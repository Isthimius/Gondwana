using Gondwana.Tooling.Studio.Assets.WinForms;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData(96, false)]
    [InlineData(144, false)]
    [InlineData(192, false)]
    [InlineData(96, true)]
    [InlineData(144, true)]
    [InlineData(192, true)]
    public void AssetInputDialogScalesAndKeepsWrappedPromptsAboveControls(int dpi, bool longPrompt) => RunSta(_ =>
    {
        string prompt = longPrompt
            ? "Directory to inspect recursively, or one GAF/ZIP. References outside the inspected scope and game code are UNKNOWN:"
            : "New filename (keep the extension):";

        using var dialog = new InputDialog(
            "Rename file (save and close documents first)",
            prompt,
            "  renamed.gspr  ",
            dpi);

        dialog.PerformLayout();
        var layout = Assert.Single(dialog.Controls.OfType<TableLayoutPanel>());
        layout.PerformLayout();
        var label = Assert.Single(layout.Controls.OfType<Label>());
        var input = Assert.Single(layout.Controls.OfType<TextBox>());
        var accept = Assert.IsType<Button>(dialog.AcceptButton);
        var cancel = Assert.IsType<Button>(dialog.CancelButton);

        Assert.Equal(AutoScaleMode.None, dialog.AutoScaleMode);
        Assert.Equal(460 * dpi / 96, dialog.ClientSize.Width);
        Assert.True(dialog.ClientSize.Height >= 168 * dpi / 96);
        Assert.Equal("renamed.gspr", dialog.Value);
        Assert.Equal(DialogResult.OK, accept.DialogResult);
        Assert.Equal(DialogResult.Cancel, cancel.DialogResult);
        Assert.Equal(new Size(108 * dpi / 96, 40 * dpi / 96), accept.Size);
        Assert.Equal(accept.Size, cancel.Size);
        Assert.True(input.Height >= input.PreferredHeight);
        Assert.True(label.Height >= label.GetPreferredSize(new Size(label.Width, 0)).Height);
        Assert.True(label.Bottom < input.Top);
        Assert.True(input.Bottom < accept.Top);
        Assert.True(accept.Right < cancel.Left);
        Assert.Equal(accept.Top, cancel.Top);

        foreach (Control control in layout.Controls)
            Assert.True(layout.DisplayRectangle.Contains(control.Bounds));
    });
}
