using System.Runtime.ExceptionServices;
using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Audio.WinForms;
using Gondwana.Tooling.Studio.Animations.WinForms;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Scenes.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;
using Gondwana.Tooling.Studio.Sprites.WinForms;
using Gondwana.Tooling.Studio.Tilesheets.WinForms;
using Gondwana.Tooling.Studio.WinForms.Documents;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

/// <summary>
/// Contains regression tests for composition.
/// </summary>
public sealed partial class CompositionTests
{
    /// <summary>
    /// Verifies real editors save rekey recover panes and dispose.
    /// </summary>
    /// <param name="format">The format value for this test case.</param>
    /// <param name="editorType">The editor type value for this test case.</param>
    [Theory]
    [InlineData("gaf", typeof(AssetEditorControl))]
    [InlineData("gts", typeof(TilesheetEditorControl))]
    [InlineData("gani", typeof(AnimationEditorControl))]
    [InlineData("gsnd", typeof(AudioEditorControl))]
    [InlineData("gscn", typeof(SceneEditorControl))]
    [InlineData("gspr", typeof(SpriteEditorControl))]
    public void RealEditors_SaveRekeyRecoverPanesAndDispose(string format, Type editorType) => RunSta(directory =>
    {
        using var studio = Host(directory);
        var firstPath = Path.Combine(directory, "first." + format);
        var document = studio.NewDocument(format, format == "gaf" ? firstPath : null);
        var model = document.Document;
        Assert.IsType(editorType, model.Editor);
        string? stateCommand = format switch { "gspr" => "Sprite states…", "gscn" => "Placement states…", _ => null };
        if (stateCommand is not null)
        {
            var dock = Assert.Single(Descendants(model.Editor).OfType<DockPanel>());
            Assert.Contains(dock.Contents.OfType<Control>().SelectMany(Descendants).OfType<ToolStrip>()
                .SelectMany(bar => bar.Items.Cast<ToolStripItem>()), item => item.Text == stateCommand);
        }
        Assert.True(studio.Workspace.ShowDocumentIcon);
        Assert.NotNull(document.Icon);
        Assert.Equal(new Size(16, 16), document.Icon.Size);
        Assert.NotNull(StudioFileTypeIcons.ResourceFileFor(format));
        Assert.True(model.Dirty());
        Assert.EndsWith(" *", document.Text);
        Assert.Same(studio.Workspace, document.DockPanel);
        Assert.Equal(6, studio.Workspace.Contents.Count); // Document plus the five built-in tools.
        var inner = Assert.Single(Descendants(model.Editor).OfType<DockPanel>());
        var contents = inner.Contents.Cast<DockContent>().ToArray();
        if (format == "gani")
        {
            Assert.Single(contents, pane => pane.Text == "State machines");
            var animations = Assert.Single(contents, pane => pane.Text == "Animations");
            Assert.DoesNotContain(Descendants(animations).OfType<ToolStrip>().SelectMany(bar => bar.Items.Cast<ToolStripItem>()),
                item => item.Text == "State machines…");
        }

        Assert.Equal(model.PaneNames.Count, contents.Length);
        Assert.All(contents, pane => Assert.Same(inner, pane.DockPanel));

        if (model.Editor is SpriteEditorControl sprites)
        {
            sprites.Document.RenameDefinition("player");
            foreach (var key in new[] { "guard-01", "guard-02" })
            {
                sprites.Document.AddDefinition();
                sprites.Document.RenameDefinition(key);
            }
        }

        Assert.True(AwaitUi(studio.SaveDocument(document, destination: firstPath)));
        Assert.False(model.Dirty());
        Assert.Equal("first." + format, document.Text);

        switch (model.Editor)
        {
            case TilesheetEditorControl editor:
                editor.Document.MarkChanged();
                break;
            case AnimationEditorControl editor:
                editor.Document.MarkChanged();
                break;
            case AudioEditorControl editor:
                editor.Document.MarkChanged();
                break;
            case SceneEditorControl editor:
                editor.Document.MarkChanged();
                break;
            case SpriteEditorControl editor:
                editor.Document.MarkChanged();
                break;
            case AssetEditorControl editor:
                editor.MarkChanged();
                break;
        }

        Assert.True(model.Dirty());
        Assert.EndsWith(" *", document.Text);
        Assert.Same(document, studio.OpenDocument(Path.Combine(directory, ".", "FIRST." + format)));

        var target = contents[^1];
        target.Activate();
        target.Pane.CloseActiveContent();
        Assert.False(model.IsPaneVisible(target.Text));
        studio.RebuildViewMenu();
        var view = (ToolStripMenuItem)studio.MainMenuStrip!.Items[1];
        var paneItem = view.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == target.Text);
        Assert.False(paneItem.Checked);
        paneItem.PerformClick();
        Assert.True(model.IsPaneVisible(target.Text));
        Assert.Contains(target, inner.Contents.Cast<DockContent>());
        target.Pane.CloseActiveContent();

        view.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text!.StartsWith("Show all "))
            .PerformClick();

