using Gondwana.Navigation;

namespace Gondwana.Scenes.GSCN;

/// <summary>Terrain rules shared by sprites that use this profile in the scene.</summary>
public sealed class SceneNavigationProfileDefinition
{
    /// <summary>The case-insensitive name used by a template or placement.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Unlisted terrain keeps its normal entry cost.</summary>
    public List<NavigationTerrainRuleDefinition> Rules { get; set; } = [];

    /// <summary>Checks the profile independently so Studio can preview it before the scene is complete.</summary>
    public IEnumerable<string> GetValidationErrors()
    {
        if (string.IsNullOrWhiteSpace(Name))
            yield return "NavigationProfiles contains a profile with an empty name.";

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rule in Rules ?? [])
        {
            if (rule is null)
            {
                yield return $"Navigation profile '{Name}' contains a null terrain rule.";
                continue;
            }

            if (string.IsNullOrWhiteSpace(rule.Terrain))
                yield return $"Navigation profile '{Name}' contains an empty terrain name.";
            else if (!seen.Add(rule.Terrain))
                yield return $"Navigation profile '{Name}' repeats terrain '{rule.Terrain}'.";

            if (!double.IsFinite(rule.Cost) || rule.Cost < 1 || rule.Cost > NavigationGrid.MaximumTraversalCost)
                yield return $"Navigation profile '{Name}', terrain '{rule.Terrain}' requires a finite cost between 1 and NavigationGrid.MaximumTraversalCost.";
        }
    }

    /// <summary>Builds the same terrain rules for the Studio preview and the running game.</summary>
    public NavigationProfile ToProfile()
    {
        if (GetValidationErrors().FirstOrDefault() is { } error)
            throw new InvalidOperationException(error);

        var profile = new NavigationProfile();

        foreach (var rule in Rules ?? [])
        {
            if (rule.Blocked)
                profile.Block(rule.Terrain);
            else
                profile.Allow(rule.Terrain, rule.Cost);
        }

        return profile;
    }

    // A delegate may close over live game state. Only declarative terrain rules
    // belong in a scene file, and blocked terrain must never emit Infinity in JSON.
    internal static SceneNavigationProfileDefinition FromProfile(string name, NavigationProfile profile)
    {
        var definition = new SceneNavigationProfileDefinition { Name = name };

        foreach (var (terrain, cost) in profile.TerrainRules)
        {
            bool blocked = double.IsPositiveInfinity(cost);
            definition.Rules.Add(new NavigationTerrainRuleDefinition
            {
                Terrain = terrain,
                Blocked = blocked,
                Cost = blocked ? 1 : cost
            });
        }

        return definition;
    }
}

/// <summary>One override for a named terrain. Blocking takes precedence over its entry cost.</summary>
public sealed class NavigationTerrainRuleDefinition
{
    /// <summary>The terrain label authored on a region, frame or cell.</summary>
    public string Terrain { get; set; } = string.Empty;

    /// <summary>Prevents this unit from entering cells of the named terrain.</summary>
    public bool Blocked { get; set; }

    /// <summary>The absolute cost to enter an allowed cell, before the diagonal multiplier.</summary>
    public double Cost { get; set; } = 1;
}
