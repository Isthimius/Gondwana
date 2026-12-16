using System.ComponentModel;
using Gondwana.Tooling.Audio.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;
using Gondwana.Tooling.Studio.Shared.WinForms.Session;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Audio.WinForms;

internal sealed partial class MainForm : Form
{
    private readonly UndoRedoMenu _undoRedo;

    private readonly ThemeBase _theme = ToolingAppearance.CreateDocumentHostTheme();
    private readonly DockPanel _dock;
    private readonly ApplicationStatusBar _statusBar;
    private readonly DockLayoutPersistence _layout;
    private readonly WorkspaceSessionController _session = new();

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

    private readonly List<AudioEditorDocument> _documents = [];
    private string _directory = Environment.CurrentDirectory;

    private AudioEditorDocument? ActiveEditor =>
        _dock.ActiveDocument as AudioEditorDocument;

    /// <summary>Creates the standalone audio editor shell with its workspace browser, document docking, and session restoration.</summary>
    public MainForm()
    {
        Icon = Gondwana.Tooling.Studio.Shared.WinForms.ToolingBranding.CreateIcon();
        ReportSessionError = message => WorkspaceSessionController.ShowPersistenceError(this, message);
        Text = "Gondwana Audio — GSND editor";
        Size = new Size(1350, 850);
        MinimumSize = new Size(850, 550);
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
        _undoRedo = new(() => ActiveEditor?.Document.History, () => ActiveEditor?.CommitEdits() == true);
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
            "&Open GSND…",
            Keys.Control | Keys.O,
            OpenFiles);
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(openDocumentItem, "open");

        Add(
            file,
            "Add audio &file…",
            Keys.Control | Keys.Shift | Keys.O,
            ChooseAudioFiles);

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

        foreach (var paneName in AudioEditorControl.PaneNames)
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
            "Show all audio panes",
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
            if (e.Node.Tag is not string path)
                return;

