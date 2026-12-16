using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

namespace Gondwana.Tooling.Studio.Sprites.WinForms;

public sealed partial class SpriteEditorControl
{
    private ToolStrip BuildAnimationToolbar()
    {
        var bar = new PaneToolStrip("GsprAnimationsToolbar");
        bar.AddCommand("Add GANI…", ToolbarGlyphs.EditingCommand.Add, (_, _) => ChooseAnimationSources(), true);
        bar.AddCommand("Add from GAF…", ToolbarGlyphs.EditingCommand.GafImage, (_, _) =>
            PackedResourcePicker.PickAndApply(
                this, _packages, Document.BaseDirectory, AssetTypes.AnimationDefinition, AddPackedAnimationSource), true);
        bar.AddCommand("Remove", ToolbarGlyphs.EditingCommand.Remove, (_, _) => RemoveSelectedAnimationSource());
        bar.Items.Add("Sprite states…", null, (_, _) =>
        {
            var entry = SelectedTemplate;
            var sources = entry.AnimationSources.Where(s => s.IsStateMachine)
                .Select(s => StateMachineSource.From(s, Document.BaseDirectory));
            using var dialog = new SpriteStateDialog(_packages, Document.BaseDirectory, sources, entry);
            if (dialog.ShowDialog(this) == DialogResult.OK)
                Document.ApplyStates(dialog.Source, dialog.LocalNames ?? [], dialog.Initial);
        });
        return bar;
    }

    private void ChooseAnimationSources()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = ToolingBranding.GaniFileFilter,
            Multiselect = true,
            InitialDirectory = Document.BaseDirectory
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            TryLoad(() => AddAnimationSources(dialog.FileNames));
            UpdateValidation();
        }
    }

    private void RemoveSelectedAnimationSource()
    {
        var selected = _animationBrowser.SelectedSource;
        var keys = selected is not null
            ? [selected.Key]
            : _animationBrowser.SourceTree.SelectedNode?.Nodes.Cast<TreeNode>()
                .Select(node => (node.Tag as AnimationDefinition)?.Key).OfType<string>().ToArray() ?? [];

        using (var edit = Document.History.BeginTransaction("Remove animation sources"))
        {
            foreach (var key in keys)
                Document.RemoveAnimationSource(key);

            edit.Commit();
        }

        RefreshSelectedDefinition();
    }

    private SpriteTilesheetSource? AnimationFrameSource(AnimationDefinition animation, AnimationFrameDefinition frame)
    {
        var sources = animation.TilesheetSources.Any(source => source.Tilesheet == frame.Tilesheet)
            ? _machineSheets.GetValueOrDefault(animation) ?? _animationTilesheets.GetValueOrDefault(animation.Key) ?? []
            : _sources;
        var matches = sources.Where(source => source.Definition.Name == frame.Tilesheet).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private FramePreview? ResolveAnimationBrowserFrame(AnimationDefinition animation, AnimationFrameDefinition frame)
    {
        var source = AnimationFrameSource(animation, frame);

        return source?.Image is { } image && source.TryResolve(
            new() { Tilesheet = frame.Tilesheet, RegionName = frame.RegionName, XTile = frame.XTile, YTile = frame.YTile },
            out _, out var bounds)
            ? new FramePreview(image, bounds)
            : null;
    }

    internal TilesheetFrameDrag? CreateAnimationFrameDrag(AnimationDefinition animation, AnimationFrameDefinition frame) =>
        AnimationFrameSource(animation, frame) is { } source
            ? new(new ResourceAddress(source.Resource, source.Definition.Name), frame.RegionName, frame.XTile, frame.YTile)
            : null;

    private void ValidateAnimationFrames()
    {
        _animationFrameWarnings.Clear();

        foreach (var animation in _animationDefinitions)
        {
            foreach (var frame in animation.Frames)
            {
                var source = AnimationFrameSource(animation, frame);

                if (source is not null && source.TryResolve(
                        new() { Tilesheet = frame.Tilesheet, RegionName = frame.RegionName, XTile = frame.XTile, YTile = frame.YTile },
                        out _, out _))
                    continue;

                _animationFrameWarnings.Add($"GANI '{animation.Key}': frame '{frame.Tilesheet}:{frame.RegionName} " +
                    $"({frame.XTile},{frame.YTile})' is missing or ambiguous.");
            }
        }
    }

    private bool ImportAnimationDrop(ResourceAddress address, AuthoringResourceResolver resolver, Func<bool> ready)
    {
        if (!NeedsDropSource(address))
            return false;

        // Validate logical frames and declared dependencies before changing the selected definition.
        resolver.ResolveAnimation(new AnimationDrag(address), DeclaredTilesheet);

        if (!ready() || !NeedsDropSource(address))
            return false;

        using (var edit = Document.History.BeginTransaction("Add animation source"))
        {
            RegisterDropSource(address);
            edit.Commit();
        }

        RefreshSelectedDefinition();
        _animationBrowser.Select(address.Member);
        return true;
    }
}
