using Gondwana;

namespace Keepocaplypse.Shared;

/// <summary>One game's state and lifecycle, shared by all platform hosts.</summary>
public sealed class Game
{
    private static Engine Engine => Engine.Instance;

    public GameInput Input { get; } = new();
    public GameContent Content { get; } = new();
    public GameScene Scene { get; }
    public GameObjects Objects { get; }

    public Game()
    {
        Scene = new GameScene(Content);
        Objects = new GameObjects(Scene, Content);
    }

    // TODO: Run pre-initialization setup here, such as choosing config paths,
    // toggling feature flags, or preparing services before assets begin loading.
    public void OnInitializing()
    {
    }

    // TODO: Run after Engine.Initialize() completes but before the engine starts.
    public void OnEngineInitialized()
    {
        // For continuous gameplay, subscribe before the engine starts.
        // Engine.SimulationUpdating += UpdateGame;
    }

    // Uncomment together with the subscription and cleanup below.
    // private void UpdateGame(double deltaSeconds)
    // {
    //     // Advance game state using simulation seconds, not rendered frames.
    // }

    // TODO: Run after the engine has started. Start gameplay, timers, or music here.
    public void OnEngineStarted()
    {
    }

    // TODO: Run after the full host initialization sequence has completed.
    public void OnInitialized()
    {
    }

    // TODO: Unsubscribe any events subscribed during initialization to avoid memory leaks.
    public void UnhookEvents()
    {
        // Engine.SimulationUpdating -= UpdateGame;
        Input.UnhookEvents();
    }

    // TODO: Run just before the host begins disposing managed resources.
    public void OnDisposing()
    {
    }

    // TODO: Run after disposal is complete.
    public void OnDisposed()
    {
        Content.Dispose();
    }
}
