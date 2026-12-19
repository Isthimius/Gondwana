using System;
using System.Drawing;
using System.Windows.Forms;
using Gondwana.WinForms.Rendering;
using Microsoft.Extensions.Logging;

namespace Gondwana.Demos.MazeChase;

internal sealed class GameWindow : Form
{
    // OpenGL-accelerated render surface provided by Gondwana.WinForms.
    private readonly WinFormGpuRenderSurfaceControl _renderSurface = new();
    private MazeHost? _host;

    internal GameWindow()
    {
        Text = "Maze Chase  /  Gondwana";
        ClientSize = new Size(888, 744);
        MinimumSize = new Size(480, 330);
        StartPosition = FormStartPosition.CenterScreen;
        Deactivate += (_, _) => _host?.Runtime.LostFocus();

        _renderSurface.Dock = DockStyle.Fill;
        Controls.Add(_renderSurface);
    }

    // Create the host once the form and all controls exist.
    /// <inheritdoc/>
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _host = new MazeHost(_renderSurface);
    }

    // Initialize AFTER the form is visible so SynchronizationContext is available,
    // which the engine requires to marshal callbacks back to the UI thread.
    // Tip: change LogLevel.Warning to LogLevel.Debug to see per-frame engine output.
    /// <inheritdoc/>
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _host!.Initialize(logLevel: LogLevel.Warning);
        _renderSurface.Host.RequestLogicalResolution(MazeRuntime.Width, MazeRuntime.Height);
        _renderSurface.Focus();
    }

    /// <inheritdoc/>
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _host?.Dispose();
        _host = null;
        base.OnFormClosed(e);
    }
}
