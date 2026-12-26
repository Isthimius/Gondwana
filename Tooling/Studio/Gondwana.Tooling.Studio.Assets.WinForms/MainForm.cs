using System.ComponentModel;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;
using Gondwana.Tooling.Studio.Shared.WinForms.Session;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using WeifenLuo.WinFormsUI.Docking;
using static Gondwana.Tooling.Studio.Shared.WinForms.StandaloneCommands;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

/// <summary>Standalone asset-package editor shell managing document tabs, the workspace browser, and session persistence.</summary>
public sealed partial class MainForm : Form
{
    private readonly UndoRedoMenu _undoRedo;
    private readonly ThemeBase _theme = ToolingAppearance.CreateDocumentHostTheme();
    private readonly DockPanel _dock;
    private readonly ApplicationStatusBar _statusBar;
    private readonly DockLayoutPersistence _layout;
    private readonly WorkspaceSessionController _session = new();
    private readonly StandaloneWorkspace<AssetEditorDocument> _tabs;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<string> ReportSessionError { get; set; }

    private readonly PersistentDockContent _workspace = new("shell.workspace")
    {
        Text = "Asset files",
        HideOnClose = true
    };

    private readonly AssetWorkspaceControl _workspaceControl;
    private readonly List<AssetEditorDocument> _documents = [];

    private AssetEditorDocument? ActiveEditor =>
        _dock.ActiveDocument as AssetEditorDocument;

    private bool IsDocumentOpen(string path) =>
        _documents.Any(document =>
            string.Equals(
                document.FilePath,
                path,
                StringComparison.OrdinalIgnoreCase));

    /// <summary>Creates the standalone assets editor shell with its workspace browser, document docking, and session restoration.</summary>
    public MainForm()
    {
        Icon = Gondwana.Tooling.Studio.Shared.WinForms.ToolingBranding.CreateIcon();
        ReportSessionError = message => WorkspaceSessionController.ShowPersistenceError(this, message);
        Text = "Gondwana Assets — GAF editor";
        Size = new Size(1450, 900);
        MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterScreen;

        _workspaceControl = new AssetWorkspaceControl(
            Environment.CurrentDirectory);

        _workspaceControl.OpenAssetFileRequested += OpenDocument;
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

        var file = new ToolStripMenuItem("&File");

        var create = Add(
            file,
            "&New",
            Keys.Control | Keys.N,
            CreateNewAssetsFile);
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetNewDocumentMenuGlyph(create);

        var openDocumentItem = Add(
            file,
            "&Open…",
            Keys.Control | Keys.O,
            OpenFiles);
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(openDocumentItem, "open");

        var openDirectoryItem = Add(
            file,
            "Open working &directory…",
            Keys.Control | Keys.Shift | Keys.O,
            () => _workspaceControl.ChooseDirectory(this));
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(openDirectoryItem, "folder");

        file.DropDownItems.Add(new ToolStripSeparator());

        var saveDocumentItem = Add(
            file,
            "&Save",
            Keys.Control | Keys.S,
            () => ActiveEditor?.Save());
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(saveDocumentItem, "save");

        var saveAsDocumentItem = Add(
            file,
            "Save &As…",
            Keys.Control | Keys.Shift | Keys.S,
            () => ActiveEditor?.SaveAs());
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(saveAsDocumentItem, "save-as");

        Add(
            file,
            "&Close",
            Keys.Control | Keys.W,
            () => ActiveEditor?.Close());

        file.DropDownItems.Add(new ToolStripSeparator());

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
            "Asset files",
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

        foreach (var paneName in AssetEditorDocument.PaneNames)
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
            "Show all asset panes",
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
        _undoRedo = new(() => ActiveEditor?.Editor.History, () => ActiveEditor?.Editor.Enabled == true);
        _dock.ActiveDocumentChanged += (_, _) => _undoRedo.Refresh();
        menu.Items.AddRange([file, _undoRedo.Menu, view]);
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
            _tabs.Restore("gaf", path => _workspaceControl.SetWorkingDirectory(path), OpenDocument, message => ReportSessionError(message));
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
            Title = "Open Asset File",
            Filter = AssetWorkspaceControl.AssetFileFilter,
            Multiselect = true,
            InitialDirectory = _workspaceControl.WorkingDirectory
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        foreach (var path in dialog.FileNames)
            OpenDocument(path);
    }

