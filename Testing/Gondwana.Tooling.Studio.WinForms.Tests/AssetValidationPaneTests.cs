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

    private static (ToolStripButton Draft, ToolStripButton Saved) ArchiveValidationButtons(AssetValidationPane pane)
    {
        var buttons = Descendants(pane).OfType<ToolStrip>().SelectMany(bar => bar.Items.OfType<ToolStripButton>()).ToArray();
        Assert.Equal(["Validate draft", "Validate saved"], buttons.Select(button => button.Text));
        return (buttons[0], buttons[1]);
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
    public void StudioValidationPaneBelongsToTheActiveArchiveAndRestoresOlderLayouts() => RunSta(root =>
    {
        var path = CreatePackArchive(root);
        var otherPath = CreatePackArchive(root, "other");
        SaveTwoPaneArchiveLayout();
        using var studio = Host(root);
        var tab = studio.OpenDocument(path);
        var editor = Assert.IsType<AssetEditorControl>(tab.Document.Editor);
        Application.DoEvents();
        Assert.Equal(["Assets", "Preview", "Validation"], tab.Document.PaneNames);
        Assert.False(editor.IsPaneVisible("Preview"));
        Assert.True(editor.IsPaneVisible("Validation"));
        var inner = Assert.Single(Descendants(editor).OfType<EditorDockWorkspace>());
        var validation = inner.DockPanel.Contents.OfType<PersistentDockContent>().Single(pane => pane.PersistenceId == "gaf.pack");
        Assert.DoesNotContain(validation, studio.Workspace.Contents.Cast<IDockContent>());
        validation.Hide();

        var view = (ToolStripMenuItem)studio.MainMenuStrip!.Items[1];
        studio.RebuildViewMenu();
        var item = view.DropDownItems.OfType<ToolStripMenuItem>().Single(entry => entry.Text == "Validation");
        Assert.False(item.Checked);
        item.PerformClick();
        Application.DoEvents();
        Assert.True(editor.IsPaneVisible("Validation"));
        Assert.False(editor.IsPaneVisible("Preview"));
        Assert.False(tab.Document.Dirty());

        var other = studio.OpenDocument(otherPath);
        var sibling = Assert.IsType<AssetEditorControl>(other.Document.Editor);
        Assert.NotSame(editor.ValidationPane, sibling.ValidationPane);
        Assert.True(sibling.ShowPane("Validation"));
        Application.DoEvents();
        ArchiveValidationButtons(sibling.ValidationPane).Saved.PerformClick();
        Assert.Equal("Saved archive on disk · Valid", sibling.ValidationPane.Validation);
        Assert.Empty(editor.ValidationPane.Validation);
        Assert.False(other.Document.Dirty());
        Assert.False(tab.Document.Dirty());

        var scene = studio.NewDocument("gscn");
        scene.Activate();
        Application.DoEvents();
        studio.RebuildViewMenu();
        var sceneValidation = view.DropDownItems.OfType<ToolStripMenuItem>().Single(entry => entry.Text == "Validation");
        Assert.Equal(scene.Document.IsPaneVisible("Validation"), sceneValidation.Checked);
        Assert.DoesNotContain(view.DropDownItems.OfType<ToolStripMenuItem>(), entry => entry.Text == "Assets");
        tab.Activate();
        Application.DoEvents();
        studio.RebuildViewMenu();
        Assert.True(view.DropDownItems.OfType<ToolStripMenuItem>().Single(entry => entry.Text == "Validation").Checked);
        editor.ResetLayout();
    });

    [Fact]
    public void StudioValidationTracksFirstSaveEvenWhileHidden() => RunSta(root =>
    {
        var path = Path.Combine(root, "first.gaf");
        using var studio = Host(root);
        var tab = studio.NewDocument("gaf", path);
        var editor = Assert.IsType<AssetEditorControl>(tab.Document.Editor);
        var (draft, saved) = ArchiveValidationButtons(editor.ValidationPane);
        Assert.True(draft.Enabled);
        Assert.False(saved.Enabled);
        Assert.True(AwaitUi(studio.SaveDocument(tab, destination: path)));
        Assert.False(draft.Enabled);
        Assert.True(saved.Enabled);
        Assert.True(editor.ShowPane("Validation"));
        Application.DoEvents();
        Assert.False(draft.Enabled);
        Assert.True(saved.Enabled);
    });

    [Fact]
    public void StudioChecksDraftAndSavedContentsIndependentlyWithoutChangingTheDocument() => RunSta(root =>
    {
        var path = CreatePackArchive(root);
        using var studio = Host(root);
        var tab = studio.OpenDocument(path);
        var editor = Assert.IsType<AssetEditorControl>(tab.Document.Editor);
        Assert.True(editor.ShowPane("Validation"));
        Application.DoEvents();
        var pane = editor.ValidationPane;
        var (draft, saved) = ArchiveValidationButtons(pane);
        Assert.False(draft.Enabled);
        Assert.True(saved.Enabled);
        saved.PerformClick();
        Assert.Equal("Saved archive on disk · Valid", pane.Validation);
        Assert.False(tab.Document.Dirty());

        editor.AssetsFile.Add(AssetTypes.SpriteDefinition, "other.gspr", () => new MemoryStream("""{"Key":"TOWER"}"""u8.ToArray()));
        editor.MarkChanged();
        Assert.Empty(pane.Validation);
        Assert.True(draft.Enabled);
        draft.PerformClick();
        Assert.Contains("Draft in memory · Validation failed", pane.Validation);
        var result = Assert.Single(pane.Controls.OfType<ValidationTextBox>());
        AssertAssetColor(result, "pack.duplicate", MessageSeverity.Error);

        Assert.True(saved.Enabled);
        saved.PerformClick();
        Assert.Equal("Saved archive on disk · Valid", pane.Validation);
        Assert.DoesNotContain("pack.duplicate", pane.Validation);
        Assert.True(tab.Document.Dirty());
    });

    [Fact]
    public void StandaloneValidationPaneRestoresOlderLayouts() => RunSta(root =>
    {
        var path = CreatePackArchive(root);
        SaveTwoPaneArchiveLayout();
        Assert.True(File.Exists(new DockLayoutStore("gaf").FilePath));
        using var shell = StandaloneHost(path, "gaf");
        var editor = Assert.IsType<AssetEditorControl>(StandaloneEditor(shell, "gaf"));
        Assert.False(editor.IsPaneVisible("Preview"));
        var inner = Descendants(editor).OfType<EditorDockWorkspace>().Single();
        var validation = inner.DockPanel.Contents.OfType<PersistentDockContent>().Single(pane => pane.PersistenceId == "gaf.pack");
        var grid = inner.DockPanel.Contents.OfType<DockContent>().Single(pane => pane.Text == "Assets");
        validation.Show(grid.Pane, DockAlignment.Bottom, .4);
        Assert.NotSame(grid.Pane, validation.Pane);
        validation.Hide();
        var view = shell.MainMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(item => item.Text == "&View");

        void Click(string title)
        {
            view.ShowDropDown();
            view.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == title).PerformClick();
            view.HideDropDown();
            Application.DoEvents();
        }

        Click("Validation");
        Assert.True(editor.IsPaneVisible("Validation"));
        validation.Hide();
        Click("Show all asset panes");
        Assert.True(editor.IsPaneVisible("Preview"));
        Assert.True(editor.IsPaneVisible("Validation"));
        Click("Reset active editor layout");
        Assert.Same(validation.Pane, inner.DockPanel.Contents.OfType<DockContent>().Single(pane => pane.Text == "Preview").Pane);
        Assert.False(editor.IsDirty);
    });

    [Fact]
    public void StandaloneValidationPaneFollowsArchiveHistoryAndSave() => RunSta(root =>
    {
        var path = CreatePackArchive(root);
        using var host = StandaloneHost(path, "gaf");
        var editor = Assert.IsType<AssetEditorControl>(StandaloneEditor(host, "gaf"));
        Assert.True(editor.ShowPane("Validation"));
        Application.DoEvents();
        var pane = editor.ValidationPane;
        var (draft, saved) = ArchiveValidationButtons(pane);
        Assert.False(draft.Enabled);
        Assert.True(saved.Enabled);
        Assert.True(editor.ReplaceAsset(AssetTypes.SpriteDefinition, "tower.gspr", """{"Key":"fortress"}"""u8.ToArray()));
        Assert.True(draft.Enabled);
        draft.PerformClick();
        Assert.Equal("Draft in memory · Valid", pane.Validation);
        editor.History.Undo();
        Assert.Empty(pane.Validation);
        Assert.False(draft.Enabled);
        Assert.False(editor.IsDirty);
        editor.History.Redo();
        Assert.True(draft.Enabled);
        editor.SaveTo(path);
        Assert.False(draft.Enabled);
        saved.PerformClick();
        Assert.Equal("Saved archive on disk · Valid", pane.Validation);
        Assert.False(editor.IsDirty);
    });

    [Fact]
    public void StandaloneValidationResultsFollowTheirOwnArchiveAndDocumentHistory() => RunSta(root =>
    {
        var first = NativeArchive(root);
        var second = CreatePackArchive(root, "other");
        using var shell = StandaloneHost(first, "gaf");
        var editor = Assert.IsType<AssetEditorControl>(StandaloneEditor(shell, "gaf"));
        var tab = StandaloneTab(editor);
        Assert.True(editor.ShowPane("Validation"));
        Application.DoEvents();
        var pane = Assert.IsType<AssetValidationPane>(editor.ValidationPane);
        ArchiveValidationButtons(pane).Saved.PerformClick();
        Assert.NotEmpty(pane.Validation);
        var dock = shell.Controls.OfType<DockPanel>().Single();
        ActivateTestOwner(shell);
        shell.GetType().GetMethod("OpenDocument", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(shell, [second]);
        Application.DoEvents();
        var active = Assert.IsType<AssetEditorDocument>(dock.ActiveDocument);
        Assert.Equal(second, active.FilePath);
        Assert.True(active.ShowPane("Validation"));
        Application.DoEvents();
        Assert.NotSame(pane, active.Editor.ValidationPane);
        Assert.Empty(active.Editor.ValidationPane.Validation);
        Assert.False(active.Editor.IsDirty);
        ActivateTestOwner(shell);
        tab.Activate();
        Application.DoEvents();
        Assert.Same(tab, dock.ActiveDocument);
        Assert.NotEmpty(pane.Validation);
        Assert.False(editor.IsDirty);
        Assert.False(active.Editor.History.CanUndo);
    });
}
