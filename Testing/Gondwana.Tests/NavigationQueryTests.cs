using System.Drawing;
using Gondwana.Drawing.Coordinates;
using Gondwana.Navigation;
using Gondwana.Scenes;

namespace Gondwana.Tests;

[Collection("Global engine state")]
public sealed class NavigationQueryTests
{
    [Fact]
    public void TwoUnitsCanTakeDifferentRoutesOnOneGrid()
    {
        var grid = new NavigationGrid(5, 3);
        var start = new Point(0, 1);
        var end = new Point(4, 1);
        var water = new Point(2, 1);
        grid.SetTerrain(water, "Water");
        var infantry = new NavigationProfile().Block("water");
        var boat = new NavigationProfile().Allow("Water", cost: 1.5);

        Assert.Equal(6, grid.FindPath(start, end, infantry).TotalCost);
        Assert.Equal(4.5, grid.FindPath(start, end, boat).TotalCost);
        Assert.Equal(4, grid.FindPath(start, end).TotalCost);
        Assert.False(grid.FindPath(start, water, infantry).Found);

        grid.SetWalkable(water, false);
        Assert.Equal(6, grid.FindPath(start, end, boat).TotalCost);
    }

    [Fact]
    public void RangeIncludesTheLastAffordableTileAndKeepsItsCheapestCost()
    {
        var grid = new NavigationGrid(3, 2);
        var goal = new Point(2, 0);
        grid.SetTraversalCost(1, 0, 8);

        var range = grid.GetReachableTiles(Point.Empty, budget: 4);

        Assert.Equal(0, range[Point.Empty]);
        Assert.Equal(4, range[goal]);
        Assert.False(range.ContainsKey(new Point(1, 0)));
        Assert.Single(grid.GetReachableTiles(Point.Empty, budget: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.GetReachableTiles(goal, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.GetReachableTiles(goal, -1));

        grid.SetWalkable(goal, false);
        Assert.Empty(grid.GetReachableTiles(goal));
    }

    [Fact]
    public void BreadthFirstCountsStepsWhileDijkstraAccountsForTerrain()
    {
        var grid = new NavigationGrid(3, 2);
        var goal = new Point(2, 0);
        grid.SetTraversalCost(1, 0, 8);
        var cheapest = grid.CreateDistanceField(goal);
        var fewest = grid.CreateStepField(goal);

        Assert.Equal(4, cheapest.GetDistance(Point.Empty));
        Assert.Equal(new Point(0, 1), cheapest.GetNextStep(Point.Empty));
        Assert.Equal(2, fewest.GetDistance(Point.Empty));
        Assert.Equal(new Point(1, 0), fewest.GetNextStep(Point.Empty));
        Assert.Null(fewest.GetNextStep(goal));
        Assert.Equal(0, cheapest.GetDistance(goal));

        grid.SetWalkable(goal, false);

        Assert.Equal(4, cheapest.GetDistance(Point.Empty));
        Assert.Equal(double.PositiveInfinity, grid.CreateDistanceField(goal).GetDistance(Point.Empty));
        Assert.Null(grid.CreateStepField(goal).GetNextStep(Point.Empty));
    }

    [Fact]
    public void BackwardSearchChargesTheDestinationAndHonorsForwardOnlyEdges()
    {
        var grid = new NavigationGrid(3, 1);
        var goal = new Point(2, 0);
        grid.SetTraversalCost(goal, 5);
        var eastbound = new NavigationProfile
        {
            AdjustCost = (from, to, cost) => to.X > from.X ? cost : double.PositiveInfinity
        };

        var towardEast = grid.CreateDistanceField(goal, eastbound);
        var towardWest = grid.CreateDistanceField(Point.Empty, eastbound);

        Assert.Equal(6, towardEast.GetDistance(Point.Empty));
        Assert.Equal(5, towardEast.GetDistance(new Point(1, 0)));
        Assert.Null(towardWest.GetNextStep(goal));
        Assert.False(grid.FindPath(goal, Point.Empty, eastbound).Found);
        Assert.Null(grid.CreateStepField(Point.Empty, eastbound).GetNextStep(goal));
    }

    [Theory]
    [InlineData(CoordinateSystemTypes.Orthogonal)]
    [InlineData(CoordinateSystemTypes.HexAxialPointedTop)]
    [InlineData(CoordinateSystemTypes.HexAxialFlatTop)]
    public void AStarAgreesWithTheSharedFieldFromEveryCell(CoordinateSystemTypes projection)
    {
        using var scene = new Scene();
        var layer = scene.AddLayer(6, 4, coordinateSystem: projection);
        layer.WrapHorizontally = true;
        layer.WrapVertically = true;
        var grid = new NavigationGrid(layer) { AllowDiagonals = true };
        grid.SetWalkable(1, 0, false);
        grid.SetTraversalCost(5, 0, 7);
        grid.SetTraversalCost(0, 3, 2.5);
        var field = grid.CreateDistanceField(Point.Empty);

        foreach (SceneLayerTile tile in layer)
        {
            var start = tile.GridCoordinatesAbs;
            var path = grid.FindPath(start, field.Destination);
            Assert.Equal(path.TotalCost, field.GetDistance(start), precision: 9);

            if (field.GetNextStep(start) is Point next)
            {
                Assert.True(grid.CanStep(start, next));
                Assert.True(field.GetDistance(next) < field.GetDistance(start));
            }
        }
    }

    [Fact]
    public void InvalidCostsCannotBreakTheHeuristic()
    {
        var profile = new NavigationProfile { AdjustCost = (_, _, _) => 0 };
        var grid = new NavigationGrid(2, 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => profile.Allow("Road", 0.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => profile.Allow("Road", double.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.FindPath(Point.Empty, new Point(1, 0), profile));
    }
}
