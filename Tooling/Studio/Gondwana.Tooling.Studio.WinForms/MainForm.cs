using System.ComponentModel;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;
using Gondwana.Tooling.Studio.Shared.WinForms.Session;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Gondwana.Tooling.Studio.ViewModels;
using Gondwana.Tooling.Studio.WinForms.Documents;
using Gondwana.Tooling.Studio.WinForms.Extensibility;
using Gondwana.Tooling.Studio.WinForms.Panels;
using Gondwana.Tooling.Studio.WinForms.Services;
using Gondwana.Tooling.Tilesheets.Sources;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.WinForms;

/// <summary>Studio owns outer documents and tools; authoring controls own their inner workspaces.</summary>
public sealed partial class MainForm : Form, Core.Extensibility.IStudioPluginHostServices
{
    private UndoRedoMenu _undoRedo = null!;

    // Packed saves disable the document while serialized bytes await archive readers.
    // Host commands must honor the same editing boundary as the disabled editor.
    private Editing.EditHistory? ActiveHistory => ActiveDocument is { Enabled: true } active
        ? active.Document.History
        : null;

    /// <inheritdoc/>
    string Core.Extensibility.IStudioPluginHostServices.CurrentWorkingDirectory => Browser.WorkingDirectory;

    /// <inheritdoc/>
    void Core.Extensibility.IStudioPluginHostServices.Log(string message) => _output.Log(message);

