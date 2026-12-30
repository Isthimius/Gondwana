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

        if (_path.CanStep(NextIndex))
            return true;

        if (!replan)
            return false;

        // Mid-step blockage: return along the same edge to the last safe waypoint
        // before turning onto the detour. This also handles a block at a corner.
        if (_remainingStep is Vector2 remaining)
            _remainingStep = remaining - StepOffset();

        _path = _path.Replan(from);
        NextIndex = _remainingStep.HasValue ? 0 : 1;
        return _path.Found;
    }

    internal bool MoveTowardWaypoint(ref float distanceLeft)
    {
        var target = new Vector2(Waypoint.X, Waypoint.Y);
        var delta = _remainingStep ?? (NextIndex == 0 ? AlignWithStart(target) : StepOffset());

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

    private Vector2 StepOffset()
    {
        var offset = _path.GetStepOffset(NextIndex);
        return new Vector2(offset.X, offset.Y);
    }

    private Vector2 AlignWithStart(Vector2 target)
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

        return delta;
    }

    private static float ShortestDelta(float delta, int period) =>
        delta - MathF.Round(delta / period) * period;
}
