using System.ComponentModel;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;
using Gondwana.Tooling.Studio.Shared.WinForms.Session;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using WeifenLuo.WinFormsUI.Docking;
using static Gondwana.Tooling.Studio.Shared.WinForms.StandaloneCommands;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

internal sealed partial class MainForm : Form
{
    private readonly UndoRedoMenu _undoRedo;

    private readonly ThemeBase _theme = ToolingAppearance.CreateDocumentHostTheme();
    private readonly DockPanel _dock;
    private readonly ApplicationStatusBar _statusBar;
    private readonly DockLayoutPersistence _layout;
    private readonly WorkspaceSessionController _session = new();
    private readonly StandaloneWorkspace<SceneEditorDocument> _tabs;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<string> ReportSessionError { get; set; }

    private readonly PersistentDockContent _workspace = new("shell.workspace")
    {
        Text = "Working directory",
        HideOnClose = true
    };

    private readonly TreeView _tree = new()
    {
        Dock = DockStyle.Fill,
        HideSelection = false,
        ShowNodeToolTips = true
    };

    private readonly List<SceneEditorDocument> _documents = [];
    private string _directory = Environment.CurrentDirectory;

    private SceneEditorDocument? ActiveEditor =>
        _dock.ActiveDocument as SceneEditorDocument;

    /// <summary>Creates the standalone scenes editor shell with its workspace browser, document docking, and session restoration.</summary>
    public MainForm()
    {
        Icon = Gondwana.Tooling.Studio.Shared.WinForms.ToolingBranding.CreateIcon();
        ReportSessionError = message => WorkspaceSessionController.ShowPersistenceError(this, message);
        Text = "Gondwana Scenes — GSCN editor";
        Size = new Size(1500, 950);
        MinimumSize = new Size(1000, 650);
        StartPosition = FormStartPosition.CenterScreen;

        _dock = new DockPanel
        {
            Dock = DockStyle.Fill,
            Theme = _theme,
            DocumentStyle = DocumentStyle.DockingWindow
        };

        _layout = new DockLayoutPersistence(_dock, "shell");
        _layout.Register(_workspace, () => _workspace.Show(_dock, DockState.DockLeft));

        var menu = new MenuStrip();
        Disposed += (_, _) => _undoRedo?.Dispose();
        _undoRedo = new(() => ActiveEditor?.Document.History, () => ActiveEditor?.CommitEdits() == true);
        _dock.ActiveDocumentChanged += (_, _) => _undoRedo.Refresh();
        var file = new ToolStripMenuItem("&File");

        var create = Add(
            file,
            "&New",
            Keys.Control | Keys.N,
            NewDocument);
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetNewDocumentMenuGlyph(create);

        var openDocumentItem = Add(
            file,
            "&Open GSCN…",
            Keys.Control | Keys.O,
            OpenFiles);
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(openDocumentItem, "open");

        Add(
            file,
            "Add &GTS…",
            Keys.Control | Keys.Shift | Keys.T,
            ChooseTilesheets);

        Add(
            file,
            "Add G&ANI…",
            Keys.Control | Keys.Shift | Keys.A,
            ChooseAnimations);

        var openDirectoryItem = Add(
            file,
            "Open working &directory…",
            Keys.None,
            ChooseDirectory);
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(openDirectoryItem, "folder");

        var saveDocumentItem = Add(
            file,
            "&Save",
            Keys.Control | Keys.S,
            () =>
            {
                if (ActiveEditor is { } document)
                    SaveDocument(document, saveAs: false);
            });
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(saveDocumentItem, "save");

        var saveAsDocumentItem = Add(
            file,
            "Save &As…",
            Keys.Control | Keys.Shift | Keys.S,
            () =>
            {
                if (ActiveEditor is { } document)
                    SaveDocument(document, saveAs: true);
            });
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(saveAsDocumentItem, "save-as");

        Add(
            file,
            "&Close",
            Keys.Control | Keys.W,
            () => ActiveEditor?.Close());

        Add(
            file,
            "E&xit",
            Keys.Alt | Keys.F4,
            Close);

        var view = new ToolStripMenuItem("&View");
        view.DropDownItems.Add(ToolingAppearance.CreateThemeMenu(this));
        view.DropDownItems.Add(NavigationSizing.CreateMenu(this));

        var workingDirectoryItem = Add(
            view,
            "Working directory",
            Keys.None,
            () => _workspace.Show());

        Add(
            view,
            "Refresh directory",
            Keys.F5,
            RefreshDirectory);

        view.DropDownItems.Add(new ToolStripSeparator());

        var paneItems = new Dictionary<string, ToolStripMenuItem>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var paneName in SceneEditorControl.PaneNames)
        {
            string capturedName = paneName;

            paneItems[capturedName] = Add(
                view,
                capturedName,
                Keys.None,
                () => ActiveEditor?.ShowPane(capturedName));
        }

