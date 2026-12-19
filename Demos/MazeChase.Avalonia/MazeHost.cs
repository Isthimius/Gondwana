using Gondwana.Avalonia.Hosting;
using Gondwana.Avalonia.Rendering;
using Gondwana.Scenes;
using Avalonia.Input;
using Gondwana.Input.SDL2;

namespace Gondwana.Demos.MazeChase;

internal sealed class MazeHost : AvaloniaGpuGameHost
{
    internal MazeRuntime Runtime { get; }

    internal MazeHost(AvaloniaGpuRenderSurfaceControl surface)
        : base(surface)
    {
        Runtime = new MazeRuntime(surface.Host, new FileScores());
    }

    protected override void OnKeyboardAdapterInitialized() =>
        Runtime.ConnectKeys((int)Key.A,
            (int)Key.Left, (int)Key.Right, (int)Key.Up, (int)Key.Down,
            (int)Key.D1, (int)Key.D2, (int)Key.Enter, (int)Key.Escape, (int)Key.Back);

    private SdlAudio? _audio;

    protected override void OnConfigurePlatform()
    {
        try
        {
            _audio = new SdlAudio();
            Engine.Managers.AudioResources.ConfigureBackend(_audio);
        }
        catch (Exception error) when (error is InvalidOperationException or DllNotFoundException)
        {
            System.Diagnostics.Trace.TraceWarning("Audio unavailable: {0}", error.Message);
        }
    }

    protected override void OnGamepadManagerInitialized()
    {
        try
        {
            Engine.InitializeSdlGamepadManager();
        }
        catch (Exception error) when (error is InvalidOperationException or DllNotFoundException)
        {
            System.Diagnostics.Trace.TraceWarning("Gamepad unavailable: {0}", error.Message);
        }
    }

    protected override void OnDisposed()
    {
        _audio?.Dispose();
        base.OnDisposed();
    }

    protected override Scene CreateInitialScene() => Runtime.Open();
    protected override void OnEngineInitialized() => Runtime.Start();
    protected override void UnhookEvents() => Runtime.Dispose();
}
