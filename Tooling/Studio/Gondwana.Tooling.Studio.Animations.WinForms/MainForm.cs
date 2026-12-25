using System.ComponentModel;
using Gondwana.Assets;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;
using Gondwana.Tooling.Studio.Shared.WinForms.Session;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using WeifenLuo.WinFormsUI.Docking;
using static Gondwana.Tooling.Studio.Shared.WinForms.StandaloneCommands;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

internal sealed partial class MainForm : Form
{
    private readonly UndoRedoMenu _undoRedo;

    private readonly ThemeBase _theme = ToolingAppearance.CreateDocumentHostTheme();
    private readonly DockPanel _dock;
    private readonly ApplicationStatusBar _statusBar;
    private readonly DockLayoutPersistence _layout;
    private readonly WorkspaceSessionController _session = new();
    private readonly StandaloneWorkspace<AnimationEditorDocument> _tabs;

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

    private readonly List<AnimationEditorDocument> _documents = [];
    private string _directory = Environment.CurrentDirectory;

    private AnimationEditorDocument? ActiveEditor =>
        _dock.ActiveDocument as AnimationEditorDocument;

    /// <summary>Creates the standalone animations editor shell with its workspace browser, document docking, and session restoration.</summary>
    public MainForm()
    {
        Icon = ToolingBranding.CreateIcon();
        ReportSessionError = message => WorkspaceSessionController.ShowPersistenceError(this, message);
        Text = $"Gondwana {ToolingBranding.GaniDisplayName} — GANI editor";
        Size = new Size(1450, 900);
        MinimumSize = new Size(900, 600);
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
        _undoRedo = new(() => ActiveEditor?.Document.History, () => ActiveEditor?.CommitEdits() == true,
            () => ActiveEditor?.Editor);
        Disposed += (_, _) => _undoRedo.Dispose();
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
            "&Open GANI…",
            Keys.Control | Keys.O,
            OpenFiles);
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(openDocumentItem, "open");

