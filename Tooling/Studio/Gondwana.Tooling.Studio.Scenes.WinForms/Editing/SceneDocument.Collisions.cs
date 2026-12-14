using Gondwana.Physics.Collisions;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Editing;

namespace Gondwana.Tooling.Scenes.Editing;

/// <summary>Resolves the runtime defaults and tracks edits to one scene's collision rules.</summary>
internal sealed class SceneCollisionRules(SceneDocument document, Func<string?, string?>? templateProfile = null)
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    private static readonly IReadOnlyCollection<string> StandardGroups = new CollisionGroupRegistry().GetGroupNames();
    private static readonly CollisionProfileRegistry StandardProfiles = new();
    private readonly SceneDefinition _scene = document.Definition;

    internal IEnumerable<string> Groups => StandardGroups.Concat(_scene.CollisionGroups).Distinct(Names);

    internal static IEnumerable<string> Profiles(SceneDefinition scene) =>
        StandardProfiles.GetProfileNames().Concat(scene.CollisionProfiles.Select(profile => profile.Name)).Distinct(Names);

    internal static bool BuiltInGroup(string name) => StandardGroups.Contains(name, Names);

    internal static bool BuiltInProfile(string name) => StandardProfiles.TryGet(name, out _);

    private SceneCollisionProfileDefinition? StoredProfile(string name) =>
        _scene.CollisionProfiles.FirstOrDefault(profile => Names.Equals(profile.Name, name));

    private static SceneCollisionProfileDefinition StandardProfile(string name)
    {
        var profile = StandardProfiles.Get(name);
        return new()
        {
            Name = profile.Name,
            CollisionGroup = profile.CollisionGroup,
            CollidesWith = profile.CollidesWith.ToList(),
            CollidesWithAll = profile.CollidesWithAll
        };
    }

    internal SceneCollisionProfileDefinition Profile(string name) => StoredProfile(name) ?? StandardProfile(name);

    private static bool SameRules(SceneCollisionProfileDefinition left, SceneCollisionProfileDefinition right) =>
        Names.Equals(left.CollisionGroup, right.CollisionGroup) && left.CollidesWithAll == right.CollidesWithAll &&
        left.CollidesWith.ToHashSet(Names).SetEquals(right.CollidesWith);

    // Runtime captures may include unchanged built-in profiles.
    internal bool Overridden(string name) =>
        BuiltInProfile(name) && StoredProfile(name) is { } profile && !SameRules(profile, StandardProfile(name));

    private static string CheckName(string? previous, string name, IEnumerable<string> existing)
    {
        name = name.Trim();
        if (name.Length == 0)
            throw new ArgumentException("Enter a name.");
        if (!Names.Equals(previous, name) && existing.Contains(name, Names))
            throw new ArgumentException($"The name '{name}' is already in use.");
        return name;
    }

    internal string SaveGroup(string? previous, string name)
    {
        name = CheckName(previous, name, Groups);
        var groups = _scene.CollisionGroups;
        if (previous is null)
        {
            // Apply the runtime's limit on the number of bits available in a group mask.
            var registry = new CollisionGroupRegistry();
            foreach (string group in groups)
                registry.Define(group);
            registry.Define(name);
            document.History.Insert("Add collision group", groups, groups.Count, name);
        }
        else if (previous != name)
        {
            if (BuiltInGroup(previous))
                throw new InvalidOperationException("Built-in groups have fixed names.");

            using var edit = document.History.BeginTransaction("Rename collision group");
            int index = groups.FindIndex(group => Names.Equals(group, previous));
            document.History.Set("Rename group", () => groups[index], value => groups[index] = value, name);
            foreach (var profile in _scene.CollisionProfiles)
            {
                if (Names.Equals(profile.CollisionGroup, previous))
                    document.History.Set("Change group", () => profile.CollisionGroup, value => profile.CollisionGroup = value, name);
                if (profile.CollidesWith.Contains(previous, Names))
                    document.History.Set("Change collision targets", () => profile.CollidesWith, value => profile.CollidesWith = value,
                        profile.CollidesWith.Select(group => Names.Equals(group, previous) ? name : group).ToList());
            }
            edit.Commit();
        }
        return name;
    }

    internal void RemoveGroup(string name)
    {
        if (BuiltInGroup(name))
            throw new InvalidOperationException("Built-in groups cannot be removed.");

        var use = _scene.CollisionProfiles.FirstOrDefault(profile =>
            Names.Equals(profile.CollisionGroup, name) || profile.CollidesWith.Contains(name, Names));
        if (use is not null)
            throw new InvalidOperationException($"Profile '{use.Name}' uses '{name}'. Change its group or individual targets first.");
        document.History.Remove("Remove collision group", _scene.CollisionGroups, name);
    }

    internal string SaveProfile(string? previous, SceneCollisionProfileDefinition rules)
    {
        string name = CheckName(previous, rules.Name, Profiles(_scene));
        if (previous is not null && BuiltInProfile(previous) && name != previous)
            throw new InvalidOperationException("Built-in profiles have fixed names.");

        var groups = Groups.ToHashSet(Names);
        if (!groups.Contains(rules.CollisionGroup) || rules.CollidesWith.Any(group => !groups.Contains(group)))
            throw new ArgumentException("Choose a collision group and targets from this scene.");

        if (previous == name && SameRules(Profile(name), rules))
            return name;

        var replacement = new SceneCollisionProfileDefinition
        {
            Name = name,
            CollisionGroup = rules.CollisionGroup,
            CollidesWith = rules.CollidesWith.Distinct(Names).ToList(),
            CollidesWithAll = rules.CollidesWithAll
        };
        using var edit = document.History.BeginTransaction("Edit collision profile");
        if (previous is not null && previous != name)
            UpdateAssignments(previous, name);

        var profiles = _scene.CollisionProfiles;
        if (BuiltInProfile(name) && SameRules(StandardProfile(name), replacement))
            RestoreProfile(name);
        else if (previous is not null && StoredProfile(previous) is { } current)
        {
            int index = profiles.IndexOf(current);
            document.History.Set("Change profile", () => profiles[index], value => profiles[index] = value, replacement);
        }
        else
            document.History.Insert("Add collision profile", profiles, profiles.Count, replacement);

        edit.Commit();
        return name;
    }

    internal void RestoreProfile(string name)
    {
        if (BuiltInProfile(name) && StoredProfile(name) is { } profile)
            document.History.Remove("Restore built-in settings", _scene.CollisionProfiles, profile);
    }

    internal void RemoveProfile(string name)
    {
        if (BuiltInProfile(name))
            throw new InvalidOperationException("Built-in profiles cannot be removed.");
        UpdateAssignments(name, null);
        document.History.Remove("Remove collision profile", _scene.CollisionProfiles, Profile(name));
    }

    // Shared templates belong to another document. Never turn inheritance into a placement edit.
    private void UpdateAssignments(string previous, string? replacement)
    {
        string RequireReplacement(string use) => replacement ??
            throw new InvalidOperationException($"{use} uses '{previous}'. Reassign it first.");

        foreach (var layer in _scene.Layers)
        {
            if (Names.Equals(layer.DefaultTileCollisionProfile, previous))
                document.History.Set("Change layer profile", () => layer.DefaultTileCollisionProfile,
                    value => layer.DefaultTileCollisionProfile = value, RequireReplacement($"Layer '{layer.ID}'"));

            foreach (var tile in layer.Tiles.Where(tile => Names.Equals(tile.CollisionProfileName, previous)))
                document.History.Set("Change tile profile", () => tile.CollisionProfileName,
                    value => tile.CollisionProfileName = value, RequireReplacement($"Tile ({tile.X}, {tile.Y}) on '{layer.ID}'"));

            foreach (var sprite in layer.Sprites)
            {
                if (sprite.Overrides is { CollisionProfileNameSpecified: true } settings)
                {
                    if (Names.Equals(settings.CollisionProfileName, previous))
                        document.History.Set("Change sprite profile", () => settings.CollisionProfileName,
                            value => settings.CollisionProfileName = value, RequireReplacement($"Sprite '{sprite.Id}' on '{layer.ID}'"));
                }
                else if (!Names.Equals(previous, replacement) && Names.Equals(templateProfile?.Invoke(sprite.TemplateKey), previous))
                {
                    throw new InvalidOperationException(
                        $"Sprite '{sprite.Id}' on '{layer.ID}' inherits '{previous}' from '{sprite.TemplateKey}'. Reassign it first.");
                }
            }
        }
    }

    internal IEnumerable<string> PlacementErrors()
    {
        var known = Profiles(_scene).ToHashSet(Names);
        foreach (var layer in _scene.Layers)
            foreach (var sprite in layer.Sprites)
            {
                bool inherits = sprite.Overrides?.CollisionProfileNameSpecified != true;
                string? name = inherits ? templateProfile?.Invoke(sprite.TemplateKey) : sprite.Overrides!.CollisionProfileName;
                if (!string.IsNullOrWhiteSpace(name) && !known.Contains(name))
                    yield return $"Layer '{layer.ID}', sprite '{sprite.Nickname ?? sprite.TemplateKey}' ({sprite.Id}) " +
                        (inherits ? $"inherits unknown collision profile '{name}' from '{sprite.TemplateKey}'. " :
                            $"uses unknown collision profile '{name}'. ") +
                        "Add the profile to this scene or select a different profile for this placement.";
            }
    }
}