        Assert.True(model.IsPaneVisible(target.Text));

        var secondPath = Path.Combine(directory, "second." + format);
        Assert.True(AwaitUi(studio.SaveDocument(document, saveAs: true, destination: secondPath)));
        Assert.Equal(secondPath, model.Path());
        Assert.Equal("second." + format, document.Text);
        Assert.Same(document, studio.OpenDocument(secondPath));
        var oldFile = studio.OpenDocument(firstPath);
        Assert.NotSame(document, oldFile);
        Exception? collision = null;
        studio.ReportError = ex => collision = ex;
        Assert.False(AwaitUi(studio.SaveDocument(oldFile, saveAs: true, destination: secondPath)));
        Assert.IsType<InvalidOperationException>(collision);
        Assert.Equal(firstPath, oldFile.Document.Path());
        oldFile.Close();
        document.Close();
        Application.DoEvents();
        Assert.Empty(studio.Documents);
        Assert.True(model.Editor.IsDisposed);
        Assert.True(inner.IsDisposed);
        Assert.All(contents, pane => Assert.True(pane.IsDisposed));
        var reopened = studio.OpenDocument(secondPath);
        Assert.NotSame(document, reopened);

        if (reopened.Document.Editor is SpriteEditorControl restoredSprites)
            Assert.Equal(
                new[] { "player", "guard-01", "guard-02" },
                restoredSprites.Document.Definitions.Select(template => template.Key));

