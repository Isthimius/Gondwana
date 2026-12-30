using System.Drawing;
using System.Numerics;
using Gondwana.Drawing.Coordinates;
using Gondwana.Drawing.Sprites;
using Gondwana.Navigation;
using Gondwana.Physics.Movement;
using Gondwana.Physics.Movement.Scripted;
using Gondwana.Scenes;

namespace Gondwana.Tests;

/// <summary>Exercises navigation through the same movement controller that SpriteManager advances.</summary>
[Collection("SpriteManager")]
public sealed class PathMovementTests : IDisposable
{
    private readonly Scene _scene = new();
    private readonly SceneLayer _layer;
    private readonly NavigationGrid _grid;
    private readonly Sprite _sprite;
    private readonly MovementController _movement;

    public PathMovementTests()
    {
        _layer = _scene.AddLayer(4, 4);
        _grid = new NavigationGrid(_layer);
        _sprite = SpriteManager.Instance.CreateSprite(_layer, default);
        _movement = _sprite.Movement;
    }

    public void Dispose()
    {
        SpriteManager.Instance.RemoveImmediately(_sprite);
        _scene.Dispose();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NavigationUsesItsOwnSpeedUntilAnIntegratedCommandTakesOver(bool setVelocity)
    {
        _movement.SetMaxSpeed(0.25f);
        _movement.SetLinearDamping(10f);
        _movement.SetVelocity(Vector2.UnitY);
        _movement.SetAcceleration(Vector2.UnitY);
        bool arrived = false;
        bool blocked = false;
        _movement.PathCompleted += _ => arrived = true;
        _movement.PathBlocked += _ => blocked = true;

        _movement.NavigateTo(_grid, new Point(3, 0), speed: 2f);
        _movement.AdvanceMovement(0.25f);
        Assert.Equal(new Vector2(0.5f, 0), _sprite.GetPosition());
        Assert.Equal(Vector2.Zero, _movement.MovementState.Velocity);
        Assert.Equal(Vector2.Zero, _movement.MovementState.Acceleration);
        Assert.True(_movement.IsScripted);

        // A keyboard handler writing zero on every idle frame would cancel the route.
        if (setVelocity)
            _movement.SetVelocity(Vector2.Zero);
        else
            _movement.SetAcceleration(Vector2.Zero);

        Assert.False(_movement.IsScripted);
        _movement.AdvanceMovement(2f);
        Assert.Equal(new Vector2(0.5f, 0), _sprite.GetPosition());
        Assert.False(arrived);
        Assert.False(blocked);
    }

    [Fact]
    public void ReplanningRetainsTheUnitProfile()
    {
        var infantry = new NavigationProfile().Block("Water");
        _grid.SetTerrain(new Point(0, 1), "Water");
        var blocked = new List<Point>();
        _movement.PathBlocked += blocked.Add;
        var goal = new Point(2, 0);
        _movement.NavigateTo(_grid, goal, speed: 1f, profile: infantry);
        _grid.SetWalkable(1, 0, false);

        _movement.AdvanceMovement(4f);

        Assert.Equal(goal, Assert.Single(blocked));
        Assert.Equal(Vector2.Zero, _sprite.GetPosition());
    }

    [Fact]
    public void OneScriptFollowsTheEntireDetourAndSpendsTheRemainingFrameAfterTurning()
    {
        var goal = new Point(2, 0);
        _grid.SetWalkable(new Point(1, 0), false);
        var path = _grid.FindPath(Point.Empty, goal);
        var waypoints = new List<Point>();
        var completed = new List<Point>();
        var started = new List<MovementScriptType>();
        var stopped = new List<MovementScriptType>();
        int callbacks = 0;
        _movement.WaypointReached += waypoints.Add;
        _movement.PathCompleted += completed.Add;
        _movement.ScriptedMovementStarted += script => started.Add(script.Type);
        _movement.ScriptedMovementStopped += script => stopped.Add(script.Type);

        _movement.SetVelocity(Vector2.UnitX);
        _movement.FollowPath(path, speed: 2f).OnComplete(() => callbacks++);
        _movement.AdvanceMovement(0.75f);

        Assert.Equal(new Vector2(0.5f, 1), _sprite.GetPosition());
        Assert.Equal(new Point(0, 1), Assert.Single(waypoints));
        Assert.True(_movement.IsScripted);
        Assert.False(_movement.MovementState.HasMotion);

        _movement.AdvanceMovement(1.25f);
        _movement.AdvanceMovement(1f);

        Assert.Equal(new Vector2(2, 0), _sprite.GetPosition());
        Assert.Equal(path.Waypoints.Skip(1), waypoints);
        Assert.Equal(goal, Assert.Single(completed));
        Assert.Equal(MovementScriptType.FollowPath, Assert.Single(started));
        Assert.Equal(MovementScriptType.FollowPath, Assert.Single(stopped));
        Assert.Equal(1, callbacks);
        Assert.False(_movement.IsScripted);
    }

    [Fact]
    public void NavigateToRetracesAPartialStepBeforeTakingANewRoute()
    {
        var goal = new Point(2, 0);
        var waypoints = new List<Point>();
        int callbacks = 0;
        _movement.WaypointReached += waypoints.Add;
        _movement.NavigateTo(_grid, goal, speed: 1f).OnComplete(() => callbacks++);
        _movement.AdvanceMovement(0.75f);
        Assert.Equal(new Vector2(0.75f, 0), _sprite.GetPosition());

        _grid.SetWalkable(new Point(1, 0), false);
        _movement.AdvanceMovement(1f);
        Assert.Equal(new Vector2(0, 0.25f), _sprite.GetPosition());

        _movement.AdvanceMovement(3.75f);
        Assert.Equal(new Vector2(2, 0), _sprite.GetPosition());
        Assert.DoesNotContain(new Point(1, 0), waypoints);
        Assert.Equal(1, callbacks);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFailedSearchOrBlockedPreparedPathStopsWithoutCompletion(bool search)
    {
        var goal = new Point(2, 0);
        var path = _grid.FindPath(Point.Empty, goal);
        var blocked = new List<Point>();
        bool completed = false;
        _movement.PathBlocked += blocked.Add;
        _movement.PathCompleted += _ => completed = true;
        _grid.SetWalkable(new Point(1, 0), false);

        if (search)
        {
            _grid.SetWalkable(new Point(0, 1), false);
            _movement.NavigateTo(_grid, goal, speed: 1f);
        }
        else
        {
            _movement.FollowPath(path, speed: 1f);
        }

        _movement.OnComplete(() => completed = true);
        _movement.AdvanceMovement(1f);

        Assert.Equal(goal, Assert.Single(blocked));
        Assert.False(completed);
        Assert.False(_movement.IsScripted);
        Assert.Equal(Vector2.Zero, _sprite.GetPosition());
    }

    [Fact]
    public void WaypointHandlerCanReplaceTheRouteBeforeTheFrameEnds()
    {
        bool completed = false;
        _movement.WaypointReached += _ => _movement.MoveTo(Vector2.One, durationSec: 1f);
        _movement.NavigateTo(_grid, new Point(3, 0), speed: 3f).OnComplete(() => completed = true);
        _movement.AdvanceMovement(1f);

        Assert.Equal(Vector2.UnitX, _sprite.GetPosition());
        _movement.AdvanceMovement(1f);
        Assert.Equal(Vector2.One, _sprite.GetPosition());
        Assert.False(completed);
    }

    [Fact]
    public void CancellingFromSpriteMovedSuppressesStaleWaypointAndCompletionEvents()
    {
        var notifications = new List<Point>();
        _movement.PathCompleted += notifications.Add;
        _movement.WaypointReached += notifications.Add;
        _sprite.SpriteMoved += _ => _movement.CancelScript();
        _movement.NavigateTo(_grid, new Point(1, 0), speed: 1f);
        _movement.AdvanceMovement(1f);

        Assert.Empty(notifications);
        Assert.False(_movement.IsScripted);
    }

    [Fact]
    public void ACollisionCorrectionStopsTheRouteInsteadOfSnappingBack()
    {
        var blocked = new List<Point>();
        _movement.PathBlocked += blocked.Add;
        _movement.NavigateTo(_grid, new Point(2, 0), speed: 1f);
        _movement.AdvanceMovement(0.5f);
        _sprite.SetPosition(Vector2.Zero);
        _movement.AdvanceMovement(1f);

        Assert.Equal(new Point(2, 0), Assert.Single(blocked));
        Assert.Equal(Vector2.Zero, _sprite.GetPosition());
    }

    [Fact]
    public void PathUsesTheSeamWithoutChangingIntegratedMovementSettings()
    {
        _layer.WrapHorizontally = true;
        var grid = new NavigationGrid(_layer);
        _movement.NavigateTo(grid, new Point(3, 0), speed: 1f);

        _movement.AdvanceMovement(0.25f);
        Assert.Equal(new Vector2(3.75f, 0), _sprite.GetPosition());
        _movement.AdvanceMovement(0.75f);
        Assert.Equal(new Vector2(3, 0), _sprite.GetPosition());
        Assert.False(_movement.WrapX);
    }

    [Fact]
    public void APartialStartAlignsWithTheGoalWithoutAnExtraWaypoint()
    {
        _sprite.SetPosition(new Vector2(0.75f, 0));
        var waypoints = new List<Point>();
        var completed = new List<Point>();
        _movement.WaypointReached += waypoints.Add;
        _movement.PathCompleted += completed.Add;
        _movement.NavigateTo(_grid, new Point(1, 0), speed: 1f);
        _movement.AdvanceMovement(0.25f);

        Assert.Empty(waypoints);
        Assert.Equal(new Point(1, 0), Assert.Single(completed));
        Assert.Equal(Vector2.UnitX, _sprite.GetPosition());
    }

    [Fact]
    public void ABlockedStartingCellCannotCompleteAStaleZeroLengthPath()
    {
        var blocked = new List<Point>();
        _movement.PathBlocked += blocked.Add;
        _movement.FollowPath(_grid.FindPath(Point.Empty, Point.Empty), speed: 1f);
        _grid.SetWalkable(Point.Empty, false);
        _movement.AdvanceMovement(1f);

        Assert.Equal(Point.Empty, Assert.Single(blocked));
        Assert.False(_movement.IsScripted);
    }

    [Fact]
    public void AHexEdgeTakesOneStepEvenWhenBothOffsetCoordinatesChange()
    {
        _layer.CoordinateSystemType = CoordinateSystemTypes.HexAxialPointedTop;
        _sprite.SetPosition(new Vector2(0, 1));
        _movement.NavigateTo(_grid, new Point(1, 2), speed: 1f);

        _movement.AdvanceMovement(0.5f);
        Assert.Equal(new Vector2(0.5f, 1.5f), _sprite.GetPosition());
        _movement.AdvanceMovement(0.5f);
        Assert.Equal(new Vector2(1, 2), _sprite.GetPosition());
    }

    [Fact]
    public void RemovingASpriteAtAWaypointReleasesTheTripImmediately()
    {
        var waypoints = new List<Point>();
        _movement.WaypointReached += waypoints.Add;
        _movement.WaypointReached += _ => SpriteManager.Instance.RemoveImmediately(_sprite);
        _movement.NavigateTo(_grid, new Point(3, 0), speed: 3f);
        _movement.AdvanceMovement(1f);

        Assert.Equal(new Point(1, 0), Assert.Single(waypoints));
        Assert.False(_movement.IsScripted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PublicRemovalAtAWaypointStopsTheRemainingFrame(bool removeThroughManager)
    {
        var waypoints = new List<Point>();
        bool completed = false;
        _movement.PathCompleted += _ => completed = true;

        _movement.WaypointReached += cell =>
        {
            waypoints.Add(cell);

            if (removeThroughManager)
                SpriteManager.Instance.Remove(_sprite);
            else
                _sprite.Dispose();
        };

        _movement.NavigateTo(_grid, new Point(3, 0), speed: 3f).OnComplete(() => completed = true);
        _movement.AdvanceMovement(1f);

        Assert.Equal(new Point(1, 0), Assert.Single(waypoints));
        Assert.Equal(Vector2.UnitX, _sprite.GetPosition());
        Assert.False(_movement.IsScripted);
        Assert.False(completed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DisplacementDuringArrivalBlocksTheRouteBeforeCompletion(bool onSpriteMoved)
    {
        var goal = new Point(1, 0);
        var blocked = new List<Point>();
        var waypoints = new List<Point>();
        bool completed = false;
        _movement.PathBlocked += blocked.Add;
        _movement.PathCompleted += _ => completed = true;
        _movement.WaypointReached += waypoints.Add;

        if (onSpriteMoved)
        {
            _sprite.SpriteMoved += _ =>
            {
                if (_sprite.GetPosition() == Vector2.UnitX)
                    _sprite.SetPosition(Vector2.Zero);
            };
        }
        else
        {
            _movement.WaypointReached += _ => _sprite.SetPosition(Vector2.Zero);
        }

        _movement.NavigateTo(_grid, goal, speed: 1f).OnComplete(() => completed = true);
        _movement.AdvanceMovement(1f);

        Assert.Equal(goal, Assert.Single(blocked));
        Assert.Equal(onSpriteMoved ? 0 : 1, waypoints.Count);
        Assert.Equal(Vector2.Zero, _sprite.GetPosition());
        Assert.False(_movement.IsScripted);
        Assert.False(completed);
    }

    [Theory]
    [InlineData(CoordinateSystemTypes.HexAxialPointedTop, true)]
    [InlineData(CoordinateSystemTypes.HexAxialPointedTop, false)]
    [InlineData(CoordinateSystemTypes.HexAxialFlatTop, true)]
    [InlineData(CoordinateSystemTypes.HexAxialFlatTop, false)]
    public void TwoCellHexSeamKeepsTheLocalEdgeAcrossUpdates(CoordinateSystemTypes projection, bool reverse)
    {
        bool horizontal = projection == CoordinateSystemTypes.HexAxialPointedTop;
        var layer = _scene.AddLayer(2, 2, coordinateSystem: projection);
        layer.WrapHorizontally = horizontal;
        layer.WrapVertically = !horizontal;
        var grid = new NavigationGrid(layer);
        var sprite = SpriteManager.Instance.CreateSprite(layer, default);

        try
        {
            sprite.SetPosition(reverse ? Vector2.Zero : Vector2.One);
            var goal = reverse ? new Point(1, 1) : Point.Empty;
            sprite.Movement.NavigateTo(grid, goal, speed: 1f);
            sprite.Movement.AdvanceMovement(0.25f);
            sprite.Movement.AdvanceMovement(0.25f);

            var midpoint = horizontal ? new Vector2(1.5f, 0.5f) : new Vector2(0.5f, 1.5f);
            Assert.Equal(midpoint, sprite.GetPosition());

            sprite.Movement.AdvanceMovement(0.5f);
            Assert.Equal(new Vector2(goal.X, goal.Y), sprite.GetPosition());
            Assert.False(sprite.Movement.IsScripted);
        }
        finally
        {
            SpriteManager.Instance.RemoveImmediately(sprite);
        }
    }

    [Theory]
    [InlineData(NavigationDirections.W, NavigationDirections.E, -1, 0)]
    [InlineData(NavigationDirections.N, NavigationDirections.S, 0, -1)]
    [InlineData(NavigationDirections.NW, NavigationDirections.SE, -1, -1)]
    [InlineData(NavigationDirections.NE, NavigationDirections.SW, 1, -1)]
    [InlineData(NavigationDirections.SW, NavigationDirections.NE, -1, 1)]
    public void OneWayEdgesChooseTheCorrectWrappedCopy(
        NavigationDirections exit,
        NavigationDirections entry,
        int dx,
        int dy)
    {
        var layer = _scene.AddLayer(2, 2);
        layer.WrapHorizontally = true;
        layer.WrapVertically = true;
        var grid = new NavigationGrid(layer) { AllowDiagonals = true };
        var goal = new Point(Math.Abs(dx), Math.Abs(dy));
        grid.SetSettings(Point.Empty, new NavigationSettings { Exit = exit });
        grid.SetSettings(goal, new NavigationSettings { Entry = entry });

        var path = grid.FindPath(Point.Empty, goal);
        Assert.Equal(new Point(dx, dy), path.GetStepOffset(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => path.GetStepOffset(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => path.GetStepOffset(2));

        var sprite = SpriteManager.Instance.CreateSprite(layer, default);

        try
        {
            sprite.Movement.FollowPath(path, speed: new Vector2(dx, dy).Length());
            sprite.Movement.AdvanceMovement(0.5f);

            var midway = layer.WrapGrid(new PointF(dx * 0.5f, dy * 0.5f));
            Assert.Equal(new Vector2(midway.X, midway.Y), sprite.GetPosition());

            sprite.Movement.AdvanceMovement(0.5f);
            Assert.Equal(new Vector2(goal.X, goal.Y), sprite.GetPosition());
        }
        finally
        {
            SpriteManager.Instance.RemoveImmediately(sprite);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReversingAOneWayGateInvalidatesTheEdgeEvenWhenTheGoalIsStillAdjacent(bool replan)
    {
        var layer = _scene.AddLayer(2, 2);
        layer.WrapHorizontally = true;
        var grid = new NavigationGrid(layer);
        var goal = new Point(1, 0);
        grid.SetSettings(Point.Empty, new NavigationSettings { Exit = NavigationDirections.W });
        var route = grid.FindPath(Point.Empty, goal);
        var sprite = SpriteManager.Instance.CreateSprite(layer, default);

        try
        {
            var blocked = new List<Point>();
            sprite.Movement.PathBlocked += blocked.Add;

            if (replan)
                sprite.Movement.NavigateTo(grid, goal, speed: 1f);
            else
                sprite.Movement.FollowPath(route, speed: 1f);

            sprite.Movement.AdvanceMovement(0.75f);
            Assert.Equal(new Vector2(1.25f, 0), sprite.GetPosition());

            grid.SetSettings(Point.Empty, new NavigationSettings { Exit = NavigationDirections.E });
            Assert.Equal(new Point(-1, 0), route.GetStepOffset(1));
            Assert.True(grid.CanStep(Point.Empty, goal));

            sprite.Movement.AdvanceMovement(0.75f);

            if (replan)
            {
                // Retrace westward progress back to zero before taking the east edge.
                Assert.Equal(Vector2.Zero, sprite.GetPosition());
                sprite.Movement.AdvanceMovement(0.5f);
                Assert.Equal(new Vector2(0.5f, 0), sprite.GetPosition());
                sprite.Movement.AdvanceMovement(0.5f);
                Assert.Equal(Vector2.UnitX, sprite.GetPosition());
                Assert.Empty(blocked);
            }
            else
            {
                Assert.Equal(new Vector2(1.25f, 0), sprite.GetPosition());
                Assert.Equal(goal, Assert.Single(blocked));
            }

            Assert.False(sprite.Movement.IsScripted);
        }
        finally
        {
            SpriteManager.Instance.RemoveImmediately(sprite);
        }
    }

    [Fact]
    public void InvalidCommandsPreserveTheCurrentScript()
    {
        var other = new NavigationGrid(_scene.AddLayer(4, 4));
        var goal = new Point(2, 0);
        var wrongStart = _grid.FindPath(new Point(1, 0), goal);
        _movement.NavigateTo(_grid, goal, speed: 1f);

        Assert.Throws<ArgumentException>(() => _movement.FollowPath(wrongStart, speed: 1f));
        Assert.Throws<ArgumentException>(() => _movement.NavigateTo(other, goal, speed: 1f));
        Assert.Throws<ArgumentOutOfRangeException>(() => _movement.NavigateTo(_grid, goal, speed: float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => _movement.NavigateTo(_grid, goal, speed: 0f));

        _movement.AdvanceMovement(2f);
        Assert.Equal(new Vector2(2, 0), _sprite.GetPosition());
    }
}
