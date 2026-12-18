using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Editing;
using Gondwana.Tooling.Studio.Animations.WinForms;
using Gondwana.Tooling.Studio.Core.Extensibility;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.WinForms.Documents;
using Gondwana.Tooling.Studio.WinForms.Extensibility;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

// Loaded by the real plugin discovery path. The test-only format contains one editable text value.
public sealed partial class ContractFixturePlugin : IStudioDocumentPlugin, IStudioPluginHostServicesAware, IDisposable
{
    private IStudioPluginHostServices? _services;
    public Func<string, string?, StudioDocument> VideoFactory { get; set; } = OpenVideo;
    public Action<IStudioPluginHostServices>? OnRelease { get; set; }

    public void AttachHostServices(IStudioPluginHostServices services) => _services = services;

    public void Dispose()
    {
        if (_services is not null)
            OnRelease?.Invoke(_services);

        _services = null;
    }

    public IEnumerable<StudioEditorRegistration> GetEditors()
    {
        if (_services is null)
            throw new InvalidOperationException("Editor requires host services.");

        yield return new("gani", "Must not replace a built-in", OpenVideo);
        yield return new("gvid", "Video / GVID", (directory, path) => VideoFactory(directory, path))
        {
            DirectoryCategory = new("Videos (.gvid)", "Video", AssetTypes.VideoDefinition)
        };
        yield return new("story", "Story", OpenVideo)
        {
            DirectoryCategory = new("Stories (.story)", "Story")
        };
    }

    private static StudioDocument OpenVideo(string directory, string? path) => CreateVideo(path);

    internal static StudioDocument CreateVideo(string? path, Action<string>? beforeInstall = null)
    {
        var location = path is null ? null : new AssetLocation(AssetTypes.VideoDefinition, path);
        var accepted = location is null ? null : DocumentSourceVersion.Read(location);
        string title = path is null ? "" : File.ReadAllText(path);

        if (location is not null)
            DocumentSourceSave.Verify(location, accepted!);

        var workspace = new EditorDockWorkspace("test.gvid");
        var value = new TextBox { Dock = DockStyle.Fill, Text = title };
        var pane = workspace.AddPane("video", "Video", value);
        workspace.Place(pane, () => pane.Show(workspace.DockPanel, DockState.Document));
        workspace.InitializeLayout();
        var history = new EditHistory(initiallySaved: path is not null);

        var document = new StudioDocument
        {
            Editor = workspace,
            Path = () => path,
            SourceVersion = () => accepted,
            History = history,
            Release = history.Dispose,
            Dirty = () => history.IsDirty,
            CommitEdits = () => true,
            Validate = () => [],
            Save = (destination, _) =>
            {
                var target = new AssetLocation(AssetTypes.VideoDefinition, destination);
                var expected = string.Equals(destination, path, StringComparison.OrdinalIgnoreCase)
                    ? accepted!
                    : DocumentSourceVersion.Read(target);

                accepted = DocumentSourceSave.Save(target, expected, check =>
                {
                    string staged = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";

                    try
                    {
                        File.WriteAllText(staged, title);
                        beforeInstall?.Invoke(destination);
                        check(staged);

                        if (expected.Status == DocumentSourceStatus.Available)
                            File.Replace(staged, destination, null);
                        else
                            File.Move(staged, destination);
                    }
                    finally
                    {
                        File.Delete(staged);
                    }
                });

                path = destination;
                history.MarkSaved();
            },
            PaneNames = workspace.PaneTitles,
            ShowPane = workspace.ShowPane,
            IsPaneVisible = workspace.IsPaneVisible,
            ShowAllPanes = workspace.ShowAllPanes,
            ResetLayout = workspace.ResetLayout
        };

        value.TextChanged += (_, _) => history.Set("Edit title", () => title, text => title = text, value.Text);
        history.Changed += (_, _) =>
        {
            if (value.Text != title)
                value.Text = title;

            document.NotifyChanged();
        };

        return document;
    }
}

