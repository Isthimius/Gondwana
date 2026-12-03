using Gondwana.WinForms.Rendering;
using Microsoft.Extensions.Logging;

namespace Gondwana.Demos.StarSiege;

internal sealed class GameWindow : Form
{
    private readonly WinFormGpuRenderSurfaceControl _surface = new() { Dock = DockStyle.Fill };
    private StarSiegeGameHost? _host;

    internal GameWindow()
    {
        Text = "Gondwana: Star Siege";
        ClientSize = new Size(StarSiegeGameHost.Width, StarSiegeGameHost.Height);
        MinimumSize = new Size(380, 460);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        Controls.Add(_surface);
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
                Close();
        };
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _host = new StarSiegeGameHost(_surface);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _host!.Initialize(logLevel: LogLevel.Warning);
        _surface.Host.RequestLogicalResolution(StarSiegeGameHost.Width, StarSiegeGameHost.Height);
        _surface.Focus();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _host?.Dispose();
        _host = null;
        base.OnFormClosed(e);
    }
}
