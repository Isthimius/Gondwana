using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData("gts")]
    [InlineData("gani")]
    [InlineData("gsnd")]
    [InlineData("gscn")]
    [InlineData("gspr")]
    public void DefinitionEditorsUseSharedValidationControl(string format) => RunSta(root =>
    {
        using var studio = Host(root);
        var document = studio.NewDocument(format);
        document.Activate();
        Application.DoEvents();
        studio.ValidateActiveDocument();

        var dock = Descendants(document.Document.Editor).OfType<DockPanel>().Single();
        var pane = dock.Contents.OfType<DockContent>().Single(content => content.Text == "Validation");
        var validation = Assert.Single(pane.Controls.OfType<ValidationTextBox>());
        Assert.True(validation.ReadOnly);
        Assert.False(validation.DetectUrls);
        Assert.Equal(ToolingAppearance.Palette.Background, validation.BackColor);
        Assert.Equal(ToolingAppearance.Palette.Foreground, validation.ForeColor);
        Assert.NotEmpty(validation.Text);

        foreach (string line in validation.Lines.Where(line => !string.IsNullOrWhiteSpace(line)))
        {
            int index = validation.Text.IndexOf(line, StringComparison.Ordinal);
            validation.Select(index, line.Length);
            Assert.Equal(ValidationTextBox.ColorFor(line, ToolingAppearance.Current), validation.SelectionColor);
        }
    });

    [Fact]
    public void ValidationColorsRefreshIndependentlyAndKeepTextSelectable() => RunSta(_ =>
    {
        using var box = new ValidationTextBox();
        string[] messages = ["VALID: Passed.", "INFO: Loaded.", "WARNING: Missing image.", "ERROR: Invalid definition.", "Plain warning.png"];
        box.SetMessages(messages);

        Assert.Equal(messages, box.Lines);

        foreach (string message in messages)
        {
            int index = box.Text.IndexOf(message, StringComparison.Ordinal);
            box.Select(index, message.Length);
            Assert.Equal(ValidationTextBox.ColorFor(message, ToolingAppearance.Current), box.SelectionColor);
        }

        box.Select(0, 5);
        box.SetMessages(messages);
        Assert.Equal("VALID", box.SelectedText);
        box.SetMessages(["INFO: Recovered.\r\nDependency available.", "", "VALID: Passed."]);
        Assert.Equal(new[] { "INFO: Recovered.", "Dependency available.", "", "VALID: Passed." }, box.Lines);
        box.Select(box.Text.IndexOf("Dependency available.", StringComparison.Ordinal), "Dependency available.".Length);
        Assert.Equal(ValidationTextBox.ColorFor("INFO: Recovered.", ToolingAppearance.Current), box.SelectionColor);
        box.Select(box.Text.IndexOf("VALID:", StringComparison.Ordinal), 6);
        Assert.Equal(ValidationTextBox.ColorFor("VALID:", ToolingAppearance.Current), box.SelectionColor);
        box.SetMessages([]);
        Assert.Empty(box.Text);
    });

    [Theory]
    [InlineData(ToolingTheme.Dark)]
    [InlineData(ToolingTheme.DarkBlue)]
    [InlineData(ToolingTheme.Light)]
    public void ValidationSeverityColorsRemainDistinctAndReadable(ToolingTheme theme)
    {
        var palette = ToolingPalette.For(theme);
        var colors = new[] { "VALID:", "INFO:", "WARNING:", "ERROR:" }
            .Select(message => ValidationTextBox.ColorFor(message, theme)).ToArray();

        Assert.Equal(4, colors.Distinct().Count());
        Assert.Equal(palette.Foreground, ValidationTextBox.ColorFor("Loaded errors.gts", theme));

        foreach (var color in colors)
        {
            Assert.True(ValidationContrast(color, palette.Background) >= 4.5);
            Assert.True(ValidationContrast(color, palette.Surface) >= 4.5);
        }
    }

    private static double ValidationContrast(Color first, Color second)
    {
        static double Luminance(Color color)
        {
            static double Linear(byte value)
            {
                double n = value / 255d;
                return n <= .04045 ? n / 12.92 : Math.Pow((n + .055) / 1.055, 2.4);
            }

            return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
        }

        double a = Luminance(first);
        double b = Luminance(second);
        return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
    }
}
