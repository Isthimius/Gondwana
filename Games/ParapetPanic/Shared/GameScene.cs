using Gondwana;
using Gondwana.Drawing.Coordinates;
using Gondwana.Scenes;

namespace ParapetPanic.Shared;

/// <summary>Builds the scene graph, then configures its views after binding.</summary>
public sealed class GameScene(GameContent content)
{
    public Scene Current { get; private set; } = Scene.Empty;

    // TODO: Build and return the initial Scene.
    // Example:
    //   var scene = new Scene();
    //   scene.AddLayer(columnCount: 8, rowCount: 8, width: 64, height: 64,
    //                  zOrder: 10, parallax: 1f,
    //                  coordinateSystem: CoordinateSystemTypes.Orthogonal);
    //   return scene;
    public Scene CreateInitialScene()
    {
        // Use the scene edited in Studio. For a blank scene instead, return Scene.Empty.
        Current = Engine.Instance.Serializers.Scenes.LoadScene(content.Archive, "Main.gscn");
        return Current;
    }

    // TODO: Create initial camera/view objects after the Scene has been created.
    public void CreateInitialViews()
    {
    }

    // TODO: Run after the initial scene and views are created, but before the scene is bound.
    public void OnSceneGraphCreated()
    {
    }

    // TODO: Run after the current scene has been bound to the render surface.
    public void OnSceneBound()
    {
    }
}
