using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Tilesheets.Sources;
using SkiaSharp;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Returns the versions a successful explicit reload can accept, or null on any failed input.</summary>
internal static class DependencyPreviewReload
{
    internal static Dictionary<AssetLocation, DocumentSourceVersion>? TryReload(
        IReadOnlyDictionary<AssetLocation, DocumentSourceVersion> accepted,
        Func<string, string?> password,
        Action<string> invalidate,
        Func<bool> reload,
        AssetPackageCatalog? packages = null)
    {
        var versions = new Dictionary<AssetLocation, DocumentSourceVersion>(DocumentSourceDependencies.Comparer);
        var decoded = new HashSet<AssetLocation>(DocumentSourceDependencies.Comparer);
        bool complete = true;
        using var reads = new DocumentSourceVersion.ReadBatch();

        foreach (var (location, previous) in accepted)
        {
            var current = reads.Read(location, password(location.Path));
            versions.Add(location, current);

            if (current.Status != DocumentSourceStatus.Available && current != previous)
                complete = false;
        }

        foreach (var path in versions.Keys.Select(location => location.Path).Distinct(StringComparer.OrdinalIgnoreCase))
            invalidate(path);

        var outer = packages?.ImageDecoded;

        try
        {
            if (packages is not null)
                packages.ImageDecoded = Observe;

            // Always refresh the editor so that a failed read also retires stale pixels.
            if (!reload() || !complete)
                return null;
        }
        finally
        {
            if (packages is not null)
                packages.ImageDecoded = outer;
        }

        // Only inactive images can be proven by independently decoding disk.
        // An active override may have supplied entirely different bytes.
        foreach (var (location, previous) in accepted)
        {
            var current = versions[location];

            if (location.AssetType != AssetTypes.Image || decoded.Contains(location) || current.ContentHash == previous.ContentHash)
                continue;

            var checkedVersion = reads.Read(location, password(location.Path), (_, stream) =>
            {
                using var image = SKBitmap.Decode(stream);
                complete &= image is not null;
            });

            if (!complete || checkedVersion != current)
                return null;
        }

        return versions;

        void Observe(AssetLocation location, string? hash)
        {
            if (!versions.TryGetValue(location, out var expected))
                return;

            complete &= hash is not null && expected.ContentHash == hash;
            decoded.Add(location);
        }
    }
}