public sealed partial class CompositionTests
{
    private static string CopyDocumentPlugin()
    {
        var pluginDirectory = Path.Combine(AppContext.BaseDirectory, "plugin-fixtures", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pluginDirectory);
        string assembly = typeof(ContractFixturePlugin).Assembly.Location;
        File.Copy(assembly, Path.Combine(pluginDirectory, Path.GetFileName(assembly)));
        return pluginDirectory;
    }

    private static MainForm OpenPluginStudio(string directory, string pluginDirectory)
    {
        var host = new MainForm(loadPlugins: true, pluginDirectory: pluginDirectory)
        {
            Opacity = 0,
            ShowInTaskbar = false,
            AskSave = _ => DialogResult.No,
            AskSourceConflict = _ => MainForm.SourceConflictChoice.KeepEdits,
            ReportError = error => throw new InvalidOperationException("Unexpected plugin error", error)
        };

        host.SetWorkingDirectory(directory);
        host.Show();
        Assert.True(AwaitUi(host.StartupTask));
        return host;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RejectingATopLevelPluginWindowPreservesItsExistingOwnership(bool visible) => RunSta(_ =>
    {
        var messages = new List<string>();
        using var host = new Extensibility.StudioPluginHost(messages.Add);
        host.DiscoverAndLoad(CopyDocumentPlugin());
        var plugin = Assert.Single(host.Plugins);
        using var owner = new Form();
        using var window = new Form { Opacity = 0, ShowInTaskbar = false };

        if (visible)
            window.Show();
        else
            window.Owner = owner;

        plugin.GetType().GetProperty(nameof(ContractFixturePlugin.ReturnedPanel))!.SetValue(plugin, window);
        Assert.Empty(host.GetPluginPanels());
        Assert.Contains(messages, message => message.Contains("Rejected top-level form"));
        Assert.False(window.IsDisposed);
        Assert.Equal(visible, window.Visible);
        Assert.Same(visible ? null : owner, window.Owner);
    });

    [Theory]
    [InlineData("top-level")]
    [InlineData("parent-changed")]
    public void FailedContributionsReleaseReturnedControlsAndLeaveEditorAndLayoutUsable(string failure) => RunSta(directory =>
    {
        var pluginDirectory = CopyDocumentPlugin();
        var assembly = Directory.GetFiles(pluginDirectory, "*.dll").Single();
        File.WriteAllText(Path.ChangeExtension(assembly, ".failure"), failure);
        using var studio = OpenPluginStudio(directory, pluginDirectory);
        var plugin = Assert.Single(studio.PluginHost.Plugins);
        var type = plugin.GetType();
        var panel = Assert.IsAssignableFrom<Control>(type.GetProperty(nameof(ContractFixturePlugin.ReturnedPanel))!.GetValue(plugin));
        var item = Assert.IsType<ToolStripMenuItem>(type.GetProperty(nameof(ContractFixturePlugin.ReturnedItem))!.GetValue(plugin));
        Assert.True(panel.IsDisposed);
        Assert.True(item.IsDisposed);
        var menu = (ToolStripMenuItem)studio.MainMenuStrip!.Items["PluginsMenu"]!;
        Assert.DoesNotContain(item, menu.DropDownItems.Cast<ToolStripItem>());
        Assert.NotNull(menu.DropDownItems["ManagePlugins"]);
        var document = studio.NewDocument("gvid");
        studio.RebuildViewMenu();
        var view = (ToolStripMenuItem)studio.MainMenuStrip.Items[1];
        view.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "Reset application layout").PerformClick();
        Application.DoEvents();
        Assert.Same(document, studio.ActiveDocument);
        Assert.DoesNotContain(studio.Workspace.Contents.OfType<DockContent>(), pane => pane.Text == plugin.Name);
    });

