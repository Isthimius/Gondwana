using System;
using System.Drawing;
using System.Windows.Forms;
using Gondwana.WinForms.Rendering;
using Microsoft.Extensions.Logging;

namespace MyGame.WinForms;

internal sealed class GameWindow : Form
{
//#if (UseGpuBackbuffer)
    // OpenGL-accelerated render surface provided by Gondwana.WinForms.
    private readonly WinFormGpuRenderSurfaceControl _renderSurface = new();
//#else
    // SkiaSharp-backed render surface provided by Gondwana.WinForms.
    private readonly WinFormBitmapRenderSurfaceControl _renderSurface = new();
//#endif
    private readonly CancellationTokenSource _startup = new();
    private GameHost? _host;

    internal GameWindow()
    {
        this.Text             = "__GameName__";
        this.ClientSize       = new Size(640, 640);
        this.FormBorderStyle  = FormBorderStyle.FixedSingle;
        this.StartPosition    = FormStartPosition.CenterScreen;
        this.MinimizeBox      = false;
        this.MaximizeBox      = false;

        _renderSurface.Dock = DockStyle.Fill;
        Controls.Add(_renderSurface);
    }

    // Create the host once the form and all controls exist.
    /// <inheritdoc/>
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _host = new GameHost(_renderSurface);
    }

    // Initialize AFTER the form is visible so SynchronizationContext is available,
    // which the engine requires to marshal callbacks back to the UI thread.
    // Tip: change LogLevel.Warning to LogLevel.Debug to see per-frame engine output.
    /// <inheritdoc/>
    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);

        try
        {
            await _host!.InitializeAsync(LogLevel.Warning, _startup.Token);
        }
        catch (OperationCanceledException) when (_startup.IsCancellationRequested)
        {
            // The window closed while assets were being read.
        }
        catch (Exception ex)
        {
            if (_startup.IsCancellationRequested)
                return;

            MessageBox.Show(this, ex.Message, "Unable to start game", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }
    }

    /// <inheritdoc/>
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _startup.Cancel();
        _startup.Dispose();
        _host?.Dispose();
        _host = null;
        base.OnFormClosed(e);
    }
}
