using Gondwana.Serialization;

namespace Gondwana.Drawing.Sprites.GSPR;

/// <summary>Non-mutating structural validation; authoring paths are never opened.</summary>
public static class SpriteDefinitionValidator
{
    /// <summary>
    /// Checks the definition and collects validation errors.
    /// </summary>
    /// <param name="definition">The persisted definition to process.</param>
    /// <returns>The validation errors; an empty collection indicates that validation passed.</returns>
    public static IReadOnlyList<string> Validate(SpriteDefinition definition) =>
        [.. ValidateRuntime(definition), .. ValidateAuthoring(definition)];

    /// <summary>Validates runtime data only. Registered dependencies are checked during materialization.</summary>
    /// <param name="definition">The definition to inspect; optional authoring sources are ignored.</param>
    /// <returns>Runtime structural diagnostics, without filesystem access.</returns>
    public static IReadOnlyList<string> ValidateRuntime(SpriteDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(definition.Key))
            errors.Add("A sprite template requires a non-empty Key.");

        ValidateConfiguration(definition, $"Sprite template '{definition.Key}'", errors);
        return errors;
    }

    /// <summary>Validates resolved sprite settings independently of a scene or a template registration.</summary>
    public static IReadOnlyList<string> ValidateConfiguration(SpriteConfigurationDefinition configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var errors = new List<string>();
        ValidateConfiguration(configuration, "Sprite", errors);
        return errors;
    }

    internal static void ValidateConfiguration(SpriteConfigurationDefinition sprite, string label, List<string> errors, bool allowInheritedStates = false)
    {
        // A default/unassigned frame is valid in the existing Sprite persistence contract.
        if (sprite.Frame is { } frame)
        {
            if (string.IsNullOrWhiteSpace(frame.Tilesheet))
                errors.Add($"{label}: Frame Tilesheet is required.");

            if (string.IsNullOrWhiteSpace(frame.RegionName))
                errors.Add($"{label}: Frame RegionName is required.");

            if (frame.XTile < 0 || frame.YTile < 0)
                errors.Add($"{label}: Frame coordinates must be nonnegative.");
        }

        if (sprite.AnimationKey is not null && string.IsNullOrWhiteSpace(sprite.AnimationKey))
            errors.Add($"{label}: AnimationKey cannot be empty or whitespace.");

        if (sprite.StartAnimation && string.IsNullOrWhiteSpace(sprite.AnimationKey) && sprite.AnimationStateMachineKey is null)
            errors.Add($"{label}: StartAnimation requires AnimationKey or AnimationStateMachineKey.");

        var stateError = Sprite.ValidateStateConfiguration(sprite.AnimationStateMachineKey, sprite.AnimationKey,
            sprite.ValidStates, sprite.CurrentState, allowInheritedStates);

        if (stateError is not null)
            errors.Add($"{label}: {stateError}");

        if (!float.IsFinite(sprite.Rotation))
            errors.Add($"{label}: Rotation must be finite.");

        if (sprite.RenderSize.Width < 0 || sprite.RenderSize.Height < 0)
            errors.Add($"{label}: RenderSize must be nonnegative.");

        if (!Enum.IsDefined(sprite.HorizAlign) || !Enum.IsDefined(sprite.VertAlign))
            errors.Add($"{label}: invalid alignment.");

        if (sprite.CollisionType is { } type && !Enum.IsDefined(type))
            errors.Add($"{label}: invalid CollisionType.");
    }

    /// <summary>Validates optional authoring source identities and locations without opening files.</summary>
    /// <param name="definition">The definition to inspect.</param>
    /// <returns>Authoring structural diagnostics.</returns>
    public static IReadOnlyList<string> ValidateAuthoring(SpriteDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var errors = new List<string>();
        var sheets = new HashSet<string>(StringComparer.Ordinal);

        foreach (var source in definition.TilesheetSources ?? [])
        {
            if (source is null)
            {
                errors.Add("Null TilesheetSources entry.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(source.Tilesheet) || !sheets.Add(source.Tilesheet))
                errors.Add("Invalid or duplicate TilesheetSources identity.");

            ValidateSource(
                source.Kind == SpriteTilesheetSourceKind.LooseDefinitionFile,
                Enum.IsDefined(source.Kind),
                source.GtsPath,
                source.AssetsFilePath,
                source.AssetEntryName,
                "TilesheetSources",
                errors);
        }

        var animations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var machines = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var source in definition.AnimationSources ?? [])
        {
            if (source is null)
            {
                errors.Add("Null AnimationSources entry.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(source.AnimationKey) || !(source.IsStateMachine ? machines : animations).Add(source.AnimationKey))
                errors.Add("Invalid or duplicate AnimationSources identity.");

            ValidateSource(
                source.Kind == SpriteAnimationSourceKind.LooseDefinitionFile,
                Enum.IsDefined(source.Kind),
                source.GaniPath,
                source.AssetsFilePath,
                source.AssetEntryName,
                "AnimationSources",
                errors);
        }

        return errors;
    }

    private static void ValidateSource(
        bool loose,
        bool validKind,
        string? path,
        string? archive,
        string? entry,
        string label,
        List<string> errors)
    {
        if (AuthoringSourceValidation.LocationErrors(
                !validKind ? -1 : loose ? 0 : 1,
                path,
                archive,
                entry,
                label,
                "definition").Any())
            errors.Add($"{label}: source location is incomplete or invalid.");
    }
}
