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
        ShowNodeToolTips = true,
        AccessibleName = "Animation sources and keys"
    };

    private AnimationDefinition? _animationSourceOwner;
    private string? _animationSourceDirectory;
    private string? _animationDropError;
    private AnimationSourceEntry[] _animationSources = [];

    private void ConfigureAnimationSourceTree()
    {
        SourceNavigationNode.Attach(_animationSourceTree, address => OpenSourceRequested?.Invoke(address));
        NavigationSizing.Attach(_animationSourceTree, AnimationSourceBrowser<AnimationDefinition>.CreateTreeImages);
        SourcePaneDrop.Attach(_animationSourceTree, AssetTypes.AnimationDefinition, _packages,
            () => CaptureSourceDropTarget(() => Definition.AnimationSources),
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

    private ToolStrip BuildAnimationToolbar()
    {
        var bar = new PaneToolStrip("GaniAnimationsToolbar");
        bar.AddCommand("Add GANI…", ToolbarGlyphs.EditingCommand.Add, (_, _) => ChooseAnimationSources(), true);
        bar.AddCommand("Add from GAF…", ToolbarGlyphs.EditingCommand.GafImage, (_, _) =>
            PackedResourcePicker.PickAndApply(this, _packages, Document.BaseDirectory,
                AssetTypes.AnimationDefinition, AddPackedAnimationSource), true);
        bar.AddCommand("Remove", ToolbarGlyphs.EditingCommand.Remove, (_, _) => RemoveSelectedAnimationSources());
        return bar;
    }

    private void ChooseAnimationSources()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "Gondwana animations|*.gani",
            Multiselect = true,
            InitialDirectory = Document.BaseDirectory
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            AddAnimationSources(dialog.FileNames);
        }
        catch (Exception ex) when (AnimationNextCyclePropertySource.IsPreviewException(ex))
        {
            ShowError(ex);
        }
    }

    /// <summary>Adds the members of loose GANI files to the selected animation's next-cycle sources.</summary>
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
        if (_animationSourceTree.SelectedNode is not { } selected)
            return;

        var references = selected.Tag is AnimationSourceEntry entry
            ? [entry.Reference]
            : selected.Nodes.Cast<TreeNode>().Select(node => ((AnimationSourceEntry)node.Tag!).Reference).ToArray();

        using var edit = Document.History.BeginTransaction("Remove animation sources");

        foreach (var reference in references)
            Document.RemoveAnimationSource(reference);

        edit.Commit();
    }

    private void RefreshAnimationSources()
    {
        if (ReferenceEquals(_animationSourceOwner, Definition) && _animationSourceDirectory == Document.BaseDirectory &&
            Definition.AnimationSources.Select(AnimationSourceSnapshot.Capture).SequenceEqual(_animationSources.Select(entry => entry.Snapshot)))
            return;

        var resolver = new AuthoringResourceResolver(_packages);
        var owner = Definition;
        var directory = Document.BaseDirectory;
        var membersByResource = new Dictionary<AuthoringResource, ILookup<string, AnimationDefinition>>();
        var entries = owner.AnimationSources.Select(reference =>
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
            catch (Exception ex) when (AnimationNextCyclePropertySource.IsPreviewException(ex))
            {
                return new AnimationSourceEntry(reference, resource, null, ex.Message);
            }
        }).ToArray();

        _animationSourceOwner = owner;
        _animationSourceDirectory = directory;
        _animationSources = entries;
        _animationSourceTree.BeginUpdate();

        try
        {
            _animationSourceTree.Nodes.Clear();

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
                        ToolTipText = entry.Error ?? root.ToolTipText
                    });
                }

                root.Expand();
            }
        }
        finally
        {
            _animationSourceTree.EndUpdate();
        }
    }
}
