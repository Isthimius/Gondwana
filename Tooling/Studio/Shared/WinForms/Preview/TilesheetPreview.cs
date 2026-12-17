using Gondwana.Assets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Owns one decoded image and records the physical inputs that made it.</summary>
internal sealed class TilesheetPreview : IDisposable
{
    private readonly Dictionary<string, AuthoringFileStamp> _versions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<AuthoringResource, string?> _entries = [];
    private AssetPackageCatalog? _catalog;
    internal Bitmap? Image { get; private set; }
    internal string? Warning { get; }
    internal bool ImageLoadFailed { get; }

    internal TilesheetPreview(AuthoringResource resource, TilesheetDefinition definition, AssetPackageCatalog packages)
    {
        if (definition.Image is null)
        {
            Warning = "GTS does not define an image source.";
            return;
        }

        try
        {
            _catalog = packages;
            _catalog.Invalidated += Invalidate;
            Observe(resource.Path);
            RememberEntry(resource);
            string? imagePath = null;
            Image = AuthoringPreviewImage.Load(definition, resource.BaseDirectory, packages, resource.ArchivePath, path =>
            {
                imagePath = path;
                Observe(path);
            });

            if (imagePath is not null && !string.IsNullOrWhiteSpace(definition.Image.AssetEntryName))
                RememberEntry(new(imagePath, AssetTypes.Image, definition.Image.AssetEntryName));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException
            or NotSupportedException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException)
        {
            Dispose();

            // A draft with no image has no dependency to acknowledge. A failed read or
            // decode of a declared image must prevent adoption of its new version.
            ImageLoadFailed = !string.IsNullOrWhiteSpace(definition.Image.FilePath) ||
                              !string.IsNullOrWhiteSpace(definition.Image.AssetEntryName) ||
                              !string.IsNullOrWhiteSpace(definition.Image.AssetsFilePath);
            Warning = "Image cannot be previewed: " + ex.Message;
        }
        catch
        {
            Dispose();
            throw;
        }

        void Observe(string path)
        {
            if (_versions.ContainsKey(path))
                return;

            if (AuthoringFileStamp.Read(path) is { } stamp)
                _versions.Add(path, stamp);
            else
                Invalidate(null);
        }

        void RememberEntry(AuthoringResource input)
        {
            if (_catalog is null || input.EntryName is null)
                return;

            // A host override can supply unsaved bytes. Its explicit invalidation
            // still applies, but no disk digest can prove reuse across a change.
            var hash = packages.PreviewEntryHash(input, _versions[input.Path], refresh: false);

            if (hash is null && packages.OpenAssetOverride is null)
                Invalidate(null);
            else
                _entries.Add(input, hash);
        }
    }

    private void Invalidate(string? path, bool verifyEntries = false)
    {
        if (_catalog is null || path is not null && !_versions.ContainsKey(path))
            return;

        if (verifyEntries && path is not null)
        {
            // A notification overrides even a matching filesystem stamp. No I/O
            // runs on the notification path. Loose sources have no entry proof.
            _versions[path] = default;
            return;
        }

        _catalog.Invalidated -= Invalidate;
        _catalog = null;
    }

    internal bool IsCurrent(AssetPackageCatalog packages)
    {
        if (Image is null || !ReferenceEquals(_catalog, packages))
            return false;

        foreach (var (path, previous) in _versions)
        {
            if (AuthoringFileStamp.Read(path) is not { } current)
                return false;

            if (current == previous)
                continue;

            bool verified = false;

            foreach (var (resource, expected) in _entries)
            {
                if (!StringComparer.OrdinalIgnoreCase.Equals(resource.Path, path))
                    continue;

                try
                {
                    if (expected is null || packages.PreviewEntryHash(resource, current, refresh: true) != expected || _catalog is null)
                        return false;
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException
                    or NotSupportedException or UnauthorizedAccessException)
                {
                    return false;
                }

                verified = true;
            }

            // A changed loose file always rebinds. For a changed archive, retain
            // pixels only when *every* consumed entry in that archive still matches.
            if (!verified)
                return false;

            _versions[path] = current;
        }

        return true;
    }

    public void Dispose()
    {
        Invalidate(null);
        Image?.Dispose();
        Image = null;
    }
}