        Assert.Equal(
            model.PaneNames.Count,
            Assert.Single(Descendants(reopened.Document.Editor).OfType<DockPanel>()).Contents.Count);
    });

    /// <summary>Document tabs keep their own 16-pixel artwork when the directory tree is resized.</summary>
    [Fact]
    public void DocumentTabIconsAreIndependentOfNavigationIconSize() => RunSta(directory =>
    {
        using var studio = Host(directory);
        var scene = studio.NewDocument("gscn");
        Assert.NotNull(scene.Icon);
        Assert.Equal(new Size(16, 16), scene.Icon.Size);
        studio.Browser.ApplyIconSize(NavigationIconSize.Large);
        Assert.Equal(new Size(16, 16), scene.Icon.Size);

        // ZIP packages continue to use the asset icon at the document-tab size.
        var archive = studio.NewDocument("gaf", Path.Combine(directory, "package.zip"));
        Assert.NotNull(archive.Icon);
        Assert.Equal(new Size(16, 16), archive.Icon.Size);
        Assert.Equal("icons8-unpack-luggage.png", StudioFileTypeIcons.ResourceFileFor("gaf"));
    });

    /// <summary>
    /// Verifies mixed documents close cancel save and shutdown are transactional.
    /// </summary>
    [Fact]
    public void MixedDocuments_CloseCancelSaveAndShutdownAreTransactional() => RunSta(directory =>
    {
        using var studio = Host(directory);

        foreach (var format in new[] { "gts", "gani", "gsnd", "gscn", "gspr", "gaf" })
            studio.NewDocument(format, format == "gaf" ? Path.Combine(directory, "assets.gaf") : null);

        Assert.Equal(6, studio.Documents.Count);
        Assert.Equal(11, studio.Workspace.Contents.Count); // Six documents and five built-in tool panes.
        var documents = studio.Documents.ToArray();
        int prompts = 0;
        studio.AskSave = _ => ++prompts == 2 ? DialogResult.Cancel : DialogResult.No;
        Assert.False(AwaitUi(studio.ApproveShutdown()));
        Assert.All(documents, doc => Assert.False(doc.CloseApproved));
        Assert.All(documents, doc => Assert.False(doc.IsDisposed));
        studio.AskSave = _ => DialogResult.Cancel;
        documents[0].Close();
        Assert.False(documents[0].IsDisposed);
        studio.AskSave = _ => DialogResult.Yes;
        studio.SavePath = model => Path.Combine(directory, "saved." + model.Extension);
        documents[0].Close();
        Assert.True(documents[0].IsDisposed);
        Assert.True(File.Exists(Path.Combine(directory, "saved.gts")));
        prompts = 0;

        studio.AskSave = _ =>
        {
            prompts++;
            return DialogResult.No;
        };

        studio.Close();
        Assert.Equal(5, prompts);
        Assert.All(documents, doc => Assert.True(doc.IsDisposed));
        Assert.All(documents, doc => Assert.True(doc.Document.Editor.IsDisposed));
    });

    [Theory]
    [InlineData("Save")]
    [InlineData("Save As")]
    [InlineData("Save All")]
    public void SavingADuplicateTransitionIdentifiesTheDocumentAndLetsTheUserCorrectIt(string command) => RunSta(directory =>
    {
        var path = Path.Combine(directory, "adventurer.gani");
        var copy = Path.Combine(directory, "copy.gani");
        AnimationDefinitionSerializer.Instance.SaveDocument(path, new()
        {
            StateMachines = [new()
            {
                Key = "movement", DefaultState = "idle",
                States = [new() { Name = "idle" }, new() { Name = "hurt" }, new() { Name = "die" }],
                Transitions = [new() { From = "idle", To = "hurt" }, new() { From = "idle", To = "die" }]
            }]
        });
        var original = File.ReadAllBytes(path);
        using var studio = Host(directory);
        var tab = studio.OpenDocument(path);
        var editor = Assert.IsType<AnimationEditorControl>(tab.Document.Editor);
        editor.ShowPane("State machines");
        Application.DoEvents();
        var to = Assert.Single(Descendants(editor).OfType<ComboBox>(), box => box.AccessibleName == "To state");
        to.SelectedItem = "die";

        if (command == "Save All")
        {
            var other = Path.Combine(directory, "other.gani");
            File.Copy(path, other);
            studio.OpenDocument(other);
        }

        var messages = new List<Exception>();
        studio.ReportError = error =>
        {
            Assert.Same(tab, tab.Pane.ActiveContent);
            messages.Add(error);
        };
        studio.SavePath = _ => copy;
        bool Save() => AwaitUi(command == "Save All" ? studio.SaveAllDocuments() : studio.SaveDocument(tab, saveAs: command == "Save As"));
        Assert.False(Save());
        var error = Assert.IsType<InvalidDataException>(Assert.Single(messages));
        Assert.Contains("Could not save 'adventurer.gani'", error.Message);
        Assert.Contains("'idle' to 'die' is duplicated", error.Message);
        Assert.Contains("Remove one copy", error.Message);
        Assert.Contains("State machines", error.Message);
        Application.DoEvents();
        Assert.Same(tab, studio.ActiveDocument);
        Assert.True(editor.HasPendingEdits);
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.False(File.Exists(copy));

        var from = Assert.Single(Descendants(editor).OfType<ComboBox>(), box => box.AccessibleName == "From state");
        from.SelectedItem = "hurt";
        Assert.True(Save());
        Assert.Single(messages);
        var saved = AnimationDefinitionSerializer.Instance.LoadDocument(command == "Save As" ? copy : path);
        Assert.Contains(Assert.Single(saved.StateMachines).Transitions, edge => edge.From == "hurt" && edge.To == "die");
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void DirtyGaniOffersSaveDiscardAndCancelEvenWithAnInvalidMachineEdit(bool closeStudio, bool saveCorrection) => RunSta(directory =>
    {
        var path = Path.Combine(directory, "adventurer.gani");
        AnimationDefinitionSerializer.Instance.SaveDocument(path, new()
        {
            Definitions = [new() { Key = "adventurer.idle", ThrottleTime = 0.1, Frames = [new() { Tilesheet = "adventurer" }] }],
            StateMachines = [new()
            {
                Key = "adventurer.movement", DefaultState = "idle",
                States = [new() { Name = "idle", AnimationKey = "adventurer.idle" }]
            }]
        });
        var saved = File.ReadAllBytes(path);
        using var studio = Host(directory);
        var tab = studio.OpenDocument(path);
        var editor = Assert.IsType<AnimationEditorControl>(tab.Document.Editor);
        Assert.True(editor.ShowPane("State machines"));
        Application.DoEvents();
        var key = Assert.Single(Descendants(editor).OfType<TextBox>(), box => box.AccessibleName == "Machine key");
        key.Text = "";
        Assert.True(editor.HasPendingEdits);
        Assert.False(editor.Document.History.CanUndo);
        Assert.EndsWith(" *", tab.Text);
        var failures = new List<Exception>();
        studio.ReportError = failures.Add;
        int prompts = 0;
        var choice = DialogResult.Cancel;
        studio.AskSave = model =>
        {
            Assert.Same(tab.Document, model);
            prompts++;
            return choice;
        };

        void Close()
        {
            if (closeStudio)
                studio.Close();
            else
                tab.Close();

            Application.DoEvents();
        }

        Close();
        Assert.Equal(1, prompts);
        Assert.False(tab.IsDisposed);
        Assert.True(editor.HasPendingEdits);
        choice = DialogResult.Yes;
        Close();
        Assert.Equal(2, prompts);
        Assert.Contains("adventurer.gani", Assert.Single(failures).Message);
        Assert.False(tab.IsDisposed);
        Assert.True(editor.HasPendingEdits);
        Assert.Equal(saved, File.ReadAllBytes(path));

        if (saveCorrection)
            key.Text = "adventurer.travel";
        else
            choice = DialogResult.No;

        Close();
        Assert.Equal(3, prompts);
        Assert.True(tab.IsDisposed);
        Assert.Equal(closeStudio, studio.IsDisposed);

        if (saveCorrection)
            Assert.Equal("adventurer.travel", Assert.Single(AnimationDefinitionSerializer.Instance.LoadDocument(path).StateMachines).Key);
        else
            Assert.Equal(saved, File.ReadAllBytes(path));
    });

    /// <summary>
    /// Verifies encrypted asset toolbar save as adopts path without registering runtime assets.
    /// </summary>
    [Fact]
    public void EncryptedAssetToolbarSaveAsAdoptsPathWithoutRegisteringRuntimeAssets() => RunSta(directory =>
    {
        var registry = AssetManager.Instance.GetAll().ToArray();
        var source = Path.Combine(directory, "source.gaf");

        using (var assets = AssetsFile.LoadOrCreate(
                   source,
                   "secret",
                   true,
                   register: false))
        {
            using var bytes = new MemoryStream([1, 2, 3]);
            assets.Add(AssetTypes.Misc, "example", bytes);
            assets.Save();
        }

        using var studio = Host(directory);
        studio.AssetPassword = _ => "secret";
        var document = studio.OpenDocument(source);
        var editor = Assert.IsType<AssetEditorControl>(document.Document.Editor);
        var destination = Path.Combine(directory, "copy.zip");
        studio.SavePath = _ => destination;
        editor.MarkChanged();
        editor.SaveRequested!(true);
        AwaitUi(studio.SaveDocument(document));
        Assert.Equal(destination, editor.FilePath);
        Assert.False(editor.IsDirty);
        Assert.Same(document, studio.OpenDocument(destination));
        Assert.Equal(registry, AssetManager.Instance.GetAll());

        using (var saved = AssetsFile.LoadOrCreate(
                   destination,
                   "secret",
                   true,
                   register: false))
        using (var stream = saved[AssetTypes.Misc, "example"])
        {
            Assert.NotNull(stream);
            Assert.Equal(1, stream.ReadByte());
        }

        Assert.ThrowsAny<Exception>(() => AssetsFile.LoadOrCreate(destination));
        Assert.Equal(registry, AssetManager.Instance.GetAll());
        document.Close();
        Assert.Null(editor.SaveRequested);
        Assert.Equal(registry, AssetManager.Instance.GetAll());
    });

    [Theory]
    [InlineData("gani")]
    [InlineData("gsnd")]
    public void ReentrantSaveDuringDestinationPromptJoinsTheOriginalOperation(string format) => RunSta(directory =>
    {
        using var studio = Host(directory);
        var tab = studio.NewDocument(format);
        studio.AllowInvalidSave = _ => true;
        var target = Path.Combine(directory, "chosen." + format);
        var secondPath = Path.Combine(directory, "other." + format);
        Task<bool>? nested = null;
        studio.SavePath = _ =>
        {
            nested = studio.SaveDocument(tab, destination: secondPath);
            return target;
        };

        var first = studio.SaveDocument(tab);
        Assert.Same(first, nested);
        Assert.True(AwaitUi(first));
        Assert.False(File.Exists(secondPath));
        Assert.Same(tab, studio.OpenDocument(target));
        Assert.False(tab.Saves.Busy);
    });

    /// <summary>
    /// Verifies cancelled or failed saves keep document open and path unchanged.
    /// </summary>
    [Fact]
    public void CancelledOrFailedSavesKeepDocumentOpenAndPathUnchanged() => RunSta(directory =>
    {
        using var studio = Host(directory);
        var document = studio.NewDocument("gani");
        studio.AskSave = _ => DialogResult.Yes;
        studio.SavePath = _ => null;
        document.Close();
        Assert.False(document.IsDisposed);
        Assert.Null(document.Document.Path());
        var destination = Path.Combine(directory, "animation.gani");
        studio.AllowInvalidSave = _ => false;
        Assert.False(AwaitUi(studio.SaveDocument(document, destination: destination)));
        Assert.False(File.Exists(destination));
        studio.AllowInvalidSave = _ => true;
        Exception? failure = null;
        studio.ReportError = ex => failure = ex;
        var blocked = Path.Combine(directory, "not-a-directory");
        File.WriteAllText(blocked, "occupied");
        Assert.False(AwaitUi(studio.SaveDocument(document, destination: Path.Combine(blocked, "animation.gani"))));
        Assert.NotNull(failure);
        Assert.Null(document.Document.Path());
        Assert.True(document.Document.Dirty());
        Assert.True(AwaitUi(studio.SaveDocument(document, destination: destination)));
        Assert.Same(document, studio.OpenDocument(destination));
    });

    /// <summary>
    /// Verifies view tracks active editor and restores global tools.
    /// </summary>
    [Fact]
    public void ViewTracksActiveEditorAndRestoresGlobalTools() => RunSta(directory =>
    {
        using var studio = Host(directory);
        var animation = studio.NewDocument("gani");
        var scene = studio.NewDocument("gscn");
        var view = (ToolStripMenuItem)studio.MainMenuStrip!.Items[1];

        foreach (var document in new[] { animation, scene, animation })
        {
            document.Activate();
            Application.DoEvents();
            studio.RebuildViewMenu();
            var items = view.DropDownItems.OfType<ToolStripMenuItem>().ToArray();

            Assert.Equal(
                document.Document.PaneNames,
                items.Where(item => document.Document.PaneNames.Contains(item.Text)).Select(item => item.Text));
        }

        var output = studio.Workspace.Contents.Cast<DockContent>().Single(content => content.Text == "Output");
        output.Hide();
        studio.RebuildViewMenu();
        var item = view.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == "Output");
        Assert.False(item.Checked);
        item.PerformClick();
        Assert.False(output.IsHidden);
    });

    /// <summary>
    /// Verifies selected project folder persists and missing folder falls back.
    /// </summary>
    [Fact]
    public void SelectedProjectFolderPersistsAndMissingFolderFallsBack() => RunSta(directory =>
    {
        string project = Directory.CreateDirectory(Path.Combine(directory, "project")).FullName;

        using (var studio = new MainForm(loadPlugins: false) { Opacity = 0, ShowInTaskbar = false })
        {
            studio.Show();
            Assert.True(AwaitUi(studio.StartupTask));
            studio.SetWorkingDirectory(project);
            studio.Close();
            Assert.True(studio.IsDisposed);
        }

        using (var reopened = new MainForm(loadPlugins: false))
            Assert.Equal(project, reopened.Browser.WorkingDirectory);

        Directory.Delete(project);
        using var fallback = new MainForm(loadPlugins: false);
        Assert.Equal(Path.GetFullPath(Environment.CurrentDirectory), fallback.Browser.WorkingDirectory);
    });

    /// <summary>
    /// Verifies dispatch uses current formats.
    /// </summary>
    /// <param name="extension">The extension value for this test case.</param>
    /// <param name="format">The format value for this test case.</param>
    [Theory]
    [InlineData(".gaf", "gaf")]
    [InlineData(".zip", "gaf")]
    [InlineData(".GTS", "gts")]
    [InlineData(".gani", "gani")]
    [InlineData(".gsnd", "gsnd")]
    [InlineData(".gscn", "gscn")]
    [InlineData(".gspr", "gspr")]
    [InlineData(".gondwana-scene", null)]
    public void DispatchUsesCurrentFormats(string extension, string? format) =>
        Assert.Equal(format, StudioDocument.FormatFor("test" + extension));

    /// <summary>
    /// Verifies browser is lazy and handles missing directories.
    /// </summary>
    [Fact]
    public void BrowserIsLazyAndHandlesMissingDirectories() => RunSta(directory =>
    {
        var child = Directory.CreateDirectory(Path.Combine(directory, "child"));
        File.WriteAllText(Path.Combine(child.FullName, "nested.gts"), "{}");

        foreach (var extension in new[] { "gaf", "zip", "gts", "gani", "gsnd", "gscn", "gspr", "txt" })
            File.WriteAllText(Path.Combine(directory, "file." + extension), "{}");

        using var studio = Host(directory);
        var root = Assert.Single(studio.Browser.Tree.Nodes.Cast<TreeNode>());
        Assert.Equal(StudioFileTypeIcons.Categories.Length + 1, root.Nodes.Count);
        var folder = root.Nodes.Cast<TreeNode>().Single(node => node.Tag is DirectoryInfo);
        Assert.Null(Assert.Single(folder.Nodes.Cast<TreeNode>()).Tag);
        folder.Expand();
        Assert.Equal(StudioFileTypeIcons.Categories.Length, folder.Nodes.Count);
        Assert.IsType<string>(Assert.Single(folder.Nodes[1].Nodes.Cast<TreeNode>()).Tag);
        studio.SetWorkingDirectory(Path.Combine(directory, "missing"));
        Assert.Contains("Cannot read directory", studio.Browser.Tree.Nodes[0].Nodes[0].Text);
    });

    /// <summary>All files are grouped, icons distinguish formats, and menu actions target the clicked file.</summary>
    [Fact]
    public void BrowserGroupsFilesAndRoutesContextMenuActions() => RunSta(directory =>
    {
        foreach (var name in new[]
                 {
                     "asset.GAF", "package.zip", "tiles.GTS", "animation.gani", "scene.gscn", "sprite.gspr",
                     "sound.gsnd", "intro.GVID", "notes.txt", "README"
                 })
            File.WriteAllText(Path.Combine(directory, name), "{}");

        using var studio = Host(directory);
        var browser = studio.Browser;
        var root = browser.Tree.Nodes[0];

        Assert.Equal(
            new[]
            {
                "Assets (.gaf)", "Tilesheets (.gts)", "Animations & State Machines (.gani)", "Scenes (.gscn)", "Sprites (.gspr)",
                "Sound (.gsnd)", "Misc"
            },
            root.Nodes.Cast<TreeNode>().Select(node => node.Text));

        Assert.Equal(7, root.Nodes.Cast<TreeNode>().Select(node => node.Name).Distinct().Count());
        Assert.Equal("application", root.ImageKey);

        Assert.All(
            root.Nodes.Cast<TreeNode>(),
            node =>
            {
                string expectedKey = node.Name == "misc" ? "misc"
                    : node.IsExpanded ? "directory-open" : "directory";

                Assert.Equal(expectedKey, node.ImageKey);
                Assert.Equal(expectedKey, node.SelectedImageKey);
            });

        Assert.Contains(root.Nodes["misc"]!.Nodes.Cast<TreeNode>(), node => node.Text == "intro.GVID");
        Assert.Equal(10, root.Nodes.Cast<TreeNode>().Sum(node => node.Nodes.Count));
        Assert.True(browser.Tree.ImageList!.Images.ContainsKey("gaf"));
        Assert.False(browser.PrepareFileMenu(root));

        foreach (TreeNode group in root.Nodes)
        {
            Assert.False(browser.PrepareFileMenu(group));

            foreach (TreeNode file in group.Nodes)
            {
                var expectedIcon = file.Text switch
                {
                    "intro.GVID" => "misc-video",
                    "notes.txt" => "misc-document",
                    _ => group.Name
                };
                Assert.Equal(expectedIcon, file.ImageKey);
                Assert.Equal(file.ImageKey, file.SelectedImageKey);
                Assert.True(browser.Tree.ImageList!.Images.ContainsKey(file.ImageKey));
                Assert.True(browser.PrepareFileMenu(file));
                Assert.Same(file, browser.Tree.SelectedNode);
                // Available reflects intended visibility even while the menu itself is hidden.
                Assert.Equal(group.Name != "misc", browser.FileMenu.Items[0].Available);

                Assert.Equal(
                    !file.Text.EndsWith(".gaf", StringComparison.OrdinalIgnoreCase),
                    browser.FileMenu.Items[1].Available);
            }
        }

        string? externalPath = null;
        browser.OpenExternal = path => externalPath = path;
        var misc = root.Nodes["misc"]!.Nodes[0];
        browser.PrepareFileMenu(misc);
        browser.FileMenu.Items[1].PerformClick();
        Assert.Equal(misc.Tag, externalPath);

        // Use a separate panel to observe activation without opening a deliberately empty fixture.
        using var panel = new Panels.DirectoryPanel(_ => { });
        panel.SetDirectory(directory);
        string? activatedPath = null;
        panel.FileActivated += path => activatedPath = path;
        var tiles = panel.Tree.Nodes[0].Nodes[1].Nodes[0];
        panel.PrepareFileMenu(tiles);
        panel.FileMenu.Items[0].PerformClick();
        Assert.Equal(tiles.Tag, activatedPath);
        File.Delete((string)tiles.Tag!);
        panel.RefreshDirectory();
        Assert.Empty(panel.Tree.Nodes[0].Nodes[1].Nodes.Cast<TreeNode>());
        Assert.Equal(StudioFileTypeIcons.Categories.Length, panel.Tree.Nodes[0].Nodes.Count);
    });

    internal static void ActivateTestOwner(Form studio)
    {
        // A hidden progress window can post its final deactivation after the startup task
        // completes. Pump those messages before activating the invisible test owner.
        var timeout = System.Diagnostics.Stopwatch.StartNew();

        do
        {
            Application.DoEvents();
            studio.Activate();
            Application.DoEvents();

            if (ReferenceEquals(studio, Form.ActiveForm))
                break;

            Thread.Sleep(10);
        }
        while (timeout.Elapsed < TimeSpan.FromSeconds(2));

        Assert.Same(studio, Form.ActiveForm);
    }

    private static MainForm Host(string directory)
    {
        var studio = new MainForm(loadPlugins: false) { Opacity = 0, ShowInTaskbar = false };
        studio.ReportError = ex => throw new InvalidOperationException("Unexpected shell error", ex);
        studio.AllowInvalidSave = _ => true;
        studio.AskSave = _ => DialogResult.No;
        studio.AskSourceConflict = _ => MainForm.SourceConflictChoice.KeepEdits;
        studio.SetWorkingDirectory(directory);
        studio.Show();
        Assert.True(AwaitUi(studio.StartupTask));

        // Invisible fixtures receive no real top-level click after the progress window.
        // Native dock activation and mouse capture require an active owner.
        Assert.True(studio.Enabled);
        ActivateTestOwner(studio);
        return studio;
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;

            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }

    private static void RunSta(Action<string> action)
    {
        Exception? error = null;

        var thread = new Thread(() =>
            {
                string directory = Path.Combine(Path.GetTempPath(), "GondwanaStudio-" + Guid.NewGuid());
                Directory.CreateDirectory(directory);

                try
                {
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException, threadScope: true);
                    action(directory);
                }
                catch (Exception ex)
                {
                    error = ex;
                }
                finally
                {
                    Directory.Delete(directory, recursive: true);
                }
            })
        { IsBackground = true };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "Studio interaction timed out.");

        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }
}
