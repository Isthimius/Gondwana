using Avalonia.Input;
using Gondwana.Avalonia.Hosting;
using Gondwana.Avalonia.Rendering;
using Gondwana.Scenes;

namespace Gondwana.Demos.Adventure;

internal sealed class AdventureGameHost : AvaloniaGpuGameHost
{
    private readonly AdventureRuntime _game;

    internal AdventureGameHost(AvaloniaGpuRenderSurfaceControl surface) : base(surface)
        => _game = new AdventureRuntime(surface.Host);

    protected override void OnConfigurePlatform()
    {
        base.OnConfigurePlatform();
#if WINDOWS
        Engine.UseNAudio();
#endif
    }

    protected override void LoadAssets() => _game.LoadAssets();
    protected override Scene CreateInitialScene() => _game.CreateScene();
    protected override void OnSceneBound() => _game.OnSceneBound(Scene!);
    protected override void CreateDirectDrawings() => _game.CreateDirectDrawings();

    protected override void OnKeyboardAdapterInitialized() =>
        _game.HookKeyboard(
            Engine.Input.KeyboardEventPoller!,
            ((int)Key.Left, "left"),
            ((int)Key.Right, "right"),
            ((int)Key.A, "a"),
            ((int)Key.D, "d"),
            ((int)Key.Up, "up"),
            ((int)Key.W, "w"),
            ((int)Key.Down, "down"),
            ((int)Key.S, "s"),
            ((int)Key.M, "m"),
            ((int)Key.V, "v"),
            ((int)Key.Space, "space"),
            ((int)Key.P, "p"),
            ((int)Key.R, "r"),
            ((int)Key.F3, "f3"));

    protected override void OnEngineInitialized()
    {
        Engine.Configuration.TargetFPS = 60;
        _game.Start();
    }

    protected override void UnhookEvents() => _game.UnhookEvents();
}
