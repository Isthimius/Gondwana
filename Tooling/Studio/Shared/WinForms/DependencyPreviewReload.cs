using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using SkiaSharp;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Returns the versions a successful explicit reload can accept, or null on any failed input.</summary>
internal static class DependencyPreviewReload
{
    internal static Dictionary<AssetLocation, DocumentSourceVersion>? TryReload(
        IReadOnlyDictionary<AssetLocation, DocumentSourceVersion> accepted,
        Func<string, string?> password,
        Action<string> invalidate,
        Func<bool> reload)
    {
        var versions = new Dictionary<AssetLocation, DocumentSourceVersion>(DocumentSourceDependencies.Comparer);
        bool complete = true;

        using (var reads = new DocumentSourceVersion.ReadBatch())
        {
            foreach (var (location, previous) in accepted)
            {
                var current = reads.Read(location, password(location.Path),
                    location.AssetType == AssetTypes.Image ? CheckImage : null);
                versions.Add(location, current);

                if (current.Status != DocumentSourceStatus.Available && current != previous)
                    complete = false;

                // Editors only materialize the selected member. Check changed image
                // payloads for all members using the same stream as the accepted hash.
                void CheckImage(string hash, Stream stream)
                {
                    if (hash == previous.ContentHash)
                        return;

                    using var image = SKBitmap.Decode(stream);

                    if (image is null)
                        complete = false;
                }
            }
        }

        foreach (var path in versions.Keys.Select(location => location.Path).Distinct(StringComparer.OrdinalIgnoreCase))
            invalidate(path);

        // Always refresh the actual editor so it can show diagnostics and discard stale artwork.
        return reload() && complete ? versions : null;
    }
}
