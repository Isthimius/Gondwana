using System.Drawing;
using System.Numerics;
using Gondwana.Drawing.Coordinates;
using Gondwana.Navigation;

namespace Gondwana.Physics.Movement.Scripted;

/// <summary>
/// Tracks a single mover's progress. Several movers can share the same immutable list of waypoints.
/// </summary>
internal sealed class PathFollowMovementScript(
    NavigationPath path,
    Point destination,
    Vector2 origin,
    bool replan)
{
    private NavigationPath _path = path;
    private Vector2? _remainingStep;

    internal Point Destination { get; } = destination;
    internal Vector2 Position { get; private set; } = origin;
    internal int NextIndex { get; set; }
    internal Point Waypoint => _path.Waypoints[NextIndex];
    internal bool AtLastWaypoint => NextIndex == _path.Waypoints.Count - 1;

    internal bool PrepareNextStep()
    {
        if (!_path.Found)
            return false;

        // At index zero we are aligning with the start of the path.
        if (NextIndex == 0)
            return _path.CanOccupy(Waypoint);

        Point from = _path.Waypoints[NextIndex - 1];

        if (_path.CanStep(from, Waypoint))
            return true;

        if (!replan)
            return false;

        // Mid-step blockage: return along the same edge to the last safe waypoint
        // before turning onto the detour. This also handles a block at a corner.
        _path = _path.Replan(from);
        _remainingStep = null;

        if (!_path.Found)
            return false;

        bool alreadyAligned = Position == new Vector2(from.X, from.Y);
        NextIndex = alreadyAligned ? 1 : 0;
        return true;
    }

    internal bool MoveTowardWaypoint(ref float distanceLeft)
    {
        var target = new Vector2(Waypoint.X, Waypoint.Y);
        var delta = _remainingStep ?? GetStepDelta(target);

        // On a hex map an edge is one step even when both offset coordinates change.
        float distance = _path.Grid.IsHex
            ? MathF.Max(MathF.Abs(delta.X), MathF.Abs(delta.Y))
            : delta.Length();

        if (distanceLeft >= distance)
        {
            Position = target;
            _remainingStep = null;
            distanceLeft -= distance;
            return true;
        }

        // Keep the chosen local direction even if the displayed position wraps.
        var movement = delta * (distanceLeft / distance);
        _remainingStep = delta - movement;
        Position += movement;
        distanceLeft = 0;

        if (_path.Grid.Layer is { } layer)
        {
            var wrapped = layer.WrapGrid(new PointF(Position.X, Position.Y));
            Position = new Vector2(wrapped.X, wrapped.Y);
        }

        return false;
    }

    private Vector2 GetStepDelta(Vector2 target)
    {
        var delta = target - Position;
        var layer = _path.Grid.Layer;

        if (layer is null)
            return delta;

        // From column 0 to 9 on a ten-column ring, move one unit left.
        if (layer.WrapHorizontally)
            delta.X = ShortestDelta(delta.X, layer.GridColumnCount);

        if (layer.WrapVertically)
            delta.Y = ShortestDelta(delta.Y, layer.GridRowCount);

        if (NextIndex == 0 || delta.X == 0 || delta.Y == 0)
            return delta;

        // On a two-cell ring both signs are equally short. A staggered hex grid
        // permits only one of them. Ask the layer which edge leads to the waypoint.
        if (layer.WrapHorizontally && layer.GridColumnCount == 2 &&
            layer.CoordinateSystemType == CoordinateSystemTypes.HexAxialPointedTop)
        {
            var from = layer[_path.Waypoints[NextIndex - 1]]!;
            var east = delta.Y < 0 ? CardinalDirections.NE : CardinalDirections.SE;
            delta.X = layer.GetAdjacentTile(from, east)?.GridCoordinatesAbs == Waypoint ? 1 : -1;
        }

        if (layer.WrapVertically && layer.GridRowCount == 2 &&
            layer.CoordinateSystemType == CoordinateSystemTypes.HexAxialFlatTop)
        {
            var from = layer[_path.Waypoints[NextIndex - 1]]!;
            var south = delta.X < 0 ? CardinalDirections.SW : CardinalDirections.SE;
            delta.Y = layer.GetAdjacentTile(from, south)?.GridCoordinatesAbs == Waypoint ? 1 : -1;
        }

        return delta;
    }

    private static float ShortestDelta(float delta, int period) =>
        delta - MathF.Round(delta / period) * period;
}
