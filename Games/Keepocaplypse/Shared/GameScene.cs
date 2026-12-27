using Gondwana.Scenes;

namespace Keepocaplypse.Shared;

/// <summary>Selects the initial scene from the content loaded by GameHost.</summary>
public sealed class GameScene(GameContent content)
{
    public Scene Current { get; private set; } = Scene.Empty;

    public Scene CreateInitialScene()
    {
        // Choose the starting scene by its ID in Studio.
        Current = content.Loaded.Scenes["Main"];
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
