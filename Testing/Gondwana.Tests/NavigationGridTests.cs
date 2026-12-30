using System.Drawing;
using Gondwana.Drawing.Coordinates;
using Gondwana.Navigation;
using Gondwana.Scenes;

namespace Gondwana.Tests;

[Collection("Global engine state")]
public sealed class NavigationGridTests
{
    [Fact]
    public void AcceptedCostsStayFiniteOnStraightAndDiagonalRoutes()
    {
        var grid = new NavigationGrid(3, 2) { AllowDiagonals = true };
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.SetTraversalCost(1, 0, 1e308));

        for (int x = 0; x < grid.Width; x++)
        {
            for (int y = 0; y < grid.Height; y++)
                grid.SetTraversalCost(x, y, NavigationGrid.MaximumTraversalCost);
        }

        Assert.True(double.IsFinite(grid.FindPath(Point.Empty, new Point(2, 0)).TotalCost));
        Assert.True(double.IsFinite(grid.FindPath(Point.Empty, new Point(2, 1)).TotalCost));
    }

    [Fact]
    public void WrappedSearchRevalidatesAfterProjectionAndTileSizeChanges()
    {
        using var scene = new Scene();
        var layer = scene.AddLayer(6, 4);
        layer.WrapHorizontally = true;
        var grid = new NavigationGrid(layer);
        var goal = new Point(5, 0);
        Assert.Equal(1, grid.FindPath(Point.Empty, goal).TotalCost);

        layer.CoordinateSystemType = CoordinateSystemTypes.HexAxialFlatTop;
        layer.SetTileSize(31, 32);
        Assert.Throws<InvalidOperationException>(() => grid.FindPath(Point.Empty, goal));

        layer.SetTileSize(32, 32);
        Assert.Equal(1, grid.FindPath(Point.Empty, goal).TotalCost);
    }

    [Fact]
    public void ALongerRouteCanCostLessThanTheDirectRoute()
    {
        var grid = new NavigationGrid(5, 3);
        var start = new Point(0, 1);
        var goal = new Point(4, 1);
        var swamp = new Point(2, 1);
        grid.SetTraversalCost(swamp, 8);

        var path = grid.FindPath(start, goal);

        Assert.True(path.Found);
        Assert.Equal(start, path.Waypoints[0]);
        Assert.Equal(goal, path.Waypoints[^1]);
        Assert.DoesNotContain(swamp, path.Waypoints);
        Assert.Equal(6, path.TotalCost);
        Assert.Equal(7, path.Waypoints.Count);
        Assert.Equal(path.Waypoints.ToArray(), grid.FindPath(start, goal).Waypoints.ToArray());
    }

    [Fact]
    public void ChangesAffectFutureQueriesAndPreserveExistingRoutes()
    {
        bool[,] open = { { true }, { false }, { true } };
        var grid = new NavigationGrid(open);
        var end = new Point(2, 0);
        open[1, 0] = true;
        var missing = grid.FindPath(Point.Empty, end);

        Assert.False(missing.Found);
        Assert.Empty(missing.Waypoints);
        Assert.Equal(double.PositiveInfinity, missing.TotalCost);

        grid.SetWalkable(1, 0, true);
        grid.SetTraversalCost(1, 0, 2.5);
        var route = grid.FindPath(Point.Empty, end);
        grid.SetWalkable(1, 0, false);

        Assert.Equal(3.5, route.TotalCost);
        Assert.False(grid.FindPath(Point.Empty, end).Found);
        Assert.Equal(3, route.Waypoints.Count);
    }

    [Fact]
    public void ATripToTheCurrentCellStillRequiresAnOpenTile()
    {
        var grid = new NavigationGrid(2, 2);
        var stay = grid.FindPath(Point.Empty, Point.Empty);
        Assert.Equal(Point.Empty, Assert.Single(stay.Waypoints));
        Assert.Equal(0, stay.TotalCost);

        grid.SetWalkable(Point.Empty, false);

        Assert.False(grid.FindPath(Point.Empty, Point.Empty).Found);
        Assert.False(grid.FindPath(new Point(0, 1), Point.Empty).Found);
        Assert.False(grid.FindPath(new Point(2, 1), new Point(1, 1)).Found);
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.SetWalkable(-1, 0, true));
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.SetTraversalCost(0, 0, 0.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.SetTraversalCost(0, 0, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.SetTraversalCost(0, 0, double.PositiveInfinity));
    }

    [Fact]
    public void DiagonalsRequireClearanceOnBothSides()
    {
        var grid = new NavigationGrid(2, 2);
        var end = new Point(1, 1);
        Assert.Equal(2, grid.FindPath(Point.Empty, end).TotalCost);

        grid.AllowDiagonals = true;
        Assert.Equal(Math.Sqrt(2), grid.FindPath(Point.Empty, end).TotalCost);

        grid.SetWalkable(1, 0, false);
        Assert.False(grid.CanStep(Point.Empty, end));
        Assert.Equal(2, grid.FindPath(Point.Empty, end).TotalCost);

        grid.SetWalkable(0, 1, false);
        Assert.False(grid.FindPath(Point.Empty, end).Found);
    }

    [Theory]
    [InlineData(CoordinateSystemTypes.Orthogonal)]
    [InlineData(CoordinateSystemTypes.IsometricAxial)]
    [InlineData(CoordinateSystemTypes.IsometricRhombic)]
    [InlineData(CoordinateSystemTypes.ObliqueLeft)]
    [InlineData(CoordinateSystemTypes.ObliqueRight)]
    public void WrappedRoutesUseTheSeamAndStillRespectBlockedCorners(CoordinateSystemTypes projection)
    {
        using var scene = new Scene();
        var layer = scene.AddLayer(6, 6, coordinateSystem: projection);
        var grid = new NavigationGrid(layer);
        var goal = new Point(5, 5);
        Assert.Equal(10, grid.FindPath(Point.Empty, goal).TotalCost);

        layer.WrapHorizontally = true;
        layer.WrapVertically = true;
        Assert.Equal(2, grid.FindPath(Point.Empty, goal).TotalCost);

        grid.AllowDiagonals = true;
        Assert.Equal(Math.Sqrt(2), grid.FindPath(Point.Empty, goal).TotalCost);

        grid.SetWalkable(5, 0, false);
        Assert.Equal(2, grid.FindPath(Point.Empty, goal).TotalCost);
    }

    [Theory]
    [InlineData(CoordinateSystemTypes.HexAxialFlatTop, CardinalDirections.N, CardinalDirections.E)]
    [InlineData(CoordinateSystemTypes.HexAxialPointedTop, CardinalDirections.E, CardinalDirections.N)]
    public void HexNeighborsMatchTheSixEdgesInBothStaggerPhases(
        CoordinateSystemTypes projection,
        CardinalDirections valid,
        CardinalDirections invalid)
    {
        using var scene = new Scene();
        var layer = scene.AddLayer(6, 6, coordinateSystem: projection);
        var grid = new NavigationGrid(layer);

        foreach (var origin in new[] { new Point(2, 2), new Point(3, 3), Point.Empty })
        {
            layer.WrapHorizontally = layer.WrapVertically = origin == Point.Empty;
            var tile = layer[origin]!;
            Assert.NotNull(layer.GetAdjacentTile(tile, valid));
            Assert.Null(layer.GetAdjacentTile(tile, invalid));

            var neighbors = grid.StepsFrom(origin).Select(step => step.Tile).Distinct().ToArray();
            Assert.Equal(6, neighbors.Length);

            foreach (var neighbor in neighbors)
            {
                Assert.True(grid.CanStep(neighbor, origin));
                Assert.Equal(1, grid.FindPath(origin, neighbor).TotalCost);
            }
        }
    }
}
