using Gondwana.Navigation;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Editing;

namespace Gondwana.Tooling.Scenes.Editing;

/// <summary>Edits the active scene only. Each profile or terrain change is one undo step.</summary>
internal sealed class SceneNavigationRules(SceneDocument document, Func<string?, string?>? templateProfile = null)
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    private SceneDefinition Scene => document.Definition;

    private void RequireActive(SceneNavigationProfileDefinition profile)
    {
        if (!Scene.NavigationProfiles.Contains(profile))
            throw new InvalidOperationException("This profile is no longer in the active scene.");
    }

    private string CheckName(string name, SceneNavigationProfileDefinition? previous = null)
    {
        name = name.Trim();

        if (name.Length == 0)
            throw new ArgumentException("Enter a profile name.");

        if (Scene.NavigationProfiles.Any(profile => profile != previous && Names.Equals(profile.Name, name)))
            throw new ArgumentException($"A navigation profile named '{name}' already exists.");

        return name;
    }

    internal SceneNavigationProfileDefinition Add(string name)
    {
        var profile = new SceneNavigationProfileDefinition { Name = CheckName(name) };
        var profiles = Scene.NavigationProfiles;
        document.History.Insert("Add navigation profile", profiles, profiles.Count, profile);
        return profile;
    }

    internal void Rename(SceneNavigationProfileDefinition profile, string name)
    {
        RequireActive(profile);
        name = CheckName(name, profile);

        if (profile.Name == name)
            return;

        using var edit = document.History.BeginTransaction("Rename navigation profile");
        UpdateAssignments(profile, name);
        document.History.Set("Change profile name", () => profile.Name, value => profile.Name = value, name);
        edit.Commit();
    }

    internal void Remove(SceneNavigationProfileDefinition profile)
    {
        RequireActive(profile);
        UpdateAssignments(profile, null);
        document.History.Remove("Remove navigation profile", Scene.NavigationProfiles, profile);
    }

    private void UpdateAssignments(SceneNavigationProfileDefinition profile, string? replacement)
    {
        string previous = profile.Name;

        // Repairing a duplicate or blank name must leave the existing assignments alone.
        if (string.IsNullOrWhiteSpace(previous) ||
            Scene.NavigationProfiles.Any(other => other != profile && Names.Equals(other.Name, previous)))
            return;

        foreach (var layer in Scene.Layers)
        {
            foreach (var sprite in layer.Sprites)
            {
                if (sprite.Overrides is { NavigationProfileNameSpecified: true } settings)
                {
                    if (!Names.Equals(settings.NavigationProfileName, previous))
                        continue;

                    if (replacement is null)
                        throw new InvalidOperationException(
                            $"Sprite '{sprite.Nickname ?? sprite.TemplateKey}' on '{layer.ID}' uses '{previous}'. Reassign it first.");

                    document.History.Set(
                        "Change sprite navigation profile",
                        () => settings.NavigationProfileName,
                        value => settings.NavigationProfileName = value,
                        replacement);
                }
                else if (!Names.Equals(previous, replacement) && Names.Equals(templateProfile?.Invoke(sprite.TemplateKey), previous))
                {
                    // A shared GSPR may serve other scenes. Preserve the inherited assignment.
                    throw new InvalidOperationException(
                        $"Sprite '{sprite.Nickname ?? sprite.TemplateKey}' on '{layer.ID}' inherits '{previous}' from '{sprite.TemplateKey}'. Reassign it first.");
                }
            }
        }
    }

    internal IEnumerable<string> InheritedPlacementErrors()
    {
        var known = Scene.NavigationProfiles.Select(profile => profile.Name).ToHashSet(Names);

        foreach (var layer in Scene.Layers)
        {
            foreach (var sprite in layer.Sprites)
            {
                // Explicit overrides are validated by SceneDefinitionValidator.
                if (sprite.Overrides?.NavigationProfileNameSpecified == true)
                    continue;

                var name = templateProfile?.Invoke(sprite.TemplateKey);

                if (!string.IsNullOrWhiteSpace(name) && !known.Contains(name))
                    yield return $"Layer '{layer.ID}', sprite '{sprite.Nickname ?? sprite.TemplateKey}' ({sprite.Id}) " +
                        $"inherits unknown navigation profile '{name}' from '{sprite.TemplateKey}'. " +
                        "Add the profile to this scene or override it for this placement.";
            }
        }
    }

    internal static NavigationTerrainRuleDefinition? FindRule(SceneNavigationProfileDefinition profile, string terrain) =>
        profile.Rules.FirstOrDefault(rule => Names.Equals(rule.Terrain ?? string.Empty, terrain));

    internal void SetRule(SceneNavigationProfileDefinition profile, string terrain, bool blocked, double cost = 1)
    {
        RequireActive(profile);
        terrain = terrain.Trim();

        if (terrain.Length == 0)
            throw new ArgumentException("Enter a terrain name.");

        if (!double.IsFinite(cost) || cost < 1 || cost > NavigationGrid.MaximumTraversalCost)
            throw new ArgumentException($"Enter a cost between 1 and {NavigationGrid.MaximumTraversalCost:G4}.");

        var current = FindRule(profile, terrain);

        if (current is null)
        {
            var rule = new NavigationTerrainRuleDefinition { Terrain = terrain, Blocked = blocked, Cost = cost };
            document.History.Insert("Add terrain rule", profile.Rules, profile.Rules.Count, rule);
            return;
        }

        using var edit = document.History.BeginTransaction("Edit terrain rule");
        document.History.Set("Change terrain access", () => current.Blocked, value => current.Blocked = value, blocked);
        document.History.Set("Change terrain cost", () => current.Cost, value => current.Cost = value, cost);
        edit.Commit();
    }

    internal void ClearRule(SceneNavigationProfileDefinition profile, string terrain)
    {
        RequireActive(profile);

        if (FindRule(profile, terrain) is { } rule)
            document.History.Remove("Clear terrain rule", profile.Rules, rule);
    }
}
