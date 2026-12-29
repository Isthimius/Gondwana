using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Gondwana.Tooling.Studio.WinForms.Documents;
using Gondwana.Tooling.Studio.WinForms.Extensibility;
using ICSharpCode.SharpZipLib;

namespace Gondwana.Tooling.Studio.WinForms.Panels;

/// <summary>One lazy filesystem browser for all supported Studio authoring formats.</summary>
public sealed partial class DirectoryPanel : UserControl
{
    private readonly Action<string> _log;
    private readonly TreeNavigationSizing _sizing;
    private readonly Label _directoryPath = new()
    {
        Name = "WorkingDirectoryPath",
        AccessibleName = "Working directory",
        Dock = DockStyle.Top,
        AutoSize = true,
        UseMnemonic = false,
        Padding = new Padding(4, 2, 4, 2),
        TextAlign = ContentAlignment.MiddleLeft
    };
    internal NavigationIconSize IconSize => _sizing.Size ?? NavigationIconSize.Small;
    private readonly ContextMenuStrip _fileMenu = new();
    private readonly ToolStripMenuItem _renameFileItem = new("Rename file…");
    private readonly ToolStripMenuItem _unpackItem = new("Unpack");
    private readonly ToolStripMenuItem _addToGafItem = new("Add to .GAF");
    private readonly ContextMenuStrip _categoryMenu = new();
    private string? _menuCategoryFormat;
    private string? _menuCategoryDirectory;
    private string? _menuPath;
    private PackedAssetNodeIdentity? _menuPacked;
    private AssetLocation? _activeDocumentLocation;
    internal event Action<PackedAssetNodeIdentity>? PackedFileActivated;
    internal event Action<string>? RenameFileRequested;
    internal event Action<string>? UnpackRequested;
    internal event Action<string>? AddToGafRequested;
    internal event Action<AssetLocation, string>? CliRequested;
    internal event Action? CliDiagnosticsRequested;
    private CancellationTokenSource _archiveRefresh = new();
    private int _refreshDeferrals;
    private bool _refreshPending;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly SemaphoreSlim _archiveGate = new(1, 1);
    private readonly SynchronizationContext _uiContext = new WindowsFormsSynchronizationContext();
    internal Task PendingArchiveLoads { get; private set; } = Task.CompletedTask;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<string> OpenExternal { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<string> OpenDirectory { get; set; } = path =>
    {
        if (!Directory.Exists(path))
            throw new DirectoryNotFoundException($"Cannot find the working directory {path}.");

        using var explorer = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    };

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, string?> ResolveFormat { get; init; } = StudioDocument.FormatFor;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<string>? ArchiveOpened { get; set; }

    // Called only on the UI thread; must return session credentials without prompting.
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, string?> KnownArchivePassword { get; set; } = _ => null;

    private Dictionary<string, StudioDirectoryCategory> _pluginCategories = new(StringComparer.OrdinalIgnoreCase);
    private (string Key, string Label, string Glyph, Color Color)[] _categories = StudioFileTypeIcons.Categories;

    internal void SetPluginCategories(Dictionary<string, StudioDirectoryCategory> categories)
    {
        if (IsDisposed || Disposing || _pluginCategories.SequenceEqual(categories))
        {
            return;
        }

        _pluginCategories = categories;
        _categories =
        [
            .. StudioFileTypeIcons.Categories.Where(item => item.Key != "misc"),
            .. categories.Select(pair => (pair.Key, pair.Value.Label, "?", Color.SlateGray)),
            StudioFileTypeIcons.Categories.Single(item => item.Key == "misc")
        ];
        _sizing.RefreshImages();

        if (Tree.Nodes.Count != 0)
        {
            RefreshDirectory();
        }
    }

    internal TreeView Tree { get; } = new()
    {
        Dock = DockStyle.Fill,
        HideSelection = false,
        ShowNodeToolTips = true,
        BackColor = ToolingAppearance.Palette.Background,
        ForeColor = ToolingAppearance.Palette.Foreground
    };

    /// <summary>Gets the full path used as the browser root; initially the process current directory.</summary>
    public string WorkingDirectory { get; private set; } = Environment.CurrentDirectory;

    /// <summary>Occurs when a supported loose file is double-clicked or opened from its context menu; supplies its full path.</summary>
    public event Action<string>? FileActivated;

    /// <summary>Occurs when the Directory button is clicked so the host can choose and set a new browser root.</summary>
    public event Action? ChooseDirectoryRequested;

    /// <summary>Requests relationship inspection for an exact loose or packed resource without opening it.</summary>
    public event Action<Gondwana.Assets.AssetLocation, bool>? ReferencesRequested;

    /// <summary>Requests a new Studio document of the specified format in the selected directory.</summary>
    public event Action<string, string>? NewFileRequested;

    /// <summary>Creates the browser controls and file actions without populating the initial directory.</summary>
    /// <param name="log">Callback for directory, archive, and external-open failures.</param>
    public DirectoryPanel(Action<string> log)
    {
        _log = log;

        OpenExternal = ShowOpenWithDialog;
        _sizing = NavigationSizing.Attach(Tree, CreateImages, NavigationIconSize.Small);

        _fileMenu.Items.Add(
            "Open",
            null,
            (_, _) =>
            {
                if (_menuPacked is { } packed)
                    PackedFileActivated?.Invoke(packed);

                if (_menuPath is { } path)
                    FileActivated?.Invoke(path);
            });

        _fileMenu.Items.Add(
            "Open External",
            null,
            (_, _) =>
            {
                if (_menuPath is not { } path)
                    return;

                try
                {
                    OpenExternal(path);
                }
                catch (Exception ex) when (ex is ExternalException or IOException or UnauthorizedAccessException)
                {
                    _log($"Error: Cannot open {path} externally: {ex.Message}");

                    ThemedMessageBox.Show(
                        this,
                        ex.Message,
                        "Open External",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            });

        _renameFileItem.Click += (_, _) =>
        {
            if (_menuPacked is null && _menuPath is { } path && File.Exists(path))
                RenameFileRequested?.Invoke(path);
        };
        ToolbarGlyphs.SetEditingGlyph(_renameFileItem, ToolbarGlyphs.EditingCommand.Rename);
        _fileMenu.Items.Add(_renameFileItem);

        _unpackItem.Click += (_, _) =>
        {
            if (_menuPath is { } path && IsGaf(path) && File.Exists(path))
                UnpackRequested?.Invoke(path);
        };
        _addToGafItem.Click += (_, _) =>
        {
            if (_menuPath is { } path && !AssetArchiveFormat.IsArchive(path) && File.Exists(path))
                AddToGafRequested?.Invoke(path);
        };
        ToolbarGlyphs.SetEditingGlyph(_unpackItem, ToolbarGlyphs.EditingCommand.Export);
        ToolbarGlyphs.SetEditingGlyph(_addToGafItem, ToolbarGlyphs.EditingCommand.Import);
        _fileMenu.Items.Add(_unpackItem);
        _fileMenu.Items.Add(_addToGafItem);

        foreach (var title in new[] { "Find References", "Show Dependencies", "Show Dependents" })
        {
            var item = _fileMenu.Items.Add(
                title,
                null,
                (_, _) =>
                {
                    if (_menuPacked is { } packed)
                        ReferencesRequested?.Invoke(
                            new(packed.AssetType, packed.ArchivePath, packed.EntryName),
                            title != "Show Dependencies");
                    else if (_menuPath is { } path)
                        ReferencesRequested?.Invoke(
                            new(Gondwana.Tooling.Assets.AssetImportPlan.InferType(path), Path.GetFullPath(path)),
                            title != "Show Dependencies");
                });

            ToolbarGlyphs.SetEditingGlyph(item, title == "Find References"
                ? ToolbarGlyphs.EditingCommand.Reference
                : ToolbarGlyphs.EditingCommand.Dependencies);
        }

        var cliMenu = new ToolStripMenuItem("CLI");
        foreach (string action in new[] { "Inspect", "Validate", "References", "Diagnostics", "Project diagnostics", "Delete preview" })
        {
            cliMenu.DropDownItems.Add(action, null, (_, _) =>
            {
                if (_menuPacked is { } packed)
                    CliRequested?.Invoke(new(packed.AssetType, packed.ArchivePath, packed.EntryName), action);
                else if (_menuPath is { } path)
                    CliRequested?.Invoke(new(Gondwana.Tooling.Assets.AssetImportPlan.InferType(path), path), action);
            });
        }

        cliMenu.DropDownOpening += (_, _) =>
        {
            AssetLocation? location = _menuPacked is { } packed
                ? new(packed.AssetType, packed.ArchivePath, packed.EntryName)
                : _menuPath is { } path ? new(Gondwana.Tooling.Assets.AssetImportPlan.InferType(path), path) : null;
            bool canInspect = location is not null && ConsoleResourceCommands.SupportsInspection(location);
            cliMenu.DropDownItems[0].Visible = canInspect;
            cliMenu.DropDownItems[1].Visible = canInspect;
            cliMenu.DropDownItems[3].Visible = location is not null && ConsoleResourceCommands.SupportsDiagnostics(location);
        };
        _fileMenu.Items.Add(cliMenu);

        _categoryMenu.Items.Add(
            "Add New",
            null,
            (_, _) =>
            {
                if (_menuCategoryFormat is { } format && _menuCategoryDirectory is { } directory)
                    NewFileRequested?.Invoke(format, directory);
            });

        Tree.NodeMouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Right || e.Node is null)
                return;

            if (PrepareCategoryMenu(e.Node))
                _categoryMenu.Show(Tree, e.Location);
            else if (PrepareFileMenu(e.Node))
                _fileMenu.Show(Tree, e.Location);
        };

        Dock = DockStyle.Fill;

        var tools = new ToolStrip
        {
            Dock = DockStyle.Top,
            LayoutStyle = ToolStripLayoutStyle.Flow,
            CanOverflow = false,
            GripStyle = ToolStripGripStyle.Hidden
        };

        var directoryButton = tools.Items.Add("Directory…", null, (_, _) => ChooseDirectoryRequested?.Invoke());
        ToolbarGlyphs.SetFileOperationGlyph(directoryButton, "folder");
        var openButton = tools.Items.Add("Open directory", null, (_, _) => OpenWorkingDirectory());
        openButton.ToolTipText = "Open the working directory in File Explorer";
        ToolbarGlyphs.SetFileOperationGlyph(openButton, "open");
        ToolbarGlyphs.AddEditingButton(tools, "Refresh", ToolbarGlyphs.EditingCommand.Reload, (_, _) => RefreshDirectory());
        ToolbarGlyphs.AddEditingButton(tools, "CLI Project diagnostics", ToolbarGlyphs.EditingCommand.Analyze,
            (_, _) => CliDiagnosticsRequested?.Invoke());

        _directoryPath.MaximumSize = new Size(ClientSize.Width, 0);
        ClientSizeChanged += (_, _) => _directoryPath.MaximumSize = new Size(ClientSize.Width, 0);
        _directoryPath.Text = WorkingDirectory;
        Controls.Add(Tree);
        Controls.Add(_directoryPath);
        Controls.Add(tools);

        Tree.BeforeExpand += (_, e) =>
        {
            if (e.Node?.Tag is DirectoryInfo directory && IsUnloadedDirectory(e.Node))
                FillDirectory(e.Node, directory.FullName);
        };

        // Keep selected and normal artwork synchronized so selection does not switch icons.
        Tree.AfterExpand += (_, e) => SetFolderIcon(e.Node, expanded: true);
        Tree.AfterCollapse += (_, e) => SetFolderIcon(e.Node, expanded: false);

        Tree.NodeMouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && e.Node is not null)
                ActivateNode(e.Node);
        };
    }

    private void OpenWorkingDirectory()
    {
        try
        {
            OpenDirectory(WorkingDirectory);
        }
        catch (Exception ex) when (ex is ExternalException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _log($"Error: Cannot open {WorkingDirectory} in File Explorer: {ex.Message}");
            ThemedMessageBox.Show(this, ex.Message, "Open directory", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>Normalizes the browser root and refreshes its contents on the UI thread.</summary>
    /// <param name="path">Directory path, resolved against the process current directory if relative.</param>
    /// <remarks>Does not change the process current directory. Unreadable directories are shown as errors and logged.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty or invalid.</exception>
    public void SetDirectory(string path)
    {
        SetDirectoryPath(path);

        // Explicit navigation must update the root immediately, even during a save batch.
        RefreshDirectoryCore();
    }

    /// <summary>Selects a startup root without enumerating it before the shell is visible.</summary>
    internal void PrepareDirectory(string path)
    {
        SetDirectoryPath(path);
        StartDirectoryRefresh();
        Tree.Nodes.Clear();
    }

    private void SetDirectoryPath(string path)
    {
        WorkingDirectory = Path.GetFullPath(path);
        _directoryPath.Text = WorkingDirectory;
    }

    /// <summary>Coalesces refresh requests until the outermost UI-thread batch ends.</summary>
    internal IDisposable DeferRefreshes(bool discardPendingOnDispose = false)
    {
        _refreshDeferrals++;
        return new RefreshDeferral(this, discardPendingOnDispose);
    }

    private void EndRefreshDeferral(bool discardPending)
    {
        if (discardPending)
            _refreshPending = false;

        _refreshDeferrals--;

        if (_refreshDeferrals == 0 && _refreshPending)
            RefreshDirectory();
    }

    private sealed class RefreshDeferral(DirectoryPanel panel, bool discardPending) : IDisposable
    {
        private DirectoryPanel? _owner = panel;

        public void Dispose()
        {
            var owner = _owner;
            _owner = null;
            owner?.EndRefreshDeferral(discardPending);
        }
    }

    /// <summary>Rebuilds the browser root, restoring the active document selection when available and cancelling obsolete scans.</summary>
    /// <remarks>Call on the UI thread. During a batch, refresh requests are deferred. Loose files load synchronously; packed entries load asynchronously and subdirectories load when expanded.</remarks>
    public void RefreshDirectory()
    {
        if (IsDisposed || Disposing)
            return;

        if (_refreshDeferrals > 0)
        {
            _refreshPending = true;
            return;
        }

        RefreshDirectoryCore();
    }

    private void RefreshDirectoryCore()
    {
        if (IsDisposed || Disposing)
            return;

        Tree.BeginUpdate();

        try
        {
            StartDirectoryRefresh();
            Tree.Nodes.Clear();

            var root = new TreeNode(WorkingDirectory)
            {
                Tag = new DirectoryInfo(WorkingDirectory),
                ImageKey = "application",
                SelectedImageKey = "application"
            };

            Tree.Nodes.Add(root);
            FillDirectory(root, WorkingDirectory);
            root.Expand();
        }
        finally
        {
            Tree.EndUpdate();
        }

        SelectActiveDocumentNode();
    }

    /// <summary>Selects the active document in the tree without changing editor keyboard focus.</summary>
    /// <param name="location">Physical location of the active document, or null for an untitled document.</param>
    /// <param name="loadDirectories">Whether missing ancestor nodes may be loaded synchronously.</param>
    /// <remarks>Packed entries may not be selectable until an asynchronous archive scan finishes.</remarks>
    internal void SelectActiveDocument(AssetLocation? location, bool loadDirectories = true)
    {
        _activeDocumentLocation = location;
        SelectActiveDocumentNode(loadDirectories);
    }

    private void SelectActiveDocumentNode(bool loadDirectories = true)
    {
        var node = FindActiveDocumentNode(loadDirectories);

        if (!ReferenceEquals(Tree.SelectedNode, node))
            Tree.SelectedNode = node;

        node?.EnsureVisible();
    }

    private TreeNode? FindActiveDocumentNode(bool loadDirectories)
    {
        if (_activeDocumentLocation is not { } location || Tree.Nodes.Count == 0 ||
            loadDirectories && !File.Exists(location.Path))
            return null;

        string relative = Path.GetRelativePath(WorkingDirectory, location.Path);

        if (relative is "." or ".." ||
            Path.IsPathRooted(relative) ||
            relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            return null;

        var segments = relative.Split(Path.DirectorySeparatorChar);
        TreeNode parent = Tree.Nodes[0];
        string parentPath = WorkingDirectory;

        for (int i = 0; i < segments.Length - 1; i++)
        {
            parentPath = Path.Combine(parentPath, segments[i]);

            var directory = parent.Nodes.Cast<TreeNode>().FirstOrDefault(node =>
                node.Tag is DirectoryInfo info &&
                string.Equals(info.FullName, parentPath, StringComparison.OrdinalIgnoreCase));

            if (directory is null)
                return null;

            // Materialize only ancestors of the selected file, leaving unrelated folders lazy.
            if (IsUnloadedDirectory(directory))
            {
                if (!loadDirectories)
                    return null;

                FillDirectory(directory, parentPath);
            }

            directory.Expand();
            parent = directory;
        }

        foreach (TreeNode group in parent.Nodes)
        {
            foreach (TreeNode child in group.Nodes)
            {
                if (location.AssetEntryName is null &&
                    child.Tag is string path &&
                    string.Equals(path, location.Path, StringComparison.OrdinalIgnoreCase))
                {
                    return child;
                }

                if (location.AssetEntryName is not null)
                {
                    foreach (TreeNode entry in child.Nodes)
                    {
                        if (entry.Tag is PackedAssetNodeIdentity packed &&
                            packed.AssetType == location.AssetType &&
                            string.Equals(packed.ArchivePath, location.Path, StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(
                                packed.EntryName,
                                location.AssetEntryName,
                                StringComparison.OrdinalIgnoreCase))
                        {
                            return entry;
                        }
                    }
                }
            }
        }

        return null;
    }

    private void FillDirectory(TreeNode parent, string path)
    {
        var snapshot = ReadDirectorySnapshot(path, CancellationToken.None, null);
        var groups = CreateDirectoryGroups(parent, snapshot);

        if (groups is null)
            return;

        foreach (string directory in snapshot.Directories)
            parent.Nodes.Add(CreateDirectoryNode(directory));

        foreach (string file in snapshot.Files)
            AddFileNode(groups, file);

        ExpandDirectoryGroups(groups);
        QueuePackedEntries(groups, snapshot.Files, _archiveRefresh.Token);
    }

    private async Task FillPackedEntriesAsync(
        Dictionary<string, TreeNode> groups,
        (string Path, string? Password)[] archives,
        CancellationToken cancellationToken,
        IProgress<WorkingDirectoryRefreshProgress>? progress = null,
        bool loadSelectionDirectories = true)
    {
        try
        {
            // Serialize scans across expanded folders and refreshes. AssetsFile buffers payloads;
            // only one archive is loaded at a time, off the UI thread, without runtime registration.
            if (archives.Length == 0)
                return;

            progress?.Report(new("Waiting for archive readers…"));
            await _archiveGate.WaitAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                for (int archiveIndex = 0; archiveIndex < archives.Length; archiveIndex++)
                {
                    var (archivePath, password) = archives[archiveIndex];
                    cancellationToken.ThrowIfCancellationRequested();
                    progress?.Report(new($"Reading archive {archiveIndex + 1} of {archives.Length}: {archivePath}…"));

                    try
                    {
                        var entries = await Task.Run(
                            () =>
                            {
                                // Sharing flags alone cannot coexist with an exclusive writer on Windows.
                                // Studio saves use RunWithoutArchiveReadsAsync to drain this handle first.
                                using var stream = new FileStream(
                                    archivePath,
                                    FileMode.Open,
                                    FileAccess.Read,
                                    FileShare.ReadWrite | FileShare.Delete);

                                ArchiveOpened?.Invoke(archivePath);

                                return AssetsFile.ReadEntryIndex(stream, password, cancellationToken)
                                    .OrderBy(entry => entry.AssetName, StringComparer.OrdinalIgnoreCase)
                                    .ThenBy(entry => entry.AssetType)
                                    .Select(entry => new PackedAssetNodeIdentity(
                                        Path.GetFullPath(archivePath),
                                        entry.AssetType,
                                        entry.AssetName))
                                    .ToArray();
                            },
                            cancellationToken).ConfigureAwait(false);

                        await PublishPackedEntriesAsync(groups, archivePath, entries, progress,
                            loadSelectionDirectories, cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception ex) when
                        (ex is IOException or InvalidDataException or UnauthorizedAccessException or SharpZipBaseException)
                    {
                        if (!cancellationToken.IsCancellationRequested)
                            await OnUiAsync(
                                () => _log($"Warning: Cannot browse archive {archivePath}: {ex.Message}"),
                                cancellationToken).ConfigureAwait(false);
                    }
                }
            }
            finally
            {
                _archiveGate.Release();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private async Task OnUiAsync(Action action, CancellationToken cancellationToken, bool yieldAfterBatch = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));

        _uiContext.Post(
            _ =>
            {
                if (cancellationToken.IsCancellationRequested)
                    return;

                try
                {
                    action();
                    // WinForms drains all callbacks posted to its synchronization window at once.
                    // Complete a batch on the panel's own window so the pump can dispatch earlier
                    // messages to other windows before the worker posts the next batch.
                    if (yieldAfterBatch && IsHandleCreated)
                        BeginInvoke(() => completion.TrySetResult());
                    else
                        completion.TrySetResult();
                }
                catch (Exception ex)
                {
                    completion.TrySetException(ex);
                }
            },
            null);

        await completion.Task.ConfigureAwait(false);
    }

    internal async Task<T> RunArchiveReadAsync<T>(Func<Task<T>> read, CancellationToken cancellationToken)
    {
        await _archiveGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            return await read().ConfigureAwait(false);
        }
        finally
        {
            _archiveGate.Release();
        }
    }

    // Serialize saves and CLI mutations with active readers, including cancelled scans that still hold a handle.
    internal async Task<T> RunWithoutArchiveReadsAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
    {
        _archiveRefresh.Cancel();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        await _archiveGate.WaitAsync(linked.Token);

        try
        {
            linked.Token.ThrowIfCancellationRequested();
            return await action();
        }
        finally
        {
            _archiveGate.Release();
        }
    }

    /// <summary>Offers creation only for real type groups directly beneath a directory node.</summary>
    internal bool PrepareCategoryMenu(TreeNode node)
    {
        _categoryMenu.Close();
        _menuCategoryFormat = null;
        _menuCategoryDirectory = null;

        if (node.Tag is not null || node.Parent?.Tag is not DirectoryInfo directory)
            return false;

        var category = _categories.FirstOrDefault(item => item.Key == node.Name);

        if (category.Key is null || !string.Equals(category.Label, node.Text, StringComparison.Ordinal))
            return false;

        string? label = category.Key switch
        {
            "gaf" => "Asset File",
            "gts" => "Tilesheet",
            "gani" => ToolingBranding.GaniMenuText + " File",
            "gscn" => "Scene",
            "gspr" => "Sprite",
            "gsnd" => "Sound",
            _ => _pluginCategories.GetValueOrDefault(category.Key)?.ItemName
        };

        if (label is null)
            return false;

        _fileMenu.Close();
        _menuPath = null;
        _menuPacked = null;
        _menuCategoryFormat = category.Key;
        _menuCategoryDirectory = directory.FullName;
        _categoryMenu.Items[0].Text = "Add New " + label;
        Tree.SelectedNode = node;
        return true;
    }

    private static bool IsGaf(string path) => Path.GetExtension(path).Equals(".gaf", StringComparison.OrdinalIgnoreCase);

    internal bool PrepareFileMenu(TreeNode node)
    {
        _categoryMenu.Close();
        _menuCategoryFormat = null;
        _menuCategoryDirectory = null;
        _fileMenu.Close();
        _menuPath = null;
        _menuPacked = null;
        _renameFileItem.Visible = false;
        _unpackItem.Visible = false;
        _addToGafItem.Visible = false;
        Tree.SelectedNode = node;

        if (node.Tag is PackedAssetNodeIdentity packed)
        {
            _menuPacked = packed;
            _fileMenu.Items[0].Visible = StudioDocument.FormatFor(packed.AssetType) is not null;
            _fileMenu.Items[1].Visible = false;

            return true;
        }

        if (node.Tag is not string path)
            return false;

        _menuPath = path;
        bool exists = File.Exists(path);
        _renameFileItem.Visible = exists;
        _unpackItem.Visible = exists && IsGaf(path);
        _addToGafItem.Visible = exists && !AssetArchiveFormat.IsArchive(path);
        _fileMenu.Items[0].Visible = ResolveFormat(path) is not null;
        _fileMenu.Items[1].Visible = !IsGaf(path);

        return true;
    }

    internal void ActivateNode(TreeNode node)
    {
        if (node.Tag is PackedAssetNodeIdentity packed && StudioDocument.FormatFor(packed.AssetType) is not null)
            PackedFileActivated?.Invoke(packed);
        else if (node.Tag is string path && ResolveFormat(path) is not null)
            FileActivated?.Invoke(path);
    }

    internal ContextMenuStrip FileMenu => _fileMenu;
    internal ContextMenuStrip CategoryMenu => _categoryMenu;

    internal void ApplyIconSize(NavigationIconSize size) => _sizing.Apply(size);

    private static void SetFolderIcon(TreeNode? node, bool expanded)
    {
        // Only folder/category artwork switches. The root is branded and Misc has its own icon.
        if (node?.ImageKey is not ("directory" or "directory-open"))
            return;

        string key = expanded ? "directory-open" : "directory";
        node.ImageKey = key;
        node.SelectedImageKey = key;
    }

    private ImageList CreateImages(int pixels)
    {
        var images = new ImageList { ImageSize = new Size(pixels, pixels), ColorDepth = ColorDepth.Depth32Bit };

        try
        {
            // The same embedded .ico is also used for Studio's window/taskbar icon.
            using (var applicationIcon = ToolingBranding.CreateIcon())
            using (var scaledIcon = new Icon(applicationIcon, new Size(pixels, pixels)))
            using (var bitmap = scaledIcon.ToBitmap())
            {
                images.Images.Add("application", bitmap);
                // ImageList must own its native copy before the temporary bitmap is disposed.
                _ = images.Handle;
            }

            AddSharedIcon(images, "directory", "icons8-folder.png");
            AddSharedIcon(images, "directory-open", "icons8-opened-folder.png");
            AddSharedIcon(images, "misc-image", AssetTypeIcons.FileName(AssetTypes.Image));
            AddSharedIcon(images, "misc-audio", AssetTypeIcons.FileName(AssetTypes.Audio));
            AddSharedIcon(images, "misc-video", AssetTypeIcons.FileName(AssetTypes.Video));
            AddSharedIcon(images, "misc-document", "icons8-create-document.png");

            foreach (var category in _categories)
                AddIcon(
                    images,
                    category.Key,
                    category.Glyph,
                    category.Color);

            return images;
        }
        catch
        {
            images.Dispose();
            throw;
        }
    }

    private static void AddSharedIcon(ImageList images, string key, string fileName)
    {
        using var bitmap = ToolingIconResources.CreateBitmap(IconProvider.Icons8, fileName, images.ImageSize.Width);
        images.Images.Add(key, bitmap);

        // Materialize the native copy before disposing the source bitmap.
        _ = images.Handle;
    }

    private void AddIcon(
        ImageList images,
        string key,
        string glyph,
        Color color)
    {
        using var bitmap = StudioFileTypeIcons.CreateFileTypeBitmap(
            images.ImageSize.Width,
            key,
            glyph,
            color,
            _pluginCategories.GetValueOrDefault(key)?.AssetType);

        images.Images.Add(key, bitmap);

        // Materialize the native copy before disposing the source bitmap.
        _ = images.Handle;
    }

    private void ShowOpenWithDialog(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException("The file no longer exists.", path);

        var info = new OpenAsInfo { File = path, Flags = 0x00000004 }; // OAIF_EXEC
        int result = SHOpenWithDialog(Handle, ref info);

        if (result != unchecked((int)0x800704C7)) // HRESULT_FROM_WIN32(ERROR_CANCELLED)
            Marshal.ThrowExceptionForHR(result);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OpenAsInfo
    {
        /// <summary>Full file path passed to the Windows Open With dialog.</summary>
        [MarshalAs(UnmanagedType.LPWStr)] public string File;

        /// <summary>Optional file-class name for the Windows Open With dialog; null uses the file path.</summary>
        [MarshalAs(UnmanagedType.LPWStr)] public string? Class;

        /// <summary>Native Open With behavior flags passed to the shell.</summary>
        public uint Flags;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHOpenWithDialog(IntPtr parent, ref OpenAsInfo info);

    /// <summary>Cancels pending archive work and releases the browser's menus, images, and child controls.</summary>
    /// <param name="disposing">Whether to release managed resources as well as native control resources.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _archiveRefresh.Cancel();
            _archiveRefresh.Dispose();
            _lifetime.Cancel();
            _lifetime.Dispose();
            _fileMenu.Dispose();
            _categoryMenu.Dispose();
            _sizing.Dispose();
        }

        base.Dispose(disposing);
    }
}
