using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Xml.Linq;
using Gondwana.Tooling.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Editing;
using Gondwana.Tooling.Studio.WinForms.Documents;
using WeifenLuo.WinFormsUI.Docking;
using AnimationEditorControl = Gondwana.Tooling.Studio.Animations.WinForms.AnimationEditorControl;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

/// <summary>
/// Contains regression tests for dock layout.
/// </summary>
public sealed class DockLayoutTests
{
    private static string Root => (string)AppContext.GetData("Gondwana.Tooling.SettingsRoot")!;

    private static string Layout(string profile, string app = "test-host") => Path.Combine(
        Root,
        app,
        "Docking",
        profile + ".xml");

    [Fact]
    public void DisposingAFaultedPaneStillReleasesTheHiddenPaneAndWorkspaceOnce() => Sta(() =>
    {
        using var host = new Form { Opacity = 0, ShowInTaskbar = false };
        using var workspace = new EditorDockWorkspace("faulted");
        host.Controls.Add(workspace);
        var first = workspace.AddPane("first", "First", new TextBox());
        var hidden = workspace.AddPane("hidden", "Hidden", new Button());
        workspace.Place(first, () => first.Show(workspace.DockPanel, DockState.Document));
        workspace.Place(hidden, () => hidden.Show(workspace.DockPanel, DockState.Document));
        workspace.InitializeLayout();
        host.Show();
        hidden.Hide();
        Assert.True(hidden.IsHandleCreated);
        var calls = new List<string>();
        first.Disposed += (_, _) =>
        {
            calls.Add("first");
            throw new InvalidOperationException("Pane failed");
        };
        hidden.Disposed += (_, _) => calls.Add("hidden");
        workspace.Disposed += (_, _) => calls.Add("workspace");
        var failure = Assert.Throws<AggregateException>(workspace.Dispose);
        Assert.Equal("Pane failed", Assert.Single(failure.InnerExceptions).Message);
        workspace.Dispose();
        Assert.True(workspace.IsDisposed);
        Assert.True(hidden.IsDisposed);
        Assert.False(hidden.IsHandleCreated);
        Assert.Equal(["first", "hidden", "workspace"], calls);
    });

    /// <summary>
    /// Verifies standalone shell restores hidden tool and view resets it.
    /// </summary>
    /// <param name="editorType">The editor type value for this test case.</param>
    [Theory]
    [InlineData(typeof(Gondwana.Tooling.Studio.Assets.WinForms.AssetEditorControl))]
    [InlineData(typeof(Gondwana.Tooling.Studio.Tilesheets.WinForms.TilesheetEditorControl))]
    [InlineData(typeof(Gondwana.Tooling.Studio.Animations.WinForms.AnimationEditorControl))]
    [InlineData(typeof(Gondwana.Tooling.Audio.WinForms.AudioEditorControl))]
    [InlineData(typeof(Gondwana.Tooling.Studio.Scenes.WinForms.SceneEditorControl))]
    [InlineData(typeof(Gondwana.Tooling.Studio.Sprites.WinForms.SpriteEditorControl))]
    public void StandaloneShellRestoresHiddenToolAndViewResetsIt(Type editorType) => Sta(() =>
    {
        Form Open()
        {
            var type = editorType.Assembly.GetType(editorType.Namespace + ".MainForm")!;
            var form = (Form)Activator.CreateInstance(type, nonPublic: true)!;
            form.Opacity = 0;
            form.ShowInTaskbar = false;
            form.Show();
            Application.DoEvents();
            return form;
        }

        using (var first = Open())
        {
            var dock = first.Controls.OfType<DockPanel>().Single();
            var status = Assert.Single(first.Controls.OfType<StatusStrip>());
            Assert.Equal(DockStyle.Bottom, status.Dock);
            Assert.Equal(first.ClientSize.Height, status.Bottom);
            Assert.Equal(status.Top, dock.Bottom);
            var tool = dock.Contents.OfType<DockContent>().Single(p => p.HideOnClose);
            tool.Show(dock, DockState.DockRight);
            dock.DockRightPortion = .42;
            tool.Hide();
        }

        using (var second = Open())
        {
            var dock = second.Controls.OfType<DockPanel>().Single();
            var tool = dock.Contents.OfType<DockContent>().Single(p => p.HideOnClose);
            Assert.True(tool.IsHidden);
            Assert.Equal(DockState.DockRight, tool.Pane.DockState);
            Assert.InRange(dock.DockRightPortion, .41, .43);
            var view = second.MainMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "&View");
            view.ShowDropDown();
            var item = view.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == tool.Text);
            Assert.False(item.Checked);
            item.PerformClick();
            Assert.False(tool.IsHidden);
            Assert.Equal(DockState.DockRight, tool.DockState);

            view.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "Reset application layout")
                .PerformClick();