    /// <inheritdoc/>
    void Core.Extensibility.IStudioPluginHostServices.RefreshWorkingDirectory()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Browser.RefreshDirectory();
    }

    /// <inheritdoc/>
    void Core.Extensibility.IStudioPluginHostServices.OpenDocument(string path)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        OpenDocument(path);
    }

    private readonly OutputViewModel _output = new();
    private readonly ApplicationStatusBar _statusBar;
    private readonly ToolStripStatusLabel _workingDirectoryStatus = new()
    {
        Name = "WorkingDirectoryStatus",
        AccessibleName = "Working directory",
        Spring = true,
        TextAlign = ContentAlignment.MiddleRight
    };
    private readonly CommandConsolePanel _commandConsole;

    internal static readonly (string Format, string Label)[] NewFileFormats = StudioEditorRegistry.BuiltInMenu;
    private readonly StudioEditorRegistry _editors = new();

    private readonly StudioPluginHost _plugins;
    private readonly Core.Extensibility.PluginPreferences _pluginPreferences;
    private readonly DockContent _pluginManagerTool;
    internal PluginManagerPanel PluginManager { get; }
    internal StudioPluginHost PluginHost => _plugins;
    private readonly ThemeBase _theme = ToolingAppearance.CreateDocumentHostTheme();
    private readonly AssetPackageCatalog _packages = new();
    private readonly DocumentOpening<AssetLocation> _opening = new(DocumentLocationComparer.Instance);
    private readonly StudioDocumentIndex _paths = new();
    private readonly List<StudioDockDocument> _documents = [];
    private readonly List<DockContent> _tools = [];
    private readonly List<(IStudioPlugin Owner, ToolStripMenuItem Item)> _pluginItems = [];
    private readonly Dictionary<DockContent, IStudioPlugin> _pluginTools = [];
    private readonly ToolStripMenuItem _newFile = new("&New");
    private readonly ToolStripMenuItem _view = new("&View");
    private readonly DockLayoutPersistence _layout;
    private readonly WorkspaceSessionController _session = new();

    private bool _disposed;
    private bool _shutdownPending;
    private bool _shutdownApproved;

    internal DockPanel Workspace { get; }
    internal DirectoryPanel Browser { get; }
    internal IReadOnlyList<StudioDockDocument> Documents => _documents;
    internal StudioDockDocument? ActiveDocument => Workspace.ActiveDocument as StudioDockDocument;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<StudioDocument, DialogResult> AskSave { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<StudioDocument, string?> SavePath { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, string?> NewArchivePath { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<(bool Encrypt, string? Password)> NewArchiveProtection { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<IReadOnlyList<string>, bool> AllowInvalidSave { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<Exception> ReportError { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, string?> AssetPassword { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal ResourceAddress? StartupSource { get; set; }

    /// <summary>Creates the Studio workspace, discovers plugins, and selects the saved or fallback working directory.</summary>
    /// <remarks>Registers workspace restoration for the Shown event and starts layout persistence. Construct on the UI thread.</remarks>
    public MainForm() : this(loadPlugins: true) { }

    internal MainForm(
        bool loadPlugins,
        string? pluginDirectory = null,
        Core.Extensibility.PluginPackageOperations? packageOperations = null)
    {
        Icon = ToolingBranding.CreateIcon();
        Text = "Gondwana Studio";
        Size = new Size(1450, 950);
        MinimumSize = new Size(900, 650);

        StartPosition = FormStartPosition.CenterScreen;
        BackColor = ToolingAppearance.Palette.Surface;
        ForeColor = ToolingAppearance.Palette.Foreground;

        Workspace = new DockPanel
        {
            Dock = DockStyle.Fill,
            Theme = _theme,
            DocumentStyle = DocumentStyle.DockingWindow,
            ShowDocumentIcon = true,
            DockLeftPortion = 250,
            DockBottomPortion = 130
        };

        _statusBar = new ApplicationStatusBar(() => ActiveDocument?.Document.Editor) { ShowItemToolTips = true };
        _statusBar.Items.Add(_workingDirectoryStatus);
        Workspace.ActiveDocumentChanged += (_, _) => _statusBar.RefreshStatus();
        _layout = new DockLayoutPersistence(Workspace, "shell");
        _pluginPreferences = PluginPreferenceStore.Open(_output.Log);
        _plugins = new StudioPluginHost(_output.Log, _pluginPreferences.WasEnabledAtStartup);

        if (loadPlugins && pluginDirectory is null && packageOperations is null)
            packageOperations = PluginPackageStore.Open(message =>
            {
                if (IsDisposed)
                    return;

                if (IsHandleCreated && InvokeRequired)
                    BeginInvoke(() =>
                    {
                        if (!IsDisposed)
                            _output.Log(message);
                    });
                else
                    _output.Log(message);
            });

        packageOperations?.StartSession(); // Transactions finish before any plugin construction.
        PluginManager = new PluginManagerPanel(_plugins, _pluginPreferences, packageOperations);
        Browser = new DirectoryPanel(_output.Log) { ResolveFormat = _editors.Resolve };
        _startupRefreshDeferral = Browser.DeferRefreshes(discardPendingOnDispose: true);

        NavigationSizing.SynchronizeOnActivation(this);

        Browser.KnownArchivePassword = path => _archivePasswords.GetValueOrDefault(Path.GetFullPath(path));
        Browser.FileActivated += path => TryOpen(path);
        Browser.RenameFileRequested += RenameFile;
        Browser.UnpackRequested += async path => await UnpackAsync(path);
        Browser.AddToGafRequested += AddToGaf;

        Browser.PackedFileActivated += packed =>
            TryOpenPacked(new AssetLocation(packed.AssetType, packed.ArchivePath, packed.EntryName));

        Browser.ChooseDirectoryRequested += ChooseDirectory;
        Browser.NewFileRequested += async (format, directory) => await TryNew(format, directory);

        Workspace.ActiveDocumentChanged += (_, _) =>
        {
            SyncActiveDocumentSelection();
            RecordDocumentVisit();
            UpdateToolbarState();
        };

        AddTool(
            "shell.working-directory",
            "Working directory",
            Browser,
            DockState.DockLeft);

        AddTool(
            "shell.output",
            "Output",
            new OutputPanel(_output),
            DockState.DockBottom);

        _commandConsole = new CommandConsolePanel(() => _documents.Any(document => document.Document.Dirty()));
        _consoleTool = AddTool(
            "shell.command-console",
            "Command Console",
            _commandConsole,
            DockState.DockBottom);

        InitializeCommandConsole();
        InitializeDependencies();

        _pluginManagerTool = AddTool(
            "shell.plugin-manager",
            "Plugin Manager",
            PluginManager,
            DockState.DockRight,
            showByDefault: false);

        Workspace.ActiveDocumentChanged += DependencySelectionChanged;

        AskSave = document => ThemedMessageBox.Show(
            this,
            $"Save changes to {document.Caption}?",
            "Unsaved changes",
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question);

        SavePath = ChooseSavePath;
        NewArchivePath = ChooseNewArchivePath;
        PackAllDestination = ChoosePackAllDestination;
        ReviewPackAll = dialog => dialog.ShowDialog(_packageProgress);
        ReviewUnpack = dialog => dialog.ShowDialog(_packageProgress);
        ConfirmPackAllRecovery = (message, _) => ThemedMessageBox.Show(
            this, message + "\n\nReopen the saved GAF now?", "Pack All",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
        NewArchiveProtection = ChooseNewArchiveProtection;

        AllowInvalidSave = _ => ThemedMessageBox.Show(
            this,
            "This definition has validation errors. See its Validation pane. Save it anyway?",
            "Validation failed",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) == DialogResult.Yes;

        ReportError = ex =>
        {
            _output.Log($"Error: {ex.Message}");
            _statusBar.Report($"Error: {ex.Message}", MessageSeverity.Error);

            ThemedMessageBox.Show(
                this,
                ex.Message,
                "Gondwana Studio",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        };

        AssetPassword = path => InputDialog.Show(
            $"Password for {Path.GetFileName(path)}:",
            "Asset password",
            owner: (IWin32Window?)_refreshProgressDialog ?? _packageProgress ?? (IWin32Window)this,
            password: true);

        _packages.PasswordProvider = path =>
        {
            path = Path.GetFullPath(path);

            if (_session.IsRestoring && _failedRestoreArchives.Contains(path))
                return null;

            // Revalidate cached credentials after package invalidation. PasswordAccepted
            // restores them on success; a changed password must remain retryable.
            string? password;

            if (_archivePasswords.Remove(path, out var known))
                password = known;
            // Keep unverified answers out of the session cache so Reload can retry.
            else
                password = AssetPassword(path);

            if (_session.IsRestoring)
                _failedRestoreArchives.Add(path);

            return password;
        };

        _packages.PackageAccessed += path =>
            (_loadingDependencies ?? ActiveDocument?.Document.DependencyArchives)?.Add(path);

        _packages.PasswordAccepted += (path, password) =>
        {
            _archivePasswords[path] = password;

            if (_session.IsRestoring)
                _failedRestoreArchives.Remove(path);
        };

        bool discover = loadPlugins && (packageOperations is null || packageOperations.CanDiscover);

        if (discover)
        {
            if (packageOperations is not null)
                _plugins.DiscoverAndLoad(packageOperations.PluginRoot);
            else if (pluginDirectory is null)
                _plugins.DiscoverAndLoad();
            else
                _plugins.DiscoverAndLoad(pluginDirectory);
        }

        MainMenuStrip = BuildMenu();
        StudioToolbar = BuildToolbar();
        Controls.Add(Workspace);
        Controls.Add(_statusBar);
        Controls.Add(StudioToolbar);
        Controls.Add(MainMenuStrip);

        _view.DropDownOpening += (_, _) => RebuildViewMenu();

        if (discover)
        {
            _plugins.AttachHostServices(this);
            _plugins.RegisterEditors(_editors);
            Browser.SetPluginCategories(_editors.DirectoryCategories);
            _plugins.DiscoveryChanged += PluginStatusChanged;
            AttachPlugins();
        }

        PopulateNewDocumentMenus();
        _layout.Start();
        SetWorkingDirectory(_session.InitialWorkingDirectory());
        Shown += (_, _) => StartWorkspaceLoading();
        ToolingAppearance.Apply(this);

        // Restore the ToolStrip's native hover tooltips after appearance is applied.
        StudioToolbar.ShowItemToolTips = true;
    }

    private MenuStrip BuildMenu()
    {
        var menu = new MenuStrip();

        Disposed += (_, _) => _undoRedo?.Dispose();
        _undoRedo = new(() => ActiveHistory, CommitActiveHistoryEdits, () => ActiveDocument?.Document.Editor as IPendingEditUndo);

        Workspace.ActiveDocumentChanged += (_, _) =>
        {
            CancelInactiveSpritePlacements();
            _undoRedo.Refresh();
        };

        var file = new ToolStripMenuItem("&File");
        ToolbarGlyphs.SetNewDocumentMenuGlyph(_newFile);
        file.DropDownItems.Add(_newFile);

        var openDocumentItem = Add(
            file,
            "&Open…",
            Keys.Control | Keys.O,
            OpenFiles);
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(openDocumentItem, "open");

        var openDirectoryItem = Add(
            file,
            "Open working &directory…",
            Keys.None,
            ChooseDirectory);
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(openDirectoryItem, "folder");

        Add(
            file,
            "Move / rename content…",
            Keys.None,
            MoveContent);

        Add(
            file,
            "Delete content…",
            Keys.None,
            DeleteContent);

        file.DropDownItems.Add(new ToolStripSeparator());

        var saveDocumentItem = Add(
            file,
            "&Save",
            Keys.Control | Keys.S,
            async () => await SaveActiveDocument());
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(saveDocumentItem, "save");

        _saveAllMenuItem = Add(
            file,
            "Save A&ll",
            Keys.Control | Keys.Alt | Keys.S,
            async () => await SaveAllDocuments());
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(_saveAllMenuItem, "save-all");

        var saveAsDocumentItem = Add(
            file,
            "Save &As…",
            Keys.Control | Keys.Shift | Keys.S,
            async () => await SaveActiveDocument(saveAs: true));
        Gondwana.Tooling.Studio.Shared.WinForms.Dpi.ToolbarGlyphs.SetFileOperationGlyph(saveAsDocumentItem, "save-as");

        file.DropDownItems.Add(new ToolStripSeparator());

        Add(file, "Pack All", Keys.None, async () => await PackAllAsync());
        Add(file, "Unpack All", Keys.None, async () => await UnpackAsync());
        file.DropDownItems.Add(new ToolStripSeparator());

        Add(
            file,
            "Reload document from disk",
            Keys.None,
            () =>
            {
                if (ActiveDocument is { } doc)
                    ReloadDocument(doc);
            });

        Add(
            file,
            "Reload dependency previews",
            Keys.None,
            () =>
            {
                if (ActiveDocument is { } doc)
                    ReloadPreviews(doc);
            });

        Add(
            file,
            "Find References",
            Keys.None,
            () => ShowDependencies(dependents: true));

        Add(
            file,
            "Show Dependencies",
            Keys.None,
            () => ShowDependencies(dependents: false));

        Add(
            file,
            "Show Dependents",
            Keys.None,
            () => ShowDependencies(dependents: true));

        file.DropDownItems.Add(new ToolStripSeparator());

        Add(
            file,
            "&Close",
            Keys.Control | Keys.W,
            () => ActiveDocument?.Close());

        Add(
            file,
            "E&xit",
            Keys.Alt | Keys.F4,
            Close);

        _session.AddMenu(file);

        var plugins = new ToolStripMenuItem("&Plugins") { Name = "PluginsMenu" };

        Add(
            plugins,
            "Manage Plugins…",
            Keys.None,
            () =>
            {
                PluginManager.RefreshSnapshot();
                _pluginManagerTool.Show(Workspace);
                _pluginManagerTool.Activate();
            }).Name = "ManagePlugins";

        plugins.DropDownItems.Add(new ToolStripSeparator());
        menu.Items.AddRange([file, _view, _undoRedo.Menu, plugins, ToolingAbout.CreateHelpMenu(this)]);

        return menu;
    }

    internal void RestoreSession() => RestoreSession(null, CancellationToken.None);

    private void RestoreSession(WorkingDirectoryRefreshDialog? progress, CancellationToken token)
    {
        int opened = 0;
        // Restoration runs behind the progress window with this owner disabled.
        // Publish its final active pane together instead of relying on focus events.
        Workspace.SuspendLayout(true);

        try
        {
            _session.Restore(
                _editors.Formats,
                path =>
                {
                    if (!string.Equals(Browser.WorkingDirectory, path, StringComparison.OrdinalIgnoreCase))
                    {
                        if (_loadingWorkspace)
                            ApplyWorkingDirectory(path, populateBrowser: false);
                        else
                            SetWorkingDirectory(path);
                    }
                },
                document =>
                {
                    opened++;
                    string name = document.EntryName ?? Path.GetFileName(document.Path);
                    progress?.ReportImmediately(new($"Restoring document {opened}: {name}"));
                    OpenDocument(SessionLocation(document));
                },
                path => _documents.FirstOrDefault(document => string.Equals(
                    document.Document.Path(),
                    path,
                    StringComparison.OrdinalIgnoreCase))?.Activate(),
                _output.Log,
                _output.Log,
                document => _paths.GetValueOrDefault(SessionLocation(document))?.Activate(),
                cancellationToken: token);

            if (StartupSource is { } source)
            {
                token.ThrowIfCancellationRequested();
                StartupSource = null;
                progress?.ReportImmediately(new($"Opening source: {source.Location.AssetEntryName ?? Path.GetFileName(source.Location.Path)}"));
                OpenEditorSource(source);
            }
        }
        finally
        {
            if (!_disposed)
            {
                Workspace.ResumeLayout(performLayout: true, allWindows: true);

                foreach (string path in _failedRestoreArchives)
                    _packages.Invalidate(path);

                ResetDocumentNavigation();
            }

            _failedRestoreArchives.Clear();
        }
    }

    private static AssetLocation SessionLocation(WorkspaceSessionDocument document)
    {
        if (document.EntryName is null)
            return new AssetLocation(AssetTypes.Misc, document.Path);

        var type = (AssetTypes)(document.AssetType ?? throw new InvalidDataException("Missing packed asset type."));

        if (StudioDocument.FormatFor(type) != document.Format)
            throw new InvalidDataException("Packed document type does not match its editor.");

        return new AssetLocation(type, document.Path, document.EntryName);
    }

    private static WorkspaceSessionDocument? SessionIdentity(StudioDocument? document) =>
        document?.Location is { } location
            ? new(
                location.Path,
                document.Kind == "asset" ? "gaf" : document.Extension,
                location.AssetEntryName is null ? null : (int)location.AssetType,
                location.AssetEntryName)
            : null;

    private void SaveSession()
    {
        if (_preserveStartupSessionOnClose)
            return;

        _session.SaveDocuments(
            Browser.WorkingDirectory,
            WorkspaceSessionController.DocumentOrder(Workspace, _documents)
                .Select(document => SessionIdentity(document.Document)),
            SessionIdentity(ActiveDocument?.Document));
    }

    private void MoveContent()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Move / rename content (save and close documents first)",
            Filter = "All content|*.*",
            InitialDirectory = Browser.WorkingDirectory
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        var path = Path.GetFullPath(dialog.FileName);
        bool archive = AssetArchiveFormat.IsArchive(path);

        AssetMoveDialog.Show(
            this,
            new AssetLocation(AssetImportPlan.InferType(path), path),
            Browser.WorkingDirectory,
            CommitContentRelocation,
            wholeArchive: archive);
    }

    private void RenameFile(string path) =>
        AssetMoveDialog.ShowRenameFile(
            this,
            path,
            Browser.WorkingDirectory,
            CommitContentRelocation,
            _archivePasswords);

    internal void CommitContentRelocation(AssetRelocationPlan plan)
    {
        ValidateRelocation(plan, null);
        plan.Commit();
        InvalidateDependencies();
        _packages.Clear();
        Browser.RefreshDirectory();
        _output.Log("Success: Move committed within scope: " + plan.Scope);
    }

    private void DeleteContent()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Delete content (save changes and close affected documents first)",
            Filter = "All content|*.*",
            Multiselect = true,
            InitialDirectory = Browser.WorkingDirectory
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        var paths = dialog.FileNames.Select(Path.GetFullPath).ToArray();
        var archives = paths.Where(AssetArchiveFormat.IsArchive).ToArray();

        var targets = paths.Except(archives).Select(path => new AssetLocation(AssetImportPlan.InferType(path), path))
            .ToArray();

        AssetDeleteDialog.Show(
            this,
            targets,
            archives,
            Browser.WorkingDirectory,
            (plan, force) =>
            {
                ValidateDeletion(plan, null);
                plan.Commit(force);
                InvalidateDependencies();
                _packages.Clear();
                Browser.RefreshDirectory();
                _output.Log("Success: Deletion committed within scope: " + plan.Scope);
            },
            knownPasswords: null,
            validate: plan => ValidateDeletion(plan, null));
    }

    /// <summary>Protects open editor models before reference-aware deletion.</summary>
    /// <param name="plan">Reviewed deletion.</param>
    /// <param name="currentArchive">Optional clean archive allowed to refresh itself.</param>
    internal void ValidateDeletion(AssetDeletionPlan plan, string? currentArchive)
    {
        var targets = plan.Targets.ToHashSet(DocumentLocationComparer.Instance);
        var owners = plan.BlockingReferences.Select(reference => reference.Document)
            .ToHashSet(DocumentLocationComparer.Instance);
        var archives = plan.WholeArchives.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var affected = plan.AffectedFiles.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var blockers = new List<string>();
        using var versions = new DocumentSourceVersion.ReadBatch();

        bool Removed(AssetLocation location) => archives.Contains(location.Path) || targets.Contains(location);

        // A file watcher may not have delivered the edit yet. Packed tabs own one
        // entry, so a change to a different entry alone does not make them stale.
        bool MatchesSavedContent(StudioDocument model, AssetLocation location)
        {
            var current = versions.Read(location, model.ArchivePassword);
            return current.Status == DocumentSourceStatus.Available &&
                   current.ContentHash == model.AcceptedSource?.ContentHash;
        }

        foreach (var tab in _documents)
        {
            var model = tab.Document;
            var location = model.Location;

            if (tab.Saves.Busy)
                blockers.Add($"Wait for {model.Caption} to finish saving.");
            else if (location is null || model.Dirty())
                blockers.Add($"Save or close {model.Caption} so its references can be checked.");
            else if (Removed(location))
                blockers.Add($"Close {model.Caption} before deleting it.");
            else if (model.Kind == "asset" && string.Equals(location.Path, currentArchive, StringComparison.OrdinalIgnoreCase))
                continue; // The initiating GAF editor verifies its bytes and reloads after commit.
            else if (model.Kind == "plugin")
                blockers.Add($"Close {model.Caption} because the plugin lists preview inputs only.");
            else if (model.SourceProblem is not null || model.PreviewStale || !MatchesSavedContent(model, location))
                blockers.Add($"Reload or close {model.Caption} before deleting content.");
            else if (owners.Contains(location) ||
                     (location.AssetEntryName is null && affected.Contains(location.Path)) ||
                     (model.Kind == "asset" && owners.Any(owner => StringComparer.OrdinalIgnoreCase.Equals(owner.Path, location.Path))))
                blockers.Add($"Close {model.Caption} because this deletion affects it.");
            else
            {
                // A clean document can live outside the disk scan or have an indirect dependency.
                // Inspect the live inputs without accepting new baselines or touching the editor.
                var captured = CaptureSourceRegistrations(model, null);

                try
                {
                    var inventory = ReadSourceRegistrations(captured, CancellationToken.None).Inventory;

                    if (!inventory.Complete)
                        blockers.Add($"Close {model.Caption} because its references could not be verified.");
                    else if (inventory.Versions.Keys.Any(Removed))
                        blockers.Add($"Close {model.Caption} because it uses content selected for deletion.");
                }
                finally
                {
                    captured.Credentials.Clear();
                }
            }
        }

        if (blockers.Count != 0)
            throw new InvalidOperationException(string.Join(Environment.NewLine, blockers));
    }

    /// <summary>Protects authoritative editor state before a filesystem relocation.</summary>
    /// <param name="plan">Reviewed relocation.</param>
    /// <param name="currentArchive">Optional clean shared archive editor allowed to refresh itself.</param>
    internal void ValidateRelocation(AssetRelocationPlan plan, string? currentArchive) =>
        ValidateContentOperation(currentArchive);

    private void ValidateContentOperation(string? currentArchive)
    {
        foreach (var document in _documents)
            if (currentArchive is null || document.Document.Kind != "asset" || document.Saves.Busy || !string.Equals(
                    document.Document.Path(),
                    currentArchive,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    "Save and close other authoring documents before moving or deleting content. This prevents overwriting models or missing unsaved references.");
    }

    private static ToolStripMenuItem Add(
        ToolStripMenuItem menu,
        string label,
        Keys shortcut,
        Action action)
    {
        var item = new ToolStripMenuItem(label) { ShortcutKeys = shortcut };
        item.Click += (_, _) => action();
        ToolbarGlyphs.EditingCommand? artwork = label switch
        {
            "Find References" => ToolbarGlyphs.EditingCommand.Reference,
            "Show Dependencies" or "Show Dependents" => ToolbarGlyphs.EditingCommand.Dependencies,
            "Manage Plugins…" => ToolbarGlyphs.EditingCommand.Plugin,
            "Move / rename content…" => ToolbarGlyphs.EditingCommand.Move,
            "Reload dependency previews" => ToolbarGlyphs.EditingCommand.Reload,
            _ => null
        };

        if (artwork is { } command)
            ToolbarGlyphs.SetEditingGlyph(item, command);

        menu.DropDownItems.Add(item);
        return item;
    }

    internal void RebuildViewMenu()
    {
        while (_view.DropDownItems.Count > 0)
            _view.DropDownItems[0].Dispose();

        _view.DropDownItems.Add(ToolingAppearance.CreateThemeMenu(this));
        _view.DropDownItems.Add(NavigationSizing.CreateMenu(this));
        _view.DropDownItems.Add(new ToolStripSeparator());

        foreach (var tool in _tools)
        {
            var item = Add(_view, tool.Text, Keys.None, () =>
            {
                if (tool.Enabled)
                    tool.Show(Workspace);
            });
            item.Enabled = tool.Enabled;
            item.Checked = !tool.IsHidden;
        }

        Add(
            _view,
            "Reset application layout",
            Keys.None,
            () =>
            {
                _layout.Reset();
                _undoRedo.Refresh();
            });

        if (ActiveDocument is not { } active)
            return;

        _view.DropDownItems.Add(new ToolStripSeparator());

        foreach (var name in active.Document.PaneNames)
            Add(
                _view,
                active.Document.GetPaneTitle(name),
                Keys.None,
                () => active.Document.ShowPane(name)).Checked = active.Document.IsPaneVisible(name);

        Add(
            _view,
            $"Show all {active.Document.DisplayKind.Replace("&", "&&")} panes",
            Keys.None,
            active.Document.ShowAllPanes);

        Add(
            _view,
            "Reset active editor layout",
            Keys.None,
            active.Document.ResetLayout);
    }

    private void SyncActiveDocumentSelection() => Browser.SelectActiveDocument(
        ActiveDocument?.Document.Location,
        loadDirectories: !_startupPending && !_loadingWorkspace);

    internal void SetWorkingDirectory(string path)
    {
        if (_cliMutation)
            return;

        _workingDirectoryRefreshCancellation?.Cancel();
        ApplyWorkingDirectory(path, populateBrowser: !_startupPending);
    }

    private void ApplyWorkingDirectory(string path, bool populateBrowser)
    {
        InvalidateDependencies();
        path = Path.GetFullPath(path);

        if (_workingDirectory is not null)
            _plugins.NotifyProjectClosed();

        if (populateBrowser)
            Browser.SetDirectory(path);
        else
            Browser.PrepareDirectory(path);

        _commandConsole.SetWorkingDirectory(path);
        _workingDirectoryStatus.Text = $"Working directory: {path.Replace("&", "&&", StringComparison.Ordinal)}";
        _workingDirectoryStatus.ToolTipText = path;

        // Open documents resolve sources against their own locations. Their existing
        // subscriptions stay valid when only the browser root changes.
        SyncActiveDocumentSelection();
        _workingDirectory = path;
        _plugins.NotifyProjectOpened(path);
        _output.Log($"Info: Working directory: {path}");
    }

    private string? _workingDirectory;

    private void ChooseDirectory()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Choose working directory",
            UseDescriptionForTitle = true,
            SelectedPath = Browser.WorkingDirectory
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
            SetWorkingDirectory(dialog.SelectedPath);
    }

    private void OpenFiles()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = _editors.OpenFilter,
            Multiselect = true,
            InitialDirectory = Browser.WorkingDirectory
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
            foreach (var path in dialog.FileNames)
                TryOpen(path);
    }

    private void TryOpen(string path)
    {
        try
        {
            OpenDocument(path);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ReportError(ex);
        }
    }

    private void TryOpenPacked(AssetLocation location)
    {
        try
        {
            OpenDocument(location);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ReportError?.Invoke(ex);
        }
    }

    internal StudioDockDocument OpenDocument(string path, string? password = null) =>
        OpenDocument(new AssetLocation(AssetTypes.Misc, Path.GetFullPath(path)), password);

    internal StudioDockDocument OpenDocument(AssetLocation location, string? password = null)
    {
        if (_cliMutation)
            throw new InvalidOperationException("Wait for the CLI content operation to finish before opening a document.");

        return _opening.Open(location, _paths.GetValueOrDefault, target => ShowDocument(CreateModel(target, password)),
            tab => tab.Activate());
    }

    private string? ChooseNewArchivePath(string directory)
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "Asset files|*.gaf;*.zip",
            DefaultExt = "gaf",
            InitialDirectory = directory
        };

        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
    }

    private (bool Encrypt, string? Password) ChooseNewArchiveProtection()
    {
        IWin32Window owner = (IWin32Window?)_packageProgress ?? this;
        bool encrypt = ThemedMessageBox.Show(
            owner,
            "Enable password protection?",
            "New asset file",
            MessageBoxButtons.YesNo) == DialogResult.Yes;

        string? password = encrypt
            ? InputDialog.Show(
                "Password:",
                "New asset file",
                owner: owner,
                password: true)
            : null;

        return (encrypt, password);
    }

    private async Task TryNew(string format, string? directory = null)
    {
        try
        {
            if (format != "gaf")
            {
                NewDocument(format, directory: directory);
                return;
            }

            var path = NewArchivePath(directory ?? Browser.WorkingDirectory);

            if (string.IsNullOrEmpty(path))
                return;

            if (File.Exists(path))
            {
                TryOpen(path);
                return;
            }

            var (encrypt, password) = NewArchiveProtection();

            if (encrypt && string.IsNullOrWhiteSpace(password))
                return;

            var document = NewDocument(
                format,
                path,
                password,
                encrypt,
                directory: Path.GetDirectoryName(path));

            await SaveDocument(document);
        }
        catch (Exception ex)
        {
            ReportError(ex);
        }
    }

    internal StudioDockDocument NewDocument(
        string format,
        string? assetPath = null,
        string? password = null,
        bool encrypt = false,
        string? directory = null)
    {
        if (assetPath is not null && _paths.GetValueOrDefault(
                new AssetLocation(AssetTypes.Misc, Path.GetFullPath(assetPath))) is { } existing)
        {
            existing.Activate();
            return existing;
        }

        if (_cliMutation)
            throw new InvalidOperationException("Wait for the CLI content operation to finish before creating a document.");

        var model = _editors.Create(
            format,
            directory ?? Browser.WorkingDirectory,
            assetPath,
            _packages,
            password,
            encrypt);

        model.SaveDirectoryHint = directory;

        return ShowDocument(model);
    }

    private StudioDockDocument ShowDocument(StudioDocument model, StudioDockDocument? replacing = null)
    {
        var document = new StudioDockDocument(model, ConfirmClose, _output.Log, tab =>
            new(() => tab.IsDisposed || _cliMutation, model.Dirty, model.CommitEdits, () => AskSave(model),
                () => SaveDocument(tab), model.History, model.DraftRevision, () => model.UncommittedRevision,
                () => tab.Saves.Pending));

        try
        {
            if (model.Editor is Gondwana.Tooling.Studio.Scenes.WinForms.SceneEditorControl sceneEditor)
            {
                sceneEditor.SaveRequestedAsync = () => SaveDocument(document);
                sceneEditor.SetSpriteOwners(GetSpriteOwners);
            }

            if (model.Editor is ISourceNavigationEditor sourceEditor)
                sourceEditor.OpenSourceRequested += OpenEditorSource;

            _documents.Add(document);
            model.Changed += ToolbarDocumentChanged;
            model.Changed += DependencySelectionChanged;
            model.Changed += SourcesChanged;

            if (model.Kind == "sprite")
                model.Changed += SpriteDocumentChanged;

            var referencesMenu = new ContextMenuStrip();

            foreach (var title in new[] { "Find References", "Show Dependencies", "Show Dependents" })
            {
                var item = referencesMenu.Items.Add(
                    title,
                    null,
                    (_, _) => ShowDependencies(
                        model.Location is { } endpoint ? new ResourceAddress(endpoint, model.SelectedMember) : null,
                        dependents: title != "Show Dependencies"));

                ToolbarGlyphs.SetEditingGlyph(item, title == "Find References"
                    ? ToolbarGlyphs.EditingCommand.Reference
                    : ToolbarGlyphs.EditingCommand.Dependencies);
            }

            var cliMenu = new ToolStripMenuItem("CLI");
            foreach (string action in new[] { "Inspect", "Validate", "References", "Diagnostics", "Project diagnostics", "Delete preview" })
            {
                cliMenu.DropDownItems.Add(action, null, (_, _) =>
                {
                    if (model.Location is { } location)
                        ShowResourceCommand(new AssetLocation(
                            location.AssetEntryName is null ? AssetImportPlan.InferType(location.Path) : location.AssetType,
                            location.Path, location.AssetEntryName), action);
                });
            }

            referencesMenu.Items.Add(cliMenu);
            referencesMenu.Opening += (_, _) =>
            {
                cliMenu.Enabled = !_cliMutation && model.Location is not null;
                bool canInspect = model.Location is { } location &&
                    ConsoleResourceCommands.SupportsInspection(new(
                        location.AssetEntryName is null ? AssetImportPlan.InferType(location.Path) : location.AssetType,
                        location.Path, location.AssetEntryName));
                cliMenu.DropDownItems[0].Visible = canInspect;
                cliMenu.DropDownItems[1].Visible = canInspect;
                cliMenu.DropDownItems[3].Visible = model.Location is { } target &&
                    ConsoleResourceCommands.SupportsDiagnostics(new(
                        target.AssetEntryName is null ? AssetImportPlan.InferType(target.Path) : target.AssetType,
                        target.Path, target.AssetEntryName));
            };
            referencesMenu.Items.Add(new ToolStripSeparator());
            referencesMenu.Items.Add("Reload from Disk", null, (_, _) => ReloadDocument(document));
            referencesMenu.Items.Add("Keep My Edits", null, (_, _) => document.UpdateCaption());
            referencesMenu.Items.Add("Save As...", null, async (_, _) => await SaveDocument(document, saveAs: true));

            referencesMenu.Items.Add(
                "Resolve external conflict...",
                null,
                async (_, _) => await ResolveSourceConflict(document));

            referencesMenu.Items.Add("Reload dependency previews", null, (_, _) => ReloadPreviews(document));
            document.TabPageContextMenuStrip = referencesMenu;

            _paths.Register(document);

            if (model.Editor is AssetEditorControl assets)
            {
                assets.SaveRequested = async saveAs => await SaveDocument(document, saveAs);
                assets.OpenDefinitionRequested = TryOpenPacked;

                assets.IsDocumentOpen = _paths.ContainsPath;

                assets.RelocationScope = () => Browser.WorkingDirectory;
                assets.ValidateRelocation = plan => ValidateRelocation(plan, assets.FilePath);
                assets.ValidateDeletion = plan => ValidateDeletion(plan, assets.FilePath);

                assets.WorkspaceChanged = () =>
                {
                    InvalidateDependencies();
                    RefreshSourceRegistrations(document);
                    _packages.Clear();
                    Browser.RefreshDirectory();
                };
            }

            document.Disposed += (_, _) =>
            {
                model.Changed -= ToolbarDocumentChanged;
                model.Changed -= DependencySelectionChanged;
                model.Changed -= SourcesChanged;
                model.Changed -= SpriteDocumentChanged;

                if (model.Editor is ISourceNavigationEditor source)
                    source.OpenSourceRequested -= OpenEditorSource;

                referencesMenu.Dispose();
                _documents.Remove(document);
                ReleaseNavigationDocument(document);

                if (model.Kind == "sprite")
                    SpriteRegistryChanged();

                _paths.Remove(document);

                UpdateToolbarState();
            };

            if (replacing is not null)
                ReplaceNavigationDocument(replacing, document);

            if (replacing?.Pane is { } pane)
                document.Show(pane, replacing);
            else
                document.Show(Workspace, DockState.Document);

            RefreshSourceRegistrations(document);

            if (model.Kind == "sprite")
                SpriteRegistryChanged();

            document.Activate();
            SyncActiveDocumentSelection();
            UpdateToolbarState();

            if (model.Kind == "asset")
                Browser.RefreshDirectory(); // authenticated archives can now be browsed without another prompt

            _output.Log($"Info: Opened {model.Path() ?? document.Text}");
            _statusBar.Report($"Opened: {model.Caption}", MessageSeverity.Info);

            return document;
        }
        catch
        {
            _documents.Remove(document);

            _paths.Remove(document);

            document.Dispose();
            throw;
        }
    }

    private async Task SaveActiveDocument(bool saveAs = false)
    {
        if (ActiveDocument is { } document)
            await SaveDocument(document, saveAs);
    }

    internal Task<bool> SaveDocument(StudioDockDocument document, bool saveAs = false, string? destination = null, bool onlyIfDirty = false)
    {
        if (_cliMutation || _workingDirectoryRefreshCancellation is not null)
            return Task.FromResult(false);

        return document.Saves.Run(() => SaveAndRefresh(document, saveAs, destination, onlyIfDirty));
    }

    private async Task<bool> SaveAndRefresh(StudioDockDocument document, bool saveAs, string? path, bool onlyIfDirty)
    {
        try
        {
            var model = document.Document;

            void Adopt(AssetLocation target)
            {
                _paths.Adopt(document, target);

                if (model.ArchiveHash is not null)
                    _archivePasswords[target.Path] = model.ArchivePassword;
            }

            void CheckOwner(AssetLocation target)
            {
                if (_opening.IsOpening(target) && !DocumentLocationComparer.Instance.Equals(model.Location, target))
                    throw new InvalidOperationException("Wait for this document to finish opening before saving to it.");

                _paths.CheckDestination(document, target);
            }

            var request = document.Saves.Prepare(saveAs, path, onlyIfDirty, SavePath, AllowInvalidSave,
                CheckOwner, Adopt, (error, pane) =>
                {
                    document.Activate();

                    if (pane is not null)
                        model.ShowPane(pane);

                    ReportError(error);
                }, out bool alreadySaved);

            if (request is null)
                return alreadySaved;

            StudioDocument[] OpenDocuments() => _documents.Select(tab => tab.Document).ToArray();
            StudioSaveResult result;

            _paths.Reserve(document, request.Target);

            try
            {
                if (request.Archive is not null)
                {
                    InvalidateDependencies();
                    document.Enabled = false;
                    _undoRedo.Refresh();
                }

                result = await document.Saves.PersistAsync(request, Browser, OpenDocuments, RunSaveUiAsync, BeforeArchiveInstall);
            }
            finally
            {
                await RunSaveUiAsync(() =>
                {
                    _paths.Release(document, request.Target);

                    if (request.Archive is not null)
                    {
                        if (!document.IsDisposed)
                        {
                            document.Enabled = true;
                            document.UpdateCaption();
                        }

                        if (!IsDisposed && !_disposed)
                        {
                            _undoRedo.Refresh();
                            _packages.ObserveWrite(request.Destination);
                            Browser.RefreshDirectory();
                        }
                    }
                });
            }

            var background = new List<StudioDockDocument>();
            await RunSaveUiAsync(() =>
            {
                UpdateNavigationLocation(document);

                if (request.Archive is null)
                {
                    _packages.Invalidate(request.Destination);
                    Browser.RefreshDirectory();
                }

                foreach (var tab in _documents.Where(tab => result.Refresh.Contains(tab.Document)).ToArray())
                {
                    tab.UpdateCaption();

                    if (request.Archive is not null || tab.Document.DependencyArchives.Count > 0)
                        background.Add(tab);
                    else
                        RefreshSourceRegistrations(tab);
                }

                SyncActiveDocumentSelection();

                if (model.Kind == "sprite")
                    SpriteRegistryChanged();

                InvalidateDependencies();

                if (_followDependencySelection)
                    _dependencyTarget = ActiveAddress();
            });

            // Registration reads take the same gate as archive writes. Start them only after releasing it.
            foreach (var tab in background)
                await RefreshSourceRegistrationsAsync(tab, CancellationToken.None);

            result.VerifyCompletion();

            await RunSaveUiAsync(() =>
            {
                _output.Log($"Success: Saved {model.Tooltip}");
                _statusBar.Report($"Saved: {model.Caption}", MessageSeverity.Success);
            });

            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (InvalidDataException ex)
        {
            await RunSaveUiAsync(() =>
            {
                var model = document.Document;
                document.Activate();

                if (model.Kind != "asset")
                    model.ShowPane("Validation");

                ReportError(SaveValidationError.Document(model.Caption, ex, archive: model.Kind == "asset"));
            });

            return false;
        }
        catch (IOException ex)
        {
            await HandleSourceSaveFailureAsync(document, ex);
            return false;
        }
        catch (Exception ex)
        {
            await RunSaveUiAsync(() => ReportError(ex));

            return false;
        }
        finally
        {
            await RunSaveUiAsync(() =>
            {
                if (!IsDisposed && !_disposed)
                    UpdateToolbarState();
            });
        }
    }

    // Archive I/O can suspend a save even when the calling STA has no ambient
    // WinForms synchronization context. All subsequent model/control access must
    // run on the form's owning thread.
    private Task RunSaveUiAsync(Action action)
    {
        if (InvokeRequired)
            return InvokeAsync(action);

        action();
        return Task.CompletedTask;
    }

    private string? ChooseSavePath(StudioDocument model)
    {
        using var dialog = new SaveFileDialog
        {
            Filter = model.Kind switch
            {
                "asset" => "Asset files|*.gaf;*.zip",
                "animation" => ToolingBranding.GaniFileFilter,
                _ => $"Gondwana {model.DisplayKind}|*.{model.Extension}"
            },
            DefaultExt = model.Extension,
            AddExtension = true,
            InitialDirectory = model.Location is { } location
                ? Path.GetDirectoryName(location.Path)
                : model.SaveDirectoryHint ?? Browser.WorkingDirectory,
            FileName = model.PackedLocation()?.AssetEntryName is { } entry ? Path.GetFileName(entry) :
                model.Path() is { } name ? Path.GetFileName(name) : $"Untitled.{model.Extension}"
        };

        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
    }

    private static bool IsCleanAfterCommit(StudioDockDocument tab)
    {
        return tab.CloseReview.IsCleanAfterCommit();
    }

    private async Task<bool> SavedAndClean(StudioDockDocument tab, Task<bool> saving)
    {
        if (!await saving)
            return false;

        // A successful write describes the captured bytes. A queued edit or draft may now be live.
        return InvokeRequired ? await InvokeAsync(() => IsCleanAfterCommit(tab)) : IsCleanAfterCommit(tab);
    }

    private Task<bool> ReviewOnUi(Func<bool> action) =>
        InvokeRequired ? InvokeAsync(action) : Task.FromResult(action());

    internal Task<bool> ConfirmClose(StudioDockDocument document) =>
        DocumentClose.ApproveAsync(() => [document.CloseReview], ReviewOnUi);

    private DocumentClose[] CloseReviews() => _documents.Select(tab => tab.CloseReview).ToArray();

    internal bool ShutdownStillApproved() =>
        DocumentClose.IsBatchStillApproved(CloseReviews) && _documents.All(tab => tab.CloseApproved);

    internal async Task<bool> ApproveShutdown()
    {
        if (_workingDirectoryRefreshCancellation is { } refresh)
        {
            refresh.Cancel();
            await WorkingDirectoryRefresh;

            return InvokeRequired
                ? await InvokeAsync<bool>(_ => new ValueTask<bool>(ApproveShutdown()), CancellationToken.None)
                : await ApproveShutdown();
        }

        await _commandConsole.StopAndWaitAsync();

        Task<bool> Review() => DocumentClose.ApproveAsync(
            CloseReviews,
            ReviewOnUi,
            () =>
            {
                foreach (var tab in _documents)
                    tab.CloseApproved = true;
            });

        return InvokeRequired
            ? await InvokeAsync<bool>(_ => new ValueTask<bool>(Review()), CancellationToken.None)
            : await Review();
    }

    /// <summary>Requests save or discard approval for open documents and records the session only after approval.</summary>
    /// <param name="e">Closing event cancelled if approval is denied or still pending.</param>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);

        if (e.Cancel)
            return;

        if (_packageProgress is not null)
        {
            e.Cancel = true;
            return;
        }

        if (_shutdownApproved)
        {
            // The second FormClosing can run after a queued edit or another handler's cancellation.
            e.Cancel = !ShutdownStillApproved();

            if (!e.Cancel)
                SaveSession();

            return;
        }

        if (_shutdownPending)
        {
            e.Cancel = true;
            return;
        }

        _preserveStartupSessionOnClose = _startupPending || _loadingWorkspace;
        var approval = ApproveShutdown();

        if (approval.IsCompleted)
        {
            e.Cancel = !approval.GetAwaiter().GetResult();

            if (!e.Cancel)
                SaveSession();
            else
                _preserveStartupSessionOnClose = false;

            return;
        }

        e.Cancel = true;
        _shutdownPending = true;
        Enabled = false;

        _ = FinishShutdownAsync(approval);
    }

    private async Task FinishShutdownAsync(Task<bool> approval)
    {
        try
        {
            if (await approval && !IsDisposed)
            {
                _shutdownApproved = true;
                Close();
            }
        }
        finally
        {
            _shutdownPending = false;

            if (!IsDisposed)
            {
                _shutdownApproved = false;

                foreach (var tab in _documents)
                    tab.CloseApproved = false;

                _preserveStartupSessionOnClose = false;
                Enabled = true;
            }
        }
    }

    private DockContent AddTool(
        string id,
        string title,
        Control control,
        DockState state,
        bool showByDefault = true)
    {
        var tool = new PersistentDockContent(id)
        {
            Text = title,
            HideOnClose = true
        };

        void Place()
        {
            tool.Show(Workspace, state);

            if (!showByDefault || _pluginTools.TryGetValue(tool, out var owner) && !_plugins.Plugins.Contains(owner, ReferenceEqualityComparer.Instance))
                tool.Hide();
        }

        try
        {
            control.Dock = DockStyle.Fill;
            ApplyTheme(control);
            tool.Controls.Add(control);

            // A contributed control can throw while being parented or shown. Only
            // a successfully hosted pane may participate in subsequent layout resets.
            Place();
            _layout.Register(tool, Place);
            _tools.Add(tool);
            return tool;
        }
        catch
        {
            tool.Dispose();
            throw;
        }
    }

    private void AttachPlugins()
    {
        var menu = (ToolStripMenuItem)MainMenuStrip!.Items["PluginsMenu"]!;

        foreach (var (owner, item) in _plugins.GetOwnedMenuItems())
        {
            try
            {
                menu.DropDownItems.Add(item);
                _pluginItems.Add((owner, item));
            }
            catch (Exception error)
            {
                _output.Log($"Error: [Plugin] Attaching menu item failed: {error}");
                ReleasePluginItem(item);
            }
        }

        foreach (var (owner, id, name, control) in _plugins.GetPersistentPluginPanels())
        {
            try
            {
                _pluginTools.Add(AddTool(id, name, control, DockState.DockRight), owner);
            }
            catch (Exception error)
            {
                _output.Log($"Error: [Plugin] Attaching panel '{id}' failed: {error}");

                if (!control.IsDisposed)
                    ReleaseContribution(control);
            }
        }

        // A plugin may have been disabled while a contribution was being parented.
        DisableInactiveContributions();
    }

    private void ReleasePluginItem(ToolStripMenuItem item)
    {
        try
        {
            item.Owner?.Items.Remove(item);
        }
        catch (Exception error)
        {
            _output.Log($"Error: [Plugin] Detaching menu item failed: {error}");
        }

        ReleaseContribution(item);
    }

    private void ReleaseContribution(IDisposable contribution)
    {
        try
        {
            contribution.Dispose();
        }
        catch (Exception error)
        {
            _output.Log($"Error: [Plugin] Disposing '{contribution.GetType().FullName}' failed: {error}");
        }
    }

    private void PluginStatusChanged(object? sender, EventArgs e)
    {
        // A lifecycle callback can disable a plugin after it contributed editors.
        // Keep existing tabs alive so that the user can still save their changes.
        if (_editors.RemoveDisabled())
        {
            Browser.SetPluginCategories(_editors.DirectoryCategories);
            PopulateNewDocumentMenus();
        }

        DisableInactiveContributions();
    }

    private void DisableInactiveContributions()
    {
        var enabled = _plugins.Plugins.ToHashSet(ReferenceEqualityComparer.Instance);

        // Each change can synchronously invoke a plugin's EnabledChanged or
        // VisibleChanged handler. A failing handler must not strand the other commands.
        foreach (var (owner, item) in _pluginItems.ToArray())
        {
            if (!enabled.Contains(owner))
                TryDisable(() => item.Enabled = false);
        }

        foreach (var (tool, owner) in _pluginTools.ToArray())
        {
            if (enabled.Contains(owner))
                continue;

            TryDisable(() => tool.Enabled = false);
            TryDisable(tool.Hide);
        }

        void TryDisable(Action change)
        {
            if (_disposed)
                return;

            try
            {
                change();
            }
            catch (Exception error)
            {
                _output.Log($"Error: [Plugin] Disabling contribution failed: {error}");
            }
        }
    }

    private void PopulateNewDocumentMenus()
    {
        foreach (var menu in new ToolStripDropDownItem[] { _newFile, _newToolbarButton })
        {
            while (menu.DropDownItems.Count > 0)
                menu.DropDownItems[0].Dispose();

            foreach (var (format, label) in _editors.Menu)
                menu.DropDownItems.Add(label, null, async (_, _) => await TryNew(format));
        }
    }

    private static void ApplyTheme(Control control) => ToolingAppearance.Apply(control);

    /// <summary>Closes plugin project state and disposes layout persistence, documents, tools, package resources, and the theme.</summary>
    /// <param name="disposing">Whether to release managed shell resources.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _plugins.DiscoveryChanged -= PluginStatusChanged;
            _workingDirectoryRefreshCancellation?.Cancel();
            _startupRefreshDeferral?.Dispose();
            _startupRefreshDeferral = null;

            if (_startupPending)
            {
                _startupPending = false;
                _startupCompletion.TrySetResult(false);
            }

            _refreshProgressDialog?.Dispose();
            _refreshProgressDialog = null;
            _sourceMonitor.Dispose();

            InvalidateDependencies();
            _layout.Dispose();

            if (_workingDirectory is not null)
                _plugins.NotifyProjectClosed();

            foreach (var document in _documents.ToArray())
            {
                try
                {
                    document.Dispose();
                }
                catch (Exception error) when (document.Document.Kind == "plugin")
                {
                    _output.Log($"Error: [Plugin] Disposing '.{document.Document.Extension}' tab failed: {error}");
                }
            }

            foreach (var (_, item) in _pluginItems)
                ReleasePluginItem(item);

            _pluginItems.Clear();

            foreach (var tool in _tools.AsEnumerable().Reverse())
            {
                if (tool is PersistentDockContent pane && pane.PersistenceId.StartsWith("plugin.", StringComparison.Ordinal))
                    ReleaseContribution(tool);
                else
                    tool.Dispose();
            }

            _tools.Clear();
            _pluginTools.Clear();
            _plugins.Dispose();
            _packages.Dispose();
        }

        base.Dispose(disposing);

        if (disposing)
            _theme.Dispose();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        (!_cliMutation && !_commandConsole.ContainsFocus && _undoRedo?.TryShortcut(this, keyData) == true) ||
        base.ProcessCmdKey(ref msg, keyData);
}
