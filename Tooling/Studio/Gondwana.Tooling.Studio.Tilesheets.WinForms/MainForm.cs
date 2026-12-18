using System.ComponentModel;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;
using Gondwana.Tooling.Studio.Shared.WinForms.Session;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Gondwana.Tooling.Studio.Tilesheets.WinForms.Editing;
using Gondwana.Tooling.Tilesheets.Sources;
using WeifenLuo.WinFormsUI.Docking;
using static Gondwana.Tooling.Studio.Shared.WinForms.StandaloneCommands;

namespace Gondwana.Tooling.Studio.Tilesheets.WinForms;

internal sealed partial class MainForm : Form
{
    private readonly UndoRedoMenu _undoRedo;

    private readonly ThemeBase _theme = ToolingAppearance.CreateDocumentHostTheme();
    private readonly DockPanel _dock;
    private readonly ApplicationStatusBar _statusBar;
    private readonly DockLayoutPersistence _layout;
    private readonly WorkspaceSessionController _session = new();
    private readonly StandaloneWorkspace<EditorDocument> _tabs;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<string> ReportSessionError { get; set; }

    private readonly PersistentDockContent _workspace = new("shell.workspace")
    {
        Text = "Project sources",
        HideOnClose = true
    };

    private readonly AssetPackageCatalog _assetPackages = new();
    private readonly TilesheetWorkspaceControl _workspaceControl;
    private readonly List<EditorDocument> _documents = [];

    private EditorDocument? ActiveEditor =>
        _dock.ActiveDocument as EditorDocument;

    /// <summary>Creates the standalone tilesheets editor shell with its workspace browser, document docking, and session restoration.</summary>
    public MainForm()
    {
        Icon = ToolingBranding.CreateIcon();
        ReportSessionError = message => WorkspaceSessionController.ShowPersistenceError(this, message);
        Text = "Gondwana Tilesheets — GTS editor";
        Size = new Size(1450, 900);
        MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterScreen;

        _assetPackages.PasswordProvider =
            path => PasswordPrompt.Show(this, path);

        _workspaceControl = new TilesheetWorkspaceControl(
            _assetPackages,
            Environment.CurrentDirectory);

        _workspaceControl.OpenGtsRequested += OpenDocument;
        _workspaceControl.CreateFromLooseImageRequested += path => NewDocument(path);
        _workspaceControl.UseLooseImageRequested += path => ActiveEditor?.ChooseImage(path);
        _workspaceControl.CreateFromPackedImageRequested += source => NewDocument(source);
        _workspaceControl.UsePackedImageRequested += source => ActiveEditor?.ChoosePackedImage(source);

        _workspace.Controls.Add(_workspaceControl);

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
            () => NewDocument());
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetNewDocumentMenuGlyph(create);

        var openDocumentItem = Add(
            file,
            "&Open GTS…",
            Keys.Control | Keys.O,
            OpenFiles);
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(openDocumentItem, "open");

        var openDirectoryItem = Add(
            file,
            "Open working &directory…",
            Keys.Control | Keys.Shift | Keys.O,
            () => _workspaceControl.ChooseDirectory(this));
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(openDirectoryItem, "folder");

        var saveDocumentItem = Add(
            file,
            "&Save",
            Keys.Control | Keys.S,
            () =>
            {
                if (ActiveEditor is { } document)
                    SaveDocument(document, false);
            });
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(saveDocumentItem, "save");

        var saveAsDocumentItem = Add(
            file,
            "Save &As…",
            Keys.Control | Keys.Shift | Keys.S,
            () =>
            {
                if (ActiveEditor is { } document)
                    SaveDocument(document, true);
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
            "Project sources",
            Keys.None,
            () => _workspace.Show());

        Add(
            view,
            "Refresh directory",
            Keys.F5,
            _workspaceControl.RefreshDirectory);

        view.DropDownItems.Add(new ToolStripSeparator());

        var paneItems = new Dictionary<string, ToolStripMenuItem>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var paneName in TilesheetEditorControl.PaneNames)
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
            "Show all tilesheet panes",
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
        menu.Items.AddRange([file, view]);
        menu.Items.Add(_undoRedo.Menu);
        menu.Items.Add(ToolingAbout.CreateHelpMenu(this));
        MainMenuStrip = menu;

        _statusBar = new ApplicationStatusBar(() => ActiveEditor?.Editor);
        _dock.ActiveDocumentChanged += (_, _) => _statusBar.RefreshStatus();
        Controls.Add(_dock);
        Controls.Add(_statusBar);
        Controls.Add(menu);

        ToolingAppearance.Apply(this);
        ToolingAppearance.Apply(_workspace);

        _tabs = new(this, _dock, _session, _documents, () => _workspaceControl.WorkingDirectory, () => ActiveEditor);

        Shown += (_, _) =>
        {
            _workspace.Show(_dock, DockState.DockLeft);
            _layout.Start();
            _workspaceControl.RefreshDirectory();
            _tabs.Restore("gts", path => _workspaceControl.SetWorkingDirectory(path), OpenDocument, message => ReportSessionError(message));
        };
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
            Filter = "Gondwana tilesheets|*.gts",
            Multiselect = true,
            InitialDirectory = _workspaceControl.WorkingDirectory
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        foreach (var path in dialog.FileNames)
            OpenDocument(path);
    }

    private void OpenDocument(string path) =>
        _tabs.OpenDefinition(path, file => ShowDocument(TilesheetDocument.Open(file)), ShowError);

    private void NewDocument(string? imagePath = null)
    {
        var editor = ShowDocument(
            TilesheetDocument.Create(
                _workspaceControl.WorkingDirectory));

        if (imagePath is null)
            return;

        editor.Document.Definition.Name =
            Path.GetFileNameWithoutExtension(imagePath);

        editor.ChooseImage(imagePath);
        editor.AddRegion();
    }

    private void NewDocument(PackedImageSource source)
    {
        var editor = ShowDocument(
            TilesheetDocument.Create(
                _workspaceControl.WorkingDirectory));

        editor.Document.Definition.Name =
            Path.GetFileNameWithoutExtension(source.AssetEntryName);

        editor.ChoosePackedImage(source);
        editor.AddRegion();
    }

    private EditorDocument ShowDocument(
        TilesheetDocument document)
    {
        var editor = new EditorDocument(
            document,
            SaveDocument,
            assetPackages: _assetPackages,
            packedImagePicker: _ =>
                PackedImagePicker.Pick(
                    this,
                    _assetPackages,
                    _workspaceControl.WorkingDirectory));

        return _tabs.Show(editor, _statusBar.RefreshStatus, MonitorDocument);
    }

    private bool SaveDocument(
        EditorDocument editor,
        bool saveAs) =>
        _tabs.SaveDefinition(editor, editor.Document, editor.Editor, saveAs,
            new("Gondwana tilesheets|*.gts", () => "Untitled.gts"),
            _workspaceControl.RefreshDirectory, _statusBar.Report, ShowError, editor.RefreshView);

    private void ShowError(Exception ex)
    {
        _statusBar.Report($"Error: {ex.Message}");
        ThemedMessageBox.Show(
            this,
            ex.Message,
            "GTS editor",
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
            _assetPackages.Dispose();
            _dock.Dispose();
            _theme.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        _undoRedo?.TryShortcut(this, keyData) == true || base.ProcessCmdKey(ref msg, keyData);
}
