using System.IO.Compression;
using Gondwana.Assets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.Sprites.WinForms.Tests;

public sealed partial class InteractionTests
{
    [Fact]
    public void ExplicitReloadReplacesSameStampPackedPixelsInABorrowedCatalog() => Sta(root =>
    {
        var (frame, _, _) = MakeSpriteDragResources(root, false);
        var sheetPath = frame.Address.Location.Path;
        var sheet = TilesheetDefinitionSerializer.Instance.Load(sheetPath, "terrain");
        sheet.Image = new() { AssetsFilePath = "images.gaf", AssetEntryName = "atlas.bmp" };
        TilesheetDefinitionSerializer.Instance.Save(sheetPath, sheet);
        var path = Path.Combine(root, "images.gaf");
        SaveImage(Color.Red);
        var stamp = File.GetLastWriteTimeUtc(path);
        long length = new FileInfo(path).Length;
        using var document = SpriteDocument.Create(root);
        document.SetLooseTilesheetSource("terrain", sheetPath);
        document.Definition.Visible = true;
        document.Definition.Frame = new() { Tilesheet = "terrain", RegionName = "ground" };
        using var packages = new AssetPackageCatalog();
        using var editor = new SpriteEditorControl(document, packages);
        using var host = ShowSpriteDropHost(editor);
        var preview = Assert.Single(Descendants(editor).OfType<SpritePreviewControl>());
        preview.Overlays.Clear();
        AssertTemplatePreviewColor(preview.DropSurface, Color.Red);
        SaveImage(Color.Blue);
        Assert.Equal(length, new FileInfo(path).Length);
        File.SetLastWriteTimeUtc(path, stamp);
        editor.ReloadSources();
        Assert.True(editor.SourcesLoadedSuccessfully);
        AssertTemplatePreviewColor(preview.DropSurface, Color.Blue);

        void SaveImage(Color color)
        {
            // Fixed-size pixels and an uncompressed entry keep both packages the same length.
            using var image = new Bitmap(32, 32);

            using (var graphics = Graphics.FromImage(image))
                graphics.Clear(color);

            using var bytes = new MemoryStream();
            image.Save(bytes, System.Drawing.Imaging.ImageFormat.Bmp);
            using var file = File.Create(path);
            using var archive = new ZipArchive(file, ZipArchiveMode.Create);
            var name = new AssetsFileEntry { AssetType = AssetTypes.Image, AssetName = "atlas.bmp" };
            using var entry = archive.CreateEntry(name.ToString(), CompressionLevel.NoCompression).Open();
            bytes.WriteTo(entry);
        }
    });

    [Fact]
    public void ExplicitReloadRetriesPasswordAfterCancellation() => Sta(root =>
    {
        var (frame, _, _) = MakeSpriteDragResources(root, true, "secret");
        string? password = null;
        using var packages = new AssetPackageCatalog { PasswordProvider = _ => password };
        using var document = SpriteDocument.Create(root);
        document.AddPackedTilesheetSource("terrain", frame.Address.Resource.Path, frame.Address.Resource.EntryName!);
        using var editor = new SpriteEditorControl(document, packages);
        Assert.False(editor.SourcesLoadedSuccessfully);
        password = "secret";
        editor.ReloadSources();
        Assert.True(editor.SourcesLoadedSuccessfully);
        Assert.NotNull(Assert.Single(TemplatePlaybackField<List<SpriteTilesheetSource>>(editor, "_sources")).Image);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RepeatedDropAfterImageInvalidationRebindsArtworkWithoutAnEdit(bool animation) => Sta(root =>
    {
        var (frame, cycle, _) = MakeSpriteDragResources(root, false, paint: bitmap =>
        {
            using var graphics = Graphics.FromImage(bitmap);
            graphics.Clear(Color.Red);
        });
        using var document = SpriteDocument.Create(root);
        document.Definition.Visible = true;
        using var packages = new AssetPackageCatalog();
        using var editor = new SpriteEditorControl(document, packages);
        using var host = ShowSpriteDropHost(editor);
        var preview = Assert.Single(Descendants(editor).OfType<SpritePreviewControl>());
        preview.Overlays.Clear();
        var canvas = preview.DropSurface;
        Drop();
        AssertTemplatePreviewColor(canvas, Color.Red);
        var previous = CanvasValue<SpriteTilesheetSource>(canvas, "_source");
        long revision = document.Revision;
        string path = Path.Combine(root, "atlas.png");

        using (var bitmap = new Bitmap(32, 32))
        {
            using (var graphics = Graphics.FromImage(bitmap))
                graphics.Clear(Color.Blue);

            bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }

        packages.Invalidate(path);
        Drop();
        Assert.Equal(revision, document.Revision);
        Assert.Null(previous.Image);
        AssertTemplatePreviewColor(canvas, Color.Blue);

        void Drop()
        {
            ResourceDragData data = animation
                ? new ResourceDragData<AnimationDrag>(cycle)
                : new ResourceDragData<TilesheetFrameDrag>(frame);
            var args = AtTemplatePreview(canvas, data);
            RaiseSpriteDrag(canvas, "Enter", args);
            RaiseSpriteDrag(canvas, "Drop", args);
            Assert.Equal(DragDropEffects.Copy, args.Effect);
            Application.DoEvents();
        }
    });
}