        Add(
            file,
            "Add &GTS source…",
            Keys.Control | Keys.Shift | Keys.O,
            ChooseGtsSources);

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
            () =>
                ActiveEditor?.Close());

        Add(
            file,
            "E&xit",
            Keys.Alt | Keys.F4,
            Close);

        var view = new ToolStripMenuItem("&View");
        view.DropDownItems.Add(ToolingAppearance.CreateThemeMenu(this));
        view.DropDownItems.Add(NavigationSizing.CreateMenu(this));

        var outerWorkspaceItem = Add(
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

        foreach (var paneName in AnimationEditorControl.PaneNames)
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
            "Show all animation panes",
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
            outerWorkspaceItem.Checked = !_workspace.IsHidden;
            var editor = ActiveEditor;

            foreach (var (paneName, item) in paneItems)
            {
                item.Enabled = editor is not null;
                item.Checked = editor?.IsPaneVisible(paneName) == true;
            }

            showAllPanesItem.Enabled = editor is not null;
            resetEditor.Enabled = editor is not null;
        };

        _session.AddMenu(file);
        menu.Items.AddRange([file, _undoRedo.Menu, view]);
        menu.Items.Add(Gondwana.Tooling.Studio.Shared.WinForms.Theming.ToolingAbout.CreateHelpMenu(this));
        MainMenuStrip = menu;

        _statusBar = new ApplicationStatusBar(() => ActiveEditor?.Editor);
        _dock.ActiveDocumentChanged += (_, _) => _statusBar.RefreshStatus();
        Controls.Add(_dock);
        Controls.Add(_statusBar);
        Controls.Add(menu);

        var workspaceTools = new ToolStrip
        {
            Dock = DockStyle.Top,
            GripStyle = ToolStripGripStyle.Hidden
        };

        var directoryButton = workspaceTools.Items.Add(
            "Directory…",
            null,
            (_, _) => ChooseDirectory());
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(directoryButton, "folder");

        ToolbarGlyphs.AddEditingButton(
            workspaceTools,
            "Refresh",
            ToolbarGlyphs.EditingCommand.Reload,
            (_, _) => RefreshDirectory());

        _workspace.Controls.Add(_tree);
        _workspace.Controls.Add(workspaceTools);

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

            var extension = Path.GetExtension(path);

            if (extension.Equals(
                    ".gani",
                    StringComparison.OrdinalIgnoreCase))
            {
                OpenDocument(path);
            }
            else if (extension.Equals(
                         ".gts",
                         StringComparison.OrdinalIgnoreCase))
            {
                EnsureEditor().AddTilesheetSources([path]);
            }
        };

        var context = new ContextMenuStrip();

        var openGani = context.Items.Add(
            "Open GANI",
            null,
            (_, _) =>
            {
                if (_tree.SelectedNode?.Tag is string path &&
                    Path.GetExtension(path).Equals(
                        ".gani",
                        StringComparison.OrdinalIgnoreCase))
                {
                    OpenDocument(path);
                }
            });

        ToolbarGlyphs.SetFileOperationGlyph(openGani, "open");

        var addGts = context.Items.Add(
            "Add GTS to active animation",
            null,
            (_, _) =>
            {
                if (_tree.SelectedNode?.Tag is string path &&
                    Path.GetExtension(path).Equals(
                        ".gts",
                        StringComparison.OrdinalIgnoreCase))
                {
                    EnsureEditor().AddTilesheetSources([path]);
                }
            });

        ToolbarGlyphs.SetEditingGlyph(addGts, ToolbarGlyphs.EditingCommand.Add);

        _tree.NodeMouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
                _tree.SelectedNode = e.Node;
        };

        _tree.ContextMenuStrip = context;

        NavigationSizing.Attach(_tree);
        ToolingAppearance.Apply(this);
        ToolingAppearance.Apply(_workspace);
        ToolingAppearance.Apply(context);

        _tabs = new(this, _dock, _session, _documents, () => _directory, () => ActiveEditor);

        Shown += (_, _) =>
        {
            _workspace.Show(_dock, DockState.DockLeft);
            _layout.Start();
            RefreshDirectory();
            _tabs.Restore("gani", path =>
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
            Description = "Choose the animation working directory",
            UseDescriptionForTitle = true,
            SelectedPath = _directory
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        _directory = dialog.SelectedPath;
        RefreshDirectory();
    }

    private void RefreshDirectory() => PopulateDirectory(_tree, _directory, FillDirectory);

    private static void FillDirectory(
        TreeNode parent,
        string path)
    {
        parent.Nodes.Clear();

        try
        {
            foreach (var directory in new DirectoryInfo(path)
                         .EnumerateDirectories()
                         .OrderBy(directory => directory.Name))
            {
                if ((directory.Attributes &
                     FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }

                var node = new TreeNode(directory.Name)
                {
                    Tag = directory
                };

                node.Nodes.Add("Expand to load…");
                parent.Nodes.Add(node);
            }

            foreach (var file in Directory.EnumerateFiles(path)
                         .Where(file =>
                         {
                             var extension = Path.GetExtension(file);

                             return extension.Equals(
                                        ".gani",
                                        StringComparison.OrdinalIgnoreCase) ||
                                    extension.Equals(
                                        ".gts",
                                        StringComparison.OrdinalIgnoreCase);
                         })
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
            ex is IOException or
                UnauthorizedAccessException)
        {
            parent.Nodes.Add(
                "Cannot read directory: " + ex.Message);
        }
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
            Filter = ToolingBranding.GaniFileFilter,
            Multiselect = true,
            InitialDirectory = _directory
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        foreach (var path in dialog.FileNames)
            OpenDocument(path);
    }

    private void ChooseGtsSources()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "Gondwana tilesheets|*.gts",
            Multiselect = true,
            InitialDirectory = _directory
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            EnsureEditor().AddTilesheetSources(
                dialog.FileNames);
        }
        catch (Exception ex) when (
            ex is IOException or
                InvalidDataException or
                ArgumentException or
                UnauthorizedAccessException or
                InvalidOperationException or
                NotSupportedException)
        {
            ShowError(ex);
        }
    }

    private AnimationEditorDocument EnsureEditor()
    {
        if (ActiveEditor is { } active)
            return active;

        NewDocument();
        return ActiveEditor!;
    }

    private void OpenDocument(string path) => OpenAnimationSource(path, null);

    private void OpenAnimationSource(string path, string? member) =>
        _tabs.OpenDefinition(path, file => ShowDocument(AnimationDocument.Open(file)), ShowError, tab =>
        {
            if (member is null)
                return;

            if (!DefinitionMember.Select(AssetTypes.AnimationDefinition, member, tab.Document.Definitions,
                    definition => definition.Key, tab.Editor.SelectDefinition, () => tab.Document.Definition))
                _statusBar.Report($"Animation '{member}' could not be selected in {tab.Document.FilePath}.", MessageSeverity.Warning);
        });

    private void NewDocument()
    {
        ShowDocument(
            AnimationDocument.Create(_directory));
    }

    private AnimationEditorDocument ShowDocument(
        AnimationDocument document)
    {
        var editor = new AnimationEditorDocument(
            document,
            SaveDocument);

        editor.Editor.OpenSourceRequested += address =>
        {
            if (address.Location.AssetType == AssetTypes.AnimationDefinition && address.Location.AssetEntryName is null)
                OpenAnimationSource(address.Location.Path, address.Member);
            else
                StudioSourceLauncher.Open(address, _statusBar.Report, ShowError);
        };
        return _tabs.Show(editor, _statusBar.RefreshStatus, MonitorDocument);
    }

    private bool SaveDocument(
        AnimationEditorDocument editor,
        bool saveAs) =>
        _tabs.SaveDefinition(editor, editor.Document, editor.Editor, saveAs,
            new(ToolingBranding.GaniFileFilter, () => SanitizeFileName(editor.Document.Definition.Key) + ".gani"),
            RefreshDirectory, _statusBar.Report, ShowError);

    private static string SanitizeFileName(string value)
    {
        var text = string.IsNullOrWhiteSpace(value)
            ? "Untitled"
            : value;

        var invalid = Path.GetInvalidFileNameChars();

        return new string(
            text.Select(character =>
                    invalid.Contains(character)
                        ? '_'
                        : character)
                .ToArray());
    }

    private void ShowError(Exception ex)
    {
        _statusBar.Report($"Error: {ex.Message}");
        ThemedMessageBox.Show(
            this,
            ex.Message,
            "GANI editor",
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
