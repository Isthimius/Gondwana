using Gondwana.Assets;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Physics.Collisions;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

public sealed partial class SceneEditorControl : ISpritePlacementVisualSource
{
    private readonly Dictionary<ResourceAddress, SpriteTilesheetSource> _placementFrameSources = [];
    private SpritePlacementProperties? _modalPlacementProperties;

    bool ISpritePlacementVisualSource.IsCurrent(SpritePlacementProperties properties) =>
        !IsDisposed && !Disposing &&
        (properties is CollectionSpriteProperties { IsEditing: true } ||
         ReferenceEquals(_modalPlacementProperties, properties) ||
         ReferenceEquals(_properties.SelectedObject, properties) &&
         CurrentSpritePlacement(new SpritePlacementNode(properties.LayerDefinition, properties.PlacementDefinition)) is not null);

    ThumbnailChoices ISpritePlacementVisualSource.Frames(
        SpritePlacementProperties properties,
        SpriteFrameDefinition? current) =>
        new SpritePlacementFrameChoices(PlacementFrameSources(properties), current);

    FramePreview? ISpritePlacementVisualSource.FramePreview(
        SpritePlacementProperties properties,
        SpriteFrameDefinition? frame)
    {
        if (frame is null)
            return null;

        var matching = PlacementFrameSources(properties)
            .Where(source => string.Equals(source.Definition.Name, frame.Tilesheet, StringComparison.Ordinal))
            .Take(2).ToArray();

        return matching.Length == 1 ? SpritePlacementFrameChoices.Preview(matching[0], frame) : null;
    }

    CollisionAdjust? ISpritePlacementVisualSource.FrameInsets(SpritePlacementProperties properties)
    {
        if (properties.Frame is not { } frame)
            return null;

        var matching = PlacementFrameSources(properties)
            .Where(source => string.Equals(source.Definition.Name, frame.Tilesheet, StringComparison.Ordinal))
            .Take(2).ToArray();

        if (matching.Length != 1 || !matching[0].TryResolve(frame, out var region, out _) || region is null)
            return null;

        var local = region.Frames.FirstOrDefault(item => item.XTile == frame.XTile && item.YTile == frame.YTile);
        return local?.CollisionAdjust ?? region.CollisionAdjust;
    }

    private IReadOnlyList<SpriteTilesheetSource> PlacementFrameSources(SpritePlacementProperties properties)
    {
        if (properties.TemplateDefinition is not { } template)
            return [];

        string directory = properties.TemplateAddress?.Resource.BaseDirectory ?? Document.BaseDirectory;
        var found = new List<SpriteTilesheetSource>();

        foreach (var source in template.TilesheetSources)
        {
            if (string.IsNullOrWhiteSpace(source.Tilesheet))
                continue;

            try
            {
                var address = SpritePreviewAddress(
                    directory,
                    AssetTypes.TilesheetDefinition,
                    source.Tilesheet,
                    source.Kind == SpriteTilesheetSourceKind.PackedDefinitionFile,
                    source.GtsPath,
                    source.AssetsFilePath,
                    source.AssetEntryName);

                if (!_placementFrameSources.TryGetValue(address, out var sheet))
                {
                    sheet = SpriteTilesheetSource.LoadResource(address.Resource, address.Member, _packages);
                    _placementFrameSources.Add(address, sheet);
                }

                found.Add(sheet);
            }
            catch (Exception ex) when (IsAuthoringException(ex))
            {
                // An unresolved source remains visible as an unavailable selection,
                // rather than risking an edit to a different GTS definition.
            }
        }

        return found;
    }

    private void ClearPlacementFrameSources()
    {
        foreach (var source in _placementFrameSources.Values)
            source.Dispose();

        _placementFrameSources.Clear();
    }

    /// <summary>Expose template inheritance through the native property context menu.</summary>
    private static void AttachPlacementResetMenu(PropertyGrid grid)
    {
        var menu = new ContextMenuStrip { ShowItemToolTips = true };
        menu.Opening += (_, e) =>
        {
            menu.Items.Clear();

            if (grid.SelectedObject is not SpritePlacementProperties properties)
            {
                e.Cancel = true;
                return;
            }

            var item = grid.SelectedGridItem;

            // Width/Height and frame-address children reset their owning override.
            while (item is not null &&
                   (item.PropertyDescriptor is not { } descriptor ||
                    !SpritePlacementProperties.CanResetToTemplate(descriptor.Name)))
                item = item.Parent;

            if (item?.PropertyDescriptor?.Name is not { } property)
            {
                e.Cancel = true;
                return;
            }

            bool overridden = properties.CanInherit(property);
            var reset = menu.Items.Add("Reset to template", null, (_, _) =>
            {
                properties.Inherit(property);
                grid.Refresh();
            });
            reset.Enabled = overridden;
            reset.ToolTipText = overridden
                ? $"Restore {property} from the referenced SpriteTemplate."
                : $"{property} already inherits its value from the SpriteTemplate.";
            ToolingAppearance.Apply(menu);
        };
        grid.ContextMenuStrip = menu;
        SpritePlacementOverrideAdornment.Attach(grid);
        grid.Disposed += (_, _) => menu.Dispose();
    }
}
