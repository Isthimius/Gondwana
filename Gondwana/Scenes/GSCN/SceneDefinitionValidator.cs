using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Physics.Collisions;
using Gondwana.Serialization;

namespace Gondwana.Scenes.GSCN;

/// <summary>
/// Provides deterministic validation for GSCN authoring data without constructing runtime scenes.
/// </summary>
public static class SceneDefinitionValidator
{
    private static readonly string[] StandardGroups =
        ["WorldStatic", "Actors", "Projectiles", "Triggers"];

    private static readonly string[] StandardProfiles =
    [
        CollisionProfileNames.World, CollisionProfileNames.Actor, CollisionProfileNames.Projectile,
        CollisionProfileNames.Sensor
    ];

    /// <summary>
    /// Validates scene, layer, tile, frame, collision and navigation metadata.
    /// </summary>
    /// <param name="definition">The persisted definition to process.</param>
    /// <returns>The validation errors; an empty collection indicates that validation passed.</returns>
    public static IReadOnlyList<string> Validate(SceneDefinition definition) =>
        [.. ValidateRuntime(definition), .. ValidateAuthoring(definition)];

    /// <summary>Validates runtime data only. Registered dependencies are checked during materialization.</summary>
    /// <param name="definition">The definition to inspect; optional authoring sources are ignored.</param>
    /// <returns>Runtime structural diagnostics, without filesystem access.</returns>
    public static IReadOnlyList<string> ValidateRuntime(SceneDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var errors = new List<string>();

        var knownGroups = new HashSet<string>(StandardGroups, StringComparer.OrdinalIgnoreCase);
        var definedGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var group in definition.CollisionGroups ?? [])
        {
            if (string.IsNullOrWhiteSpace(group))
            {
                errors.Add("CollisionGroups contains an empty name.");
                continue;
            }

            if (!definedGroups.Add(group))
                errors.Add($"Collision group '{group}' is duplicated.");

            knownGroups.Add(group);
        }

