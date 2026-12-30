using System.Drawing;
using Gondwana.Drawing.Coordinates;
using Gondwana.Scenes;

namespace Gondwana.Navigation;

/// <summary>
/// A map of legal steps and their costs. All positions are zero-based (column, row)
/// coordinates. A layer supplies its own adjacency and wrapping rules.
/// </summary>
public sealed partial class NavigationGrid
{
    /// <summary>
    /// Leaves room for a diagonal step (less than twice the cost) through every
    /// cell of the largest possible grid without overflowing the route total.
    /// </summary>
    public const double MaximumTraversalCost = double.MaxValue / (2d * int.MaxValue * int.MaxValue);

    private static readonly CardinalDirections[] Directions = Enum.GetValues<CardinalDirections>();
    private readonly HashSet<Point> _blocked = [];
    private readonly Dictionary<Point, double> _costs = [];
    private readonly Dictionary<Point, string> _terrain = [];
    private bool _allowDiagonals;

    /// <summary>Creates a four-way rectangular grid. All cells start open and cost one to enter.</summary>
    public NavigationGrid(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        Width = width;
        Height = height;
    }

    /// <summary>Uses the layer's coordinate system. The caller retains ownership of the layer.</summary>
    public NavigationGrid(SceneLayer layer)
        : this((layer ?? throw new ArgumentNullException(nameof(layer))).GridColumnCount, layer.GridRowCount)
    {
        Layer = layer;
    }

    /// <summary>Copies a [column, row] map. True means open.</summary>
    public NavigationGrid(bool[,] walkable)
        : this((walkable ?? throw new ArgumentNullException(nameof(walkable))).GetLength(0), walkable.GetLength(1))
    {
        for (int x = 0; x < Width; x++)
        {
            for (int y = 0; y < Height; y++)
            {
                if (!walkable[x, y])
                    _blocked.Add(new Point(x, y));
            }
        }
    }

    public int Width { get; }
    public int Height { get; }
    public SceneLayer? Layer { get; }

    /// <summary>Changes on edits through this grid. External changes to a layer are independent.</summary>
    public int Version { get; private set; }

    /// <summary>Allows square-grid diagonals at √2 times the entry cost, with both side cells open.
    /// Hexagons always use six edge neighbors.</summary>
    public bool AllowDiagonals
    {
        get => _allowDiagonals;
        set
        {
            if (_allowDiagonals == value)
                return;

            _allowDiagonals = value;
            Version++;
        }
    }

    internal bool IsHex => Layer?.CoordinateSystemType is
        CoordinateSystemTypes.HexAxialFlatTop or CoordinateSystemTypes.HexAxialPointedTop;

    /// <summary>Returns the cheapest legal path. Blocked or out-of-bounds endpoints yield no route.</summary>
    public NavigationPath FindPath(Point start, Point destination) =>
        FindPath(start, destination, null);

    /// <summary>Uses the specified unit's terrain and edge rules for this trip.</summary>
    public NavigationPath FindPath(Point start, Point destination, NavigationProfile? profile) =>
        Pathfinder.FindPath(this, start, destination, profile);

    /// <summary>Names a cell's terrain for profile lookup. An empty string removes the name.</summary>
    public void SetTerrain(Point tile, string terrain)
    {
        CheckBounds(tile);
        ArgumentNullException.ThrowIfNull(terrain);

        if (GetTerrain(tile) == terrain)
            return;

        _terrain[tile] = terrain;
        Version++;
    }

    public string GetTerrain(Point tile)
    {
        CheckBounds(tile);
        return _terrain.GetValueOrDefault(tile, string.Empty);
    }

    /// <summary>Changes whether a tile can be occupied without losing its traversal cost.</summary>
    public void SetWalkable(Point tile, bool walkable)
    {
        CheckBounds(tile);
        bool changed = walkable ? _blocked.Remove(tile) : _blocked.Add(tile);

        if (changed)
            Version++;
    }

    public void SetWalkable(int x, int y, bool walkable) => SetWalkable(new Point(x, y), walkable);

