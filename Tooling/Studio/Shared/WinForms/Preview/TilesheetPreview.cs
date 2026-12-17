using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Owns one decoded image and records the physical inputs that made it.</summary>
internal sealed class TilesheetPreview : IDisposable
{
    private readonly Dictionary<string, (long Length, DateTime Modified)> _versions = new(StringComparer.OrdinalIgnoreCase);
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
            Observe(resource.Path);
            Image = AuthoringPreviewImage.Load(definition, resource.BaseDirectory, packages, resource.ArchivePath, Observe);
            _catalog = packages;
            _catalog.Invalidated += Invalidate;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException
            or NotSupportedException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException)
        {
            // A draft with no image has no dependency to acknowledge. A failed read or
            // decode of a declared image must prevent adoption of its new version.
            ImageLoadFailed = !string.IsNullOrWhiteSpace(definition.Image.FilePath) ||
                              !string.IsNullOrWhiteSpace(definition.Image.AssetEntryName) ||
                              !string.IsNullOrWhiteSpace(definition.Image.AssetsFilePath);
            Warning = "Image cannot be previewed: " + ex.Message;
        }

        void Observe(string path) => _versions[path] = Version(path);
    }

    private void Invalidate(string? path)
    {
        if (_catalog is null || path is not null && !_versions.ContainsKey(path))
            return;

        _catalog.Invalidated -= Invalidate;
        _catalog = null;
    }

    private static (long, DateTime) Version(string path)
    {
        var info = new FileInfo(path);
        return (info.Exists ? info.Length : -1, info.LastWriteTimeUtc);
    }

    internal bool IsCurrent(AssetPackageCatalog packages) =>
        Image is not null && ReferenceEquals(_catalog, packages) &&
        _versions.All(pair => pair.Value == Version(pair.Key));

    public void Dispose()
    {
        Invalidate(null);
        Image?.Dispose();
        Image = null;
    }
}
