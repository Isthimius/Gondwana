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
    private static readonly NavigationSettings Inherit = new();
    private static readonly NavigationSettings Closed = new() { Walkable = false };
    private readonly Dictionary<Point, NavigationSettings> _overrides = [];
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
                    _overrides[new Point(x, y)] = Closed;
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

    /// <summary>
    /// Replaces the runtime overrides on one tile. Pass null to restore inheritance.
    /// Does not edit the scene, frames or tilesheet.
    /// </summary>
    public void SetSettings(Point tile, NavigationSettings? settings)
    {
        CheckBounds(tile);
        settings?.ThrowIfInvalid();

        if (settings is null || settings == Inherit)
        {
            if (_overrides.Remove(tile))
                Version++;

            return;
        }

        if (_overrides.GetValueOrDefault(tile) == settings)
            return;

        _overrides[tile] = settings;
        Version++;
    }

    /// <summary>Gets the current runtime, placement, frame and region settings in precedence order.</summary>
    public NavigationSettings GetSettings(Point tile)
    {
        CheckBounds(tile);
        var authored = Layer?[tile]?.EffectiveNavigation;

        if (_overrides.TryGetValue(tile, out var settings))
            return NavigationSettings.Resolve(settings, authored, null);

        return authored ?? NavigationSettings.Resolve(null, null, null);
    }

    // Start an edit with just the existing overrides. Copying the effective settings
    // would freeze unrelated values that should still follow a changing frame.
    private NavigationSettings Overrides(Point tile) => _overrides.GetValueOrDefault(tile, Inherit);

    /// <summary>Names a cell's terrain for profile lookup. An empty string removes the name.</summary>
    public void SetTerrain(Point tile, string terrain)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        SetSettings(tile, Overrides(tile) with { Terrain = terrain });
    }

    public string GetTerrain(Point tile) => GetSettings(tile).Terrain!;

    /// <summary>Changes whether a tile can be occupied without losing its traversal cost.</summary>
    public void SetWalkable(Point tile, bool walkable) =>
        SetSettings(tile, Overrides(tile) with { Walkable = walkable });

    public void SetWalkable(int x, int y, bool walkable) => SetWalkable(new Point(x, y), walkable);

    public bool IsWalkable(Point tile) => IsWalkable(tile, null);

    public bool IsWalkable(Point tile, NavigationProfile? profile) =>
        Contains(tile) && AllowsUnit(GetSettings(tile), profile);

    private static bool AllowsUnit(NavigationSettings settings, NavigationProfile? profile) =>
        settings.Walkable == true && (profile is null || double.IsFinite(profile.EntryCost(settings.Terrain!, 1)));

    /// <summary>Sets the cost to enter a tile. One is the minimum used by A* to estimate distances.</summary>
    public void SetTraversalCost(Point tile, double cost)
    {
        NavigationProfile.ValidateCost(cost);
        SetSettings(tile, Overrides(tile) with { TraversalCost = cost });
    }

    public void SetTraversalCost(int x, int y, double cost) => SetTraversalCost(new Point(x, y), cost);

    public double GetTraversalCost(Point tile) => GetTraversalCost(tile, null);

    /// <summary>
    /// Returns a terrain's entry cost for the specified profile, before edge adjustments
    /// or diagonal movement. Use IsWalkable to check whether the unit can occupy the cell.
    /// </summary>
    public double GetTraversalCost(Point tile, NavigationProfile? profile) =>
        EntryCost(GetSettings(tile), profile);

    private static double EntryCost(NavigationSettings settings, NavigationProfile? profile)
    {
        double cost = settings.TraversalCost!.Value;
        return profile?.EntryCost(settings.Terrain!, cost) ?? cost;
    }

    /// <summary>Checks one step using exactly the same rules as the path search.</summary>
    public bool CanStep(Point from, Point to) => CanStep(from, to, null);

    public bool CanStep(Point from, Point to, NavigationProfile? profile) =>
        StepsFrom(from, profile).Any(step => step.Tile == to);

    internal IEnumerable<(Point Tile, double Cost, Point Offset)> StepsFrom(
        Point current,
        NavigationProfile? profile = null,
        bool backwards = false)
    {
        if (!Contains(current))
            yield break;

        var here = GetSettings(current);

        if (!AllowsUnit(here, profile))
            yield break;

        foreach (var direction in Directions)
        {
            bool diagonal = !IsHex && direction is CardinalDirections.NE or CardinalDirections.SE
                or CardinalDirections.SW or CardinalDirections.NW;

            if (diagonal && !AllowDiagonals)
                continue;

            if (Neighbor(current, direction) is not Point neighbor ||
                neighbor == current || !Contains(neighbor))
                continue;

            var there = GetSettings(neighbor);

            if (!AllowsUnit(there, profile) || !AllowsDirection(here, there, direction, backwards))
                continue;

            // Looking backwards from the goal visits a predecessor. Charge the cost
            // to enter the CURRENT cell, just as a unit would on the way to the goal.
            Point from = backwards ? neighbor : current;
            Point to = backwards ? current : neighbor;

            // A diagonal cannot squeeze past either of the two walls beside it.
            if (diagonal && (!IsWalkable(new Point(from.X, to.Y), profile) ||
                !IsWalkable(new Point(to.X, from.Y), profile)))
                continue;

            var arrival = backwards ? here : there;
            double cost = EntryCost(arrival, profile);

            if (profile?.AdjustCost is { } adjust)
            {
                cost = adjust(from, to, cost);

                if (double.IsPositiveInfinity(cost))
                    continue;

                NavigationProfile.ValidateCost(cost);
            }

            double length = diagonal ? Math.Sqrt(2) : 1;
            var offset = StepOffset(current, neighbor, direction);
            yield return (neighbor, length * cost, offset);
        }
    }

    private static bool AllowsDirection(
        NavigationSettings here,
        NavigationSettings there,
        CardinalDirections direction,
        bool backwards)
    {
        // Compass values run clockwise. Four positions across the dial gives
        // the opposite side. To go east, leave via E and enter via W.
        var facing = (NavigationDirections)(1 << (int)direction);
        var opposite = (NavigationDirections)(1 << (((int)direction + 4) % 8));

        if (backwards)
            return (there.Exit & opposite) != 0 && (here.Entry & facing) != 0;

        return (here.Exit & facing) != 0 && (there.Entry & opposite) != 0;
    }

    private Point? Neighbor(Point from, CardinalDirections direction)
    {
        if (Layer is not null)
            return Layer.GetAdjacentTile(Layer[from]!, direction)?.GridCoordinatesAbs;

        return SquareNeighbor(from, direction);
    }

    private Point StepOffset(Point from, Point to, CardinalDirections direction)
    {
        // On a two-column ring, east and west lead to the same tile. Use the
        // actual legal edge before wrapping so a one-way gate stays one-way.
        if (Layer is { WrapHorizontally: true } or { WrapVertically: true })
        {
            Point? local = Layer.CoordinateSystemType switch
            {
                CoordinateSystemTypes.HexAxialFlatTop => HexAxialFlatTopCoordinates.UnwrappedNeighbor(from, direction),
                CoordinateSystemTypes.HexAxialPointedTop => HexAxialPointedTop.UnwrappedNeighbor(from, direction),
                _ => SquareNeighbor(from, direction)
            };

            to = local ?? throw new InvalidOperationException("The selected edge has no local neighbor.");
        }

        return new Point(to.X - from.X, to.Y - from.Y);
    }

    private static Point? SquareNeighbor(Point from, CardinalDirections direction)
    {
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
