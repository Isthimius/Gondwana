using Avalonia.Controls;
using Gondwana.Avalonia.Rendering;
using Microsoft.Extensions.Logging;

namespace Keepocaplypse.Avalonia;

internal sealed class GameWindow : Window
{
    // Gondwana.Avalonia bitmap-based render surface — works on all Avalonia desktop targets.
    private readonly AvaloniaBitmapRenderSurfaceControl _renderSurface = new();
    private readonly CancellationTokenSource _startup = new();
    private GameHost? _host;

    internal GameWindow()
    {
        this.Title     = "Keepocaplypse";
        this.Width     = 640;
        this.Height    = 640;
        this.CanResize = false;

        _renderSurface.HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Stretch;
        _renderSurface.VerticalAlignment   = global::Avalonia.Layout.VerticalAlignment.Stretch;

        Content = _renderSurface;
    }

    // Create the host once the window is fully loaded.
    /// <inheritdoc/>
    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _host = new GameHost(_renderSurface);
        // Tip: change LogLevel.Warning to LogLevel.Debug to see per-frame engine output.

        try
        {
            await _host.InitializeAsync(LogLevel.Warning, _startup.Token);
        }
        catch (OperationCanceledException) when (_startup.IsCancellationRequested)
        {
            // The window closed while assets were being read.
        }
        catch (Exception ex)
        {
            if (_startup.IsCancellationRequested)
                return;

            Console.Error.WriteLine(ex);
            Close();
        }
    }

    /// <inheritdoc/>
    protected override void OnClosed(EventArgs e)
    {
        _startup.Cancel();
        _startup.Dispose();
        _host?.Dispose();
        _host = null;
        base.OnClosed(e);
    }
}
