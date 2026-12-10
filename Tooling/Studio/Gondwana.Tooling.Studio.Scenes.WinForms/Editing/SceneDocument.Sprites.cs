using Gondwana.Assets;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Editing;
using Newtonsoft.Json;

namespace Gondwana.Tooling.Scenes.Editing;

public sealed partial class SceneDocument
{
    /// <summary>Associates one exact GSPR member without creating a placement. An existing identical source is unchanged.</summary>
    public bool AddSpriteSource(ResourceAddress template) => AddSpriteSources([template]) > 0;

    /// <summary>Associates exact GSPR members in one undo step, rejecting all conflicts before changing the document.</summary>
    public int AddSpriteSources(IEnumerable<ResourceAddress> templates)
    {
        ArgumentNullException.ThrowIfNull(templates);
        var addresses = Definition.SpriteSources.ToDictionary(
            source => source.TemplateKey,
            source => AuthoringResourceResolver.SceneSpriteSource(source, BaseDirectory),
            StringComparer.OrdinalIgnoreCase);
        var additions = new List<SceneSpriteSourceDefinition>();

        foreach (var template in templates)
        {
            ArgumentNullException.ThrowIfNull(template);

            if (template.Location.AssetType != AssetTypes.SpriteDefinition || string.IsNullOrWhiteSpace(template.Member))
                throw new ArgumentException("A sprite source requires an exact GSPR template member.", nameof(templates));

            var address = template with { FieldPath = null };

            if (addresses.TryGetValue(template.Member, out var existing))
            {
                if (existing != address)
                    throw new InvalidDataException($"Template '{template.Member}' already refers to a different GSPR source.");

                continue;
            }

            addresses.Add(template.Member, address);
            var path = Path.GetRelativePath(BaseDirectory, template.Location.Path);
            additions.Add(template.Location.AssetEntryName is { } entry
                ? SceneSpriteSourceDefinition.Packed(template.Member, path, entry)
                : SceneSpriteSourceDefinition.Loose(template.Member, path));
        }

        if (additions.Count == 0)
            return 0;

        using var edit = History.BeginTransaction(additions.Count == 1 ? "Add sprite source" : "Add sprite sources");

        foreach (var source in additions)
            History.Insert("Add sprite source", Definition.SpriteSources, Definition.SpriteSources.Count, source);

        edit.Commit();
        return additions.Count;
    }

    /// <summary>Counts placements using a template across every layer in the selected scene definition.</summary>
    public int SpriteSourceUseCount(string templateKey) => Definition.Layers.Sum(layer => layer.Sprites.Count(placement =>
        string.Equals(placement.TemplateKey, templateKey, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Removes an unused source association without changing placements or deleting its file.</summary>
    public bool RemoveSpriteSource(string templateKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateKey);
        var source = Definition.SpriteSources.SingleOrDefault(item =>
            string.Equals(item.TemplateKey, templateKey, StringComparison.OrdinalIgnoreCase));

        if (source is null)
            return false;

        int used = SpriteSourceUseCount(templateKey);

        if (used > 0)
            throw new InvalidOperationException($"Template '{source.TemplateKey}' is used by {used} placement(s). Remove those placements before removing its source.");

        return History.Remove("Remove sprite source", Definition.SpriteSources, source);
    }

    /// <summary>Places a fresh instance and records its GSPR address in the same undo step.</summary>
    public SpritePlacementDefinition PlaceTemplate(SceneLayerDefinition layer, ResourceAddress template, System.Drawing.PointF position)
    {
        if (!Definition.Layers.Contains(layer) || template.Location.AssetType != AssetTypes.SpriteDefinition ||
            string.IsNullOrWhiteSpace(template.Member) || !float.IsFinite(position.X) || !float.IsFinite(position.Y))
            throw new ArgumentException("A placement requires a destination layer, template member and finite coordinates.");

        using var edit = History.BeginTransaction("Place sprite template");
        AddSpriteSource(template);
        var placement = new SpritePlacementDefinition { Id = Guid.NewGuid(), TemplateKey = template.Member, Position = position };
        History.Insert("Place sprite", layer.Sprites, layer.Sprites.Count, placement);
        edit.Commit();
        return placement;
    }

    /// <summary>Duplicates one owned placement on the same layer with independent overrides and a fresh identity.</summary>
    public SpritePlacementDefinition DuplicatePlacement(
        SceneLayerDefinition layer,
        SpritePlacementDefinition placement,
        System.Drawing.PointF position)
    {
        if (!Definition.Layers.Contains(layer) || !layer.Sprites.Contains(placement) ||
            string.IsNullOrWhiteSpace(placement.TemplateKey) || !float.IsFinite(position.X) || !float.IsFinite(position.Y))
            throw new ArgumentException("Duplicating a sprite requires an owned placement, template key and finite coordinates.");

        var duplicate = new SpritePlacementDefinition
        {
            Id = Guid.NewGuid(),
            Nickname = placement.Nickname,
            TemplateKey = placement.TemplateKey,
            Position = position,
            Overrides = placement.Overrides is null
                ? null
                : JsonConvert.DeserializeObject<SpriteOverrideDefinition>(JsonConvert.SerializeObject(placement.Overrides))
        };
        History.Insert("Duplicate sprite placement", layer.Sprites, layer.Sprites.IndexOf(placement) + 1, duplicate);
        return duplicate;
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
