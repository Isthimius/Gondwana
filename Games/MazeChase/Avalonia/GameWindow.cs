using Avalonia.Controls;
using Gondwana.Avalonia.Rendering;
using Microsoft.Extensions.Logging;

namespace Gondwana.Games.MazeChase;

internal sealed class GameWindow : Window, IDisposable
{
    private bool _disposed;

    // OpenGL-accelerated render surface provided by Gondwana.Avalonia.
    private readonly AvaloniaGpuRenderSurfaceControl _renderSurface = new();
    private MazeHost? _host;

    internal GameWindow()
    {
        Title = "Maze Chase  /  Gondwana";
        Width = 888;
        Height = 744;
        MinWidth = 480;
        MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Deactivated += (_, _) => _host?.Runtime.LostFocus();

        _renderSurface.HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Stretch;
        _renderSurface.VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Stretch;

        Content = _renderSurface;
    }

    // Create the host once the window is fully loaded.
    /// <inheritdoc/>
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _host = new MazeHost(_renderSurface);
        _host.Initialize(logLevel: LogLevel.Warning);
        _renderSurface.Host.RequestLogicalResolution(MazeRuntime.Width, MazeRuntime.Height);
        _renderSurface.Focus();
    }

    /// <inheritdoc/>
    protected override void OnClosed(EventArgs e)
    {
        Dispose();
        base.OnClosed(e);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        // The GPU host owns the surface once constructed.
        if (_host is null)
            _renderSurface.Dispose();
        else
            _host.Dispose();

        _host = null;
    }
}
