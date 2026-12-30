using System.Drawing;

namespace Gondwana.Navigation;

/// <summary>A* on the legal steps supplied by a navigation grid.</summary>
internal static class Pathfinder
{
    internal static NavigationPath FindPath(
        NavigationGrid grid,
        Point start,
        Point destination,
        NavigationProfile? profile)
    {
        if (!grid.IsWalkable(start, profile) || !grid.IsWalkable(destination, profile))
            return new NavigationPath(grid, profile, [], [], double.PositiveInfinity);

        // Each time we find a cheaper way to a tile, remember how we got there.
        var cameFrom = new Dictionary<Point, (Point Previous, Point Offset)>();
        var costSoFar = new Dictionary<Point, double> { [start] = 0 };

        // Explore the lowest estimated total first. Break ties in discovery order
        // so identical maps yield identical paths, even when several are optimal.
        var frontier = new PriorityQueue<(Point Tile, double Cost), (double Estimate, long Order)>();
        long order = 0;
        frontier.Enqueue((start, 0), (0, order++));

        while (frontier.TryDequeue(out var current, out _))
        {
            // A cheaper entry for this tile may have overtaken it in the queue.
            if (current.Cost > costSoFar[current.Tile])
                continue;

            if (current.Tile == destination)
            {
                var (route, offsets) = TracePath(cameFrom, destination);
                return new NavigationPath(
                    grid,
                    profile,
                    route,
                    offsets,
                    current.Cost);
            }

            foreach (var step in grid.StepsFrom(current.Tile, profile))
            {
                double nextCost = current.Cost + step.Cost;

                if (nextCost >= costSoFar.GetValueOrDefault(step.Tile, double.PositiveInfinity))
                    continue;

                costSoFar[step.Tile] = nextCost;
                cameFrom[step.Tile] = (current.Tile, step.Offset);
                double estimate = nextCost + EstimateRemaining(grid, step.Tile, destination);
                frontier.Enqueue((step.Tile, nextCost), (estimate, order++));
            }
        }

        return new NavigationPath(grid, profile, [], [], double.PositiveInfinity);
    }

    private static (List<Point> Route, List<Point> Offsets) TracePath(
        Dictionary<Point, (Point Previous, Point Offset)> cameFrom,
        Point destination)
    {
        // Follow the breadcrumbs backwards, then put the start first.
        var route = new List<Point> { destination };
        var offsets = new List<Point>();
        Point tile = destination;

        while (cameFrom.TryGetValue(tile, out var step))
        {
            route.Add(step.Previous);
            offsets.Add(step.Offset);
            tile = step.Previous;
        }

        route.Reverse();
        offsets.Reverse();
        return (route, offsets);
    }

    private static double EstimateRemaining(NavigationGrid grid, Point from, Point destination)
    {
        int columns = Math.Abs(destination.X - from.X);
        int rows = Math.Abs(destination.Y - from.Y);

        // A wrapped edge can be shorter than the route across the visible map.
        if (grid.Layer?.WrapHorizontally == true)
            columns = Math.Min(columns, grid.Width - columns);

        if (grid.Layer?.WrapVertically == true)
            rows = Math.Min(rows, grid.Height - rows);

        // Never overestimate. A hex step changes each offset coordinate by at most one.
        if (grid.IsHex)
            return Math.Max(columns, rows);

        if (!grid.AllowDiagonals)
            return (double)columns + rows;

        int diagonalSteps = Math.Min(columns, rows);
        int straightSteps = Math.Abs(columns - rows);
        return diagonalSteps * Math.Sqrt(2) + straightSteps;
    }
}
