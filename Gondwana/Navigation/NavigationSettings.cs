namespace Gondwana.Navigation;

/// <summary>
/// Optional navigation values for a region, frame or scene cell.
/// Each missing property inherits independently. Setting a value explicitly,
/// even if it matches the current default, keeps it when the default changes.
/// </summary>
public sealed record NavigationSettings
{
    /// <summary>Terrain name for movement profiles. Use an empty string to clear an inherited name.</summary>
    public string? Terrain { get; init; }

    /// <summary>Whether the cell can be traversed independently of physical collision.</summary>
    public bool? Walkable { get; init; }

    /// <summary>Cost of entering the cell. Use one through NavigationGrid.MaximumTraversalCost.</summary>
    public double? TraversalCost { get; init; }

    /// <summary>Allowed sides of arrival. A unit travelling east enters through the west side.</summary>
    public NavigationDirections? Entry { get; init; }

    /// <summary>Allowed sides of departure. A unit travelling east leaves through the east side.</summary>
    public NavigationDirections? Exit { get; init; }

    private static readonly NavigationSettings Defaults = new()
    {
        Terrain = string.Empty,
        Walkable = true,
        TraversalCost = 1,
        Entry = NavigationDirections.All,
        Exit = NavigationDirections.All
    };

    /// <summary>Resolves each setting from the most specific source that supplies it.</summary>
    /// <param name="tile">Overrides on one scene cell.</param>
    /// <param name="frame">Overrides on the referenced frame.</param>
    /// <param name="region">Defaults on the frame's tilesheet region.</param>
    /// <returns>Complete settings, including engine defaults for any remaining gaps.</returns>
    public static NavigationSettings Resolve(
        NavigationSettings? tile,
        NavigationSettings? frame,
        NavigationSettings? region)
    {
        if (tile is null && frame is null && region is null)
            return Defaults;

        return new NavigationSettings
        {
            Terrain = tile?.Terrain ?? frame?.Terrain ?? region?.Terrain ?? Defaults.Terrain,
            Walkable = tile?.Walkable ?? frame?.Walkable ?? region?.Walkable ?? Defaults.Walkable,
            TraversalCost = tile?.TraversalCost ?? frame?.TraversalCost ?? region?.TraversalCost ?? Defaults.TraversalCost,
            Entry = tile?.Entry ?? frame?.Entry ?? region?.Entry ?? Defaults.Entry,
            Exit = tile?.Exit ?? frame?.Exit ?? region?.Exit ?? Defaults.Exit
        };
    }

    /// <summary>Checks authored values without constructing a grid.</summary>
    /// <returns>An error message or null when all supplied values are valid.</returns>
    public string? GetValidationError()
    {
        if (TraversalCost is double cost && (!double.IsFinite(cost) || cost < 1 || cost > NavigationGrid.MaximumTraversalCost))
            return "Navigation TraversalCost must be between 1 and NavigationGrid.MaximumTraversalCost.";

        if (Entry is { } entry && (entry & ~NavigationDirections.All) != 0)
            return "Navigation Entry contains an unknown direction.";

        if (Exit is { } exit && (exit & ~NavigationDirections.All) != 0)
            return "Navigation Exit contains an unknown direction.";

        return null;
    }

    internal void ThrowIfInvalid()
    {
        if (GetValidationError() is { } error)
            throw new ArgumentException(error);
    }
}