            if (Path.GetExtension(path).Equals(".gsnd", StringComparison.OrdinalIgnoreCase))
                OpenDocument(path);
            else if (IsAudioFile(path))
                EnsureEditor().AddLooseFiles([path]);
        };

        NavigationSizing.Attach(_tree);
        ToolingAppearance.Apply(this);
        ToolingAppearance.Apply(_workspace);

        Shown += (_, _) =>
        {
            _workspace.Show(_dock, DockState.DockLeft);
            _layout.Start();
            RefreshDirectory();
            RestoreSession();

            if (_documents.Count == 0 && !_session.StartEmpty)
                NewDocument();
        };

        FormClosing += (_, e) =>
        {
            if (e.Cancel)
                return;

            foreach (var document in _documents.ToArray())
            {
                if (!document.ConfirmClose())
                {
                    e.Cancel = true;
                    return;
                }
            }

            SaveSession();

            foreach (var document in _documents)
                document.CloseApproved = true;
        };
    }

    private void RestoreSession()
    {
        var messages = new List<string>();

        _session.Restore(
            ["gsnd"],
            path =>
            {
                _directory = path;
                RefreshDirectory();
            },
            document => OpenDocument(document.Path),
            path => _documents.FirstOrDefault(document => string.Equals(
                document.Document.FilePath,
                path,
                StringComparison.OrdinalIgnoreCase))?.Activate(),
            messages.Add,
            message => ReportSessionError(message));

        WorkspaceSessionController.ShowStatus(this, messages);
    }

    private void SaveSession() => _session.Save(
        _directory,
        WorkspaceSessionController.DocumentOrder(_dock, _documents).Select(document => document.Document.FilePath),
        ActiveEditor?.Document.FilePath);

    private static ToolStripMenuItem Add(
        ToolStripMenuItem menu,
        string label,
        Keys shortcut,
        Action action)
    {
        var item = new ToolStripMenuItem(label)
        {
            ShortcutKeys = shortcut,
            ForeColor = ToolingAppearance.Palette.Foreground
        };

        item.Click += (_, _) => action();
        menu.DropDownItems.Add(item);
        return item;
    }

    private void ChooseDirectory()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Choose the audio working directory",
            UseDescriptionForTitle = true,
            SelectedPath = _directory
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        _directory = dialog.SelectedPath;
        RefreshDirectory();
    }

    private void RefreshDirectory()
    {
        _tree.BeginUpdate();

        try
        {
            _tree.Nodes.Clear();

            var root = new TreeNode(_directory)
            {
                Tag = new DirectoryInfo(_directory),
                ToolTipText = _directory
            };

            _tree.Nodes.Add(root);
            FillDirectory(root, _directory);
            root.Expand();
        }
        finally
        {
            _tree.EndUpdate();
        }
    }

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
                         .Where(file =>
                             Path.GetExtension(file).Equals(".gsnd", StringComparison.OrdinalIgnoreCase) ||
                             IsAudioFile(file))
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

    private static bool IsAudioFile(string path)
    {
        var extension = Path.GetExtension(path);

        return extension.Equals(".wav", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".mp3", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".ogg", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".flac", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".aif", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".aiff", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".wma", StringComparison.OrdinalIgnoreCase);
    }

    private void OpenFiles()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "Gondwana audio definitions|*.gsnd",
            Multiselect = true,
            InitialDirectory = _directory
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        foreach (var path in dialog.FileNames)
            OpenDocument(path);
    }

    private void ChooseAudioFiles()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "Audio files|*.wav;*.mp3;*.ogg;*.flac;*.aif;*.aiff;*.wma|All files|*.*",
            Multiselect = true,
            InitialDirectory = _directory
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        EnsureEditor().AddLooseFiles(dialog.FileNames);
    }

    private AudioEditorDocument EnsureEditor()
    {
        if (ActiveEditor is { } active)
            return active;

        NewDocument();
        return ActiveEditor!;
    }

    private void OpenDocument(string path)
    {
        try
        {
            path = Path.GetFullPath(path);

            var existing = _documents.FirstOrDefault(document =>
                string.Equals(
                    document.Document.FilePath,
                    path,
                    StringComparison.OrdinalIgnoreCase));

            if (existing is not null)
            {
                existing.Activate();
                return;
            }

            ShowDocument(AudioDocument.Open(path));
        }
        catch (Exception ex) when (
            ex is IOException or
                InvalidDataException or
                ArgumentException or
                UnauthorizedAccessException or
                InvalidOperationException or
                NotSupportedException)
        {
            if (_session.IsRestoring)
                throw;

            ShowError(ex);
        }
    }

    private void NewDocument() =>
        ShowDocument(AudioDocument.Create(_directory));

    private AudioEditorDocument ShowDocument(AudioDocument document)
    {
        var editor = new AudioEditorDocument(document, SaveDocument);
        _documents.Add(editor);
        editor.Disposed += (_, _) => _documents.Remove(editor);
        editor.Show(_dock, DockState.Document);
        _statusBar.RefreshStatus();
        MonitorDocument(editor);
        return editor;
    }

    private bool SaveDocument(AudioEditorDocument editor, bool saveAs)
    {
        try
        {
            if (!editor.CommitEdits())
                return false;

            string? path = editor.Document.FilePath;

            if (saveAs || path is null)
            {
                using var dialog = new SaveFileDialog
                {
                    Filter = "Gondwana audio definitions|*.gsnd",
                    DefaultExt = "gsnd",
                    AddExtension = true,
                    InitialDirectory = editor.Document.BaseDirectory,
                    FileName = path is null ? "audio.gsnd" : Path.GetFileName(path)
                };

                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return false;

                path = dialog.FileName;
            }

            if (_documents.Any(document =>
                    document != editor &&
                    string.Equals(
                        document.Document.FilePath,
                        Path.GetFullPath(path),
                        StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException(
                    "That destination is already open in another document. Close it before overwriting it.");
            }

            var errors = editor.UpdateValidation();
            bool allowInvalid = errors.Count > 0;

            if (allowInvalid &&
                ThemedMessageBox.Show(
                    this,
                    "This definition has validation errors. See the validation panel. Save this invalid definition anyway?",
                    "Validation failed",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return false;
            }

            editor.Document.Save(path, allowInvalid);
            RefreshDirectory();
            editor.Sources?.Saved();
            _statusBar.Report($"Saved: {path}");
            return true;
        }
        catch (InvalidDataException ex)
        {
            editor.ShowPane("Validation");
            ShowError(SaveValidationError.Document(editor.Text.TrimEnd(' ', '*'), ex));
            return false;
        }
        catch (Exception ex) when (
            ex is IOException or
                ArgumentException or
                UnauthorizedAccessException or
                InvalidOperationException or
                NotSupportedException)
        {
            if (editor.Sources?.SaveFailed(ex) != true)
                ShowError(ex);

            return false;
        }
    }

    private void ShowError(Exception ex)
    {
        _statusBar.Report($"Error: {ex.Message}");
        ThemedMessageBox.Show(
            this,
            ex.Message,
            "GSND editor",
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
        UndoRedoMenu.TryShortcut(
            this,
            keyData,
            ActiveEditor?.Document.History,
            () => ActiveEditor?.CommitEdits() == true) || base.ProcessCmdKey(ref msg, keyData);
}
