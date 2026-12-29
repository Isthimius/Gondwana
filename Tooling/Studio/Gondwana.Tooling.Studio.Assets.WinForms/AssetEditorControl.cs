using System.ComponentModel;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

/// <summary>
/// Hostable WinForms editor for one Gondwana asset package. The standalone GAF
/// application wraps this control in DockContent; Gondwana Studio can host the
/// same surface directly.
/// </summary>
public sealed partial class AssetEditorControl : UserControl, IEditorStatusSource, IArchiveEntrySelection, IArchiveSaveTarget
{
    string IEditorStatusSource.StatusContext => GetSelectedRecord() is { } record
        ? $"{_files.Length} asset(s)  |  {record.DisplaySize}"
        : $"{_files.Length} asset(s)";

    string? IEditorStatusSource.StatusMessage => _statusMessage;
    MessageSeverity IEditorStatusSource.StatusSeverity => _statusSeverity;

    /// <summary>Gets the pane titles accepted by the pane visibility methods.</summary>
    public static IReadOnlyList<string> PaneNames { get; } =
        Array.AsReadOnly(["Assets", "Preview", AssetValidationPane.Title]);

    private const string AssetFileFilter = "Asset Files (*.gaf;*.zip)|*.gaf;*.zip|All Files (*.*)|*.*";

    private AssetsFile _assetsFile;
    private AssetsFile? _ownedSavedCopy;
    private bool _refreshFailed;

    /// <summary>Exact accepted physical archive version. Independent of automatic monitoring.</summary>
    public DocumentSourceVersion SourceVersion { get; private set; }

    byte[]? IArchiveSaveTarget.AcceptedHash
    {
        get => SourceVersion.PhysicalHash is { } hash ? Convert.FromHexString(hash) : null;
        set => AcceptSourceHash(value);
    }

