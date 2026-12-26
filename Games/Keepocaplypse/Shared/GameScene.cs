using Gondwana;
using Gondwana.Scenes;

namespace Keepocaplypse.Shared;

/// <summary>Loads the archive's definitions and selects the scene to bind.</summary>
public sealed class GameScene(GameContent content)
{
    public Scene Current { get; private set; } = Scene.Empty;

    public Scene CreateInitialScene()
    {
        // Load the packed definitions once. Choose the starting scene by its ID in Studio.
        var loaded = Engine.Instance.Serializers.LoadAll(content.Archive);
        Current = loaded.Scenes["Main"];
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
