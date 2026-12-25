using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StudioDirectoryDragReviewsWholeLooseFileInEitherArchiveHost(bool hosted) => RunSta(root =>
    {
        string file = Path.Combine(root, "terrain.gts");
        string path = Path.Combine(root, "target.gaf");
        File.WriteAllText(file, "untouched");

        using (var initial = AssetsFile.LoadOrCreate(path, null, false, register: false))
            initial.Save();

        using var studio = Host(root);
        var address = Assert.IsType<ResourceAddress>(MainForm.DirectoryDragAddress(new TreeNode { Tag = file }));
        var data = studio.CreateAddressDrag(address);
        Assert.Equal(address, Assert.IsAssignableFrom<ResourceDragData>(data).Address);
        Assert.True(((ITypedDataObject)data).TryGetData<string[]>(DataFormats.FileDrop, autoConvert: false, out var files));
        Assert.Equal(file, Assert.Single(files!));

        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        using var standalone = hosted ? null : new AssetEditorControl(archive);
        var editor = hosted ? Assert.IsType<AssetEditorControl>(studio.OpenDocument(path).Document.Editor) : standalone!;
        var grid = Assert.IsType<DataGridView>(Private(editor, "_grid"));
        var reviewed = new List<AssetImportSource>();
        editor.ReviewImportSources = picker =>
        {
            reviewed.AddRange(picker.Sources);
            return DialogResult.Cancel;
        };

        // Across processes the standalone only needs the standard OLE file list.
        var payload = hosted ? data : new DataObject(DataFormats.FileDrop, files!);
        Assert.True(grid.AllowDrop);
        Assert.Equal(DragDropEffects.Copy, DropDependencyResource(grid, payload));
        var source = Assert.Single(reviewed);
        Assert.Equal(file, source.FilePath);
        Assert.Equal(AssetTypes.TilesheetDefinition, source.AssetType);
        Assert.False(editor.IsDirty);
        Assert.Empty(editor.AssetsFile.GetAllEntries());
        Assert.Equal("untouched", File.ReadAllText(file));
    });

    [Fact]
    public void StandaloneWorkspaceOnlyOpensArchivesAndDragsLooseFiles() => RunSta(root =>
    {
        string file = Path.Combine(root, "loose.txt");
        File.WriteAllText(file, "loose");
        using var archive = AssetsFile.LoadOrCreate(Path.Combine(root, "target.gaf"), null, false, register: false);
        archive.Save();
        using var editor = new AssetEditorControl(archive);
        using var workspace = new AssetWorkspaceControl(root);
        var opened = new List<string>();
        workspace.OpenAssetFileRequested += opened.Add;
        workspace.CreateControl();
        var tree = Assert.Single(workspace.Controls.OfType<TreeView>());
        var nodes = tree.Nodes[0].Nodes.Cast<TreeNode>();
        var package = nodes.Single(node => node.Tag as string == editor.FilePath);
        var loose = nodes.Single(node => node.Tag as string == file);
        tree.SelectedNode = loose;
        Assert.Empty(opened);
        tree.SelectedNode = package;
        Assert.Equal(editor.FilePath, Assert.Single(opened));
        Assert.Null(AssetWorkspaceControl.CreateFileDrag(package));
        Assert.Null(AssetWorkspaceControl.CreateFileDrag(tree.Nodes[0]));
        var data = Assert.IsType<DataObject>(AssetWorkspaceControl.CreateFileDrag(loose));
        string? reviewed = null;
        editor.ReviewImportSources = picker =>
        {
            reviewed = Assert.Single(picker.Sources).FilePath;
            return DialogResult.Cancel;
        };

        var preview = Assert.IsAssignableFrom<Control>(Private(editor, "_assetPreview"));
        Assert.Equal(DragDropEffects.Copy, DropDependencyResource(preview, data));
        Assert.Equal(file, reviewed);
    });

    [Fact]
    public void ArchiveDropsRejectPartialResourcesAndInvalidBatchesBeforeReview() => RunSta(root =>
    {
        string first = Path.Combine(root, "first.txt");
        string second = Path.Combine(root, "second.txt");
        File.WriteAllText(first, "first");
        File.WriteAllText(second, "second");
        using var archive = AssetsFile.LoadOrCreate(Path.Combine(root, "target.gaf"), null, false, register: false);
        archive.Save();
        using var studio = Host(root);
        using var editor = new AssetEditorControl(archive);
        var reviewed = new List<string>();
        editor.ReviewImportSources = picker =>
        {
            reviewed.AddRange(picker.Sources.Select(source => source.FilePath));
            return DialogResult.Cancel;
        };

        var packed = new ResourceAddress(new AssetLocation(AssetTypes.Misc, editor.FilePath, "first.txt"));
        var member = new ResourceAddress(new AssetLocation(AssetTypes.Misc, first), "member");
        Assert.Equal(DragDropEffects.None, DropDependencyResource(editor, studio.CreateAddressDrag(packed)));
        Assert.Equal(DragDropEffects.None, DropDependencyResource(editor, studio.CreateAddressDrag(member)));
        Assert.Equal(DragDropEffects.None, DropDependencyResource(editor, new DataObject(DataFormats.UnicodeText, first)));

        foreach (var invalid in new[] { editor.FilePath, root, first, "relative.txt", Path.Combine(root, "missing.txt") })
        {
            var batch = new DataObject(DataFormats.FileDrop, new[] { first, invalid });
            Assert.Equal(DragDropEffects.None, DropDependencyResource(editor, batch));
        }

        var files = new DataObject(DataFormats.FileDrop, new[] { first, second });
        Assert.Equal(DragDropEffects.None, DropDependencyResource(editor, files, DragDropEffects.Move));
        editor.Enabled = false;
        Assert.Equal(DragDropEffects.None, DropDependencyResource(editor, files));
        Assert.Empty(reviewed);
        editor.Enabled = true;
        Assert.Equal(DragDropEffects.Copy, DropDependencyResource(editor, files, DragDropEffects.Copy | DragDropEffects.Move));
        Assert.Equal(new[] { first, second }, reviewed);
    });
}
