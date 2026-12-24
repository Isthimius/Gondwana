using Avalonia.Controls;
using Gondwana.Avalonia.Rendering;
using Microsoft.Extensions.Logging;

namespace MyGame.Avalonia;

internal sealed class GameWindow : Window
{
//#if (UseGpuBackbuffer)
    // OpenGL-accelerated render surface provided by Gondwana.Avalonia.
    private readonly AvaloniaGpuRenderSurfaceControl _renderSurface = new();
//#else
    // Gondwana.Avalonia bitmap-based render surface — works on all Avalonia desktop targets.
    private readonly AvaloniaBitmapRenderSurfaceControl _renderSurface = new();
//#endif
    private GameHost? _host;

    internal GameWindow()
    {
        this.Title     = "__GameName__";
        this.Width     = 640;
        this.Height    = 640;
        this.CanResize = false;

        _renderSurface.HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Stretch;
        _renderSurface.VerticalAlignment   = global::Avalonia.Layout.VerticalAlignment.Stretch;

        Content = _renderSurface;
    }

    // Create the host once the window is fully loaded.
    /// <inheritdoc/>
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _host = new GameHost(_renderSurface);
        // Tip: change LogLevel.Warning to LogLevel.Debug to see per-frame engine output.
        _host.Initialize(logLevel: LogLevel.Warning);
    }

    /// <inheritdoc/>
    protected override void OnClosed(EventArgs e)
    {
        _host?.Dispose();
        _host = null;
        base.OnClosed(e);
    }
}
