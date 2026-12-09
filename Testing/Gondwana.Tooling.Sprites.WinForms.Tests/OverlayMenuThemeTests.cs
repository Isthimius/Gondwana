using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Sprites.WinForms.Tests;

public sealed partial class InteractionTests
{
    [Theory]
    [InlineData(ToolingTheme.Dark)]
    [InlineData(ToolingTheme.DarkBlue)]
    [InlineData(ToolingTheme.Light)]
    public void OverlayRowsRenderThemeTextAndRetainInteractionState(ToolingTheme theme) => Sta(root =>
    {
        var palette = ToolingPalette.For(theme);
        var settings = OverlaySettings.Load(Path.Combine(root, "colors.json"));
        var changes = new List<(OverlayKind Kind, bool Visible)>();
        using var owner = new Form();
        using var menu = OverlayMenu.Create(owner, settings,
        [
            (OverlayKind.Collision, "Collision: effective bounds", true),
            (OverlayKind.Overhang, "Overhang: runtime footprint", true),
            (OverlayKind.Regions, "Regions: atlas only (not applicable)", false)
        ], kind => kind != OverlayKind.Overhang, (kind, visible) => changes.Add((kind, visible)));
        ToolingAppearance.Apply(menu.DropDown);
        var rows = menu.DropDownItems.OfType<ToolStripControlHost>().Select(host => host.Control).ToArray();

        for (int index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            var toggle = Descendants(row).OfType<CheckBox>().Single();
            var button = Descendants(row).OfType<Button>().Single();
            bool applicable = index < 2;
            Assert.Equal(applicable, row.Enabled);
            Assert.Equal(applicable, toggle.Enabled);
            Assert.Equal(applicable, button.Enabled);
            Assert.Equal(index == 0, toggle.Checked);
            Assert.Equal(applicable ? ToolingAppearance.Palette.Foreground : ToolingAppearance.Palette.DisabledForeground,
                toggle.ForeColor);

            // Appearance is immutable per process. Exercise painting with each palette after
            // checking that the shared appearance assigned the current theme's semantic color.
            toggle.BackColor = palette.Background;
            toggle.ForeColor = applicable ? palette.Foreground : palette.DisabledForeground;
            using var bitmap = new Bitmap(toggle.Width, toggle.Height);
            toggle.DrawToBitmap(bitmap, toggle.ClientRectangle);
            int textPixels = 0;

            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = toggle.Width / 4; x < bitmap.Width; x++)
                {
                    if (bitmap.GetPixel(x, y).ToArgb() == toggle.ForeColor.ToArgb())
                        textPixels++;
                }
            }

            Assert.True(textPixels > 10, $"{theme}, applicable={applicable}, checked={toggle.Checked}: missing themed text pixels");

            if (applicable)
            {
                // GTS uses the same enabled rows; keep its native flat-checkbox rendering.
                using var baseline = new CheckBox
                {
                    Text = toggle.Text,
                    Size = toggle.Size,
                    Font = toggle.Font,
                    Checked = toggle.Checked,
                    FlatStyle = FlatStyle.Flat,
                    UseVisualStyleBackColor = false,
                    BackColor = toggle.BackColor,
                    ForeColor = toggle.ForeColor
                };
                using var expected = new Bitmap(baseline.Width, baseline.Height);
                baseline.DrawToBitmap(expected, baseline.ClientRectangle);

                for (int y = 0; y < bitmap.Height; y++)
                {
                    for (int x = 0; x < bitmap.Width; x++)
                        Assert.Equal(expected.GetPixel(x, y), bitmap.GetPixel(x, y));
                }

                toggle.Checked = !toggle.Checked;
            }
            else
            {
                row.Enabled = true;
                Assert.Equal(ToolingAppearance.Palette.Foreground, toggle.ForeColor);
                row.Enabled = false;
                Assert.Equal(ToolingAppearance.Palette.DisabledForeground, toggle.ForeColor);
                Assert.False(toggle.Enabled);
                Assert.False(button.Enabled);
            }
        }

        Assert.Equal(new[] { (OverlayKind.Collision, false), (OverlayKind.Overhang, true) }, changes);
        Assert.False(File.Exists(settings.FilePath));
    });
}