    private void OpenDocument(string path)
    {
        path = Path.GetFullPath(path);

        if (_session.IsRestoring && !File.Exists(path))
            throw new FileNotFoundException("Asset file was removed.", path);

        try
        {
            var opened = _tabs.Open(path, OpenArchive);

            // The previous archive can still own focus through its inner dock panel.
            // Route the shell's commands to the opened document after its panes are attached.
            if (!_session.IsRestoring && ActiveEditor != opened)
            {
                opened.Activate();
                opened.Editor.Focus();
            }
        }
        catch (OperationCanceledException) when (!_session.IsRestoring)
        {
        }
        catch (Exception ex) when (!_session.IsRestoring)
        {
            ShowError("Failed to open asset file.", ex);
        }
    }

    private AssetEditorDocument OpenArchive(string path)
    {
        AssetsFile? assetsFile = null;
        var version = DocumentSourceVersion.Read(new(AssetTypes.Misc, path));

        try
        {
            try
            {
                assetsFile = AssetsFile.LoadOrCreate(path);
                _ = assetsFile.GetAllEntries().ToList();
            }
            catch
            {
                assetsFile?.Dispose();
                assetsFile = null;

                var password = InputDialog.Show(
                    this,
                    "Password",
                    "Enter password for this asset file:",
                    password: true);

                if (password is null)
                    throw new OperationCanceledException("Password entry cancelled.");

                assetsFile = AssetsFile.LoadOrCreate(
                    path,
                    password,
                    encrypt: true);

                _ = assetsFile.GetAllEntries().ToList();
            }

            DocumentSourceSave.Verify(new(AssetTypes.Misc, path), version);
            var tab = ShowDocument(assetsFile, version);
            assetsFile = null;
            return tab;
        }
        finally
        {
            assetsFile?.Dispose();
        }
    }

    private void CreateNewAssetsFile()
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Create Asset File",
            Filter = AssetWorkspaceControl.AssetFileFilter,
            DefaultExt = "gaf",
            InitialDirectory = _workspaceControl.WorkingDirectory
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        var path = Path.GetFullPath(dialog.FileName);

        var existing = _tabs.Find(path);

        if (existing is not null)
        {
            existing.Activate();
            return;
        }

        var encrypt = ThemedMessageBox.Show(
            this,
            "Enable password protection for this asset file?",
            "Encryption",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question) == DialogResult.Yes;

        string? password = null;

        if (encrypt)
        {
            password = InputDialog.Show(
                this,
                "Password",
                "Enter password for the new asset file:");

            if (string.IsNullOrWhiteSpace(password))
            {
                ThemedMessageBox.Show(
                    this,
                    "A password is required when encryption is enabled.",
                    "Password Required",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);

                return;
            }
        }

        AssetsFile? assetsFile = null;

        try
        {
            assetsFile = AssetsFile.LoadOrCreate(
                path,
                password,
                encrypt);

            assetsFile.Save();
            ShowDocument(assetsFile);
            assetsFile = null;

            _workspaceControl.SetWorkingDirectory(
                Path.GetDirectoryName(path) ??
                _workspaceControl.WorkingDirectory);
        }
        catch (Exception ex)
        {
            ShowError("Failed to create asset file.", ex);
        }
        finally
        {
            assetsFile?.Dispose();
        }
    }

    private AssetEditorDocument ShowDocument(
        AssetsFile assetsFile,
        DocumentSourceVersion? acceptedSource = null)
    {
        var editor = new AssetEditorDocument(
            assetsFile,
            _workspaceControl.RefreshDirectory,
            IsDocumentOpen,
            acceptedSource);

        editor.Editor.RelocationScope = () => _workspaceControl.WorkingDirectory;

        void ValidateContentOperation()
        {
            if (_documents.Any(document => document != editor))
                throw new InvalidOperationException(
                    "Save and close other open archives before moving or deleting content.");
        }

        editor.Editor.ValidateRelocation = _ => ValidateContentOperation();
        editor.Editor.ValidateDeletion = _ => ValidateContentOperation();

        return _tabs.Show(editor, _statusBar.RefreshStatus, MonitorDocument);
    }

    /// <inheritdoc/>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        _undoRedo?.TryShortcut(this, keyData) == true || base.ProcessCmdKey(ref msg, keyData);

    private void ShowError(
        string message,
        Exception ex)
    {
        _statusBar.Report($"Error: {message}");
        ThemedMessageBox.Show(
            this,
            message + Environment.NewLine + Environment.NewLine + ex.Message,
            "AssetFiles Editor",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _sources.Dispose();
            _undoRedo.Dispose();
            _layout.Dispose();

            foreach (var document in _documents.ToArray())
                document.Dispose();

            _workspace.Dispose();
        }

        base.Dispose(disposing);

        if (disposing)
            _theme.Dispose();
    }
}
