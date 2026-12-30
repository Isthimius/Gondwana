using System.Drawing;
using System.Numerics;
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

        if (!_path.Found)
            return false;

        bool alreadyAligned = Position == new Vector2(from.X, from.Y);
        NextIndex = alreadyAligned ? 1 : 0;
        return true;
    }

    internal bool MoveTowardWaypoint(ref float distanceLeft)
    {
        var target = new Vector2(Waypoint.X, Waypoint.Y);
        var delta = target - Position;
        var layer = _path.Grid.Layer;

        // Example: from column 0 to 9 on a ten-column ring, move one unit left.
        if (layer?.WrapHorizontally == true)
            delta.X = ShortestDelta(delta.X, layer.GridColumnCount);

        if (layer?.WrapVertically == true)
            delta.Y = ShortestDelta(delta.Y, layer.GridRowCount);

        // On a hex map an edge is one step even when both offset coordinates change.
        float distance = _path.Grid.IsHex
            ? MathF.Max(MathF.Abs(delta.X), MathF.Abs(delta.Y))
            : delta.Length();

        if (distanceLeft >= distance)
        {
            Position = target;
            distanceLeft -= distance;
            return true;
        }

        Position += delta * (distanceLeft / distance);
        distanceLeft = 0;

        if (layer is not null)
        {
            var wrapped = layer.WrapGrid(new PointF(Position.X, Position.Y));
            Position = new Vector2(wrapped.X, wrapped.Y);
        }

        return false;
    }

    private static float ShortestDelta(float delta, int period) =>
        delta - MathF.Round(delta / period) * period;
}