    [Fact]
    public void DocumentPluginUsesTheNormalTabSavePaneAndSessionLifecycle() => RunSta(directory =>
    {
        var pluginDirectory = CopyDocumentPlugin();
        var path = Path.Combine(directory, "sample.gvid");

        Control original;
        EditHistory history;

        using (var studio = OpenPluginStudio(directory, pluginDirectory))
        {
            var builtIn = studio.NewDocument("gani");
            Assert.IsType<AnimationEditorControl>(builtIn.Document.Editor);
            builtIn.Close();
            Assert.Equal("gvid", studio.Browser.ResolveFormat(path));
            var videos = studio.Browser.Tree.Nodes[0].Nodes["gvid"]!;
            Assert.True(studio.Browser.PrepareCategoryMenu(videos));
            Assert.Equal("Add New Video", studio.Browser.CategoryMenu.Items[0].Text);
            Assert.True(studio.Browser.Tree.ImageList!.Images.ContainsKey("gvid"));
            var tab = studio.NewDocument("gvid");
            original = tab.Document.Editor;
            history = Assert.IsType<EditHistory>(tab.Document.History);
            var workspace = Assert.IsType<EditorDockWorkspace>(original);
            var pane = Assert.Single(workspace.DockPanel.Contents.OfType<DockContent>());
            var field = Assert.Single(pane.Controls.OfType<TextBox>());
            field.Text = "clip";
            Assert.True(tab.Document.Dirty());
            Assert.True(AwaitUi(studio.SaveDocument(tab, destination: path)));
            Assert.Same(tab, studio.OpenDocument(path));
            pane.Hide();
            Assert.True(tab.Document.ShowPane("Video"));
            Assert.True(tab.Document.IsPaneVisible("Video"));
            pane.Hide();
            studio.RebuildViewMenu();
            var view = (ToolStripMenuItem)studio.MainMenuStrip!.Items[1];
            view.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == "Video").PerformClick();
            Assert.True(tab.Document.IsPaneVisible("Video"));
            field.Text = "edited";
            Assert.EndsWith(" *", tab.Text);
            history.Undo();
            Assert.Equal("clip", field.Text);
            Assert.False(tab.Document.Dirty());
            history.Redo();
            Assert.Equal("edited", field.Text);
            Assert.True(tab.Document.Dirty());
            var edit = studio.MainMenuStrip.Items.OfType<ToolStripMenuItem>().Single(item => item.Text == "&Edit");
            edit.DropDownItems[0].PerformClick();
            Assert.Equal("clip", field.Text);
            edit.DropDownItems[1].PerformClick();
            Assert.Equal("edited", field.Text);
            Assert.True(AwaitUi(studio.SaveAllDocuments()));
            Assert.Equal("edited", File.ReadAllText(path));
            Assert.False(tab.Document.Dirty());
            studio.Close();
        }

        Assert.True(original.IsDisposed);
        Assert.False(history.CanUndo);
        using var reopened = OpenPluginStudio(directory, pluginDirectory);
        var restored = Assert.Single(reopened.Documents);
        Assert.Same(restored, reopened.OpenDocument(path));
        Assert.NotSame(original, restored.Document.Editor);
        Assert.True(restored.Document.ShowPane("Video"));
        Assert.False(restored.Document.Dirty());
        var restoredWorkspace = Assert.IsType<EditorDockWorkspace>(restored.Document.Editor);
        var restoredPane = Assert.Single(restoredWorkspace.DockPanel.Contents.OfType<DockContent>());
        Assert.Equal("edited", Assert.Single(restoredPane.Controls.OfType<TextBox>()).Text);
        restored.Close();
        Assert.True(restored.Document.Editor.IsDisposed);
        reopened.Close();
    });

    [Fact]
    public void DocumentPluginRejectsAnExternalOverwriteAndAdoptsTheSavedCopy() => RunSta(directory =>
    {
        var path = Path.Combine(directory, "sample.gvid");
        var copy = Path.Combine(directory, "copy.gvid");
        File.WriteAllText(path, "original");
        using var studio = OpenPluginStudio(directory, CopyDocumentPlugin());
        var tab = studio.OpenDocument(path);
        var accepted = tab.Document.AcceptedSource;
        Assert.Equal(DocumentSourceVersion.Read(new AssetLocation(AssetTypes.VideoDefinition, path)), accepted);
        var workspace = Assert.IsType<EditorDockWorkspace>(tab.Document.Editor);
        var pane = Assert.Single(workspace.DockPanel.Contents.OfType<DockContent>());
        int prompts = 0;

        studio.AskSourceConflict = _ =>
        {
            prompts++;
            return MainForm.SourceConflictChoice.KeepEdits;
        };

        Assert.Single(pane.Controls.OfType<TextBox>()).Text = "local";
        File.WriteAllText(path, "external");
        VerifySources(studio);
        Assert.Contains("[conflict]", tab.Text);
        Assert.False(AwaitUi(studio.SaveDocument(tab)));
        Application.DoEvents();
        Assert.False(AwaitUi(studio.SaveAllDocuments()));
        Application.DoEvents();
        Assert.Equal(1, prompts);
        Assert.True(tab.Document.Dirty());
        Assert.Equal(accepted, tab.Document.AcceptedSource);
        Assert.Equal("external", File.ReadAllText(path));
        Assert.True(AwaitUi(studio.SaveDocument(tab, saveAs: true, destination: copy)));
        Assert.Equal("external", File.ReadAllText(path));
        Assert.Equal("local", File.ReadAllText(copy));
        Assert.False(tab.Document.Dirty());
        Assert.Equal(copy, tab.Document.Path());
        Assert.Equal(DocumentSourceVersion.Read(new AssetLocation(AssetTypes.VideoDefinition, copy)), tab.Document.AcceptedSource);
        VerifySources(studio);
        Assert.False(tab.Document.ContentStale);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PluginPreviewTracksMediaIndependentlyOfDocumentEdits(bool packed) => RunSta(directory =>
    {
        string file = Path.Combine(directory, "sample.gvid");
        string media = Path.Combine(directory, packed ? "media.gaf" : "clip.mp4");
        var source = new AssetLocation(AssetTypes.Video, media, packed ? "clip.mp4" : null);
        File.WriteAllText(file, "original");
        WriteMedia(1);

        using var studio = OpenPluginStudio(directory, CopyDocumentPlugin());
        var tab = studio.OpenDocument(file);
        var document = tab.Document;
        bool decoded = false;
        var inputs = new List<AssetLocation> { source, source };
        var loaded = DocumentSourceVersion.Read(source);
        WriteMedia(2);
        document.SetPreviewSources(inputs, () => decoded,
            new Dictionary<AssetLocation, DocumentSourceVersion> { [source] = loaded });
        inputs.Clear();
        WaitForWatches(2);
        Assert.Equal(2, document.Sources.Count);
        var watcher = document.Sources[source];
        var accepted = document.Subscriptions.Dependencies[source];
        Assert.Equal(loaded, accepted);
        Assert.Equal(DocumentSourceStatus.Available, accepted.Status);
        Assert.False(document.Dirty());

        document.History!.MarkUntracked();
        document.SetPreviewSources([source], () => decoded);
        Application.DoEvents();
        Assert.Same(watcher, document.Sources[source]);

        VerifySources(studio);
        Assert.True(document.PreviewStale);
        Assert.False(document.ContentStale);
        studio.ReloadPreviews(tab);
        Assert.True(document.PreviewStale);
        Assert.Equal(accepted, document.Subscriptions.Dependencies[source]);

        var staleWatcher = document.Sources[source];
        document.History.MarkUntracked();
        Application.DoEvents();
        Assert.Same(staleWatcher, document.Sources[source]);

        decoded = true;
        studio.ReloadPreviews(tab);
        Assert.False(document.PreviewStale);
        Assert.Equal(DocumentSourceVersion.Read(source), document.Subscriptions.Dependencies[source]);
        Assert.True(document.Dirty());
        Assert.Same(document, tab.Document);

        WriteMedia(3);
        VerifySources(studio);
        Assert.True(document.PreviewStale);
        document.SetPreviewSources([], () => true);
        WaitForWatches(1);
        Assert.False(document.PreviewStale);
        Assert.Equal(file, Assert.Single(document.Sources.Keys).Path);

        void WaitForWatches(int count)
        {
            var timeout = System.Diagnostics.Stopwatch.StartNew();

            while (document.Sources.Count != count && timeout.Elapsed < TimeSpan.FromSeconds(10))
            {
                Application.DoEvents();
                Thread.Sleep(5);
            }

            Assert.Equal(count, document.Sources.Count);
        }

        void WriteMedia(byte value)
        {
            if (!packed)
            {
                File.WriteAllBytes(media, new byte[] { value });
                return;
            }

            using var archive = AssetsFile.LoadOrCreate(media, null, false, register: false);
            using var payload = new MemoryStream([value]);
            archive.Add(AssetTypes.Video, "clip.mp4", payload);
            archive.Save();
        }
    });

    [Fact]
    public void PluginSaveAsRejectsACompetingWriteDuringStaging() => RunSta(directory =>
    {
        string copy = Path.Combine(directory, "competing.gvid");
        using var model = ContractFixturePlugin.CreateVideo(null, target => File.WriteAllText(target, "competing"));
        Assert.Throws<DocumentSourceConflictException>(() => model.Save(copy, false));
        Assert.Equal("competing", File.ReadAllText(copy));
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        Assert.Null(model.Path());
        Assert.Null(model.SourceVersion!());
        Assert.True(model.Dirty());
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DisabledPluginLosesGlobalCommandsButKeepsItsOpenEditor(bool throwOnDisable) => RunSta(directory =>
    {
        var pluginDirectory = CopyDocumentPlugin();
        string assembly = Directory.GetFiles(pluginDirectory, "*.dll").Single();
        File.WriteAllText(Path.ChangeExtension(assembly, ".failure"), "global");
        string story = Path.Combine(directory, "opening.STORY");
        File.WriteAllText(story, "Once upon a time");
        using var studio = OpenPluginStudio(directory, pluginDirectory);
        var stories = studio.Browser.Tree.Nodes[0].Nodes["story"]!;
        Assert.Equal("Stories (.story)", stories.Text);
        Assert.Equal(story, Assert.Single(stories.Nodes.Cast<TreeNode>()).Tag);
        Assert.True(studio.Browser.PrepareCategoryMenu(stories));
        Assert.Equal("Add New Story", studio.Browser.CategoryMenu.Items[0].Text);
        var document = studio.NewDocument("gvid");
        var text = Assert.Single(Descendants(document.Document.Editor).OfType<TextBox>());
        text.Text = "edited";
        var menu = (ToolStripMenuItem)studio.MainMenuStrip!.Items["PluginsMenu"]!;
        var item = menu.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "Fixture command");
        int clicks = 0;
        item.Click += (_, _) => clicks++;
        item.PerformClick();
        Assert.Equal(1, clicks);
        var pane = studio.Workspace.Contents.OfType<DockContent>().Single(p => p.Text == "Contract fixture");
        Assert.True(pane.Enabled);
        int notifications = 0;

        if (throwOnDisable)
        {
            void RejectDisable(object? sender, EventArgs e)
            {
                notifications++;
                throw new InvalidOperationException("Plugin failed while being disabled.");
            }

            item.EnabledChanged += RejectDisable;
            pane.Controls[0].EnabledChanged += RejectDisable;
        }

        studio.PluginHost.NotifyProjectOpened("throw");
        Assert.Null(studio.Browser.Tree.Nodes[0].Nodes["story"]);
        Assert.Null(studio.Browser.Tree.Nodes[0].Nodes["gvid"]);
        Assert.Contains(studio.Browser.Tree.Nodes[0].Nodes["misc"]!.Nodes.Cast<TreeNode>(),
            node => Equals(node.Tag, story));
        Assert.Equal(throwOnDisable ? 2 : 0, notifications);
        Assert.False(item.Enabled);
        item.PerformClick();
        Assert.Equal(1, clicks);
        Assert.False(pane.Enabled);
        Assert.True(pane.IsHidden);
        studio.RebuildViewMenu();
        var view = (ToolStripMenuItem)studio.MainMenuStrip.Items[1];
        var tools = view.DropDownItems.OfType<ToolStripMenuItem>().ToArray();
        Assert.False(tools.Single(i => i.Text == pane.Text).Enabled);
        tools.Single(i => i.Text == "Reset application layout").PerformClick();
        Assert.True(pane.IsHidden);
        Assert.True(tools.Single(i => i.Text == "Output").Enabled);
        var path = Path.Combine(directory, "sample.gvid");
        Assert.True(AwaitUi(studio.SaveDocument(document, destination: path)));
        Assert.Equal("edited", File.ReadAllText(path));
        Assert.False(document.Document.Dirty());
    });

    [Fact]
    public void PluginServicesRejectOpensDuringDisposalButRemainAvailableAfterVeto() => RunSta(directory =>
    {
        using var studio = OpenPluginStudio(directory, CopyDocumentPlugin());
        var plugin = Assert.Single(studio.PluginHost.Plugins);
        var path = Path.Combine(directory, "late.gsnd");
        var tab = studio.NewDocument("gsnd");
        Assert.True(AwaitUi(studio.SaveDocument(tab, destination: path)));
        tab.Close();
        studio.NewDocument("gvid");
        studio.AskSave = _ => DialogResult.Cancel;
        studio.Close();
        Application.DoEvents();
        Assert.False(studio.IsDisposed);
        ((IStudioPluginHostServices)studio).OpenDocument(path);
        Assert.Single(studio.Documents, document => document.Document.Path() == path).Close();
        int added = 0;
        int releases = 0;
        Exception? openError = null;
        Exception? refreshError = null;
        studio.Workspace.ContentAdded += (_, _) => added++;
        Action<IStudioPluginHostServices> release = services =>
        {
            releases++;
            openError = Record.Exception(() => services.OpenDocument(path));
            refreshError = Record.Exception(services.RefreshWorkingDirectory);
        };
        plugin.GetType().GetProperty(nameof(ContractFixturePlugin.OnRelease))!.SetValue(plugin, release);
        studio.Dispose();
        studio.Dispose();
        Assert.Equal(1, releases);
        Assert.Equal(0, added);
        Assert.IsType<ObjectDisposedException>(openError);
        Assert.IsType<ObjectDisposedException>(refreshError);
    });

    [Fact]
    public void LayoutResetRetainsDirtyDocumentsOpenedDuringDetach() => RunSta(directory =>
    {
        static TextBox Field(StudioDockDocument tab) =>
            Assert.Single(Descendants(tab.Document.Editor).OfType<TextBox>());

        using var studio = OpenPluginStudio(directory, CopyDocumentPlugin());
        var original = studio.NewDocument("gvid");
        Field(original).Text = "first draft";
        var other = studio.NewDocument("gsnd");
        var path = Path.Combine(directory, "opened.gvid");
        File.WriteAllText(path, "disk");
        int prompts = 0;
        studio.AskSave = _ =>
        {
            prompts++;
            return DialogResult.Cancel;
        };

        StudioDockDocument? opened = null;
        studio.Workspace.ContentRemoved += (_, args) =>
        {
            if (args.Content != original || opened is not null)
                return;

            ((IStudioPluginHostServices)studio).OpenDocument(path);
            opened = Assert.Single(studio.Documents, tab => tab.Document.Path() == path);
            Field(opened).Text = "pending";
            Assert.True(opened.Document.Dirty());
        };
        studio.RebuildViewMenu();
        var view = (ToolStripMenuItem)studio.MainMenuStrip!.Items[1];
        view.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == "Reset application layout").PerformClick();
        Application.DoEvents();
        Assert.NotNull(opened);
        Assert.Equal(3, studio.Documents.Count);
        Assert.Contains(other, studio.Documents);
        Assert.Contains(original, studio.Documents);
        Assert.True(original.Document.Dirty());
        Assert.Equal("first draft", Field(original).Text);
        Assert.Same(opened, studio.OpenDocument(path));
        Assert.Same(studio.Workspace, opened.DockPanel);
        Assert.True(opened.Document.Dirty());
        Assert.Equal("pending", Field(opened).Text);
        Assert.Equal("disk", File.ReadAllText(path));
        Assert.Equal(0, prompts);
    });

    [Fact]
    public void FailedPluginTabsReleaseOnceAndDoNotPreventOtherTabsFromClosing() => RunSta(directory =>
    {
        using var studio = OpenPluginStudio(directory, CopyDocumentPlugin());
        var calls = new List<string>();

        StudioDocument Create(string root, string? path)
        {
            string name = Path.GetFileNameWithoutExtension(path)!;

            if (name == "factory")
                throw new InvalidOperationException("Factory failed");

            var editor = new UserControl();

            editor.Disposed += (_, _) =>
            {
                calls.Add("editor " + name);

                if (name == "editor")
                    throw new InvalidOperationException("Editor disposal failed");
            };

            return new StudioDocument
            {
                Editor = editor,
                Path = () => path,
                Dirty = () => name == "caption" ? throw new InvalidOperationException("Caption failed") : false,
                CommitEdits = () => true,
                Validate = () => [],
                Save = (_, _) => throw new NotSupportedException(),
                PaneNames = [],
                ShowPane = _ => false,
                IsPaneVisible = _ => false,
                ShowAllPanes = () => { },
                ResetLayout = () => { },
                Release = () =>
                {
                    calls.Add("release " + name);

                    if (name is "release" or "caption")
                        throw new InvalidOperationException("Release failed");
                }
            };
        }

        // Discovery creates the fixture in its own load context. Only the host contracts are shared.
        var plugin = Assert.Single(studio.PluginHost.Plugins, plugin => plugin.Name == "Contract fixture");
        Func<string, string?, StudioDocument> factory = Create;
        plugin.GetType().GetProperty(nameof(ContractFixturePlugin.VideoFactory))!.SetValue(plugin, factory);

        StudioDockDocument Open(string name)
        {
            string path = Path.Combine(directory, name + ".gvid");
            File.WriteAllText(path, "");
            return studio.OpenDocument(path);
        }

        Assert.Equal("Factory failed", Assert.Throws<InvalidOperationException>(() => Open("factory")).Message);
        Assert.Equal("Caption failed", Assert.Throws<InvalidOperationException>(() => Open("caption")).Message);
        Assert.Empty(studio.Documents);
        Assert.Equal(["editor caption", "release caption"], calls);
        var broken = Open("editor");
        broken.Close();
        broken.Dispose();
        Assert.True(broken.IsDisposed);
        Assert.Empty(studio.Documents);
        Assert.Equal(["editor caption", "release caption", "editor editor", "release editor"], calls);
        calls.Clear();
        var release = Open("release");
        var reopened = Open("editor");
        Assert.NotSame(broken, reopened);
        var healthy = Open("healthy");
        studio.Dispose();
        Assert.True(release.IsDisposed);
        Assert.True(reopened.IsDisposed);
        Assert.True(healthy.IsDisposed);
        Assert.Equal(["editor release", "release release", "editor editor", "release editor", "editor healthy", "release healthy"], calls);
    });
}
