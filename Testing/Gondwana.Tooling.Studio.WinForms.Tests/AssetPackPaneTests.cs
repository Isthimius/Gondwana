using System.Reflection;
using Gondwana.Assets;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    private static string CreatePackArchive(string root, string name = "siege.fortifications")
    {
        var path = Path.Combine(root, name + ".gaf");

        using var archive = AssetsFile.LoadOrCreate(
            path,
            null,
            false,
            register: false);

        archive.Add(AssetTypes.Misc, "README.md", () => new MemoryStream("A tower sprite"u8.ToArray()));
        archive.Add(AssetTypes.SpriteDefinition, "tower.gspr", () => new MemoryStream("""{"Key":"tower"}"""u8.ToArray()));
        archive.Save();
        return path;
    }

    private static void SaveTwoPaneArchiveLayout()
    {
        using var form = new Form { Opacity = 0, ShowInTaskbar = false };
        var workspace = new EditorDockWorkspace("gaf");
        form.Controls.Add(workspace);
        var assets = workspace.AddPane("assets", "Assets");
        var preview = workspace.AddPane("preview", "Preview");
        workspace.Place(assets, () => assets.Show(workspace.DockPanel, DockState.Document));
        workspace.Place(preview, () => preview.Show(assets.Pane, DockAlignment.Right, .30));
        workspace.InitializeLayout();
        workspace.ResetLayout();
        form.Show();
        Application.DoEvents();
        preview.Hide();
    }

    [Fact]
    public void StudioPackPaneBelongsToTheActiveArchiveAndRestoresOlderLayouts() => RunSta(root =>
    {
        var path = CreatePackArchive(root);
        var otherPath = CreatePackArchive(root, "other");
        SaveTwoPaneArchiveLayout();
        using var studio = Host(root);
        var tab = studio.OpenDocument(path);
        var editor = Assert.IsType<AssetEditorControl>(tab.Document.Editor);
        Application.DoEvents();
        Assert.Equal(["Assets", "Preview", "Asset Pack"], tab.Document.PaneNames);
        Assert.False(editor.IsPaneVisible("Preview"));
        Assert.True(editor.IsPaneVisible("Asset Pack"));
        var inner = Assert.Single(Descendants(editor).OfType<EditorDockWorkspace>());
        var pack = inner.DockPanel.Contents.OfType<PersistentDockContent>().Single(pane => pane.PersistenceId == "gaf.pack");
        Assert.DoesNotContain(pack, studio.Workspace.Contents.Cast<IDockContent>());
        pack.Hide();

        var view = (ToolStripMenuItem)studio.MainMenuStrip!.Items[1];
        studio.RebuildViewMenu();
        var item = view.DropDownItems.OfType<ToolStripMenuItem>().Single(entry => entry.Text == "Asset Pack");
        Assert.False(item.Checked);
        item.PerformClick();
        Application.DoEvents();
        Assert.True(editor.IsPaneVisible("Asset Pack"));
        Assert.False(editor.IsPaneVisible("Preview"));
        Assert.False(tab.Document.Dirty());

        var other = studio.OpenDocument(otherPath);
        var sibling = Assert.IsType<AssetEditorControl>(other.Document.Editor);
        Assert.NotSame(editor.PackPane, sibling.PackPane);
        Assert.True(sibling.ShowPane("Asset Pack"));
        Application.DoEvents();
        sibling.PackPane.ValidatePack(saved: false);
        Assert.Equal("Draft in memory · Valid", sibling.PackPane.Validation);
        Assert.Empty(editor.PackPane.Validation);
        Assert.False(other.Document.Dirty());
        Assert.False(tab.Document.Dirty());

        studio.NewDocument("gscn").Activate();
        Application.DoEvents();
        studio.RebuildViewMenu();
        Assert.DoesNotContain(view.DropDownItems.OfType<ToolStripMenuItem>(), entry => entry.Text == "Asset Pack");
        tab.Activate();
        Application.DoEvents();
        studio.RebuildViewMenu();
        Assert.True(view.DropDownItems.OfType<ToolStripMenuItem>().Single(entry => entry.Text == "Asset Pack").Checked);
        editor.ResetLayout();
    });

    [Fact]
    public void StudioChecksDraftAndSavedContentsIndependentlyWithoutChangingTheDocument() => RunSta(root =>
    {
        var path = CreatePackArchive(root);
        using var studio = Host(root);
        var tab = studio.OpenDocument(path);
        var editor = Assert.IsType<AssetEditorControl>(tab.Document.Editor);
        Assert.True(editor.ShowPane("Asset Pack"));
        Application.DoEvents();
        var pane = editor.PackPane;
        var buttons = Descendants(pane).OfType<ToolStrip>().SelectMany(bar => bar.Items.OfType<ToolStripButton>()).ToArray();
        Assert.Equal(["Validate draft", "Validate saved"], buttons.Select(button => button.Text));
        Assert.Contains("tower.gspr", pane.Summary);
        Assert.Contains("Misc", pane.Summary);
        buttons[0].PerformClick();
        Assert.Equal("Draft in memory · Valid", pane.Validation);
        Assert.False(tab.Document.Dirty());

        editor.AssetsFile.Add(AssetTypes.SpriteDefinition, "other.gspr", () => new MemoryStream("""{"Key":"TOWER"}"""u8.ToArray()));
        editor.MarkChanged();
        Assert.Empty(pane.Validation);
        Assert.Contains("other.gspr", pane.Summary);
        buttons[0].PerformClick();
        Assert.Contains("Draft in memory · Validation failed", pane.Validation);
        var result = pane.Controls.OfType<ValidationTextBox>().Single(box => box.AccessibleName == "Pack validation");
        AssertAssetColor(result, "pack.duplicate", MessageSeverity.Error);

        Assert.True(buttons[1].Enabled);
        buttons[1].PerformClick();
        Assert.Equal("Saved archive on disk · Valid", pane.Validation);
        Assert.DoesNotContain("pack.duplicate", pane.Validation);
        Assert.True(tab.Document.Dirty());
    });

    [Fact]
    public void StandalonePackPaneRestoresOlderLayouts() => RunSta(root =>
    {
        var path = CreatePackArchive(root);
        SaveTwoPaneArchiveLayout();
        Assert.True(File.Exists(new DockLayoutStore("gaf").FilePath));
        using var shell = StandaloneHost(path, "gaf");
        var editor = Assert.IsType<AssetEditorControl>(StandaloneEditor(shell, "gaf"));
        Assert.False(editor.IsPaneVisible("Preview"));
        var inner = Descendants(editor).OfType<EditorDockWorkspace>().Single();
        var pack = inner.DockPanel.Contents.OfType<PersistentDockContent>().Single(pane => pane.PersistenceId == "gaf.pack");
        var grid = inner.DockPanel.Contents.OfType<DockContent>().Single(pane => pane.Text == "Assets");
        pack.Show(grid.Pane, DockAlignment.Bottom, .4);
        Assert.NotSame(grid.Pane, pack.Pane);
        pack.Hide();
        var view = shell.MainMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(item => item.Text == "&View");

        void Click(string title)
        {
            view.ShowDropDown();
            view.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == title).PerformClick();
            view.HideDropDown();
            Application.DoEvents();
        }

        Click("Asset Pack");
        Assert.True(editor.IsPaneVisible("Asset Pack"));
        pack.Hide();
        Click("Show all asset panes");
        Assert.True(editor.IsPaneVisible("Preview"));
        Assert.True(editor.IsPaneVisible("Asset Pack"));
        Click("Reset active editor layout");
        Assert.Same(pack.Pane, inner.DockPanel.Contents.OfType<DockContent>().Single(pane => pane.Text == "Preview").Pane);
        Assert.False(editor.IsDirty);
    });

    [Fact]
    public void StandalonePackPaneFollowsArchiveHistoryAndSave() => RunSta(root =>
    {
        var path = CreatePackArchive(root);
        using var host = StandaloneHost(path, "gaf");
        var editor = Assert.IsType<AssetEditorControl>(StandaloneEditor(host, "gaf"));
        Assert.True(editor.ShowPane("Asset Pack"));
        Application.DoEvents();
        var pane = editor.PackPane;
        Assert.Contains("tower.gspr", pane.Summary);
        Assert.True(editor.ReplaceAsset(AssetTypes.SpriteDefinition, "tower.gspr", """{"Key":"fortress"}"""u8.ToArray()));
        Assert.Contains("fortress", pane.Summary);
        pane.ValidatePack(saved: false);
        Assert.Equal("Draft in memory · Valid", pane.Validation);
        editor.History.Undo();
        Assert.Empty(pane.Validation);
        Assert.DoesNotContain("fortress", pane.Summary);
        Assert.False(editor.IsDirty);
        editor.History.Redo();
        Assert.Contains("fortress", pane.Summary);
        editor.SaveTo(path);
        pane.ValidatePack(saved: true);
        Assert.Equal("Saved archive on disk · Valid", pane.Validation);
        Assert.False(editor.IsDirty);
    });

    [Fact]
    public void StandalonePacksFollowTheirOwnArchiveAndDocumentHistory() => RunSta(root =>
    {
        var first = NativeArchive(root);
        var second = CreatePackArchive(root, "other");
        using var shell = StandaloneHost(first, "gaf");
        var editor = Assert.IsType<AssetEditorControl>(StandaloneEditor(shell, "gaf"));
        var tab = StandaloneTab(editor);
        Assert.True(editor.ShowPane("Asset Pack"));
        Application.DoEvents();
        var pane = Assert.IsType<AssetPackPane>(editor.PackPane);
        Assert.Contains("nested/same.gspr", pane.Summary);
        pane.ValidatePack(saved: true);
        Assert.NotEmpty(pane.Validation);
        var dock = shell.Controls.OfType<DockPanel>().Single();
        ActivateTestOwner(shell);
        shell.GetType().GetMethod("OpenDocument", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(shell, [second]);
        Application.DoEvents();
        var active = Assert.IsType<AssetEditorDocument>(dock.ActiveDocument);
        Assert.Equal(second, active.FilePath);
        Assert.True(active.ShowPane("Asset Pack"));
        Application.DoEvents();
        Assert.Contains("tower.gspr", active.Editor.PackPane.Summary);
        Assert.Empty(active.Editor.PackPane.Validation);
        Assert.False(active.Editor.IsDirty);
        ActivateTestOwner(shell);
        tab.Activate();
        Application.DoEvents();
        Assert.Same(tab, dock.ActiveDocument);
        Assert.Contains("nested/same.gspr", pane.Summary);
        Assert.NotEmpty(pane.Validation);
        Assert.False(editor.IsDirty);
        Assert.False(active.Editor.History.CanUndo);
    });
}
