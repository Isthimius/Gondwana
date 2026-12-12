using Gondwana.Serialization;

namespace Gondwana.Drawing.Animation.GANI;

/// <summary>
/// Provides deterministic GANI authoring diagnostics without creating runtime cycles.
/// </summary>
public static class AnimationDefinitionValidator
{
    /// <summary>
    /// Validates the structural contents of an animation definition.
    /// Tilesheet existence and frame bounds are validated when the definition is materialized.
    /// </summary>
    /// <param name="definition">The persisted definition to process.</param>
    /// <returns>The validation errors; an empty collection indicates that validation passed.</returns>
    public static IReadOnlyList<string> Validate(AnimationDefinition definition) =>
        [.. ValidateRuntime(definition), .. ValidateAuthoring(definition)];

    /// <summary>Validates runtime data only. Registered dependencies are checked during materialization.</summary>
    /// <param name="definition">The definition to inspect; optional authoring sources are ignored.</param>
    /// <returns>Runtime structural diagnostics, without filesystem access.</returns>
    public static IReadOnlyList<string> ValidateRuntime(AnimationDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(definition.Key))
            errors.Add("Animation key is empty.");

        if (!double.IsFinite(definition.ThrottleTime) || definition.ThrottleTime < 0)
            errors.Add("ThrottleTime must be a finite, non-negative number.");

        if (!Enum.IsDefined(definition.CycleType))
            errors.Add($"Unknown cycle type '{definition.CycleType}'.");

        definition.Frames ??= [];

        if (definition.Frames.Count == 0)
            errors.Add("Animation must contain at least one frame.");

        for (int i = 0; i < definition.Frames.Count; i++)
        {
            var frame = definition.Frames[i];
            var label = $"Frame {i}";

            if (frame is null)
            {
                errors.Add($"{label}: frame definition is null.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(frame.Tilesheet))
                errors.Add($"{label}: tilesheet name is empty.");

            if (string.IsNullOrWhiteSpace(frame.RegionName))
                errors.Add($"{label}: region name is empty.");

            if (frame.XTile < 0 || frame.YTile < 0)
                errors.Add($"{label}: frame coordinates cannot be negative.");

            if (frame.DurationSeconds is { } duration && (!double.IsFinite(duration) || duration <= 0))
                errors.Add($"{label}: DurationSeconds must be finite and positive, or null for ThrottleTime.");
        }

        return errors;
    }

    /// <summary>Validates optional authoring source identities and locations without opening files.</summary>
    /// <param name="definition">The definition to inspect.</param>
    /// <returns>Authoring structural diagnostics.</returns>
    public static IReadOnlyList<string> ValidateAuthoring(AnimationDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var errors = new List<string>();

        var tilesheetSources = definition.TilesheetSources ?? [];
        var sourceNames = new HashSet<string>(StringComparer.Ordinal);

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
            {
                errors.Add($"{label}: tilesheet name is empty.");
            }
            else if (!sourceNames.Add(source.Tilesheet))
            {
                errors.Add(
                    $"{label}: duplicate source for tilesheet '{source.Tilesheet}'.");
            }

            errors.AddRange(AuthoringSourceValidation.LocationErrors(
                (int)source.Kind,
                source.GtsPath,
                source.AssetsFilePath,
                source.AssetEntryName,
                label,
                "GTS"));
        }

        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var source in definition.AnimationSources ?? [])
        {
            if (source is null)
            {
                errors.Add("Null AnimationSources entry.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(source.AnimationKey) || !keys.Add(source.AnimationKey))
                errors.Add($"Invalid or duplicate AnimationSources key '{source.AnimationKey}'.");

            errors.AddRange(AuthoringSourceValidation.LocationErrors(
                (int)source.Kind, source.GaniPath, source.AssetsFilePath, source.AssetEntryName,
                $"Animation source '{source.AnimationKey}'", "GANI"));
        }

        return errors;
    }
}
