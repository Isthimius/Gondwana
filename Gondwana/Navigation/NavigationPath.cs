using System.Drawing;

namespace Gondwana.Navigation;

/// <summary>A snapshot of one route. Later edits to the grid affect future queries.</summary>
public sealed class NavigationPath
{
    private readonly NavigationProfile? _profile;
    private readonly List<Point> _stepOffsets;

    internal NavigationPath(
        NavigationGrid grid,
        NavigationProfile? profile,
        List<Point> waypoints,
        List<Point> stepOffsets,
        double totalCost)
    {
        Grid = grid;
        _profile = profile;
        Waypoints = waypoints.AsReadOnly();
        _stepOffsets = stepOffsets;
        TotalCost = totalCost;
    }

    internal NavigationGrid Grid { get; }

    /// <summary>True even for a zero-length trip to an open starting cell.</summary>
    public bool Found => Waypoints.Count != 0;

    /// <summary>Includes start and destination in travel order. Empty when no route exists.</summary>
    public IReadOnlyList<Point> Waypoints { get; }

    /// <summary>Sum of the step costs, excluding the start. Positive infinity if unreachable.</summary>
    public double TotalCost { get; }

    /// <summary>
    /// Gets the signed grid offset used to enter a waypoint before wrapping.
    /// For example, a westward step from column zero has offset (-1, 0).
    /// </summary>
    /// <param name="waypointIndex">Index of the arrival waypoint, from 1 to Waypoints.Count - 1.</param>
    public Point GetStepOffset(int waypointIndex)
    {
        if (waypointIndex < 1 || waypointIndex >= Waypoints.Count)
            throw new ArgumentOutOfRangeException(nameof(waypointIndex));

        return _stepOffsets[waypointIndex - 1];
    }

    internal bool CanOccupy(Point tile) => Grid.IsWalkable(tile, _profile);

    internal bool CanStep(int waypointIndex)
    {
        var offset = GetStepOffset(waypointIndex);
        var from = Waypoints[waypointIndex - 1];
        var to = Waypoints[waypointIndex];
        return Grid.StepsFrom(from, _profile).Any(step => step.Tile == to && step.Offset == offset);
    }

    internal NavigationPath Replan(Point from) => Grid.FindPath(from, Waypoints[^1], _profile);
}
