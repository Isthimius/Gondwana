using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

internal readonly record struct AnimationSourceSnapshot(AnimationCycleSourceDefinition Reference, string Key,
    AnimationCycleSourceKind Kind, string? GaniPath, string? AssetsFilePath, string? AssetEntryName)
{
    internal static AnimationSourceSnapshot Capture(AnimationCycleSourceDefinition source) =>
        new(source, source.AnimationKey, source.Kind, source.GaniPath, source.AssetsFilePath, source.AssetEntryName);
}

internal sealed record AnimationSourceEntry(AnimationCycleSourceDefinition Reference, AuthoringResource? Resource,
    AnimationDefinition? Definition, string? Error)
{
    internal AnimationSourceSnapshot Snapshot { get; } = AnimationSourceSnapshot.Capture(Reference);

    internal string SourceText => Reference.AssetEntryName is { } entry
        ? $"{Path.GetFileName(Reference.AssetsFilePath)}/{entry}"
        : Path.GetFileName(Reference.GaniPath) ?? "(missing GANI path)";
}

public sealed partial class AnimationEditorControl
{
    private readonly TreeView _animationSourceTree = new()
    {
        Dock = DockStyle.Fill,
        HideSelection = false,
        LabelEdit = true,
        ShowNodeToolTips = true,
        AccessibleName = "Animation sources and keys"
    };

    private ToolStripButton _removeGaniReference = null!;
    private ToolStripButton _addCycle = null!;
    private ToolStripButton _removeCycle = null!;
    private string? _animationSourceDirectory;
    private string? _animationDropError;
    private AnimationSourceEntry[] _animationSources = [];
    private AnimationDefinition[] _selfDefinitions = [];
    private string[] _selfAnimationKeys = [];
    private string? _selfSourceText;
    private bool _rebuildingAnimationSourceTree;
    private AnimationDefinition? _previewedLocalCycle;

