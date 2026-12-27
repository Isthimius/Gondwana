using Gondwana.Assets;
using Gondwana.Tooling.Studio.Assets.WinForms;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ArchiveClipboardAndDropReviewTheSameSavedEntryInEitherHost(bool hosted) => RunSta(root =>
    {
        var sourcePath = CreatePackArchive(root);
        var destinationPath = Path.Combine(root, "target.gaf");

        using (var initial = AssetsFile.LoadOrCreate(destinationPath, null, false, register: false))
            initial.Save();

        using var studio = Host(root);
        var source = Assert.IsType<AssetEditorControl>(studio.OpenDocument(sourcePath).Document.Editor);
        var sourceGrid = Assert.IsType<DataGridView>(Private(source, "_grid"));
        DataObject? clipboard = null;
        source.WriteClipboard = data => clipboard = data;
        sourceGrid.CurrentCell = sourceGrid.Rows[0].Cells["Name"];
        PressAssetGridKey(sourceGrid, Keys.Control | Keys.C);
        var data = Assert.IsType<DataObject>(clipboard);
        var format = Assert.Single(data.GetFormats(autoConvert: false));
        Assert.True(((ITypedDataObject)data).TryGetData<string>(format, autoConvert: false, out var json));
        Assert.Contains("readme.md", json!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("A tower sprite", json!);

        // A separate process sees only the registered format and the serialized string.
        var transfer = new DataObject(format, json!);
        Assert.Equal(DragDropEffects.None, DropDependencyResource(sourceGrid, transfer));
        using var borrowed = AssetsFile.LoadOrCreate(destinationPath, null, false, register: false);
        using var standalone = hosted ? null : new AssetEditorControl(borrowed);
        var target = hosted
            ? Assert.IsType<AssetEditorControl>(studio.OpenDocument(destinationPath).Document.Editor)
            : standalone!;
        var targetGrid = Assert.IsType<DataGridView>(Private(target, "_grid"));
        int reviews = 0;
        target.ReviewImportPreview = _ =>
        {
            reviews++;
            return DialogResult.Cancel;
        };
        target.ReadClipboard = () => transfer;

        Assert.Equal(DragDropEffects.None, DropDependencyResource(targetGrid, transfer, DragDropEffects.Move));
        Assert.Equal(DragDropEffects.None, DropDependencyResource(targetGrid, new DataObject(format, "{")));
        Assert.Equal(DragDropEffects.None, DropDependencyResource(targetGrid, new DataObject(format, new string('x', 65537))));
        Assert.Equal(0, reviews);
        Assert.Equal(DragDropEffects.Copy, DropDependencyResource(targetGrid, transfer));
        Assert.Equal(1, reviews);
        PressAssetGridKey(targetGrid, Keys.Control | Keys.V);
        Assert.Equal(2, reviews);
        Assert.False(source.IsDirty);
        Assert.False(target.IsDirty);
        Assert.Empty(target.AssetsFile.GetAllEntries());
    });

    [Fact]
    public void ArchiveCopyRequiresAFileRowAndAnUnchangedSavedSource() => RunSta(root =>
    {
        var sourcePath = CreatePackArchive(root);
        using var shell = StandaloneHost(sourcePath, "gaf");
        var source = Assert.IsType<AssetEditorControl>(StandaloneEditor(shell, "gaf"));
        var grid = Assert.IsType<DataGridView>(Private(source, "_grid"));
        DataObject? clipboard = null;
        source.WriteClipboard = data => clipboard = data;
        grid.CurrentCell = grid.Rows[1].Cells["Name"];
        PressAssetGridKey(grid, Keys.Right);
        grid.CurrentCell = grid.Rows[2].Cells["Name"];
        PressAssetGridKey(grid, Keys.Control | Keys.C);
        Assert.Null(clipboard);

        grid.CurrentCell = grid.Rows[1].Cells["Name"];
        grid.ContextMenuStrip!.Items[0].PerformClick();
        var original = Assert.IsType<DataObject>(clipboard);
        clipboard = null;
        Assert.True(source.ReplaceAsset(AssetTypes.SpriteDefinition, "tower.gspr", """{"Key":"fortress"}"""u8.ToArray()));
        PressAssetGridKey(grid, Keys.Control | Keys.C);
        Assert.Null(clipboard);
        source.SaveTo(sourcePath);

        using var archive = AssetsFile.LoadOrCreate(Path.Combine(root, "target.gaf"), null, false, register: false);
        using var target = new AssetEditorControl(archive);
        int reviews = 0;
        target.ReadClipboard = () => original;
        target.ReviewImportPreview = _ =>
        {
            reviews++;
            return DialogResult.Cancel;
        };

        var targetGrid = Assert.IsType<DataGridView>(Private(target, "_grid"));
        PressAssetGridKey(targetGrid, Keys.Control | Keys.V);
        Assert.Equal(DragDropEffects.None, DropDependencyResource(targetGrid, original));
        Assert.Equal(0, reviews);
        Assert.Empty(archive.GetAllEntries());
    });
}
