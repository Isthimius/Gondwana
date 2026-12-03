using System.Runtime.InteropServices;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    /// <summary>Native scroll operations cannot move or repaint the fixed status window.</summary>
    [Theory]
    [InlineData(0x020A, 120 << 16)]
    [InlineData(0x020A, -120 << 16)]
    [InlineData(0x0115, 0)]
    [InlineData(0x0115, 1)]
    [InlineData(0x0115, 2)]
    [InlineData(0x0115, 3)]
    [InlineData(0x0114, 0)]
    [InlineData(0x0114, 1)]
    public void SceneStatusRemainsStationaryDuringNativeScroll(int message, int command) => RunSta(() =>
    {
        using var preview = new ScenePreviewControl { ShowGridLines = false };
        using var viewport = new ScenePreviewHost(preview);
        using var host = new Form { Size = new(800, 400), Opacity = 0, ShowInTaskbar = false };
        host.Controls.Add(viewport);
        host.Show();
        preview.Configure(ScrollingScene(), _ => null, _ => null);
        preview.AutoScrollPosition = new Point(300, 300);
        Application.DoEvents();

        var status = viewport.Controls.Cast<Control>().Single(control => control != preview);
        Assert.True(status.Visible);
        Assert.Equal(Color.White, status.BackColor);
        Assert.Equal(Color.Black, status.ForeColor);
        Assert.Same(preview.Parent, status.Parent);
        AssertStatusBottomCenter(preview, status);
        var statusBounds = status.Bounds;
        var text = status.Text;
        var before = preview.AutoScrollPosition;
        int moves = 0;
        int paints = 0;
        status.LocationChanged += (_, _) => moves++;
        status.Paint += (_, _) => paints++;

        var point = preview.PointToScreen(new Point(20, 20));
        SendPreviewMessage(
            preview.Handle,
            message,
            command,
            message == 0x020A ? (point.Y << 16) | (point.X & 0xffff) : 0);

        Assert.NotEqual(before, preview.AutoScrollPosition);
        Assert.Equal(statusBounds, status.Bounds);
        Application.DoEvents();
        Assert.Equal(statusBounds, status.Bounds);
        Assert.Equal(text, status.Text);
        Assert.Equal(0, moves);
        Assert.Equal(0, paints);
    });

    /// <summary>Status follows selection and font changes, stays clipped to the viewport, and releases with it.</summary>
    [Fact]
    public void SceneStatusTracksContentAndViewportWithoutEditingDocument() => RunSta(() =>
    {
        var definition = ScrollingScene();
        var layer = definition.Layers[0];
        using var preview = new ScenePreviewControl();
        using var viewport = new ScenePreviewHost(preview);
        using var host = new Form { Size = new(1000, 500), Opacity = 0, ShowInTaskbar = false };
        host.Controls.Add(viewport);
        preview.Configure(definition, _ => null, _ => null);
        preview.SetSelection(layer, 25, 13);
        preview.SetSelectedCells(new Rectangle(25, 13, 2, 3));
        host.Show();
        Application.DoEvents();

        var status = viewport.Controls.Cast<Control>().Single(control => control != preview);
        Assert.True(status.Visible);
        Assert.Contains("Active layer: test.layer", status.Text);
        Assert.Contains("6 cell(s) selected", status.Text);
        Assert.Contains("(25,13)", status.Text);
        AssertStatusBottomCenter(preview, status);
        Assert.Empty(layer.Tiles);
        int previousHeight = status.Height;
        preview.SpriteStatus = "Sprite: example";
        preview.Invalidate();
        Assert.EndsWith("Sprite: example", status.Text);
        Assert.True(status.Height > previousHeight);
        AssertStatusBottomCenter(preview, status);

        previousHeight = status.Height;
        using var largerFont = new Font(preview.Font.FontFamily, preview.Font.Size * 1.5f);
        preview.Font = largerFont;
        Assert.True(status.Height > previousHeight);
        AssertStatusBottomCenter(preview, status);
        ToolingAppearance.Apply(viewport);
        Assert.Equal(Color.White, status.BackColor);
        Assert.Equal(Color.Black, status.ForeColor);

        preview.Visible = false;
        Assert.False(status.Visible);
        preview.Visible = true;
        Assert.True(status.Visible);

        host.ClientSize = new Size(150, 100);
        Application.DoEvents();
        Assert.True(preview.ClientRectangle.Contains(status.Bounds));
        AssertStatusBottomCenter(preview, status);
        Assert.False(status.TabStop);

        preview.SetSelectedCells(new Rectangle(25, 13, 1, 1));
        Assert.DoesNotContain("Tile property fields edit", status.Text);
        Assert.Contains("Active cell (25,13)", status.Text);

        Assert.Equal(
            new IntPtr(-1),
            SendPreviewMessage(
                status.Handle,
                0x0084,
                0,
                0));

        preview.Configure(new SceneDefinition(), _ => null, _ => null);
        Assert.False(status.Visible);
        viewport.Dispose();
        Assert.True(status.IsDisposed);
        Assert.True(preview.IsDisposed);
    });

    private static SceneDefinition ScrollingScene() => new()
    {
        Layers =
        [
            new SceneLayerDefinition
            {
                ID = "test.layer", Columns = 100, Rows = 100, TileWidth = 16, TileHeight = 16
            }
        ]
    };

    private static void AssertStatusBottomCenter(Control preview, Control status)
    {
        Assert.Equal(preview.Top + preview.ClientSize.Height - 4, status.Bottom);
        Assert.InRange(Math.Abs(status.Left * 2 + status.Width - (preview.Left * 2 + preview.ClientSize.Width)), 0, 1);
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendPreviewMessage(
        IntPtr window,
        int message,
        IntPtr wParam,
        IntPtr lParam);
}