        view.DropDownItems.Add(new ToolStripSeparator());

        var showAllPanesItem = Add(
            view,
            "Show all scene panes",
            Keys.None,
            () => ActiveEditor?.ShowAllPanes());

        Add(
            view,
            "Reset application layout",
            Keys.None,
            () => _layout.Reset());

        var resetEditor = Add(
            view,
            "Reset active editor layout",
            Keys.None,
            () => ActiveEditor?.Editor.ResetLayout());

        view.DropDownOpening += (_, _) =>
        {
            workingDirectoryItem.Checked = !_workspace.IsHidden;

            var editor = ActiveEditor;

            foreach (var (paneName, item) in paneItems)
            {
                item.Text = editor?.Editor.GetPaneTitle(paneName) ?? paneName;
                item.Enabled = editor is not null;

                item.Checked =
                    editor?.IsPaneVisible(paneName) == true;
            }

            showAllPanesItem.Enabled = editor is not null;
            resetEditor.Enabled = editor is not null;
        };

        _session.AddMenu(file);
        menu.Items.AddRange([file, view]);
        menu.Items.Add(_undoRedo.Menu);
        menu.Items.Add(ToolingAbout.CreateHelpMenu(this));
        MainMenuStrip = menu;

        _statusBar = new ApplicationStatusBar(() => ActiveEditor?.Editor);
        _dock.ActiveDocumentChanged += (_, _) => _statusBar.RefreshStatus();
        Controls.Add(_dock);
        Controls.Add(_statusBar);
        Controls.Add(menu);

        var tools = new ToolStrip
        {
            Dock = DockStyle.Top,
            GripStyle = ToolStripGripStyle.Hidden
        };

        var directoryButton = tools.Items.Add("Directory…", null, (_, _) => ChooseDirectory());
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(directoryButton, "folder");
        tools.Items.Add("Refresh", null, (_, _) => RefreshDirectory());
        _workspace.Controls.Add(_tree);
        _workspace.Controls.Add(tools);

        _tree.BeforeExpand += (_, e) =>
        {
            if (e.Node is { Tag: DirectoryInfo directory } node &&
                node.Nodes.Count == 1 &&
                node.Nodes[0].Tag is null)
            {
                FillDirectory(node, directory.FullName);
            }
        };

