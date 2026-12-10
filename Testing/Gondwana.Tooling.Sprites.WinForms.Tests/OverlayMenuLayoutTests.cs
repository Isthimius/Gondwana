using System.Reflection;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

namespace Gondwana.Tooling.Studio.Sprites.WinForms.Tests;

public sealed partial class InteractionTests
{
    /// <summary>Disabled opaque checkboxes must overwrite reused pixels, including remnants of a longer previous label.</summary>
    [Theory]
    [InlineData(96)]
    [InlineData(144)]
    [InlineData(192)]
    public void DisabledOverlayPaintClearsDirtyBufferAndPreviousLabel(int dpi) => Sta(root =>
    {
        var settings = OverlaySettings.Load(Path.Combine(root, "colors.json"));
        using var font = new Font("Segoe UI", 9f * dpi / 96f);
        using var row = new OverlayLegendRow(OverlayKind.Regions,
            "Selected region: atlas only (not applicable)", settings, _ => { }, () => { })
        {
            Enabled = false
        };
        row.Size = row.MeasureLayout(dpi, font);
        row.PerformLayout();
        var toggle = Descendants(row).OfType<CheckBox>().Single();
        using var actual = new Bitmap(toggle.Width, toggle.Height);
        using var expected = new Bitmap(toggle.Width, toggle.Height);

        using (var graphics = Graphics.FromImage(actual))
            graphics.Clear(Color.Magenta);

        PaintOverlayToggle(toggle, actual);
        toggle.Text = "Regions: atlas only (not applicable)";
        toggle.BackColor = Color.FromArgb(23, 31, 45);
        toggle.ForeColor = Color.FromArgb(174, 188, 208);

        using (var graphics = Graphics.FromImage(expected))
            graphics.Clear(toggle.BackColor);

        PaintOverlayToggle(toggle, actual);
        PaintOverlayToggle(toggle, expected);

        for (int y = 0; y < actual.Height; y++)
        {
            for (int x = 0; x < actual.Width; x++)
                Assert.Equal(expected.GetPixel(x, y), actual.GetPixel(x, y));
        }

        Assert.False(toggle.Enabled);
        Assert.True(toggle.Checked);
        Assert.False(File.Exists(settings.FilePath));
    });

    /// <summary>Checkbox text, swatch, and color selector fit a row measured once at its owning DPI.</summary>
    [Theory]
    [InlineData(96)]
    [InlineData(144)]
    [InlineData(192)]
    public void OverlayRowFitsDpiMetricsWithoutChangingItsActions(int dpi) => Sta(root =>
    {
        var settings = OverlaySettings.Load(Path.Combine(root, "colors.json"));
        var visibility = new List<bool>();
        int colors = 0;
        using var font = new Font("Segoe UI", 9f * dpi / 96f);
        using var row = new OverlayLegendRow(OverlayKind.Collision,
            "Collision: effective axis-aligned bounds", settings, visibility.Add, () => colors++);
        using var host = new ToolStripControlHost(row)
        {
            AutoSize = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            Size = row.MeasureLayout(dpi, font)
        };
        row.PerformLayout();
        var layout = Assert.Single(row.Controls.OfType<TableLayoutPanel>());
        layout.PerformLayout();
        var toggle = layout.Controls.OfType<CheckBox>().Single();
        var swatch = layout.Controls.OfType<Panel>().Single();
        var color = layout.Controls.OfType<Button>().Single();
        Assert.Equal(AutoScaleMode.None, row.AutoScaleMode);
        Assert.Equal(host.Size, row.Size);
        Assert.True(row.Width >= ToolbarSizing.Pixels(450, dpi));
        Assert.True(row.Height >= ToolbarSizing.Pixels(32, dpi));
        Assert.True(toggle.Width >= toggle.GetPreferredSize(Size.Empty).Width);
        Assert.True(toggle.Height >= toggle.GetPreferredSize(Size.Empty).Height);
        Assert.True(toggle.Right < swatch.Left);
        Assert.True(swatch.Right < color.Left);

        foreach (Control child in layout.Controls)
            Assert.True(layout.ClientRectangle.Contains(child.Bounds));

        toggle.Checked = false;
        color.PerformClick();
        Assert.Equal([false], visibility);
        Assert.Equal(1, colors);
        Assert.False(File.Exists(settings.FilePath));
    });

    /// <summary>Changing the dropdown font and reopening recomputes matching host/row sizes without accumulating text or scale.</summary>
    [Fact]
    public void OverlayHostsFollowFontChangesAndRepeatedOpening() => Sta(root =>
    {
        var settings = OverlaySettings.Load(Path.Combine(root, "colors.json"));
        using var owner = new Form { Size = new(1400, 900), Opacity = 0, ShowInTaskbar = false };
        var toolbar = new ToolStrip();
        owner.Controls.Add(toolbar);
        using var menu = OverlayMenu.Create(owner, settings,
        [
            (OverlayKind.Regions, "Selected region: atlas only (not applicable)", false),
            (OverlayKind.Collision, "Collision: effective axis-aligned bounds", true)
        ], _ => true, (_, _) => { });
        toolbar.Items.Add(menu);
        owner.Show();
        menu.ShowDropDown();
        Application.DoEvents();
        var hosts = menu.DropDownItems.OfType<ToolStripControlHost>().ToArray();
        var originalFont = menu.DropDown.Font;
        int originalHeight = hosts[0].Height;
        using var largerFont = new Font(originalFont.FontFamily, originalFont.SizeInPoints * 2);
        menu.DropDown.Font = largerFont;
        Application.DoEvents();
        Assert.True(hosts[0].Height > originalHeight);
        var enlarged = hosts.Select(host => host.Size).ToArray();

        for (int count = 0; count < 3; count++)
        {
            menu.HideDropDown();
            menu.ShowDropDown();
            Application.DoEvents();
            Assert.Equal(enlarged, hosts.Select(host => host.Size));
            Assert.Single(hosts.Select(host => host.Width).Distinct());

            foreach (var host in hosts)
            {
                Assert.Equal(host.Size, host.Control.Size);
                var toggle = Descendants(host.Control).OfType<CheckBox>().Single();
                Assert.True(toggle.Width >= toggle.GetPreferredSize(Size.Empty).Width);
                Assert.True(toggle.Height >= toggle.GetPreferredSize(Size.Empty).Height);
            }

            Assert.Equal("Selected region: atlas only (not applicable)",
                Descendants(hosts[0].Control).OfType<CheckBox>().Single().Text);
        }

        menu.HideDropDown();
        menu.DropDown.Font = originalFont;
    });

    private static void PaintOverlayToggle(CheckBox toggle, Bitmap bitmap)
    {
        using var graphics = Graphics.FromImage(bitmap);
        using var args = new PaintEventArgs(graphics, toggle.ClientRectangle);
        toggle.GetType().GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(toggle, [args]);
    }
}
