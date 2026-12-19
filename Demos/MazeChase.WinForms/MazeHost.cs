using Gondwana.WinForms.Hosting;
using Gondwana.WinForms.Rendering;
using Gondwana.Scenes;

namespace Gondwana.Demos.MazeChase;

internal sealed class MazeHost : WinFormsGpuGameHost
{
    internal MazeRuntime Runtime { get; }

    internal MazeHost(WinFormGpuRenderSurfaceControl surface)
        : base(surface)
    {
        Runtime = new MazeRuntime(surface.Host, new FileScores());
    }

    protected override void OnKeyboardAdapterInitialized() =>
        Runtime.ConnectKeys((int)Keys.A,
            (int)Keys.Left, (int)Keys.Right, (int)Keys.Up, (int)Keys.Down,
            (int)Keys.D1, (int)Keys.D2, (int)Keys.Enter, (int)Keys.Escape, (int)Keys.Back);

    protected override Scene CreateInitialScene() => Runtime.Open();
    protected override void OnEngineInitialized() => Runtime.Start();
    protected override void UnhookEvents() => Runtime.Dispose();
}