    private void ConfigureAnimationSourceTree()
    {
        SourceNavigationNode.Attach(_animationSourceTree, address => OpenSourceRequested?.Invoke(address));
        _animationSourceTree.BeforeLabelEdit += (_, e) => e.CancelEdit = e.Node?.Tag is not AnimationDefinition;
        _animationSourceTree.AfterLabelEdit += (_, e) =>
        {
            e.CancelEdit = true;

            if (e.Node?.Tag is not AnimationDefinition local || e.Label is null || e.Label.Trim() == local.Key)
                return;

            try
            {
                if (CommitMachineEdits())
                    Document.RenameDefinition(local, e.Label.Trim());
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidDataException)
            {
                ShowError(ex);
            }
        };
        _animationSourceTree.NodeMouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && e.Node?.Tag is AnimationDefinition && !e.Node.IsEditing && e.Node.Bounds.Contains(e.Location))
                e.Node.BeginEdit();
        };
        _animationSourceTree.KeyDown += (_, e) =>
        {
            if (e.KeyData == Keys.F2 && _animationSourceTree.SelectedNode is { Tag: AnimationDefinition } node)
            {
                node.BeginEdit();
                e.SuppressKeyPress = true;
            }
        };
        _animationSourceTree.BeforeSelect += (_, e) =>
        {
            if (!_rebuildingAnimationSourceTree && !Disposing && e.Node?.Tag is AnimationDefinition or AnimationSourceEntry)
                e.Cancel = !CommitFocusedProperties();
        };
        _animationSourceTree.AfterSelect += (_, e) =>
        {
            UpdateAnimationCommands();
            SelectAnimationNode(e.Node);
        };
        _animationSourceTree.NodeMouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && e.Node == _animationSourceTree.SelectedNode)
                SelectAnimationNode(e.Node);
        };
        NavigationSizing.Attach(_animationSourceTree, AnimationSourceBrowser<AnimationDefinition>.CreateTreeImages);
        SourcePaneDrop.Attach(_animationSourceTree, AssetTypes.AnimationDefinition, _packages,
            () => CaptureSourceDropTarget(() => Document.AnimationSources.Select(AnimationSourceSnapshot.Capture)),
            (address, resolver, ready) =>
            {
                var member = resolver.LoadAnimation(address.Resource, address.Member);
                return ready() && Document.AddAnimationSource(member.Key, address.Resource);
            },
            error =>
            {
                _animationDropError = error;
                UpdateValidation();
            });
    }

    private void SelectAnimationNode(TreeNode? node)
    {
        if (_rebuildingAnimationSourceTree || IsDisposed || Disposing ||
            _animationSourceTree.IsDisposed || _animationSourceTree.Disposing || _sourceTree.IsDisposed || _sourceTree.Disposing)
            return;

        if (node?.Tag is AnimationDefinition local)
        {
            if (ReferenceEquals(_previewedLocalCycle, local) && !_preview.IsShowingSourceFrame)
                return;

            SelectDefinition(local);

            if (IsDisposed || Disposing || _previewSession is not null || !ReferenceEquals(local, Definition))
                return;

            _previewedLocalCycle = local;
            _preview.StartCycle(local, ResolveFramePreview, local.Key, play: _preview.Visible);
        }
        else if (node?.Tag is AnimationSourceEntry entry && !ReferenceEquals(entry, _externalPreview))
            PreviewExternalAnimation(entry);
    }

    private ToolStrip BuildAnimationToolbar()
    {
        var bar = new PaneToolStrip("GaniAnimationsToolbar") { ShowItemToolTips = true };
        bar.AddCommand("Add GANI…", ToolbarGlyphs.EditingCommand.Add, (_, _) => ChooseAnimationSources(), true);
        bar.AddCommand("Add from GAF…", ToolbarGlyphs.EditingCommand.GafImage, (_, _) =>
            PackedResourcePicker.PickAndApply(this, _packages, Document.BaseDirectory,
                AssetTypes.AnimationDefinition, AddPackedAnimationSource), true);
        _removeGaniReference = bar.AddCommand("Remove gani reference", ToolbarGlyphs.EditingCommand.Remove, (_, _) => RemoveSelectedAnimationSources());
        bar.Items.Add(new ToolStripSeparator());
        _addCycle = bar.AddCommand("Add cycle", ToolbarGlyphs.EditingCommand.Add, (_, _) =>
        {
            if (CommitFocusedProperties())
                Document.AddDefinition();
        });

        _removeCycle = bar.AddCommand("Remove cycle", ToolbarGlyphs.EditingCommand.Remove, (_, _) =>
        {
            if (_animationSourceTree.SelectedNode?.Tag is AnimationDefinition cycle && CommitFocusedProperties())
                Document.RemoveDefinition(cycle);
        });
        AttachNodeMenu(_animationSourceTree, node =>
        {
            if (IsSelfRoot(node))
                return ("Add cycle", _addCycle);

            if (node.Tag is AnimationDefinition cycle)
                return ($"Remove {cycle.Key}", _removeCycle);

            return null;
        });
        UpdateAnimationCommands();
        return bar;
    }

    private static bool IsSelfRoot(TreeNode? node) => node is { Parent: null, Name: "self" } and not SourceNavigationNode;

    private void UpdateAnimationCommands()
    {
        var node = _animationSourceTree.SelectedNode;
        bool localCycle = node?.Tag is AnimationDefinition cycle && Document.Definitions.Contains(cycle);
        _addCycle.Enabled = IsSelfRoot(node) || localCycle;
        _removeCycle.Enabled = localCycle && Document.CanRemoveCycle;
        _removeGaniReference.Enabled = SelectedAnimationReferences().Any();
    }

    private IEnumerable<AnimationCycleSourceDefinition> SelectedAnimationReferences()
    {
        var node = _animationSourceTree.SelectedNode;

        if (node is not SourceNavigationNode)
            return [];

        var sources = Document.AnimationSources;

        if (node.Tag is AnimationSourceEntry entry)
            return sources.Contains(entry.Reference) ? [entry.Reference] : [];

        return node.Nodes.Cast<TreeNode>().Select(child => child.Tag).OfType<AnimationSourceEntry>()
            .Select(child => child.Reference).Where(sources.Contains);
    }

    private void ChooseAnimationSources()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = ToolingBranding.GaniFileFilter,
            Multiselect = true,
            InitialDirectory = Document.BaseDirectory
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            AddAnimationSources(dialog.FileNames);
        }
        catch (Exception ex) when (IsPreviewException(ex))
        {
            ShowError(ex);
        }
    }

    /// <summary>Adds the members of loose GANI files to this document's shared animation sources.</summary>
    public void AddAnimationSources(IEnumerable<string> paths)
    {
        using var edit = Document.History.BeginTransaction("Add animation sources");

        foreach (var path in paths)
        {
            var resource = new AuthoringResource(Path.GetFullPath(path), AssetTypes.AnimationDefinition);

            foreach (var member in AnimationDefinitionSerializer.Instance.LoadAll(resource.Path))
                Document.AddAnimationSource(member.Key, resource);
        }

        edit.Commit();
    }

    /// <summary>Adds the selected member of a typed GANI entry in a GAF.</summary>
    public void AddPackedAnimationSource(PackedResourceSelection selection)
    {
        selection.Validate(_packages, AssetTypes.AnimationDefinition);
        Document.AddAnimationSource(selection.Member!, selection.Resource);
    }

    private void RemoveSelectedAnimationSources()
    {
        var references = SelectedAnimationReferences().ToArray();

        if (references.Length == 0)
            return;

        using var edit = Document.History.BeginTransaction("Remove animation sources");

        foreach (var reference in references)
            Document.RemoveAnimationSource(reference);

        edit.Commit();
    }

    /// <summary>Mirrors the active Definition in the (self) tree without navigating external GANI nodes.</summary>
    private void SyncSelectedAnimationNode()
    {
        if (IsDisposed || Disposing || _animationSourceTree.IsDisposed || _animationSourceTree.Disposing)
            return;

        var self = _animationSourceTree.Nodes.Cast<TreeNode>()
            .FirstOrDefault(node => node.Name == "self");
        var selected = self?.Nodes.Cast<TreeNode>()
            .FirstOrDefault(node => ReferenceEquals(node.Tag, Document.SelectedDefinition));

        if (selected is null || ReferenceEquals(_animationSourceTree.SelectedNode, selected))
            return;

        // Reflect changes from the definition bar and machine tree without taking over their preview.
        _rebuildingAnimationSourceTree = true;

        try
        {
            _animationSourceTree.SelectedNode = selected;
        }
        finally
        {
            _rebuildingAnimationSourceTree = false;
        }
    }

    internal static bool IsPreviewException(Exception exception) => exception is IOException or InvalidDataException
        or ArgumentException or InvalidOperationException or NotSupportedException or UnauthorizedAccessException
        or OperationCanceledException or System.Runtime.InteropServices.ExternalException;

    private void RefreshAnimationSources()
    {
        string selfSourceText = Document.PackedLocation is { } packed
            ? $"{Path.GetFileName(packed.Path)}/{packed.AssetEntryName}"
            : Document.FilePath is { } path ? Path.GetFileName(path) : "(unsaved GANI)";
        var selfDefinitions = Document.Definitions.ToArray();
        var selfKeys = selfDefinitions.Select(member => member.Key).ToArray();

        if (_animationSourceDirectory == Document.BaseDirectory &&
            _selfSourceText == selfSourceText && _selfDefinitions.SequenceEqual(selfDefinitions) &&
            _selfAnimationKeys.SequenceEqual(selfKeys) &&
            Document.AnimationSources.Select(AnimationSourceSnapshot.Capture).SequenceEqual(_animationSources.Select(entry => entry.Snapshot)))
            return;

        var resolver = new AuthoringResourceResolver(_packages);
        var directory = Document.BaseDirectory;
        var membersByResource = new Dictionary<AuthoringResource, ILookup<string, AnimationDefinition>>();
        var entries = Document.AnimationSources.Select(reference =>
        {
            AuthoringResource? resource = null;

            try
            {
                resource = AuthoringResourceResolver.AnimationSource(reference, directory);
                if (!membersByResource.TryGetValue(resource, out var members))
                {
                    members = resolver.LoadAnimations(resource).ToLookup(member => member.Key, StringComparer.OrdinalIgnoreCase);
                    membersByResource.Add(resource, members);
                }

                var matches = members[reference.AnimationKey].ToArray();

                if (matches.Length == 1)
                    return new AnimationSourceEntry(reference, resource, matches[0], null);

                var error = matches.Length == 0 ? "Key not found" : "Ambiguous key";
                return new AnimationSourceEntry(reference, resource, null, $"{error} in {resource.Path}.");
            }
            catch (Exception ex) when (IsPreviewException(ex))
            {
                return new AnimationSourceEntry(reference, resource, null, ex.Message);
            }
        }).ToArray();

        _animationSourceDirectory = directory;
        _animationSources = entries;
        _selfSourceText = selfSourceText;
        _selfDefinitions = selfDefinitions;
        _selfAnimationKeys = selfKeys;
        _rebuildingAnimationSourceTree = true;
        _animationSourceTree.BeginUpdate();

        try
        {
            _animationSourceTree.Nodes.Clear();

            var selfRoot = new TreeNode(selfSourceText + " (self)")
            {
                Name = "self",
                ImageKey = "source",
                SelectedImageKey = "source",
                ToolTipText = Document.PackedLocation?.Path ?? Document.FilePath ?? "Current unsaved GANI document"
            };
            _animationSourceTree.Nodes.Add(selfRoot);

            foreach (var definition in selfDefinitions)
            {
                selfRoot.Nodes.Add(new TreeNode(definition.Key)
                {
                    Name = definition.Key,
                    ImageKey = "animation",
                    SelectedImageKey = "animation",
                    Tag = definition,
                    ToolTipText = $"{definition.Key} · Click to preview. Double-click or press F2 to rename."
                });
            }

            selfRoot.Expand();

            foreach (var group in entries.GroupBy(entry => (entry.Reference.GaniPath, entry.Reference.AssetsFilePath, entry.Reference.AssetEntryName)))
            {
                var first = group.First();
                var address = first.Resource is { } resource ? new ResourceAddress(resource) : null;
                var root = new SourceNavigationNode(first.SourceText, address)
                {
                    Name = first.SourceText,
                    ImageKey = "source",
                    SelectedImageKey = "source",
                    ToolTipText = first.Resource?.Path ?? first.Error ?? string.Empty
                };
                _animationSourceTree.Nodes.Add(root);

                foreach (var entry in group.OrderBy(item => item.Reference.AnimationKey, StringComparer.OrdinalIgnoreCase))
                {
                    string key = entry.Reference.AnimationKey;
                    var target = entry.Resource is { } memberResource ? new ResourceAddress(memberResource, key) : null;
                    root.Nodes.Add(new SourceNavigationNode(key, target)
                    {
                        Name = key,
                        ImageKey = "animation",
                        SelectedImageKey = "animation",
                        Tag = entry,
                        ToolTipText = entry.Error ?? (selfKeys.Contains(key, StringComparer.OrdinalIgnoreCase)
                            ? "Duplicate key in the current GANI. The local cycle takes precedence; rename the external key to use it separately."
                            : root.ToolTipText)
                    });
                }

                root.Expand();
            }
        }
        finally
        {
            _animationSourceTree.EndUpdate();
            _rebuildingAnimationSourceTree = false;
        }

        if (selfDefinitions.Length == 0)
            _animationSourceTree.SelectedNode = _animationSourceTree.Nodes["self"];
        else
            SyncSelectedAnimationNode();

        UpdateAnimationCommands();
    }
}
