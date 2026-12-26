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

        archive.Add(AssetTypes.Misc, "license.txt", () => new MemoryStream("Original terms"u8.ToArray()));
        using var thumbnail = new Bitmap(2, 2);
        using var bytes = new MemoryStream();
        thumbnail.Save(bytes, System.Drawing.Imaging.ImageFormat.Png);
        bytes.Position = 0;
        archive.Add(AssetTypes.Image, "thumbnail.png", bytes);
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
        Assert.True(sibling.PackPane.Apply(new() { Id = "other", Version = "1.0.0", DisplayName = "Other" }));
        Assert.True(other.Document.Dirty());
        Assert.Null(AssetPackManifest.Read(editor.AssetsFile));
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
    public void StudioSaveRevealsPendingPackPropertiesAndPersistsAppliedEdits() => RunSta(root =>
    {
        var path = CreatePackArchive(root);
        using var studio = Host(root);
        var tab = studio.OpenDocument(path);
        var editor = Assert.IsType<AssetEditorControl>(tab.Document.Editor);
        Assert.True(editor.ShowPane("Asset Pack"));
        Application.DoEvents();
        var pane = editor.PackPane;
        Descendants(pane).OfType<ToolStrip>().SelectMany(bar => bar.Items.OfType<ToolStripButton>())
            .Single(button => button.Text == "Create").PerformClick();
        var fields = Assert.Single(Descendants(pane).OfType<AssetPackPropertiesEditor>());
        var manifest = fields.ReadFields();
        Assert.Equal("siege.fortifications", manifest.Id);
        Assert.Equal("siege.fortifications", manifest.DisplayName);
        Assert.True(tab.Document.Dirty());
        var inner = Assert.Single(Descendants(editor).OfType<EditorDockWorkspace>());
        inner.DockPanel.Contents.OfType<DockContent>().Single(content => content.Text == "Asset Pack").Hide();
        Assert.False(AwaitUi(studio.SaveDocument(tab)));
        Assert.True(editor.IsPaneVisible("Asset Pack"));
        Assert.Null(AssetPackManifest.Read(editor.AssetsFile));

        Descendants(fields).OfType<Button>().Single(button => button.Text == "Apply").PerformClick();
        Assert.False(pane.Editing);
        Assert.True(tab.Document.Dirty());
        pane.ValidatePack(saved: false);
        Assert.Contains("Draft in memory · Valid", pane.Validation);
        var validateSaved = Descendants(pane).OfType<ToolStrip>().SelectMany(bar => bar.Items.OfType<ToolStripButton>())
            .Single(button => button.Text == "Validate saved");
        Assert.True(validateSaved.Enabled);
        validateSaved.PerformClick();
        Assert.Contains("Saved archive on disk · No manifest", pane.Validation);
        Assert.Contains("Validate draft", pane.Validation);
        Assert.Contains("Save, then Validate saved", pane.Validation);
        Assert.DoesNotContain("Validation failed", pane.Validation);
        editor.History.Undo();
        Assert.False(tab.Document.Dirty());
        Assert.Null(AssetPackManifest.Read(editor.AssetsFile));
        editor.History.Redo();
        Assert.True(AwaitUi(studio.SaveDocument(tab)));
        Assert.False(tab.Document.Dirty());
        validateSaved.PerformClick();
        Assert.Contains("Saved archive on disk · Valid", pane.Validation);
        using var saved = AssetsFile.LoadOrCreate(path, null, false, register: false);
        Assert.Equal(manifest.Id, AssetPackManifest.Read(saved)!.Id);
    });

    [Fact]
    public void PackPaneShowsCollisionsBeforePrefixWarningsAndPreservesSavedDependencyErrors() => RunSta(root =>
    {
        var path = CreatePackArchive(root);
        CreatePackArchive(root, "art");
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        archive.Add(AssetTypes.SpriteDefinition, "tower.gspr", () => new MemoryStream("""{"Key":"tower"}"""u8.ToArray()));
        using var editor = new AssetEditorControl(archive);
        var pane = editor.PackPane;
        var result = pane.Controls.OfType<ValidationTextBox>().Single(box => box.AccessibleName == "Pack validation");
        var manifest = new AssetPackManifest
        {
            Id = "siege.fortifications",
            Version = "1.0.0",
            DisplayName = "Fortifications",
            Dependencies = [new() { Id = "art", Version = "1.0.0" }]
        };
        Assert.True(pane.Apply(manifest));
        editor.SaveTo(path);
        manifest.Dependencies.Clear();
        Assert.True(pane.Apply(manifest));
        pane.ValidatePack(saved: true);
        Assert.Contains("Saved archive on disk · Validation failed", pane.Validation);
        Assert.Contains("art.gaf", pane.Validation);
        Assert.DoesNotContain("only in your draft", pane.Validation);

        pane.ValidatePack(saved: false);
        Assert.Contains("Draft in memory · Valid with warnings", pane.Validation);
        AssertAssetColor(result, "pack.prefix", MessageSeverity.Warning);
        Assert.Contains("Load order", pane.Validation);

        editor.AssetsFile.Add(AssetTypes.SpriteDefinition, "other.gspr", () => new MemoryStream("""{"Key":"TOWER"}"""u8.ToArray()));
        editor.MarkChanged();
        pane.ValidatePack(saved: false);
        Assert.Contains("Draft in memory · Validation failed", pane.Validation);
        AssertAssetColor(result, "pack.duplicate", MessageSeverity.Error);
        AssertAssetColor(result, "pack.prefix", MessageSeverity.Warning);
        Assert.True(pane.Validation.IndexOf("pack.duplicate", StringComparison.Ordinal) <
                    pane.Validation.IndexOf("pack.prefix", StringComparison.Ordinal));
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
        Assert.Null(AssetPackManifest.Read(editor.AssetsFile));
        Assert.False(editor.IsDirty);
    });

    [Fact]
    public void StandalonePackEditsRespectHistoryDraftValidationSaveAndCopy() => RunSta(root =>
    {
        var path = CreatePackArchive(root);
        using var host = StandaloneHost(path, "gaf");
        var editor = Assert.IsType<AssetEditorControl>(StandaloneEditor(host, "gaf"));
        Assert.True(editor.ShowPane("Asset Pack"));
        Application.DoEvents();
        var pane = Assert.IsType<AssetPackPane>(editor.PackPane);
        Assert.Contains("Ordinary archive", pane.Summary);
        Assert.False(editor.IsDirty);
        var create = Descendants(pane).OfType<ToolStrip>().SelectMany(bar => bar.Items.OfType<ToolStripButton>())
            .Single(button => button.Text == "Create");
        create.PerformClick();
        var fields = Assert.Single(Descendants(pane).OfType<AssetPackPropertiesEditor>());
        Assert.True(editor.IsDirty);
        Assert.False(editor.CommitEdits());
        Assert.Throws<InvalidOperationException>(() => editor.SaveTo(path));
        Descendants(fields).OfType<Button>().Single(button => button.Text == "Cancel").PerformClick();
        Assert.False(editor.IsDirty);
        Assert.Null(AssetPackManifest.Read(editor.AssetsFile));

        create.PerformClick();
        fields = Assert.Single(Descendants(pane).OfType<AssetPackPropertiesEditor>());
        var controls = Descendants(fields).ToArray();
        var rows = controls.OfType<DataGridView>().Single();
        rows.Rows.Add("siege.stone", "1.*");
        Assert.Throws<InvalidDataException>(() => fields.ReadFields());
        rows.Rows[0].Cells[1].Value = "1.0.0";
        controls.OfType<ComboBox>().Single(combo => combo.AccessibleName == "Thumbnail").SelectedIndex = 1;
        controls.OfType<ComboBox>().Single(combo => combo.AccessibleName == "License entry").SelectedIndex = 1;
        var manifest = fields.ReadFields();
        controls.OfType<Button>().Single(button => button.Text == "Apply").PerformClick();
        Assert.False(pane.Editing);
        Assert.True(editor.CommitEdits());
        Assert.True(editor.IsDirty);
        Assert.Contains("siege.stone", pane.Summary);
        Assert.NotNull(Descendants(pane).OfType<PictureBox>().Single().Image);
        pane.ValidatePack(saved: false);
        Assert.Contains("Draft in memory", pane.Validation);
        Assert.Contains("siege.stone", pane.Validation);
        editor.History.Undo();
        Assert.Equal("", pane.Validation);
        Assert.False(editor.IsDirty);
        Assert.Null(AssetPackManifest.Read(editor.AssetsFile));
        editor.History.Redo();
        manifest.Dependencies.Clear();
        Assert.True(pane.Apply(manifest));
        pane.ValidatePack(saved: false);
        Assert.Contains("Draft in memory · Valid", pane.Validation);
        pane.ValidatePack(saved: true);
        Assert.Contains("manifest is only in your draft", pane.Validation);
        Assert.DoesNotContain("pack.manifest.missing", pane.Validation);
        string copy = Path.Combine(root, "copy.gaf");
        editor.SaveCopyTo(copy, null, encrypt: false);
        Assert.Equal(path, editor.FilePath);
        Assert.True(editor.IsDirty);

        using (var copied = AssetsFile.LoadOrCreate(copy, null, false, register: false))
            Assert.Equal("thumbnail.png", AssetPackManifest.Read(copied)!.ThumbnailEntry);

        editor.SaveTo(path);
        pane.ValidatePack(saved: true);
        Assert.Contains("Saved archive on disk · Valid", pane.Validation);
        Assert.False(editor.IsDirty);
        Assert.True(pane.Apply(null));
        Assert.True(editor.IsDirty);
        Assert.Null(AssetPackManifest.Read(editor.AssetsFile));
        editor.History.Undo();
        Assert.Equal("license.txt", AssetPackManifest.Read(editor.AssetsFile)!.LicenseEntry);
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
        Assert.True(pane.Apply(new() { Id = "castle", Version = "1.0.0", DisplayName = "Castle" }));
        var dock = shell.Controls.OfType<DockPanel>().Single();
        ActivateTestOwner(shell);
        shell.GetType().GetMethod("OpenDocument", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(shell, [second]);
        Application.DoEvents();
        var active = Assert.IsType<AssetEditorDocument>(dock.ActiveDocument);
        Assert.Equal(second, active.FilePath);
        Assert.True(active.ShowPane("Asset Pack"));
        Application.DoEvents();
        Assert.Contains("Ordinary archive", active.Editor.PackPane!.Summary);
        Assert.False(active.Editor.IsDirty);
        ActivateTestOwner(shell);
        tab.Activate();
        Application.DoEvents();
        Assert.Same(tab, dock.ActiveDocument);
        Assert.Contains("Castle", pane.Summary);
        editor.History.Undo();
        Assert.False(editor.IsDirty);
        Assert.False(active.Editor.History.CanUndo);
    });
}
