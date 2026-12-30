using System.Drawing;

namespace Gondwana.Navigation;

public sealed partial class NavigationGrid
{
    /// <summary>
    /// Runs Dijkstra's search outward from start. The result includes the start at cost zero
    /// and every cell whose cheapest route fits the inclusive budget.
    /// </summary>
    public IReadOnlyDictionary<Point, double> GetReachableTiles(
        Point start,
        double budget = double.PositiveInfinity,
        NavigationProfile? profile = null)
    {
        if (double.IsNaN(budget) || budget < 0)
            throw new ArgumentOutOfRangeException(nameof(budget));

        return MeasureCosts(start, profile, budget, nextSteps: null);
    }

    /// <summary>Runs Dijkstra's search backwards from the destination, retaining the cheapest next steps.</summary>
    public DistanceField CreateDistanceField(Point destination, NavigationProfile? profile = null)
    {
        var nextSteps = new Dictionary<Point, Point>();
        var distances = MeasureCosts(destination, profile, double.PositiveInfinity, nextSteps);
        return new DistanceField(destination, distances, nextSteps);
    }

    private Dictionary<Point, double> MeasureCosts(
        Point origin,
        NavigationProfile? profile,
        double budget,
        Dictionary<Point, Point>? nextSteps)
    {
        var distances = new Dictionary<Point, double>();

        if (!IsWalkable(origin, profile))
            return distances;

        // A range asks "where can I go from here?" A distance field asks
        // "who can reach me?" Only the second query records directions home.
        bool backwards = nextSteps is not null;
        var frontier = new PriorityQueue<Point, (double Cost, long Order)>();
        long order = 0;
        distances[origin] = 0;
        frontier.Enqueue(origin, (0, order++));

        while (frontier.TryDequeue(out var current, out var priority))
        {
            if (priority.Cost > distances[current])
                continue;

            foreach (var step in StepsFrom(current, profile, backwards))
            {
                double cost = priority.Cost + step.Cost;

                if (cost > budget || cost >= distances.GetValueOrDefault(step.Tile, double.PositiveInfinity))
                    continue;

                distances[step.Tile] = cost;

                if (nextSteps is not null)
                    nextSteps[step.Tile] = current;

                frontier.Enqueue(step.Tile, (cost, order++));
            }
        }

        return distances;
    }

    /// <summary>
    /// Counts steps instead of cost. Every legal edge counts once, including diagonals.
    /// Uses breadth-first search because all those distances increase by exactly one.
    /// </summary>
    public DistanceField CreateStepField(Point destination, NavigationProfile? profile = null)
    {
        var distances = new Dictionary<Point, double>();
        var nextSteps = new Dictionary<Point, Point>();

        if (IsWalkable(destination, profile))
        {
            var frontier = new Queue<Point>();
            distances[destination] = 0;
            frontier.Enqueue(destination);

            while (frontier.TryDequeue(out var current))
            {
                foreach (var step in StepsFrom(current, profile, backwards: true))
                {
                    // A FIFO queue visits every tile one step away before any two steps away.
                    if (!distances.TryAdd(step.Tile, distances[current] + 1))
                        continue;

                    nextSteps[step.Tile] = current;
                    frontier.Enqueue(step.Tile);
                }
            }
        }

        return new DistanceField(destination, distances, nextSteps);
    }
}