    private void AcceptSourceHash(byte[]? hash)
    {
        var fingerprint = hash is null ? null : Convert.ToHexString(hash);
        SourceVersion = new(hash is null ? DocumentSourceStatus.Missing : DocumentSourceStatus.Available,
            fingerprint, fingerprint);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<Exception, bool>? SourceSaveFailed { get; set; }

    internal event Action? SourceSaved;

    /// <summary>Dirty state for edits made through this editor.</summary>
    public bool IsDirty => History.IsDirty;

    private readonly AssetEditSession _edits;
    internal AssetValidationPane ValidationPane { get; }

    /// <summary>Document-local entry history.</summary>
    public EditHistory History => _edits.History;

    /// <summary>Whether current buffers can be safely persisted; a failed post-commit refresh requires reopening.</summary>
    public bool CanSave => !_refreshFailed;

    /// <summary>Commits pending editor fields. A failed refresh still permits discard, close, and reload.</summary>
    public bool CommitEdits() => true;

    private void RequireUsableArchive()
    {
        if (_refreshFailed)
            throw new InvalidOperationException(
                "The disk transaction committed but archive refresh failed. Close and reopen this document before editing or saving.");
    }

    /// <summary>Occurs synchronously when edits mark the archive dirty or an accepted save clears the dirty state.</summary>
    public event EventHandler? Changed;

    /// <summary>Gets or sets host routing for Save and Save As; the argument is false for Save and true for Save As. Null uses the standalone save flow.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Action<bool>? SaveRequested { get; set; }

    /// <summary>Opens a native packed definition in a host editor; null retains double-click export.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Action<AssetLocation>? OpenDefinitionRequested { get; set; }

    /// <summary>Notifies a host that the underlying package or a saved copy changed.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Action WorkspaceChanged { get; set; } = () => { };

    /// <summary>Allows a host to prevent Save As from colliding with another open document.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<string, bool> IsDocumentOpen { get; set; } = _ => false;

    /// <summary>Suggested directory or archive scope for semantic moves and deletions; the user reviews it.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<string>? RelocationScope { get; set; }

    /// <summary>Allows a host to require other in-scope documents to be saved and closed.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Action<AssetRelocationPlan>? ValidateRelocation { get; set; }

    /// <summary>Allows the host to protect other open authoring documents before deletion.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Action<AssetDeletionPlan>? ValidateDeletion { get; set; }

    private readonly BindingList<AssetRecord> _records = new();

    private readonly DataGridView _grid;
    private string _statusMessage = string.Empty;
    private MessageSeverity _statusSeverity;
    private readonly ToolStripComboBox _typeComboBox;
    private readonly ToolStripTextBox _searchTextBox;

    private readonly ToolStripButton _saveButton;
    private readonly ToolStripButton _saveAsButton;
    private readonly ToolStripButton _refreshButton;
    private readonly ToolStripButton _addButton;
    private readonly ToolStripButton _replaceButton;
    private readonly ToolStripButton _renameButton;
    private readonly ToolStripButton _moveButton;
    private readonly ToolStripButton _exportButton;
    private readonly ToolStripButton _deleteButton;
    private EditorDockWorkspace _workspace = null!;

    /// <summary>Gets the mutable archive currently displayed; callers must not dispose it while the editor is using it.</summary>
    public AssetsFile AssetsFile => _assetsFile;

    /// <summary>Gets the full source path of the currently displayed archive.</summary>
    public string FilePath => Path.GetFullPath(_assetsFile.SourcePath!);

    /// <summary>Creates an editor for a loaded archive without taking ownership of that initial archive.</summary>
    /// <param name="assetsFile">The mutable archive to edit, with a source path assigned.</param>
    /// <exception cref="ArgumentNullException"><paramref name="assetsFile"/> is null.</exception>
    public AssetEditorControl(AssetsFile assetsFile) : this(assetsFile, null) { }

    /// <summary>Creates an editor with a version verified around the host's opening read.</summary>
    public AssetEditorControl(AssetsFile assetsFile, DocumentSourceVersion? acceptedSource)
    {
        _assetsFile = assetsFile ?? throw new ArgumentNullException(nameof(assetsFile));
        SourceVersion = acceptedSource ?? DocumentSourceVersion.Read(new(AssetTypes.Misc, FilePath));
        _edits = new(assetsFile, initiallySaved: File.Exists(assetsFile.SourcePath));
        var shortcuts = UndoRedoMenu.Route(this, () => Enabled ? History : null, () => Enabled);
        Disposed += (_, _) => shortcuts.Dispose();
        Size = new Size(1000, 650);
        Dock = DockStyle.Fill;

        var fileTools = new PaneToolStrip("GafAssetsToolbar");

        _saveButton = AddButton(fileTools, "Save", (_, _) => Save());
        _saveAsButton = AddButton(fileTools, "Save As…", (_, _) => SaveAs());
        fileTools.SetCommandGlyph(_saveButton, pixels => ToolbarGlyphs.Studio("save", pixels, ToolingAppearance.Palette));
        fileTools.SetCommandGlyph(_saveAsButton, pixels => ToolbarGlyphs.Studio("save-as", pixels, ToolingAppearance.Palette));
        _refreshButton = AddButton(fileTools, "Refresh", (_, _) => RefreshEntries());
        fileTools.Items.Add(new ToolStripSeparator());
        _addButton = AddButton(fileTools, "Add / Import", (_, _) => AddAsset());
        _replaceButton = AddButton(fileTools, "Replace", (_, _) => ReplaceSelectedAsset());
        _renameButton = AddButton(fileTools, "Rename…", (_, _) => RelocateSelectedAsset(rename: true));
        _moveButton = AddButton(fileTools, "Move…", (_, _) => RelocateSelectedAsset(rename: false));
        _exportButton = AddButton(fileTools, "Export", (_, _) => ExportSelectedAsset());
        _deleteButton = AddButton(fileTools, "Delete", (_, _) => DeleteSelectedAsset());
        fileTools.SetCommandGlyph(_refreshButton, ToolbarGlyphs.EditingCommand.Reload);
        fileTools.SetCommandGlyph(_addButton, ToolbarGlyphs.EditingCommand.Import);
        fileTools.SetCommandGlyph(_replaceButton, ToolbarGlyphs.EditingCommand.Replace);
        fileTools.SetCommandGlyph(_renameButton, ToolbarGlyphs.EditingCommand.Rename);
        fileTools.SetCommandGlyph(_moveButton, ToolbarGlyphs.EditingCommand.Move);
        fileTools.SetCommandGlyph(_deleteButton, ToolbarGlyphs.EditingCommand.Delete);
        fileTools.SetCommandGlyph(_exportButton, ToolbarGlyphs.EditingCommand.Export);

        // Keep filters on their own strip so hosted text controls never move into
        // the command overflow menu as the docked preview reduces the grid width.
        var filterTools = new ToolStrip
        {
            Name = "GafFiltersToolbar",
            Dock = DockStyle.Top,
            GripStyle = ToolStripGripStyle.Hidden,
            TabStop = true
        };

        _typeComboBox = new ToolStripComboBox
        {
            Width = 135,
            AutoSize = false,
            DropDownStyle = ComboBoxStyle.DropDownList
        };

        _typeComboBox.Items.Add("All Types");

        foreach (var value in Enum.GetValues<AssetTypes>())
            _typeComboBox.Items.Add(value);

        _typeComboBox.ComboBox.FormattingEnabled = true;
        _typeComboBox.ComboBox.Format += (_, args) =>
        {
            if (args.ListItem is AssetTypes type)
                args.Value = AssetRecord.FormatType(type);
        };
        _typeComboBox.AccessibleName = "Asset type";
        _typeComboBox.SelectedIndex = 0;
        _typeComboBox.SelectedIndexChanged += (_, _) => RefreshEntries();
        filterTools.Items.Add(_typeComboBox);

        filterTools.Items.Add(new ToolStripSeparator());
        filterTools.Items.Add(new ToolStripLabel("Search:"));

        _searchTextBox = new ToolStripTextBox
        {
            Width = 180,
            AutoSize = false
        };

        _searchTextBox.TextChanged += (_, _) => RefreshEntries();
        _searchTextBox.AccessibleName = "Search assets";
        filterTools.Items.Add(_searchTextBox);

        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToOrderColumns = true,
            AutoGenerateColumns = false,
            MultiSelect = false,
            RowHeadersVisible = false,
            AllowUserToResizeRows = false,
            CellBorderStyle = DataGridViewCellBorderStyle.None,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            DataSource = _records
        };

        ConfigureAssetGrid();

        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not AssetRecord { Parent: null } record ||
                (e.ColumnIndex == 0 && record.CanExpand))
                return;

