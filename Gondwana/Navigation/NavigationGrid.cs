using System.Drawing;
using Gondwana.Drawing.Coordinates;
using Gondwana.Scenes;

namespace Gondwana.Navigation;

/// <summary>
/// A map of legal steps and their costs. All positions are zero-based (column, row)
/// coordinates. A layer supplies its own adjacency and wrapping rules.
/// </summary>
public sealed class NavigationGrid
{
    /// <summary>
    /// Leaves room for a diagonal step (less than twice the cost) through every
    /// cell of the largest possible grid without overflowing the route total.
    /// </summary>
    public const double MaximumTraversalCost = double.MaxValue / (2d * int.MaxValue * int.MaxValue);

    private static readonly CardinalDirections[] Directions = Enum.GetValues<CardinalDirections>();
    private readonly HashSet<Point> _blocked = [];
    private readonly Dictionary<Point, double> _costs = [];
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
        Pathfinder.FindPath(this, start, destination);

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

    /// <summary>Sets the cost to enter a tile. One is the minimum used by A* to estimate distances.</summary>
    public void SetTraversalCost(Point tile, double cost)
    {
        CheckBounds(tile);

        if (!double.IsFinite(cost) || cost < 1 || cost > MaximumTraversalCost)
            throw new ArgumentOutOfRangeException(nameof(cost), "Cost must be between 1 and MaximumTraversalCost.");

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
    public bool CanStep(Point from, Point to) => StepsFrom(from).Any(step => step.Tile == to);

    internal IEnumerable<(Point Tile, double Cost)> StepsFrom(Point from)
    {
        if (!IsWalkable(from))
            yield break;

        foreach (var direction in Directions)
        {
            bool diagonal = !IsHex && direction is CardinalDirections.NE or CardinalDirections.SE
                or CardinalDirections.SW or CardinalDirections.NW;

            if (diagonal && !AllowDiagonals)
                continue;

            if (Neighbor(from, direction) is not Point to || to == from || !IsWalkable(to))
                continue;

            // A diagonal cannot squeeze past either of the two walls beside it.
            if (diagonal && (!IsWalkable(new Point(from.X, to.Y)) || !IsWalkable(new Point(to.X, from.Y))))
                continue;

            double length = diagonal ? Math.Sqrt(2) : 1;
            yield return (to, length * GetTraversalCost(to));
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
