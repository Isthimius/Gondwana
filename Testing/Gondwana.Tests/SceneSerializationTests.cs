using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;

namespace Gondwana.Tests;

/// <summary>
/// Regression tests for the native GSCN scene ownership and runtime construction.
/// </summary>
[Collection("Global engine state")]
public sealed class SceneSerializationTests
{
    /// <summary>
    /// Verifies scene graph serializes clean ownership shape and round trips.
    /// </summary>
    [Fact]
    public void Gscn_RoundTripRestoresOwnershipAndTileState()
    {
        using var scene = new Scene();

        var layer = scene.AddLayer(
            2,
            2,
            16,
            16);

        layer.WrapHorizontally = true;
        layer.OriginPx = new(7, 9);

        var tile = layer[1, 1]!;
        tile.Nickname = "preserved tile";
        tile.Visible = false;

        var json = SceneDefinitionSerializer.Instance.ToJson(scene);
        Assert.DoesNotContain("$ref", json);
        Assert.DoesNotContain("parentSceneLayer", json);
        using var restored = SceneDefinitionSerializer.Instance.ToScene(SceneDefinitionSerializer.Instance.FromJson(json));

        var restoredLayer = Assert.Single(restored.SceneLayers);
        Assert.Same(restored, restoredLayer.Scene);
        Assert.True(restoredLayer.WrapHorizontally);
        Assert.Equal(new System.Drawing.Point(7, 9), restoredLayer.OriginPx);

        var restoredTile = restoredLayer[1, 1]!;
        Assert.Same(restoredLayer, restoredTile.SceneLayer);
        Assert.Equal("preserved tile", restoredTile.Nickname);
        Assert.False(restoredTile.Visible);
    }

    /// <summary>Normal construction registers scenes, while the null-object scene stays unregistered.</summary>
    [Fact]
    public void SceneConstruction_RegistersOnlyRuntimeScenes()
    {
        using var scene = new Scene();
        Assert.Contains(scene, SceneManager.Instance.GetAll());
        Assert.DoesNotContain(Scene.Empty, SceneManager.Instance.GetAll());
    }
}