            // Only a physical entry can be opened or exported.
            if (OpenDefinitionRequested is { } open && record.AssetType != AssetTypes.VideoDefinition &&
                PackDefinitionDocument.IsNative(record.AssetType))
            {
                if (IsDirty || !File.Exists(FilePath))
                {
                    SetStatus("Save this archive before opening a packed definition.", MessageSeverity.Warning);
                    return;
                }

                open(new AssetLocation(record.AssetType, FilePath, record.AssetName));
            }
            else
                ExportSelectedAsset();
        };

        _grid.CurrentCellChanged += (_, _) =>
        {
            if (_bindingAssets)
                return;

            UpdateUiState();

            if (!ReferenceEquals(SelectedRow, _previewRow))
                QueuePreview();
        };

        _workspace = new EditorDockWorkspace("gaf");
        Controls.Add(_workspace);
        var dock = _workspace.DockPanel;

        var entries = _workspace.AddPane(
            "assets",
            "Assets",
            _grid,
            filterTools,
            fileTools);

        var preview = _workspace.AddPane("preview", "Preview", _assetPreview);
        _workspace.Place(entries, () => entries.Show(dock, DockState.Document));
        _workspace.Place(preview, () => preview.Show(entries.Pane, DockAlignment.Right, .30));

        ValidationPane = new AssetValidationPane(_edits);
        ValidationPane.CopyRequested += location => ReviewCopy(location);
        // Keep the original layout ID so saved positions and visibility survive the pane rename.
        var validation = _workspace.AddPane("pack", AssetValidationPane.Title, ValidationPane);
        _workspace.Place(validation, () =>
        {
            // A saved two-pane layout may have hidden Preview or grouped it with Assets.
            // Add only the missing tab. Do not show hidden siblings or change the selected tab.
            var active = preview.Pane.ActiveContent;
            validation.Show(preview.Pane, null);

            if (active is not null && !active.DockHandler.IsHidden)
                active.DockHandler.Activate();
        });

        _workspace.InitializeLayout();

        ToolingAppearance.Apply(this);
        StyleAssetGrid();
        _assetPreview.VisibleChanged += (_, _) => QueuePreview();
        TrackPreviewActivity();
        _typeComboBox.BackColor = ToolingAppearance.Palette.Surface;
        _typeComboBox.ForeColor = ToolingAppearance.Palette.Foreground;
        _searchTextBox.BackColor = ToolingAppearance.Palette.Surface;
        _searchTextBox.ForeColor = ToolingAppearance.Palette.Foreground;

        ReviewImportSources = dialog => dialog.ShowDialog(this);
        ReviewImportPreview = dialog => dialog.ShowDialog(this);
        InitializeFileDrop();
        History.Changed += HistoryChanged;
        RefreshEntries();
    }

    private void HistoryChanged(object? sender, EventArgs e)
    {
        ValidationPane.RefreshArchive();
        RefreshEntries();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private bool ConfirmNonUndoable(long bytes) => ThemedMessageBox.Show(
        this,
        $"This edit needs {bytes / (1024d * 1024):F1} MiB of history, exceeding the {History.ByteLimit / (1024d * 1024):F1} MiB budget. " +
        "Continue without Undo? All existing Undo and Redo for this archive will be cleared after success. Cancel leaves the archive and history unchanged.",
        "Edit exceeds Undo budget",
        MessageBoxButtons.YesNo,
        MessageBoxIcon.Warning) == DialogResult.Yes;

    private static ToolStripButton AddButton(ToolStrip strip, string text, EventHandler onClick)
    {
        var button = new ToolStripButton(text);
        button.Click += onClick;
        strip.Items.Add(button);
        return button;
    }

    /// <summary>
    /// Shows the named editor pane.
    /// </summary>
    /// <param name="paneName">The name of the editor pane.</param>
    /// <returns><see langword="true"/> if the named pane was found; otherwise, <see langword="false"/>.</returns>
    public bool ShowPane(string paneName) =>
        _workspace.ShowPane(paneName);

    /// <summary>
    /// Determines whether the named editor pane is visible.
    /// </summary>
    /// <param name="paneName">The name of the editor pane.</param>
    /// <returns><see langword="true"/> if the pane is visible; otherwise, <see langword="false"/>.</returns>
    public bool IsPaneVisible(string paneName) =>
        _workspace.IsPaneVisible(paneName);

    /// <summary>Restore the default pane arrangement for this editor type.</summary>
    public void ResetLayout() => _workspace.ResetLayout();

    /// <summary>
    /// Shows every editor pane.
    /// </summary>
    public void ShowAllPanes() =>
        _workspace.ShowAllPanes();

    /// <summary>Routes Save to the host, or saves to the current path and displays standalone save failures in a dialog.</summary>
    public void Save()
    {
        if (SaveRequested is { } save)
        {
            save(false);
            return;
        }

        try
        {
            SaveTo(FilePath);
        }
        catch (InvalidDataException ex)
        {
            ShowError(SaveValidationError.Document(Path.GetFileName(FilePath), ex, archive: true).Message);
        }
        catch (Exception ex)
        {
            if (SourceSaveFailed?.Invoke(ex) == true)
                return;

            ShowError("Failed to save asset file.", ex);
        }
    }

    /// <summary>Routes Save As to the host, or prompts for a copy destination and encryption settings without adopting the copy.</summary>
    /// <remarks>The standalone flow retains the original path and dirty state and reports save failures in a dialog.</remarks>
    public void SaveAs()
    {
        if (SaveRequested is { } save)
        {
            save(true);
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Title = "Save Asset File As",
            Filter = AssetFileFilter,
            DefaultExt = Path.GetExtension(FilePath),
            InitialDirectory = Path.GetDirectoryName(FilePath),
            FileName = Path.GetFileNameWithoutExtension(FilePath) + "-copy" + Path.GetExtension(FilePath)
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        var destination = Path.GetFullPath(dialog.FileName);

        if (IsDocumentOpen(destination))
        {
            ThemedMessageBox.Show(
                this,
                "Save As creates a copy. Choose a destination different from any currently open asset file.",
                "Choose Another Destination",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);

            return;
        }

        try
        {
            var encrypt = ThemedMessageBox.Show(
                this,
                "Enable password protection for the saved copy?",
                "Encryption",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) == DialogResult.Yes;

            string? password = null;

            if (encrypt)
            {
                password = InputDialog.Show(this, "Password", "Enter password for the saved copy:");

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

            SaveCopyTo(destination, password, encrypt);
            WorkspaceChanged();
            SetStatus($"Saved copy: {destination}", MessageSeverity.Success);
        }
        catch (InvalidDataException ex)
        {
            ShowError(SaveValidationError.Document(Path.GetFileName(destination), ex, archive: true).Message);
        }
        catch (Exception ex)
        {
            ShowError("Failed to save copy of asset file.", ex);
        }
    }

    /// <summary>Saves a standalone copy without changing source identity, history, or checkpoint.</summary>
    public void SaveCopyTo(string destination, string? password, bool encrypt)
    {
        RequireUsableArchive();

        if (History.IsExecuting || History.InTransaction)
            throw new InvalidOperationException("Archive history is busy.");

        destination = Path.GetFullPath(destination);

        if (IsDocumentOpen(destination))
            throw new InvalidOperationException("The copy destination is already open.");

        AssetArchiveCopy.Save(
            _assetsFile,
            destination,
            password,
            encrypt);
    }

    /// <summary>Notify the editor after a host edits its borrowed AssetsFile directly.</summary>
    public void MarkChanged()
    {
        History.MarkUntracked();
    }

    /// <summary>Accepts a host-persisted snapshot, clears the dirty state, refreshes entries, and raises <see cref="Changed"/>.</summary>
    /// <param name="replacement">A distinct saved archive whose ownership transfers to this control.</param>
    /// <param name="externalRefresh">Whether persisted external edits make earlier local history obsolete.</param>
    /// <remarks>Preserves the borrowed instance for same-path saves; owns snapshots adopted at new paths. External refreshes discard obsolete local history; ordinary saves preserve it.</remarks>
    public void AcceptSavedArchive(AssetsFile replacement, bool externalRefresh = false) =>
        AcceptSavedArchiveCore(replacement, null, externalRefresh);

    void IArchiveSaveTarget.AcceptSavedArchive(AssetsFile replacement, byte[] verifiedHash, bool externalRefresh) =>
        AcceptSavedArchiveCore(replacement, verifiedHash, externalRefresh);

    private void AcceptSavedArchiveCore(AssetsFile replacement, byte[]? verifiedHash, bool externalRefresh)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        _ = replacement.GetAllEntries().ToArray(); // validate before transferring ownership or advancing the checkpoint

        if (History.IsExecuting || History.InTransaction)
            throw new InvalidOperationException("Archive history is busy.");

        // Publish the receipt only after the buffer is ready, before history raises Changed.
        void Accept()
        {
            if (verifiedHash is not null)
                AcceptSourceHash(verifiedHash);

            _edits.AcceptSavedArchive(_assetsFile, externalRefresh);
        }

        if (ReferenceEquals(_assetsFile, replacement))
        {
            Accept();
        }
        else if (string.Equals(FilePath, replacement.SourcePath, StringComparison.OrdinalIgnoreCase) &&
                 _assetsFile.Password == replacement.Password && _assetsFile.UseEncryption == replacement.UseEncryption)
        {
            // Preserve borrowed-instance compatibility for same-path refreshes. Read everything
            // before mutation and compensate if copying fails; never advance a failed checkpoint.
            var before = AssetImportPlan.Snapshot(_assetsFile);
            var after = AssetImportPlan.Snapshot(replacement);

            void Copy(IReadOnlyDictionary<AssetsFileEntry, byte[]> contents)
            {
                foreach (var entry in _assetsFile.GetAllEntries().ToArray())
                    _assetsFile.Remove(entry.AssetType, entry.AssetName);

                foreach (var pair in contents)
                {
                    using var bytes = new MemoryStream(pair.Value, writable: false);
                    _assetsFile.Add(pair.Key.AssetType, pair.Key.AssetName, bytes);
                }
            }

            try
            {
                Copy(after);
            }
            catch
            {
                Copy(before);
                throw;
            }

            replacement.Dispose();
            Accept();
        }
        else
        {
            var original = _assetsFile;
            var previousVersion = SourceVersion;
            var previous = _ownedSavedCopy;
            _ownedSavedCopy = replacement;
            _assetsFile = replacement;

            try
            {
                Accept();
            }
            finally
            {
                // Session preparation can fail before adoption, or a history subscriber
                // can throw after adoption. Keep the editor on the session's actual buffer.
                if (IsDisposed || ReferenceEquals(_edits.Archive, replacement))
                    previous?.Dispose();
                else
                {
                    _ownedSavedCopy = previous;
                    _assetsFile = original;
                    SourceVersion = previousVersion;
                }
            }
        }

        SetStatus($"Saved: {FilePath}", MessageSeverity.Success);
    }

    /// <summary>
    /// Saves and adopts a new path for document hosts. Standalone Save As retains
    /// its save-copy behavior. The caller still owns the originally supplied file;
    /// the editor owns any replacement created here. Encryption is preserved.
    /// </summary>
    /// <param name="destination">The final archive path. A different path creates a copy and must not exist.</param>
    public void SaveTo(string destination)
    {
        RequireUsableArchive();

        if (History.IsExecuting || History.InTransaction)
            throw new InvalidOperationException("Archive history is busy.");

        if (SaveRequested is not null)
            throw new InvalidOperationException(
                "This editor is hosted. Save through the host's asynchronous save command so archive writes are coordinated.");

        destination = Path.GetFullPath(destination);

        if (string.Equals(destination, FilePath, StringComparison.OrdinalIgnoreCase))
        {
            // Never call Save on the live archive: a failed Save can invalidate its loaded buffer.
            DocumentSourceSave.Verify(new(AssetTypes.Misc, destination), SourceVersion);
            var expected = SourceVersion.PhysicalHash is { } hash ? Convert.FromHexString(hash) : null;
            var installed = AssetArchivePersistence.Commit(_assetsFile, destination, expected);
            var fingerprint = Convert.ToHexString(installed);
            SourceVersion = new(DocumentSourceStatus.Available, fingerprint, fingerprint);
        }
        else
        {
            var installed = AssetArchiveCopy.SaveVersioned(
                _assetsFile,
                destination,
                _assetsFile.Password,
                _assetsFile.UseEncryption);

            var fingerprint = Convert.ToHexString(installed);
            var version = new DocumentSourceVersion(DocumentSourceStatus.Available, fingerprint, fingerprint);

            var replacement = AssetsFile.LoadOrCreate(
                destination,
                _assetsFile.Password,
                _assetsFile.UseEncryption,
                register: AssetManager.Instance.GetAll().Contains(_assetsFile));

            try
            {
                DocumentSourceSave.Verify(new(AssetTypes.Misc, destination), version);
            }
            catch
            {
                replacement.Dispose();
                throw;
            }

            _ownedSavedCopy?.Dispose();
            _ownedSavedCopy = replacement;
            _assetsFile = replacement;
            SourceVersion = version;
        }

        _edits.AcceptSavedArchive(_assetsFile);
        SourceSaved?.Invoke();
        WorkspaceChanged();
        SetStatus($"Saved: {FilePath}", MessageSeverity.Success);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _previewTimer.Dispose();
            _assetPreview.Clear();
            foreach (var icon in _assetIcons.Values)
                icon.Dispose();

            _assetIcons.Clear();
            SaveRequested = null;
            History.Changed -= HistoryChanged;
            _edits.Dispose();
            _ownedSavedCopy?.Dispose();
            _ownedSavedCopy = null;
        }

        base.Dispose(disposing);
    }

    /// <summary>Applies a reviewed plan to the current borrowed archive and marks successful additions and replacements dirty once.</summary>
    /// <param name="plan">The prepared plan for this archive instance.</param>
    /// <param name="cancellation">Cancellation token.</param>
    /// <returns>The number of added or replaced entries.</returns>
    public int ApplyImport(AssetImportPlan plan, CancellationToken cancellation = default)
    {
        RequireUsableArchive();
        int count = _edits.Import(plan, ConfirmNonUndoable, cancellation);

        if (count > 0)
            SetStatus(
                History.CanUndo
                    ? $"Imported {count} asset(s). Undo available; Save to persist."
                    : $"Imported {count} asset(s) without Undo (history budget). Earlier history cleared; Save to persist.",
                History.CanUndo ? MessageSeverity.Success : MessageSeverity.Warning);
        else
            SetStatus("No changes to import. Archive and history unchanged.", MessageSeverity.Info);

        return count;
    }

    /// <summary>Replaces an existing exact typed entry; suppresses identical payloads.</summary>
    public bool ReplaceAsset(AssetTypes type, string name, byte[] replacement)
    {
        RequireUsableArchive();

        bool changed = _edits.Replace(
            type,
            name,
            replacement,
            ConfirmNonUndoable);

        SetStatus(
            !changed ? "Replacement identical; archive and history unchanged." :
            History.CanUndo ? $"Replaced: {name}. Undo available; Save to persist." :
            $"Replaced: {name} without Undo (history budget). Earlier history cleared; Save to persist.",
            !changed ? MessageSeverity.Info : History.CanUndo ? MessageSeverity.Success : MessageSeverity.Warning);

        return changed;
    }

    private void AddAsset()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Import Asset",
            Multiselect = true,
            Filter = "All Files (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        ReviewFiles(dialog.FileNames);
    }

    private void ReplaceSelectedAsset()
    {
        var selected = GetSelectedRecord();

        if (selected is null)
            return;

        using var dialog = new OpenFileDialog
        {
            Title = $"Replace '{selected.AssetName}'",
            Filter = "All Files (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        ReviewFiles(dialog.FileNames, new() { AssetType = selected.AssetType, AssetName = selected.AssetName });
    }

    /// <summary>Commits a reviewed entry move after protecting dirty/open documents, then refreshes the borrowed archive.</summary>
    /// <param name="plan">Prepared move transaction.</param>
    public void ApplyRelocation(AssetRelocationPlan plan)
    {
        ValidateRelocationPlan(plan);
        plan.Commit();

        if (plan.Mappings is [var mapping] && mapping.Source.AssetEntryName is not null &&
            mapping.Destination.AssetEntryName is { } name &&
            string.Equals(mapping.Source.Path, FilePath, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(mapping.Destination.Path, FilePath, StringComparison.OrdinalIgnoreCase))
        {
            RefreshAfterDiskOperation($"Renamed to {name}. In-scope references updated.");
            ((IArchiveEntrySelection)this).SelectEntry(new() { AssetType = mapping.Destination.AssetType, AssetName = name });
            return;
        }

        RefreshAfterDiskOperation("Move committed. In-scope references updated.");
    }

    /// <summary>Applies a reviewed safe or explicitly forced deletion and refreshes the same borrowed archive.</summary>
    /// <param name="plan">Prepared deletion transaction.</param>
    /// <param name="force">Explicit permission to break the listed surviving references.</param>
    /// <param name="cancellation">Cancellation token, honored through transaction retirement.</param>
    public void ApplyDeletion(AssetDeletionPlan plan, bool force = false, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        ValidateDeletionPlan(plan);
        plan.Commit(force, cancellation);
        RefreshAfterDiskOperation("Deletion committed. Only selected resources were removed.");
    }

    // Run the same read-only checks for preview and commit. Files can change while the dialog is open.
    private void ValidateRelocationPlan(AssetRelocationPlan plan)
    {
        ValidateRelocation?.Invoke(plan);
        ValidateDiskOperation(plan.AffectedFiles, plan.RetiredFiles);
    }

    internal void ValidateDeletionPlan(AssetDeletionPlan plan)
    {
        ValidateDeletion?.Invoke(plan);
        ValidateDiskOperation(plan.AffectedFiles, plan.RetiredFiles);
    }

    private void ValidateDiskOperation(IReadOnlyList<string> affectedFiles, IReadOnlyList<string> retiredFiles)
    {
        RequireUsableArchive();

        if (History.IsExecuting || History.InTransaction)
            throw new InvalidOperationException("Archive history is busy.");

        if (IsDirty)
            throw new InvalidOperationException("Save this archive before modifying resources.");

        if (retiredFiles.Contains(FilePath, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "Close this archive and use the workspace or CLI to remove or move the whole GAF.");

        foreach (var path in affectedFiles)
            if (!string.Equals(path, FilePath, StringComparison.OrdinalIgnoreCase) && IsDocumentOpen(path))
                throw new InvalidOperationException($"Save and close affected document before modifying: {path}");

        using (var disk = AssetsFile.LoadOrCreate(
                   FilePath,
                   _assetsFile.Password,
                   _assetsFile.UseEncryption,
                   register: false))
        {
            var current = AssetImportPlan.Snapshot(_assetsFile);
            var saved = AssetImportPlan.Snapshot(disk);

            if (current.Count != saved.Count || current.Any(p =>
                    !saved.TryGetValue(p.Key, out var bytes) || !bytes.AsSpan().SequenceEqual(p.Value)))
                throw new InvalidOperationException(
                    "The open archive differs from disk. Save or reopen it before modifying.");
        }
    }

    private void RefreshAfterDiskOperation(string status)
    {
        try
        {
            var version = DocumentSourceVersion.Read(new(AssetTypes.Misc, FilePath));

            using var disk = AssetsFile.LoadOrCreate(
                FilePath,
                _assetsFile.Password,
                _assetsFile.UseEncryption,
                register: false);

            var contents = AssetImportPlan.Snapshot(disk); // read successfully before touching the borrowed instance
            DocumentSourceSave.Verify(new(AssetTypes.Misc, FilePath), version);

            foreach (var key in _assetsFile.GetAllEntries().ToArray())
                _assetsFile.Remove(key.AssetType, key.AssetName);

            foreach (var pair in contents)
            {
                using var stream = new MemoryStream(pair.Value, writable: false);
                _assetsFile.Add(pair.Key.AssetType, pair.Key.AssetName, stream);
            }

            SourceVersion = version;
        }
        catch (Exception ex)
        {
            // The transaction already committed. Old commands must never target its retired state,
            // even when loading the refreshed archive fails. Prevent persisting stale buffers.
            _refreshFailed = true;
            Enabled = false;
            History.MarkUntracked();
            WorkspaceChanged();

            throw new IOException(
                "Disk transaction committed, but archive refresh failed. It is not undoable. Close and reopen this document before editing or saving.",
                ex);
        }

        History.ResetSaved();
        SourceSaved?.Invoke();
        WorkspaceChanged();
        SetStatus(status + " Committed disk operation; not locally undoable. Earlier history cleared.", MessageSeverity.Warning);
    }

    private void RelocateSelectedAsset(bool rename)
    {
        var selected = GetSelectedRecord();

        if (selected is null)
            return;

        if (IsDirty || !File.Exists(FilePath))
        {
            ThemedMessageBox.Show(this, "Save this archive before renaming or moving entries.", "Save required");
            return;
        }

        var source = new AssetLocation(selected.AssetType, FilePath, selected.AssetName);
        var scope = RelocationScope?.Invoke() ?? Path.GetDirectoryName(FilePath)!;
        var passwords = new Dictionary<string, string?> { [FilePath] = _assetsFile.Password };

        if (rename)
            AssetMoveDialog.ShowRename(this, source, scope, ApplyRelocation, passwords);
        else
            AssetMoveDialog.Show(this, source, scope, ApplyRelocation, knownPasswords: passwords);
    }

    /// <summary>Exports a copy without changing archive ownership, dirty state, or notifications.</summary>
    /// <param name="entry">Exact typed entry.</param>
    /// <param name="destination">Final loose destination filename.</param>
    /// <param name="overwrite">Whether replacement of an existing loose file was authorized.</param>
    /// <param name="cancellation">Cancellation token.</param>
    internal void ExportAsset(
        AssetsFileEntry entry,
        string destination,
        bool overwrite,
        CancellationToken cancellation = default)
    {
        if (IsDirty && PackDefinitionDocument.IsNative(entry.AssetType))
            throw new InvalidOperationException(
                "Save this archive before exporting a definition. Dependencies left packed must resolve from the saved archive.");

        SemanticUnpackPlan.CreateEntry(
            _assetsFile,
            entry,
            destination,
            overwrite,
            cancellation).Commit();
    }

    private void ExportSelectedAsset()
    {
        var selected = GetSelectedRecord();

        if (selected is null)
            return;

        if (IsDirty && PackDefinitionDocument.IsNative(selected.AssetType))
        {
            ThemedMessageBox.Show(
                this,
                "Save this archive before exporting a definition. Dependencies left packed must resolve from the saved archive.",
                "Save required");

            return;
        }

        using var dialog = new SaveFileDialog
        {
            Title = $"Export '{selected.AssetName}'",
            FileName = selected.AssetName,
            Filter = "All Files (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            ExportAsset(
                new AssetsFileEntry { AssetType = selected.AssetType, AssetName = selected.AssetName },
                dialog.FileName,
                overwrite: true);

            SetStatus($"Exported: {selected.AssetName}", MessageSeverity.Success);
        }
        catch (Exception ex)
        {
            ShowError("Failed to export asset.", ex);
        }
    }

    private void DeleteSelectedAsset()
    {
        var selected = GetSelectedRecord();

        if (selected is null)
            return;

        if (IsDirty)
        {
            ThemedMessageBox.Show(this, "Save this archive before deleting resources.", "Save required");
            return;
        }

        AssetDeleteDialog.Show(
            this,
            [new(selected.AssetType, FilePath, selected.AssetName)],
            [],
            RelocationScope?.Invoke() ?? Path.GetDirectoryName(FilePath)!,
            (plan, force) => ApplyDeletion(plan, force),
            new Dictionary<string, string?> { [FilePath] = _assetsFile.Password },
            ValidateDeletionPlan);
    }

    /// <summary>Rebuilds the entry list from the in-memory archive using the current type and search filters; does not reload the file from disk.</summary>
    public void RefreshEntries()
    {
        var selected = SelectedRow;
        int oldRow = _grid.CurrentRow?.Index ?? 0;
        int scroll = _grid.FirstDisplayedScrollingRowIndex;
        var records = new List<AssetRecord>();

        try
        {
            var selectedType = _typeComboBox.SelectedItem;
            var search = _searchTextBox.Text.Trim();

            foreach (var entry in _assetsFile.GetAllEntries())
            {
                if (selectedType is AssetTypes assetType && entry.AssetType != assetType)
                    continue;

                if (!string.IsNullOrWhiteSpace(search) &&
                    entry.AssetName.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                long size = 0;
                using var stream = _assetsFile[entry.AssetType, entry.AssetName];

                if (stream is not null && stream.CanSeek)
                {
                    size = stream.Length;
                }
                else if (stream is not null)
                {
                    using var buffer = new MemoryStream();
                    stream.CopyTo(buffer);
                    size = buffer.Length;
                }

                records.Add(
                    new AssetRecord
                    {
                        AssetType = entry.AssetType,
                        AssetName = entry.AssetName,
                        SizeBytes = size
                    });
            }

            SetStatus($"{FilePath} ({records.Count} asset(s))");
        }
        catch (Exception ex)
        {
            ShowError("Failed to load asset entries.", ex);
        }

        _files = records.ToArray();
        SortAndBindFiles(selected, oldRow, scroll);
    }

    private AssetRecord? SelectedRow => RecordAt(_grid.CurrentCellAddress.Y);

    // File commands must never treat a logical member as its containing entry.
    private AssetRecord? GetSelectedRecord() => SelectedRow is { Parent: null } file ? file : null;

    AssetsFileEntry? IArchiveEntrySelection.SelectedEntry => GetSelectedRecord() is { } record
        ? new() { AssetType = record.AssetType, AssetName = record.AssetName }
        : null;

    void IArchiveEntrySelection.SelectEntry(AssetsFileEntry? entry)
    {
        if (entry is null)
            return;

        var index = _records.ToList().FindIndex(r => r.Parent is null && r.AssetType == entry.AssetType &&
                                                     string.Equals(
                                                         r.AssetName,
                                                         entry.AssetName,
                                                         StringComparison.OrdinalIgnoreCase));

        if (index >= 0)
            _grid.CurrentCell = _grid.Rows[index].Cells[0];
    }

    private void UpdateUiState()
    {
        var hasSelection = GetSelectedRecord() is not null;

        _saveButton.Enabled = true;
        _saveAsButton.Enabled = true;
        _refreshButton.Enabled = true;
        _addButton.Enabled = true;
        _replaceButton.Enabled = hasSelection;
        _renameButton.Enabled = hasSelection;
        _moveButton.Enabled = hasSelection;
        _exportButton.Enabled = hasSelection;
        _deleteButton.Enabled = hasSelection;
    }

    /// <inheritdoc/>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        UndoRedoMenu.TryShortcut(
            this,
            keyData,
            Enabled ? History : null,
            () => Enabled) || base.ProcessCmdKey(ref msg, keyData);

    private void SetStatus(string message, MessageSeverity severity = MessageSeverity.Normal)
    {
        _statusMessage = message;
        _statusSeverity = severity;
    }

    private void ShowError(string message, Exception ex) => ShowError(message + Environment.NewLine + Environment.NewLine + ex.Message);

    private void ShowError(string message)
    {
        ThemedMessageBox.Show(
            this,
            message,
            "AssetFiles Editor",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);

        SetStatus(message, MessageSeverity.Error);
    }
}