        var knownProfiles = new HashSet<string>(StandardProfiles, StringComparer.OrdinalIgnoreCase);
        var definedProfiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var profile in definition.CollisionProfiles ?? [])
        {
            if (profile is null)
            {
                errors.Add("CollisionProfiles contains a null entry.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(profile.Name))
                errors.Add("CollisionProfiles contains a profile with an empty name.");
            else
            {
                if (!definedProfiles.Add(profile.Name))
                    errors.Add($"Collision profile '{profile.Name}' is duplicated.");

                knownProfiles.Add(profile.Name);
            }

            if (string.IsNullOrWhiteSpace(profile.CollisionGroup))
                errors.Add($"Collision profile '{profile.Name}' has an empty CollisionGroup.");
            else if (!knownGroups.Contains(profile.CollisionGroup))
                errors.Add($"Collision profile '{profile.Name}' references unknown group '{profile.CollisionGroup}'.");

            foreach (var group in profile.CollidesWith ?? [])
            {
                if (!knownGroups.Contains(group))
                    errors.Add($"Collision profile '{profile.Name}' references unknown CollidesWith group '{group}'.");
            }
        }

        var navigationProfiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var profile in definition.NavigationProfiles ?? [])
        {
            if (profile is null)
            {
                errors.Add("NavigationProfiles contains a null entry.");
                continue;
            }

            errors.AddRange(profile.GetValidationErrors());

            if (!string.IsNullOrWhiteSpace(profile.Name) && !navigationProfiles.Add(profile.Name))
                errors.Add($"Navigation profile '{profile.Name}' is duplicated.");
        }

        var spriteIds = new HashSet<Guid>();
        var layerIds = new HashSet<string>(StringComparer.Ordinal);
        int layerIndex = 0;

        foreach (var layer in definition.Layers ?? [])
        {
            if (layer is null)
            {
                errors.Add($"Layers contains a null entry at index {layerIndex++}.");
                continue;
            }

            var label = string.IsNullOrWhiteSpace(layer.ID)
                ? $"Layer #{layerIndex}"
                : $"Layer '{layer.ID}'";

            if (!string.IsNullOrWhiteSpace(layer.ID) && !layerIds.Add(layer.ID))
                errors.Add($"{label}: duplicate ID.");

            if (layer.Columns < 0 || layer.Rows < 0)
                errors.Add($"{label}: Columns and Rows cannot be negative.");

            if (layer.TileWidth <= 0 || layer.TileHeight <= 0)
                errors.Add($"{label}: TileWidth and TileHeight must be positive.");

            if (!float.IsFinite(layer.Parallax))
                errors.Add($"{label}: Parallax must be finite.");

            if (!Enum.IsDefined(layer.CoordinateSystemType))
                errors.Add($"{label}: unknown coordinate system type '{layer.CoordinateSystemType}'.");

            if (string.IsNullOrWhiteSpace(layer.DefaultTileCollisionProfile))
                errors.Add($"{label}: DefaultTileCollisionProfile cannot be empty.");
            else if (!knownProfiles.Contains(layer.DefaultTileCollisionProfile))
                errors.Add($"{label}: unknown default collision profile '{layer.DefaultTileCollisionProfile}'.");

            var coordinates = new HashSet<(int X, int Y)>();

            foreach (var tile in layer.Tiles ?? [])
            {
                if (tile is null)
                {
                    errors.Add($"{label}: Tiles contains a null entry.");
                    continue;
                }

                var tileLabel = $"{label}, tile ({tile.X}, {tile.Y})";

                if (!coordinates.Add((tile.X, tile.Y)))
                    errors.Add($"{tileLabel}: duplicate tile entry.");

                if (tile.X < 0 || tile.Y < 0 || tile.X >= layer.Columns || tile.Y >= layer.Rows)
                    errors.Add($"{tileLabel}: coordinates are outside the layer grid.");

                if (!Enum.IsDefined(tile.Transform))
                    errors.Add($"{tileLabel}: unknown tile transform '{tile.Transform}'.");

                if (tile.Navigation?.GetValidationError() is { } navigationError)
                    errors.Add($"{tileLabel}: {navigationError}");

                if (!Enum.IsDefined(tile.CollisionType))
                    errors.Add($"{tileLabel}: unknown collision type '{tile.CollisionType}'.");

                if (!string.IsNullOrWhiteSpace(tile.CollisionProfileName) &&
                    !knownProfiles.Contains(tile.CollisionProfileName))
                {
                    errors.Add($"{tileLabel}: unknown collision profile '{tile.CollisionProfileName}'.");
                }

                if (tile.Frame is { } frame)
                {
                    if (string.IsNullOrWhiteSpace(frame.Tilesheet))
                        errors.Add($"{tileLabel}: frame Tilesheet cannot be empty.");

                    if (string.IsNullOrWhiteSpace(frame.RegionName))
                        errors.Add($"{tileLabel}: frame RegionName cannot be empty.");

                    if (frame.XTile < 0 || frame.YTile < 0)
                        errors.Add($"{tileLabel}: frame coordinates cannot be negative.");
                }

                bool hasAnimationKey =
                    !string.IsNullOrWhiteSpace(tile.AnimationKey);

                if (tile.AnimationKey is not null && !hasAnimationKey)
                    errors.Add($"{tileLabel}: AnimationKey cannot be empty.");

                if (tile.StartAnimation && !hasAnimationKey)
                    errors.Add($"{tileLabel}: StartAnimation requires an AnimationKey.");
            }

            foreach (var placement in layer.Sprites ?? [])
            {
                if (placement is null)
                {
                    errors.Add($"{label}: null sprite placement.");
                    continue;
                }

                if (placement.Id != Guid.Empty && !spriteIds.Add(placement.Id))
                    errors.Add($"{label}: duplicate sprite Id '{placement.Id}'.");

                if (!float.IsFinite(placement.Position.X) || !float.IsFinite(placement.Position.Y))
                    errors.Add($"{label}: sprite Position must be finite.");

                if (string.IsNullOrWhiteSpace(placement.TemplateKey))
                    errors.Add($"{label}: sprite placement requires a nonblank TemplateKey.");

                if (placement.Overrides is { } overrides)
                {
                    // Only an explicit assignment can be checked before loading the template.
                    var navigation = overrides.NavigationProfileName;

                    if (!string.IsNullOrWhiteSpace(navigation) && !navigationProfiles.Contains(navigation))
                        errors.Add($"{label}, sprite '{placement.Nickname ?? placement.TemplateKey}': unknown navigation profile '{navigation}'.");

                    // Structure can be checked without loading templates. Inherited animation may satisfy startup.
                    var baseline = new SpriteConfigurationDefinition { AnimationKey = "inherited" };
                    var settings = overrides.Apply(baseline);
                    // A cleared cycle can still inherit a machine. Only full materialization knows the template.
                    if (overrides.AnimationKeySpecified && overrides.AnimationKey is null && !overrides.AnimationStateMachineKeySpecified)
                        settings.StartAnimation = false;

                    SpriteDefinitionValidator.ValidateConfiguration(settings, label, errors,
                        allowInheritedStates: overrides.ValidStates is null ||
                            (overrides.ValidStates.Count == 0 && !overrides.AnimationStateMachineKeySpecified && overrides.AnimationKey is null));
                }
            }

            layerIndex++;
        }

        return errors;
    }

    /// <summary>Validates optional authoring source identities and locations without opening files.</summary>
    /// <param name="definition">The definition to inspect.</param>
    /// <returns>Authoring structural diagnostics.</returns>
    public static IReadOnlyList<string> ValidateAuthoring(SceneDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var errors = new List<string>();
        ValidateTilesheetSources(definition, errors);
        ValidateAnimationSources(definition, errors);
        ValidateSpriteSources(definition, errors);
        return errors;
    }

    private static void ValidateTilesheetSources(
        SceneDefinition definition,
        List<string> errors)
    {
        var tilesheetSources = definition.TilesheetSources ?? [];
        var names = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < tilesheetSources.Count; i++)
        {
            var source = tilesheetSources[i];
            var label = $"Tilesheet source {i}";

            if (source is null)
            {
                errors.Add($"{label}: source definition is null.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(source.Tilesheet))
                errors.Add($"{label}: tilesheet name is empty.");
            else if (!names.Add(source.Tilesheet))
                errors.Add($"{label}: duplicate source for tilesheet '{source.Tilesheet}'.");

            errors.AddRange(AuthoringSourceValidation.LocationErrors(
                (int)source.Kind,
                source.GtsPath,
                source.AssetsFilePath,
                source.AssetEntryName,
                label,
                "GTS"));
        }
    }

    private static void ValidateAnimationSources(
        SceneDefinition definition,
        List<string> errors)
    {
        var animationSources = definition.AnimationSources ?? [];
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var machines = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < animationSources.Count; i++)
        {
            var source = animationSources[i];
            var label = $"Animation source {i}";

            if (source is null)
            {
                errors.Add($"{label}: source definition is null.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(source.AnimationKey))
                errors.Add($"{label}: animation key is empty.");
            else if (!(source.IsStateMachine ? machines : keys).Add(source.AnimationKey))
                errors.Add($"{label}: duplicate source for animation '{source.AnimationKey}'.");

            errors.AddRange(AuthoringSourceValidation.LocationErrors(
                (int)source.Kind,
                source.GaniPath,
                source.AssetsFilePath,
                source.AssetEntryName,
                label,
                "GANI"));
        }
    }

    private static void ValidateSpriteSources(
        SceneDefinition definition,
        List<string> errors)
    {
        var spriteSources = definition.SpriteSources ?? [];
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < spriteSources.Count; i++)
        {
            var source = spriteSources[i];
            var label = $"Sprite source {i}";

            if (source is null)
            {
                errors.Add($"{label}: source definition is null.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(source.TemplateKey))
                errors.Add($"{label}: sprite key is empty.");
            else if (!keys.Add(source.TemplateKey))
                errors.Add($"{label}: duplicate source for sprite '{source.TemplateKey}'.");

            errors.AddRange(AuthoringSourceValidation.LocationErrors(
                (int)source.Kind,
                source.GsprPath,
                source.AssetsFilePath,
                source.AssetEntryName,
                label,
                "GSPR"));
        }
    }
}
