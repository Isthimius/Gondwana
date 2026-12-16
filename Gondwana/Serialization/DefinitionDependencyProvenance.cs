using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Drawing.Tilesheets.GTS;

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

    internal static DefinitionProvenance? ForAnimation(string key)
    {
        if (!AnimationManager.Instance.TryGetRegisteredCycle(key, out var cycle))
            return null;

        var source = cycle.DefinitionProvenance;
        return source is not null && source.MatchesSource(AnimationDefinitionSerializer.Instance.FromCycle(cycle))
            ? source
            : null;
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
