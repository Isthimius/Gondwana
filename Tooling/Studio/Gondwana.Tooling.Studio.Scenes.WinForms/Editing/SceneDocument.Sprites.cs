using Gondwana.Assets;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Editing;

namespace Gondwana.Tooling.Scenes.Editing;

public sealed partial class SceneDocument
{
    /// <summary>Places a fresh instance and records its GSPR address in the same undo step.</summary>
    public SpritePlacementDefinition PlaceTemplate(SceneLayerDefinition layer, ResourceAddress template, System.Drawing.PointF position)
    {
        if (!Definition.Layers.Contains(layer) || template.Location.AssetType != AssetTypes.SpriteDefinition ||
            string.IsNullOrWhiteSpace(template.Member) || !float.IsFinite(position.X) || !float.IsFinite(position.Y))
            throw new ArgumentException("A placement requires a destination layer, template member and finite coordinates.");

        var source = Definition.SpriteSources.SingleOrDefault(item =>
            string.Equals(item.TemplateKey, template.Member, StringComparison.OrdinalIgnoreCase));

        if (source is not null && AuthoringResourceResolver.SceneSpriteSource(source, BaseDirectory) != template with { FieldPath = null })
            throw new InvalidDataException($"Template '{template.Member}' already refers to a different GSPR source.");

        using var edit = History.BeginTransaction("Place sprite template");

        if (source is null)
        {
            var path = Path.GetRelativePath(BaseDirectory, template.Location.Path);
            var added = template.Location.AssetEntryName is { } entry
                ? SceneSpriteSourceDefinition.Packed(template.Member, path, entry)
                : SceneSpriteSourceDefinition.Loose(template.Member, path);
            History.Insert("Add template source", Definition.SpriteSources, Definition.SpriteSources.Count, added);
        }

        var placement = new SpritePlacementDefinition { Id = Guid.NewGuid(), TemplateKey = template.Member, Position = position };
        History.Insert("Place sprite", layer.Sprites, layer.Sprites.Count, placement);
        edit.Commit();
        return placement;
    }

    /// <summary>Adds an independent inline configuration to the selected layer.</summary>
    public SpritePlacementDefinition PlaceInline(SceneLayerDefinition layer, System.Drawing.PointF position,
        string? nickname = null, SpriteConfigurationDefinition? configuration = null)
    {
        if (!Definition.Layers.Contains(layer) || !float.IsFinite(position.X) || !float.IsFinite(position.Y))
            throw new ArgumentException("A placement requires an owned layer and finite coordinates.");

        var placement = new SpritePlacementDefinition
        {
            Id = Guid.NewGuid(),
            Position = position,
            Nickname = nickname,
            Configuration = configuration ?? new SpriteConfigurationDefinition()
        };

        History.Insert("Place inline sprite", layer.Sprites, layer.Sprites.Count, placement);
        return placement;
    }

    /// <summary>Removes the selected placement from its owning layer.</summary>
    public bool RemovePlacement(SceneLayerDefinition layer, SpritePlacementDefinition placement) =>
        Definition.Layers.Contains(layer) && History.Remove("Remove sprite placement", layer.Sprites, placement);

    /// <summary>Commits a placement edit, including a possible layer change, as one undo operation.</summary>
    public void UpdatePlacement(
        SceneLayerDefinition layer,
        SceneLayerDefinition destination,
        SpritePlacementDefinition placement,
        SpritePlacementDefinition values)
    {
        if (!Definition.Layers.Contains(layer) || !Definition.Layers.Contains(destination) || !layer.Sprites.Contains(placement))
            throw new InvalidOperationException("The destination layer or placement has changed.");

        using var edit = History.BeginTransaction("Edit sprite placement");
        Edit(placement, "Edit placement properties", () =>
        {
            placement.Nickname = values.Nickname;
            placement.Position = values.Position;
            placement.Configuration = values.Configuration;
            placement.Overrides = values.Overrides;
        });

        if (!ReferenceEquals(layer, destination))
        {
            History.Remove("Remove from original layer", layer.Sprites, placement);
            History.Insert("Move to destination layer", destination.Sprites, destination.Sprites.Count, placement);
        }

        edit.Commit();
    }
}
