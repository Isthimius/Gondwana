using Gondwana.Drawing.Coordinates;
using Gondwana.Scenes;

namespace Gondwana.Tests;

[Collection("Global engine state")]
public sealed class SceneLayerLifecycleTests
{
    [Fact]
    public void OrthogonalNeighborsAreAbsentOnlyBeyondUnwrappedEdges()
    {
        using var scene = new Scene();
        using var layer = scene.AddLayer(3, 2);
        var corner = layer[0, 0];
        Assert.NotNull(corner);

        Assert.Same(layer[1, 0], layer.GetAdjacentTile(corner, CardinalDirections.E));
        Assert.Null(layer.GetAdjacentTile(corner, CardinalDirections.NW));
        layer.WrapHorizontally = true;
        Assert.Null(layer.GetAdjacentTile(corner, CardinalDirections.NW));
        layer.WrapVertically = true;
        Assert.Same(layer[2, 1], layer.GetAdjacentTile(corner, CardinalDirections.NW));
    }

    [Fact]
    public void DetachedLayerRequiresAnOwnerForCollisionGroupsAndCanBeReattached()
    {
        using var original = new Scene();
        using var destination = new Scene();
        using var layer = original.AddLayer(1, 1);
        Assert.Same(original.CollisionGroups, layer.CollisionGroups);

        original.RemoveLayer(layer);

        Assert.Null(layer.Scene);
        Assert.Throws<InvalidOperationException>(() => layer.CollisionGroups);
        destination.AddLayer(layer);
        Assert.Same(destination, layer.Scene);
        Assert.Same(destination.CollisionGroups, layer.CollisionGroups);

        original.FullRefreshNeeded = false;
        destination.FullRefreshNeeded = false;
        layer.ShowGridLines = !layer.ShowGridLines;
        Assert.False(original.FullRefreshNeeded);
        Assert.True(destination.FullRefreshNeeded);
    }

    [Fact]
    public void UnrelatedSceneCannotDetachALayerAndDisposalRemovesItOnce()
    {
        using var owner = new Scene();
        using var unrelated = new Scene();
        var layer = owner.AddLayer(1, 1);
        var removed = new List<SceneLayer>();
        owner.SceneLayerRemoved += removed.Add;
        unrelated.SceneLayerRemoved += removed.Add;

        unrelated.RemoveLayer(layer);

        Assert.Empty(removed);
        Assert.Same(owner, layer.Scene);
        layer.Dispose();
        owner.RemoveLayer(layer);
        Assert.Same(layer, Assert.Single(removed));
        Assert.Null(layer.Scene);
        Assert.Empty(owner.SceneLayers);
    }
}
