using System.Drawing;
using System.Numerics;
using Gondwana.Drawing.Sprites;
using Gondwana.Navigation;
using Gondwana.Physics.Movement.Scripted;

namespace Gondwana.Physics.Movement;

public sealed partial class MovementController
{
    private PathFollowMovementScript? _path;

    /// <summary>Raised on arrival at each waypoint after the start, including the destination.</summary>
    public event Action<Point>? WaypointReached;

    /// <summary>Raised with the destination when the entire route completes successfully.</summary>
    public event Action<Point>? PathCompleted;

    /// <summary>
    /// Raised with the intended destination when there is no route, the next step is blocked
    /// and cannot be rerouted, or another system has moved the sprite off its route.
    /// </summary>
    public event Action<Point>? PathBlocked;

    /// <summary>Follows a previously calculated route, stopping if a step becomes impassable.</summary>
    /// <param name="path">A successful path starting at the grid cell nearest the mover.</param>
    /// <param name="speed">Positive, finite speed in grid units per second.</param>
    /// <returns>This controller for fluent configuration.</returns>
    /// <remarks>Use <see cref="NavigateTo(NavigationGrid, Point, float)"/> to automatically search for a detour.</remarks>
    public MovementController FollowPath(NavigationPath path, float speed)
    {
        ArgumentNullException.ThrowIfNull(path);
        var start = GetPathStart(path.Grid, speed);

        if (!path.Found || path.Waypoints[0] != start)
            throw new ArgumentException("The path must start at the mover's current cell.", nameof(path));

        return StartPath(path, path.Waypoints[^1], speed, replan: false);
    }

    /// <summary>
    /// Finds and follows a route using the sprite's selected scene profile, if any.
    /// Searches again with the same rules when the next step becomes impassable.
    /// If there is no route, the next movement update raises <see cref="PathBlocked"/>.
    /// </summary>
    /// <param name="navigation">The grid to query for the initial path and any detours.</param>
    /// <param name="destination">The goal in grid coordinates.</param>
    /// <param name="speed">Positive, finite speed in grid units per second.</param>
    /// <returns>This controller for fluent configuration.</returns>
    public MovementController NavigateTo(NavigationGrid navigation, Point destination, float speed) =>
        NavigateTo(navigation, destination, speed, (_mover as Sprite)?.NavigationProfile);

    /// <summary>
    /// Overrides the sprite's profile for this trip and its detours. Pass null
    /// explicitly to use the grid's own rules without changing the sprite.
    /// </summary>
    public MovementController NavigateTo(
        NavigationGrid navigation,
        Point destination,
        float speed,
        NavigationProfile? profile)
    {
        ArgumentNullException.ThrowIfNull(navigation);
        var start = GetPathStart(navigation, speed);
        var path = navigation.FindPath(start, destination, profile);
        return StartPath(path, destination, speed, replan: true);
    }

    private Point GetPathStart(NavigationGrid navigation, float speed)
    {
        if (speed <= 0 || !float.IsFinite(speed))
            throw new ArgumentOutOfRangeException(nameof(speed));

        if (_mover.PositionSpace != MovementSpace.Grid)
            throw new InvalidOperationException("A navigation path requires a grid-space mover.");

        if (navigation.Layer is { } layer && layer != _sceneLayer)
            throw new ArgumentException("The navigation grid belongs to a different scene layer.", nameof(navigation));

        var position = _mover.GetPosition();
        var nearest = new PointF(MathF.Round(position.X), MathF.Round(position.Y));

        // On a wrapped map a fractional start just past the last column can round to column zero.
        return Point.Round(navigation.Layer?.WrapGrid(nearest) ?? nearest);
    }

    private MovementController StartPath(
        NavigationPath path,
        Point destination,
        float speed,
        bool replan)
    {
        var script = new ScriptedMovement
        {
            Type = MovementScriptType.FollowPath,
            Origin = _mover.GetPosition(),
            Target = new Vector2(destination.X, destination.Y),
            SpeedPerSec = speed
        };

        var route = new PathFollowMovementScript(
            path,
            destination,
            script.Origin,
            replan);

        return StartScript(script, route);
    }

    private bool AdvancePath(PathFollowMovementScript route, float dt)
    {
        // One script owns the whole trip. If a frame crosses a corner, spend the
        // remaining distance along the next edge instead of cutting across it.
        float distanceLeft = _state.Script.SpeedPerSec * dt;

        if (!CanContinuePath(route))
            return true;

        while (distanceLeft > 0)
        {
            bool stepOpen = route.PrepareNextStep();

            if (!CanContinuePath(route, stepOpen))
                break;

            bool arrived = route.MoveTowardWaypoint(ref distanceLeft);

            if (_mover.GetPosition() != route.Position)
                _mover.SetPosition(route.Position);

            // SpriteMoved and WaypointReached may each move or remove the sprite,
            // even on the last step. Recheck before sending the next notification.
            if (!CanContinuePath(route) || !arrived)
                break;

            if (route.NextIndex > 0)
                WaypointReached?.Invoke(route.Waypoint);

            if (!CanContinuePath(route))
                break;

            if (route.AtLastWaypoint)
            {
                CompleteScript();

                if (_mover is not Sprite { _pendingDispose: true })
                    PathCompleted?.Invoke(route.Destination);

                break;
            }

            route.NextIndex++;
        }

        return true;
    }

    private bool CanContinuePath(PathFollowMovementScript route, bool stepOpen = true)
    {
        // A callback may already have started a different script. Leave it alone.
        if (_path != route)
            return false;

        // Public sprite removal is deferred until the end of the movement pass.
        bool removing = _mover is Sprite { _pendingDispose: true };

        if (!removing && stepOpen && _mover.GetPosition() == route.Position)
            return true;

        CancelScript();

        if (!removing)
            PathBlocked?.Invoke(route.Destination);

        return false;
    }
}
