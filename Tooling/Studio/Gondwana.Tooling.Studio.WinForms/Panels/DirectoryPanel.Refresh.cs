using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.WinForms.Documents;

namespace Gondwana.Tooling.Studio.WinForms.Panels;

public sealed partial class DirectoryPanel
{
    private const int RefreshBatchSize = 128;
    private const string UnloadedDirectory = "UnloadedDirectory";
    private static readonly AssetTypeMap DefaultTypes = AssetTypeMap.BuildDefault();

    private sealed record DirectorySnapshot(string Path, string[] Directories, string[] Files, string? Error = null);

    private CancellationTokenSource StartDirectoryRefresh(CancellationToken cancellationToken = default)
    {
        _archiveRefresh.Cancel();
        _archiveRefresh.Dispose();
        _archiveRefresh = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        _refreshPending = false;
        _fileMenu.Close();
        _categoryMenu.Close();
        _menuPath = null;
        _menuPacked = null;
        _menuCategoryFormat = null;
        _menuCategoryDirectory = null;
        return _archiveRefresh;
    }

    /// <summary>Refreshes a manual request without blocking directory reads or native tree publication.</summary>
    /// <remarks>Start on the UI thread. Unrelated subdirectories remain lazy.</remarks>
    internal async Task RefreshDirectoryAsync(
        IProgress<WorkingDirectoryRefreshProgress> progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(progress);

        if (IsDisposed || Disposing)
            return;

        string directory = WorkingDirectory;
        string[] paths = ActiveDirectoryChain(directory, _activeDocumentLocation?.Path);
        var previousRoots = Tree.Nodes.Cast<TreeNode>().ToArray();
        var previousSelection = Tree.SelectedNode;
        var previousTop = Tree.TopNode;
        var lifetime = _lifetime.Token;
        var refresh = StartDirectoryRefresh(cancellationToken);
        var token = refresh.Token;
        bool replacedTree = false;
        bool completed = false;

        try
        {
            var snapshots = await Task.Run(
                () =>
                {
                    var result = new List<DirectorySnapshot>();

                    foreach (string path in paths)
                    {
                        token.ThrowIfCancellationRequested();

                        if (result.Count > 0 && !result[^1].Directories.Contains(path, StringComparer.OrdinalIgnoreCase))
                            break;

                        result.Add(ReadDirectorySnapshot(path, token, progress));
                    }

                    return result.ToArray();
                },
                token).ConfigureAwait(false);

            var nodes = new Dictionary<string, TreeNode>(StringComparer.OrdinalIgnoreCase);
            var loaded = new List<(DirectorySnapshot Snapshot, Dictionary<string, TreeNode> Groups)>();
            int installed = 0;
            int total = snapshots.Sum(snapshot => snapshot.Directories.Length + snapshot.Files.Length);

            await OnUiAsync(
                () =>
                {
                    var root = new TreeNode(directory)
                    {
                        Tag = new DirectoryInfo(directory),
                        ImageKey = "application",
                        SelectedImageKey = "application"
                    };

                    Tree.BeginUpdate();

                    try
                    {
                        Tree.Nodes.Clear();
                        Tree.Nodes.Add(root);
                        nodes.Add(directory, root);
                        replacedTree = true;
                    }
                    finally
                    {
                        Tree.EndUpdate();
                    }
                },
                token).ConfigureAwait(false);

            foreach (var snapshot in snapshots)
            {
                TreeNode? parent = null;
                Dictionary<string, TreeNode>? groups = null;

                await OnUiAsync(
                    () =>
                    {
                        if (!nodes.TryGetValue(snapshot.Path, out parent))
                            return;

                        groups = CreateDirectoryGroups(parent, snapshot);

                        if (groups is not null)
                            loaded.Add((snapshot, groups));
                    },
                    token).ConfigureAwait(false);

                if (parent is null || groups is null)
                    continue;

                for (int offset = 0; offset < snapshot.Directories.Length + snapshot.Files.Length; offset += RefreshBatchSize)
                {
                    int start = offset;
                    int end = Math.Min(offset + RefreshBatchSize, snapshot.Directories.Length + snapshot.Files.Length);

                    await OnUiAsync(
                        () =>
                        {
                            Tree.BeginUpdate();

                            try
                            {
                                for (int index = start; index < end; index++)
                                {
                                    if (index < snapshot.Directories.Length)
                                    {
                                        string path = snapshot.Directories[index];
                                        var node = CreateDirectoryNode(path);
                                        parent.Nodes.Add(node);
                                        nodes[path] = node;
                                    }
                                    else
                                        AddFileNode(groups, snapshot.Files[index - snapshot.Directories.Length]);

                                    installed++;
                                }
                            }
                            finally
                            {
                                Tree.EndUpdate();
                            }

                            progress.Report(new("Updating working directory…", installed, total));
                        },
                        token, yieldAfterBatch: total > RefreshBatchSize).ConfigureAwait(false);
                }
            }

            await OnUiAsync(
                () =>
                {
                    foreach (var (_, groups) in loaded)
                        ExpandDirectoryGroups(groups);

                    Tree.Nodes[0].Expand();
                    SelectActiveDocumentNode(loadDirectories: false);
                },
                token).ConfigureAwait(false);

            foreach (var (snapshot, groups) in loaded)
            {
                Task scan = Task.CompletedTask;

                await OnUiAsync(
                    () => scan = QueuePackedEntries(groups, snapshot.Files, token, progress, loadSelectionDirectories: false),
                    token).ConfigureAwait(false);

                await scan.WaitAsync(token).ConfigureAwait(false);
            }

            await OnUiAsync(
                () =>
                {
                    SelectActiveDocumentNode(loadDirectories: false);
                    progress.Report(new("Working directory refreshed", 1, 1));
                    completed = true;
                },
                token).ConfigureAwait(false);
        }
        finally
        {
            try
            {
                await OnUiAsync(
                    () =>
                    {
                        if (IsDisposed || Disposing || !ReferenceEquals(_archiveRefresh, refresh))
                            return;

                        // This explicit refresh owns its deferred requests, including cancellation.
                        _refreshPending = false;

                        if (completed)
                            return;

                        refresh.Cancel();

                        if (!replacedTree)
                            return;

                        Tree.BeginUpdate();

                        try
                        {
                            Tree.Nodes.Clear();
                            Tree.Nodes.AddRange(previousRoots);
                            Tree.SelectedNode = previousSelection;

                            if (previousTop is not null)
                                Tree.TopNode = previousTop;
                        }
                        finally
                        {
                            Tree.EndUpdate();
                        }
                    },
                    lifetime).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
            {
            }
        }
    }

    private static string[] ActiveDirectoryChain(string root, string? activeFile)
    {
        var result = new List<string> { root };

        if (activeFile is null)
            return result.ToArray();

        string relative = Path.GetRelativePath(root, activeFile);

        if (relative is "." or ".." || Path.IsPathRooted(relative) ||
            relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            return result.ToArray();

        var segments = relative.Split(Path.DirectorySeparatorChar);
        string current = root;

        for (int index = 0; index < segments.Length - 1; index++)
        {
            current = Path.Combine(current, segments[index]);
            result.Add(current);
        }

        return result.ToArray();
    }

    private static DirectorySnapshot ReadDirectorySnapshot(
        string path,
        CancellationToken cancellationToken,
        IProgress<WorkingDirectoryRefreshProgress>? progress)
    {
        try
        {
            progress?.Report(new($"Scanning folder {path}…"));
            var directories = new List<string>();
            var files = new List<string>();

            foreach (var directory in new DirectoryInfo(path).EnumerateDirectories())
            {
                cancellationToken.ThrowIfCancellationRequested();

                if ((directory.Attributes & FileAttributes.ReparsePoint) == 0)
                    directories.Add(directory.FullName);
            }

            foreach (string file in Directory.EnumerateFiles(path))
            {
                cancellationToken.ThrowIfCancellationRequested();
                files.Add(file);

                if (files.Count % RefreshBatchSize == 0)
                    progress?.Report(new($"Scanning folder {path}… {files.Count:N0} files found"));
            }

            cancellationToken.ThrowIfCancellationRequested();
            return new(path, directories.OrderBy(Path.GetFileName).ToArray(),
                files.OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase).ToArray());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(path, [], [], ex.Message);
        }
    }

    private Dictionary<string, TreeNode>? CreateDirectoryGroups(TreeNode parent, DirectorySnapshot snapshot)
    {
        parent.Nodes.Clear();

        if (snapshot.Error is { } error)
        {
            parent.Nodes.Add("Cannot read directory: " + error);
            _log($"Warning: Cannot read {snapshot.Path}: {error}");
            return null;
        }

        var groups = _categories.ToDictionary(
            category => category.Key,
            category => new TreeNode(category.Label)
            {
                Name = category.Key,
                ToolTipText = category.Label,
                ImageKey = category.Key == "misc" ? "misc" : "directory",
                SelectedImageKey = category.Key == "misc" ? "misc" : "directory"
            });

        parent.Nodes.AddRange(_categories.Select(category => groups[category.Key]).ToArray());
        return groups;
    }

    private static TreeNode CreateDirectoryNode(string path)
    {
        var node = new TreeNode(Path.GetFileName(path))
        {
            Tag = new DirectoryInfo(path),
            ImageKey = "directory",
            SelectedImageKey = "directory"
        };

        node.Nodes.Add(new TreeNode("Expand to load…") { Name = UnloadedDirectory });
        return node;
    }

    private static bool IsUnloadedDirectory(TreeNode node) =>
        node.Nodes.Count == 1 && node.Nodes[0].Name == UnloadedDirectory;

    private static string FileImageKey(string group, string name, AssetTypes type = AssetTypes.Misc)
    {
        if (group != "misc")
            return group;

        // Typed entries can be extensionless. Only infer a type for loose or untyped files.
        if (type == AssetTypes.Misc)
            type = DefaultTypes.Infer(name, AssetTypes.Misc);

        return type switch
        {
            AssetTypes.Image or AssetTypes.Svg => "misc-image",
            AssetTypes.Audio => "misc-audio",
            AssetTypes.Video or AssetTypes.VideoDefinition => "misc-video",
            AssetTypes.Misc when Path.GetExtension(name).ToLowerInvariant() is
                ".txt" or ".md" or ".json" or ".xml" or ".csv" or ".yaml" or ".yml" or ".ini" or ".log" or ".cs" => "misc-document",
            _ => StudioDocument.FormatFor(type) ?? "misc"
        };
    }

    private static void AddFileNode(Dictionary<string, TreeNode> groups, string file)
    {
        string extension = Path.GetExtension(file).TrimStart('.').ToLowerInvariant();
        string key = StudioDocument.FormatFor(file) ?? (groups.ContainsKey(extension) ? extension : "misc");
        string image = FileImageKey(key, file);

        groups[key].Nodes.Add(new TreeNode(Path.GetFileName(file))
        {
            Tag = file,
            ToolTipText = file,
            ImageKey = image,
            SelectedImageKey = image
        });
    }

    private static void ExpandDirectoryGroups(Dictionary<string, TreeNode> groups)
    {
        foreach (var group in groups.Values)
        {
            group.Expand();
            SetFolderIcon(group, group.IsExpanded);
        }
    }

    private Task QueuePackedEntries(
        Dictionary<string, TreeNode> groups,
        string[] files,
        CancellationToken cancellationToken,
        IProgress<WorkingDirectoryRefreshProgress>? progress = null,
        bool loadSelectionDirectories = true)
    {
        var archives = files.Where(IsGaf)
            .Select(file => (Path: file, Password: KnownArchivePassword(file))).ToArray();
        var scan = FillPackedEntriesAsync(groups, archives, cancellationToken, progress, loadSelectionDirectories);
        PendingArchiveLoads = PendingArchiveLoads.IsCompleted ? scan : Task.WhenAll(PendingArchiveLoads, scan);
        return scan;
    }

    private async Task PublishPackedEntriesAsync(
        Dictionary<string, TreeNode> groups,
        string archivePath,
        PackedAssetNodeIdentity[] entries,
        IProgress<WorkingDirectoryRefreshProgress>? progress,
        bool loadSelectionDirectories,
        CancellationToken cancellationToken)
    {
        int completed = 0;

        var packedGroups = _pluginCategories
            .Where(pair => pair.Value.AssetType != AssetTypes.Misc && groups.ContainsKey(pair.Key))
            .ToDictionary(pair => pair.Value.AssetType, pair => pair.Key);

        foreach (var group in entries.GroupBy(entry =>
                     StudioDocument.FormatFor(entry.AssetType) ?? packedGroups.GetValueOrDefault(entry.AssetType, "misc")))
        {
            TreeNode? archiveNode = null;

            foreach (var batch in group.Chunk(RefreshBatchSize))
            {
                await OnUiAsync(
                    () =>
                    {
                        Tree.BeginUpdate();

                        try
                        {
                            if (archiveNode is null)
                            {
                                archiveNode = new TreeNode(Path.GetFileName(archivePath))
                                {
                                    ToolTipText = archivePath,
                                    ImageKey = "gaf",
                                    SelectedImageKey = "gaf"
                                };

                                groups[group.Key].Nodes.Add(archiveNode);
                            }

                            foreach (var entry in batch)
                            {
                                string image = FileImageKey(group.Key, entry.EntryName, entry.AssetType);
                                archiveNode.Nodes.Add(new TreeNode(entry.EntryName)
                                {
                                    Tag = entry,
                                    ToolTipText = $"Archive: {entry.ArchivePath}\nEntry: {entry.EntryName}\nAsset type: {entry.AssetType}",
                                    ImageKey = image,
                                    SelectedImageKey = image
                                });

                                completed++;
                            }

                            groups[group.Key].Expand();
                        }
                        finally
                        {
                            Tree.EndUpdate();
                        }

                        progress?.Report(new($"Updating archive {Path.GetFileName(archivePath)}…", completed, entries.Length));
                    },
                    cancellationToken, yieldAfterBatch: entries.Length > RefreshBatchSize).ConfigureAwait(false);
            }
        }

        await OnUiAsync(
            () =>
            {
                if (_activeDocumentLocation?.AssetEntryName is not null &&
                    string.Equals(_activeDocumentLocation.Path, archivePath, StringComparison.OrdinalIgnoreCase))
                    SelectActiveDocumentNode(loadSelectionDirectories);
            },
            cancellationToken).ConfigureAwait(false);
    }
}
