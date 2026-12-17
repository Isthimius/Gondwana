using Gondwana.Assets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Tilesheets.Sources;
using SkiaSharp;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Fact]
    public void ReloadRejectsDifferentBytesDecodedAfterTheVersionRead() => RunSta(root =>
    {
        var path = Path.Combine(root, "tile.png");
        WritePreviewImage(path, Color.Red);
        var location = new AssetLocation(AssetTypes.Image, path);
        var previous = DocumentSourceVersion.Read(location);
        var accepted = new Dictionary<AssetLocation, DocumentSourceVersion> { [location] = previous };
        WritePreviewImage(path, Color.Blue);
        using var catalog = new AssetPackageCatalog();
        var sheet = new TilesheetDefinition { Image = new() { FilePath = "tile.png" } };
        var first = DependencyPreviewReload.TryReload(accepted, _ => null, catalog.Invalidate, () =>
        {
            WritePreviewImage(path, Color.Green);
            return Load();
        }, catalog);
        Assert.Null(first);
        var retry = DependencyPreviewReload.TryReload(accepted, _ => null, catalog.Invalidate, Load, catalog);
        Assert.Equal(DocumentSourceVersion.Read(location), Assert.Single(retry!).Value);

        bool Load()
        {
            using var bitmap = AuthoringPreviewImage.Load(sheet, root, catalog);
            Assert.Equal(Color.Green.ToArgb(), bitmap.GetPixel(0, 0).ToArgb());
            return true;
        }
    });

    [Fact]
    public void PreviewCopyHasIndependentStraightAlphaPixelsOnEveryRow()
    {
        using var pixels = new SKBitmap(new SKImageInfo(3, 2, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        pixels.Erase(SKColors.Red);
        pixels.SetPixel(2, 1, new SKColor(64, 128, 255, 128));
        using var preview = AuthoringPreviewImage.FromDecoded(pixels);
        pixels.Erase(SKColors.Black);
        Assert.Equal(Color.Red.ToArgb(), preview.GetPixel(2, 0).ToArgb());
        Assert.Equal(Color.FromArgb(128, 64, 128, 255).ToArgb(), preview.GetPixel(2, 1).ToArgb());
    }
}