            view.HideDropDown();
            Assert.Equal(DockState.DockLeft, tool.DockState);
            Assert.False(File.Exists(Layout("shell")));
        }

        using (var third = Open())
        {
            var tool = third.Controls.OfType<DockPanel>().Single().Contents.OfType<DockContent>()
                .Single(p => p.HideOnClose);

            Assert.False(tool.IsHidden);
            Assert.Equal(DockState.DockLeft, tool.DockState);
        }
    });

    /// <summary>
    /// Verifies unwritable preference location does not break authoring or reset.
    /// </summary>
    [Fact]
    public void UnwritablePreferenceLocationDoesNotBreakAuthoringOrReset() => Sta(() =>
    {
        // A regular file in place of the application's directory deterministically denies writes.
        File.WriteAllText(Path.Combine(Root, "test-host"), "occupied");
        using var editor = Editor("gts");
        Panes(editor.Model).Single(p => p.Text == "Validation").Hide();
        editor.Model.ResetLayout();
        Assert.True(editor.Model.IsPaneVisible("Validation"));
        Panes(editor.Model).Single(p => p.Text == "Validation").Hide();
    });

    /// <summary>
    /// Verifies editor split tabs sizing visibility recovery and reset survive new instances.
    /// </summary>
    /// <param name="kind">The kind value for this test case.</param>
    /// <param name="count">The count value for this test case.</param>
    /// <param name="defaultPaneGroups">Number of distinct dock groups in the default layout.</param>
    [Theory]
    [InlineData("gts", 6, 6)]
    [InlineData("gani", 8, 6)]
    [InlineData("gsnd", 4, 4)]
    [InlineData("gscn", 13, 10)]
    [InlineData("gspr", 5, 5)]
    public void EditorSplitTabsSizingVisibilityRecoveryAndResetSurviveNewInstances(string kind, int count, int defaultPaneGroups) => Sta(() =>
    {
        string[] names;
        DockContent[] owned;
        int splitWidth;

        using (var editor = Editor(kind))
        {
            var panes = Panes(editor.Model);
            Assert.Equal(count, panes.Length);
            if (kind == "gscn")
            {
                string[] inspectors = ["Scene properties", "Scene Layer properties", "Tile properties"];
                Assert.Equal(3, inspectors.Select(name => panes.Single(pane => pane.Text == name).Pane).Distinct().Count());
            }

            Assert.All(panes, pane => Assert.False(pane.IsHidden));
            names = panes.Select(pane => pane.Text).ToArray();
            panes[1].Show(panes[0].Pane, DockAlignment.Right, .62);
            Application.DoEvents();
            splitWidth = panes[1].Width;
            panes[1].Hide();
            owned = panes;
        }

        Assert.All(owned, pane => Assert.True(pane.IsDisposed));
        Assert.True(File.Exists(Layout(kind)));

        using (var editor = Editor(kind))
        {
            var panes = names.Select(name => Panes(editor.Model).Single(p => p.Text == name)).ToArray();
            Assert.True(panes[1].IsHidden);
            Assert.False(panes[1].IsDisposed);
            Assert.NotSame(panes[0].Pane, panes[1].Pane);
            Assert.Same(panes[0].Pane, panes[1].Pane.NestedDockingStatus.PreviousPane);
            Assert.Equal(DockAlignment.Right, panes[1].Pane.NestedDockingStatus.Alignment);
            Assert.InRange(panes[1].Pane.NestedDockingStatus.Proportion, .60, .64);
            Assert.True(editor.Model.ShowPane(names[1]));
            Application.DoEvents();
            Assert.False(panes[1].IsHidden);
            Assert.InRange(panes[1].Width, splitWidth - 10, splitWidth + 10);

            Assert.All(
                panes,
                pane =>
                {
                    Assert.False(pane.DockHandler.IsDockStateValid(DockState.Float));
                    Assert.False(pane.DockHandler.IsDockStateValid(DockState.DockLeftAutoHide));
                });

            panes[1].DockHandler.DockTo(panes[0].Pane, DockStyle.Fill, -1);
            panes[1].Hide();
        }

        using (var editor = Editor(kind))
        {
            var panes = names.Select(name => Panes(editor.Model).Single(p => p.Text == name)).ToArray();
            Assert.Same(panes[0].Pane, panes[1].Pane);
            Assert.True(panes[1].IsHidden);
            editor.Model.ShowAllPanes();
            Assert.All(panes, pane => Assert.False(pane.IsHidden));
            editor.Model.ResetLayout();
            Assert.False(File.Exists(Layout(kind)));
            Assert.Equal(defaultPaneGroups, Panes(editor.Model).Select(p => p.Pane).Distinct().Count());
        }

        using (var editor = Editor(kind))
        {
            Assert.All(Panes(editor.Model), pane => Assert.False(pane.IsHidden));
            Assert.Equal(defaultPaneGroups, Panes(editor.Model).Select(p => p.Pane).Distinct().Count());
        }
    });

    /// <summary>Verifies GAF retains its Assets pane layout and a non-dockable status bar.</summary>
    [Fact]
    public void AssetLayoutPersistsWithoutDockableStatusPane() => Sta(() =>
    {
        using (var editor = Editor("gaf"))
        {
            var pane = Panes(editor.Model).Single(p => p.Text == "Assets");
            Assert.Contains(Panes(editor.Model), p => p.Text == "Preview");
            pane.Hide();
        }

        Assert.True(File.Exists(Layout("gaf")));

        using (var editor = Editor("gaf"))
        {
            var pane = Panes(editor.Model).Single(p => p.Text == "Assets");
            Assert.True(pane.IsHidden);
            Assert.False(editor.Model.ShowPane("Status"));
            Assert.Empty(editor.Model.Editor.Controls.OfType<StatusStrip>());
            editor.Model.ShowAllPanes();
            Assert.False(pane.IsHidden);
            editor.Model.ResetLayout();
            Assert.False(File.Exists(Layout("gaf")));
            Assert.Equal(new[] { "Assets", "Preview", "Validation" }, Panes(editor.Model).Select(p => p.Text).Order(StringComparer.Ordinal).ToArray());
        }
    });

    /// <summary>
    /// Verifies profiles are isolated and unchanged sibling cannot overwrite latest change.
    /// </summary>
    [Fact]
    public void ProfilesAreIsolatedAndUnchangedSiblingCannotOverwriteLatestChange() => Sta(() =>
    {
        using (var unchanged = Editor("gts"))
        {
            using var changed = Editor("gts");
            Panes(changed.Model).Single(p => p.Text == "Validation").Hide();

            // The timer persists while the editor is still open, after the layout settles.
            PumpUntil(() => File.Exists(Layout("gts")) && XDocument.Load(Layout("gts")).Root!.Element("Contents")!
                .Elements().Any(e =>
                    (string?)e.Attribute("PersistString") == "gts.validation" &&
                    (string?)e.Attribute("IsHidden") == "True"));

            using var next = Editor("gts");
            Assert.False(next.Model.IsPaneVisible("Validation"));
        }

        using (var next = Editor("gts"))
            Assert.False(next.Model.IsPaneVisible("Validation"));

        using (var other = Editor("gani"))
            Assert.True(other.Model.IsPaneVisible("Validation"));

        AppContext.SetData("Gondwana.Tooling.ApplicationId", "standalone-gscn");

        using (var editor = Editor("gscn"))
            Panes(editor.Model).Single(p => p.Text == "Validation").Hide();

        AppContext.SetData("Gondwana.Tooling.ApplicationId", "studio");

        using (var editor = Editor("gscn"))
            Assert.True(editor.Model.IsPaneVisible("Validation"));

        AppContext.SetData("Gondwana.Tooling.ApplicationId", "standalone-gscn");

        using (var editor = Editor("gscn"))
            Assert.False(editor.Model.IsPaneVisible("Validation"));
    });

    /// <summary>
    /// Verifies bad and stale preferences do not prevent editor startup.
    /// </summary>
    /// <param name="fault">The fault value for this test case.</param>
    /// <param name="kind">The kind value for this test case.</param>
    [Theory]
    [InlineData("malformed", "gscn")]
    [InlineData("malformed", "gspr")]
    [InlineData("unknown", "gscn")]
    [InlineData("unknown", "gspr")]
    [InlineData("partial-load-failure", "gscn")]
    [InlineData("partial-load-failure", "gspr")]
    public void BadAndStalePreferencesDoNotPreventEditorStartup(string fault, string kind) => Sta(() =>
    {
        using (var editor = Editor(kind))
            Panes(editor.Model).Single(p => p.Text == "Validation").Hide();

        if (fault == "malformed")
            File.WriteAllText(Layout(kind), "<broken");
        else
        {
            var xml = XDocument.Load(Layout(kind));

            if (fault == "unknown")
                xml.Root!.Element("Contents")!.Elements().Single(e =>
                        (string?)e.Attribute("PersistString") ==
                        (kind == "gspr" ? "gspr.gts-sources" : "gscn.gani-animations"))
                    .SetAttributeValue("PersistString", "plugin.removed");
            else
                xml.Root!.Element("Panes")!.Elements().First().SetAttributeValue("ActiveContent", "9999");

            xml.Save(Layout(kind));
        }

        using var restored = Editor(kind);
        Assert.Equal(kind == "gspr" ? 5 : 13, Panes(restored.Model).Length);
        Assert.True(restored.Model.IsPaneVisible(kind == "gspr" ? "Tilesheets" : "Animations"));
        Assert.Equal(fault != "unknown", restored.Model.IsPaneVisible("Validation"));
        restored.Model.ShowAllPanes();
        Assert.All(Panes(restored.Model), pane => Assert.False(pane.IsHidden));
    });

    /// <summary>
    /// Verifies studio tools restore without documents and view and reset remain available.
    /// </summary>
    [Fact]
    public void StudioToolsRestoreWithoutDocumentsAndViewAndResetRemainAvailable() => Sta(() =>
    {
        using (var studio = Studio())
        {
            var status = Assert.Single(studio.Controls.OfType<StatusStrip>());
            Assert.Equal(DockStyle.Bottom, status.Dock);
            Assert.Equal(studio.ClientSize.Height, status.Bottom);
            Assert.Equal(status.Top, studio.Workspace.Bottom);
            var working = Tool(studio, "Working directory");
            var output = Tool(studio, "Output");
            var console = Tool(studio, "Command Console");
            Assert.Equal(DockState.DockBottom, console.DockState);
            console.Hide();
            working.Show(studio.Workspace, DockState.DockRight);
            studio.Workspace.DockRightPortion = .35;
            output.Show(studio.Workspace, DockState.DockLeft);
            working.Hide();
            studio.NewDocument("gts");
        }

        var persisted = File.ReadAllText(Layout("shell"));
        Assert.DoesNotContain(Root, persisted);
        Assert.Contains("ignored-document", persisted);
        Action checkReleased;

        using (var studio = Studio())
        {
            Assert.Empty(studio.Documents);
            Assert.Equal(5, studio.Workspace.Contents.Count);
            Assert.NotNull(Tool(studio, "Dependency Explorer"));
            Assert.True(Tool(studio, "Command Console").IsHidden);
            var working = Tool(studio, "Working directory");
            Assert.True(working.IsHidden);
            Assert.Equal(DockState.DockRight, working.Pane.DockState);
            Assert.Equal(DockState.DockLeft, Tool(studio, "Output").DockState);
            Assert.InRange(studio.Workspace.DockRightPortion, .34, .36);
            studio.RebuildViewMenu();
            var view = (ToolStripMenuItem)studio.MainMenuStrip!.Items[1];
            var item = view.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "Working directory");
            Assert.False(item.Checked);
            item.PerformClick();
            Assert.False(working.IsHidden);
            var reset = view.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "Reset application layout");
            checkReleased = ExerciseDockResets(studio, working, reset);
            Assert.Equal(DockState.DockLeft, working.DockState);
            Assert.Equal(DockState.DockBottom, Tool(studio, "Output").DockState);
            Assert.Equal(DockState.DockBottom, Tool(studio, "Command Console").DockState);
        }

        checkReleased();

        using (var studio = Studio())
        {
            Assert.Empty(studio.Documents);
            Assert.False(Tool(studio, "Working directory").IsHidden);
            Assert.Equal(DockState.DockBottom, Tool(studio, "Output").DockState);
        }
    });

    private static Action ExerciseDockResets(MainForm studio, DockContent working, ToolStripMenuItem reset)
    {
        // Inspect our own publishers directly. A forced collection would also depend on
        // WinForms message queues and the JIT's choice of which locals to keep alive.
        static object? Field(object source, string name) =>
            source.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(source);

        static Delegate[] Handlers(object source, string name) =>
            (Field(source, name) as Delegate)?.GetInvocationList() ?? [];

        static System.Windows.Forms.Timer LayoutTimer(Control owner)
        {
            var layout = Assert.IsType<DockLayoutPersistence>(Field(owner, "_layout"));
            return Assert.IsType<System.Windows.Forms.Timer>(Field(layout, "_timer"));
        }

        var scene = studio.NewDocument("gscn");
        var animation = studio.NewDocument("gani");
        var editor = Assert.IsType<AnimationEditorControl>(animation.Document.Editor);
        var history = Assert.IsType<EditHistory>(animation.Document.History);
        var menu = Assert.IsType<UndoRedoMenu>(Field(studio, "_undoRedo"));
        var inner = Assert.Single(Descendants(editor).OfType<EditorDockWorkspace>());
        var timers = new[] { LayoutTimer(studio), LayoutTimer(inner) };
        var disposed = new List<System.Windows.Forms.Timer>();

        foreach (var timer in timers)
        {
            Assert.True(timer.Enabled);
            timer.Disposed += (_, _) => disposed.Add(timer);
        }

        void CheckSubscriptions(bool active)
        {
            bool IsMenu(Delegate handler) => ReferenceEquals(handler.Target, menu);
            var drafts = Handlers(editor, nameof(editor.PendingEditsChanged));
            Assert.Single(drafts, handler => ReferenceEquals(handler.Target, animation.Document));
            Assert.Equal(active ? 1 : 0, drafts.Count(IsMenu));
            Assert.Equal(active ? 1 : 0, Handlers(history, nameof(history.Changed)).Count(IsMenu));
        }

        for (int i = 0; i < 3; i++)
        {
            // An inactive owner can select a tab before DockPanelSuite receives
            // the focus event that makes it the active document.
            CompositionTests.ActivateTestOwner(studio);
            scene.Activate();
            Application.DoEvents();
            Assert.Same(scene, studio.Workspace.ActiveDocument);
            working.Hide();
            reset.PerformClick();
            Application.DoEvents();
            Assert.Same(scene, studio.Workspace.ActiveDocument);
            Assert.False(animation.IsDisposed);
            Assert.Equal(2, studio.Documents.Count);
            CheckSubscriptions(active: false);
            Assert.Same(scene.Document.History, Field(menu, "_observed"));
            CompositionTests.ActivateTestOwner(studio);
            animation.Activate();
            Application.DoEvents();
            Assert.Same(animation, studio.Workspace.ActiveDocument);
            CheckSubscriptions(active: true);
        }

        Assert.False(scene.IsDisposed);
        Assert.True(scene.Document.Dirty());

        return () =>
        {
            Assert.Empty(studio.Documents);
            Assert.True(scene.IsDisposed);
            Assert.True(animation.IsDisposed);
            Assert.True(inner.IsDisposed);
            Assert.Empty(Handlers(animation.Document, nameof(StudioDocument.Changed)));
            Assert.Empty(Handlers(editor, nameof(editor.PendingEditsChanged)));
            Assert.Empty(Handlers(history, nameof(history.Changed)));
            Assert.Null(Field(menu, "_pendingSource"));
            Assert.Null(Field(menu, "_observed"));

            foreach (var timer in timers)
            {
                Assert.False(timer.Enabled);
                Assert.Single(disposed, retired => ReferenceEquals(retired, timer));
            }
        };
    }

    /// <summary>
    /// Verifies studio ignores missing plugins and corrupt preferences.
    /// </summary>
    /// <param name="corrupt">The corrupt value for this test case.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StudioIgnoresMissingPluginsAndCorruptPreferences(bool corrupt) => Sta(() =>
    {
        using (var studio = Studio())
            Tool(studio, "Output").Hide();

        if (corrupt)
            File.WriteAllText(Layout("shell"), "not XML");
        else
            File.WriteAllText(
                Layout("shell"),
                File.ReadAllText(Layout("shell")).Replace("shell.working-directory", "plugin.uninstalled"));

        using var restored = Studio();
        Assert.Equal(5, restored.Workspace.Contents.Count);
        Assert.False(Tool(restored, "Working directory").IsHidden);
        Assert.Equal(!corrupt, Tool(restored, "Output").IsHidden);
    });

    private sealed class EditorHost : IDisposable
    {
        internal StudioDocument Model { get; }
        private readonly Form _host = new() { Size = new Size(1400, 900), Opacity = 0, ShowInTaskbar = false };

        internal EditorHost(string kind)
        {
            Model = StudioDocument.Create(
                kind,
                Root,
                kind == "gaf" ? Path.Combine(Root, Guid.NewGuid() + ".gaf") : null);

            _host.Controls.Add(Model.Editor);
            _host.Show();
            Application.DoEvents();
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            Model.Dispose();
            _host.Dispose();
        }
    }

    private static EditorHost Editor(string kind) => new(kind);

    private static DockContent[] Panes(StudioDocument editor) => Descendants(editor.Editor).OfType<DockPanel>().Single()
        .Contents.Cast<DockContent>().ToArray();

    private static DockContent Tool(MainForm studio, string name) =>
        studio.Workspace.Contents.OfType<DockContent>().Single(p => p.Text == name);

    private static MainForm Studio()
    {
        var studio = new MainForm(loadPlugins: false) { Opacity = 0, ShowInTaskbar = false };
        studio.SetWorkingDirectory(Root);
        studio.Show();
        PumpUntil(() => studio.StartupTask.IsCompleted);
        Assert.True(studio.StartupTask.GetAwaiter().GetResult());
        Application.DoEvents();
        return studio;
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;

            foreach (var nested in Descendants(child))
                yield return nested;
        }
    }
    private static void PumpUntil(Func<bool> done)
    {
        var elapsed = Stopwatch.StartNew();

        while (!done() && elapsed.Elapsed < TimeSpan.FromSeconds(5))
        {
            Application.DoEvents();
            Thread.Sleep(20);
        }

        Assert.True(done(), "Debounced layout save did not complete.");
    }

    private static void Sta(Action action)
    {
        Exception? error = null;

        var thread = new Thread(() =>
            {
                try
                {
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException, threadScope: true);
                    action();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            })
        { IsBackground = true };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "Layout interaction timed out.");

        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }
}
