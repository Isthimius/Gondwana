using System.Diagnostics.CodeAnalysis;

namespace Gondwana.Navigation;

/// <summary>
/// Named movement rules for one scene. Templates carry a name so each scene can
/// supply its own rules without changing the shared template.
/// </summary>
public sealed class NavigationProfileRegistry
{
    private readonly Dictionary<string, NavigationProfile> _profiles = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Defines a profile or replaces the one used by subsequent navigation requests.</summary>
    public NavigationProfile Define(string name, NavigationProfile profile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(profile);

        _profiles[name] = profile;
        return profile;
    }

    /// <summary>Gets a profile by its case-insensitive scene name.</summary>
    public NavigationProfile Get(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (!TryGet(name, out var profile))
            throw new KeyNotFoundException($"Navigation profile '{name}' is not defined in this scene.");

        return profile;
    }

    /// <summary>Looks up an optional name without throwing if the profile is absent.</summary>
    public bool TryGet(string? name, [NotNullWhen(true)] out NavigationProfile? profile)
    {
        profile = null;
        return !string.IsNullOrWhiteSpace(name) && _profiles.TryGetValue(name, out profile);
    }

    /// <summary>Returns a snapshot of the names defined in this scene.</summary>
    public IReadOnlyCollection<string> GetProfileNames() => _profiles.Keys.ToArray();
}