    public bool IsWalkable(Point tile) => Contains(tile) && !_blocked.Contains(tile);

    public bool IsWalkable(Point tile, NavigationProfile? profile) =>
        IsWalkable(tile) && (profile is null || double.IsFinite(profile.EntryCost(GetTerrain(tile), 1)));

    /// <summary>Sets the cost to enter a tile. One is the minimum used by A* to estimate distances.</summary>
    public void SetTraversalCost(Point tile, double cost)
    {
        CheckBounds(tile);

        NavigationProfile.ValidateCost(cost);

        if (cost == GetTraversalCost(tile))
            return;

        _costs[tile] = cost;
        Version++;
    }

    public void SetTraversalCost(int x, int y, double cost) => SetTraversalCost(new Point(x, y), cost);

    public double GetTraversalCost(Point tile)
    {
        CheckBounds(tile);
        return _costs.GetValueOrDefault(tile, 1);
    }

    /// <summary>Checks one step using exactly the same rules as the path search.</summary>
    public bool CanStep(Point from, Point to) => CanStep(from, to, null);

    public bool CanStep(Point from, Point to, NavigationProfile? profile) =>
        StepsFrom(from, profile).Any(step => step.Tile == to);

    internal IEnumerable<(Point Tile, double Cost)> StepsFrom(
        Point current,
        NavigationProfile? profile = null,
        bool backwards = false)
    {
        if (!IsWalkable(current, profile))
            yield break;

        foreach (var direction in Directions)
        {
            bool diagonal = !IsHex && direction is CardinalDirections.NE or CardinalDirections.SE
                or CardinalDirections.SW or CardinalDirections.NW;

            if (diagonal && !AllowDiagonals)
                continue;

            if (Neighbor(current, direction) is not Point neighbor ||
                neighbor == current || !IsWalkable(neighbor, profile))
                continue;

            // Looking backwards from the goal visits a predecessor. Charge the cost
            // to enter the CURRENT cell, just as a unit would on the way to the goal.
            Point from = backwards ? neighbor : current;
            Point to = backwards ? current : neighbor;

            // A diagonal cannot squeeze past either of the two walls beside it.
            if (diagonal && (!IsWalkable(new Point(from.X, to.Y), profile) ||
                !IsWalkable(new Point(to.X, from.Y), profile)))
                continue;

            double cost = GetTraversalCost(to);

            if (profile is not null)
                cost = profile.EntryCost(GetTerrain(to), cost);

            if (profile?.AdjustCost is { } adjust)
            {
                cost = adjust(from, to, cost);

                if (double.IsPositiveInfinity(cost))
                    continue;

                NavigationProfile.ValidateCost(cost);
            }

            double length = diagonal ? Math.Sqrt(2) : 1;
            yield return (neighbor, length * cost);
        }
    }

    private Point? Neighbor(Point from, CardinalDirections direction)
    {
        if (Layer is not null)
            return Layer.GetAdjacentTile(Layer[from]!, direction)?.GridCoordinatesAbs;

        // A standalone grid has no projection or wrapping.
        return direction switch
        {
            CardinalDirections.N => new Point(from.X, from.Y - 1),
            CardinalDirections.NE => new Point(from.X + 1, from.Y - 1),
            CardinalDirections.E => new Point(from.X + 1, from.Y),
            CardinalDirections.SE => new Point(from.X + 1, from.Y + 1),
            CardinalDirections.S => new Point(from.X, from.Y + 1),
            CardinalDirections.SW => new Point(from.X - 1, from.Y + 1),
            CardinalDirections.W => new Point(from.X - 1, from.Y),
            CardinalDirections.NW => new Point(from.X - 1, from.Y - 1),
            _ => null
        };
    }

    private bool Contains(Point tile) =>
        (uint)tile.X < Width && (uint)tile.Y < Height;

    private void CheckBounds(Point tile)
    {
        if (!Contains(tile))
            throw new ArgumentOutOfRangeException(nameof(tile));
    }
}
