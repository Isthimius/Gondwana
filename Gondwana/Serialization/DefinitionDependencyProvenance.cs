using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;

namespace Gondwana.Serialization;

/// <summary>
/// Resolves an existing, unchanged physical definition source for a runtime dependency.
/// A logical reference alone is not evidence that the original source still describes
/// the currently registered object.
/// </summary>
internal static class DefinitionDependencyProvenance
{
    internal static DefinitionProvenance? ForTilesheet(Tilesheet? tilesheet)
    {
        var provenance = tilesheet?.DefinitionProvenance;

        return provenance is not null &&
               provenance.MatchesSource(TilesheetDefinitionSerializer.Instance.FromTilesheet(tilesheet!))
            ? provenance
            : null;
    }

    /// <summary>
    /// Captures the registered animation and its transitive NextCycle dependencies.
    /// Tile and sprite animators hold playback clones; follow the canonical registry
    /// instead so transitions that are not directly assigned are also exported.
    /// </summary>
    internal static IEnumerable<(string Key, DefinitionProvenance Source)> ForAnimationChain(
        string key,
        HashSet<string> visited)
    {
        var nextKey = key;

        while (!string.IsNullOrWhiteSpace(nextKey) && visited.Add(nextKey))
        {
            if (!AnimationManager.Instance.TryGetRegisteredCycle(nextKey, out var cycle))
                yield break;

            var provenance = cycle.DefinitionProvenance;

            if (provenance is not null &&
                provenance.MatchesSource(AnimationDefinitionSerializer.Instance.FromCycle(cycle)))
                yield return (cycle.CycleKey, provenance);

            // Keep traversing when this cycle lacks usable provenance: a later
            // transition can still have an independently persisted definition.
            nextKey = cycle.NextCycle?.CycleKey;
        }
    }

    internal static DefinitionProvenance? ForTemplate(SpriteTemplate template)
    {
        var provenance = template.DefinitionProvenance;

        return provenance is not null &&
               provenance.MatchesSource(SpriteDefinitionSerializer.Instance.FromTemplate(template))
            ? provenance
            : null;
    }
}
