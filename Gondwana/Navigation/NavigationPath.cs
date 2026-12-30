using System.Drawing;

namespace Gondwana.Navigation;

/// <summary>A snapshot of one route. Later edits to the grid affect future queries.</summary>
public sealed class NavigationPath
{
    internal NavigationPath(NavigationGrid grid, List<Point> waypoints, double totalCost)
    {
        Grid = grid;
        Waypoints = waypoints.AsReadOnly();
        TotalCost = totalCost;
    }

    internal NavigationGrid Grid { get; }

    /// <summary>True even for a zero-length trip to an open starting cell.</summary>
    public bool Found => Waypoints.Count != 0;

    /// <summary>Includes start and destination in travel order. Empty when no route exists.</summary>
    public IReadOnlyList<Point> Waypoints { get; }

    /// <summary>Sum of the step costs, excluding the start. Positive infinity if unreachable.</summary>
    public double TotalCost { get; }

    internal bool CanOccupy(Point tile) => Grid.IsWalkable(tile);

    internal bool CanStep(Point from, Point to) => Grid.CanStep(from, to);

    internal NavigationPath Replan(Point from) => Grid.FindPath(from, Waypoints[^1]);
}