        _tree.NodeMouseDoubleClick += (_, e) =>
        {
            if (e.Node?.Tag is not string path)
                return;

            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".gscn":
                    OpenDocument(path);
                    break;
                case ".gts":
                    EnsureEditor().AddTilesheetSources([path]);
                    break;
                case ".gani":
                    EnsureEditor().AddAnimationSources([path]);
                    break;
                case ".gspr":
                    EnsureEditor().Editor.AddSpriteSources([path]);
                    break;
            }
        };

        _tree.ItemDrag += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && e.Item is TreeNode { Tag: string path } &&
                CreateSourceFileDrag(path) is { } data)
                _tree.DoDragDrop(data, DragDropEffects.Copy);
        };

        NavigationSizing.Attach(_tree);
        ToolingAppearance.Apply(this);
        ToolingAppearance.Apply(_workspace);

        _tabs = new(this, _dock, _session, _documents, () => _directory, () => ActiveEditor);

        Shown += (_, _) =>
        {
            _workspace.Show(_dock, DockState.DockLeft);
            _layout.Start();
            RefreshDirectory();
            _tabs.Restore("gscn", path =>
                {
                    _directory = path;
                    RefreshDirectory();
                }, OpenDocument, message => ReportSessionError(message));

            if (_documents.Count == 0 && !_session.StartEmpty)
                NewDocument();
        };
    }

    private void ChooseDirectory()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Choose the scene working directory",
            UseDescriptionForTitle = true,
            SelectedPath = _directory
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        _directory = dialog.SelectedPath;
        RefreshDirectory();
    }

    private void RefreshDirectory() => PopulateDirectory(_tree, _directory, FillDirectory);

    private static void FillDirectory(TreeNode parent, string path)
    {
        parent.Nodes.Clear();

        try
        {
            foreach (var directory in new DirectoryInfo(path)
                         .EnumerateDirectories()
                         .OrderBy(directory => directory.Name))
            {
                if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
                    continue;

                var node = new TreeNode(directory.Name) { Tag = directory };
                node.Nodes.Add("Expand to load…");
                parent.Nodes.Add(node);
            }

            foreach (var file in Directory.EnumerateFiles(path)
                         .Where(IsAuthoringFile)
                         .OrderBy(Path.GetFileName))
            {
                parent.Nodes.Add(
                    new TreeNode(Path.GetFileName(file))
                    {
                        Tag = file,
                        ToolTipText = file
                    });
            }
        }
        catch (Exception ex) when (
            ex is IOException or UnauthorizedAccessException)
        {
            parent.Nodes.Add("Cannot read directory: " + ex.Message);
        }
    }

    private static bool IsAuthoringFile(string path)
    {
        string extension = Path.GetExtension(path);

        return extension.Equals(".gscn", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".gts", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".gani", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".gspr", StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc/>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        _tabs.ReviewClose(e);
    }

    private void OpenFiles()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "Gondwana scenes|*.gscn",
            Multiselect = true,
            InitialDirectory = _directory
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        foreach (var path in dialog.FileNames)
            OpenDocument(path);
    }

    private void ChooseTilesheets()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "Gondwana tilesheets|*.gts",
            Multiselect = true,
            InitialDirectory = _directory
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
            EnsureEditor().AddTilesheetSources(dialog.FileNames);
    }

    private void ChooseAnimations()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = ToolingBranding.GaniFileFilter,
            Multiselect = true,
            InitialDirectory = _directory
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
            EnsureEditor().AddAnimationSources(dialog.FileNames);
    }

    private SceneEditorDocument EnsureEditor()
    {
        if (ActiveEditor is { } active)
            return active;

        NewDocument();
        return ActiveEditor!;
    }

    private void OpenDocument(string path) =>
        _tabs.OpenDefinition(path, file => ShowDocument(SceneDocument.Open(file)), ShowError);

    private void NewDocument() =>
        ShowDocument(SceneDocument.Create(_directory));

    private SceneEditorDocument ShowDocument(SceneDocument document)
    {
        var editor = new SceneEditorDocument(document, SaveDocument);
        editor.Editor.OpenSourceRequested += OpenSource;
        editor.Disposed += (_, _) => editor.Editor.OpenSourceRequested -= OpenSource;
        return _tabs.Show(editor, _statusBar.RefreshStatus, MonitorDocument);
    }

    private bool SaveDocument(SceneEditorDocument editor, bool saveAs) =>
        _tabs.SaveDefinition(editor, editor.Document, editor.Editor, saveAs,
            new("Gondwana scenes|*.gscn", () => "scene.gscn", "Validation pane"),
            RefreshDirectory, _statusBar.Report, ShowError);

    private void ShowError(Exception ex)
    {
        _statusBar.Report($"Error: {ex.Message}");
        ThemedMessageBox.Show(
            this,
            ex.Message,
            "GSCN editor",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _sources.Dispose();
            _layout.Dispose();
            _workspace.Dispose();
            _dock.Dispose();
            _theme.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        _undoRedo?.TryShortcut(this, keyData) == true || base.ProcessCmdKey(ref msg, keyData);
}
