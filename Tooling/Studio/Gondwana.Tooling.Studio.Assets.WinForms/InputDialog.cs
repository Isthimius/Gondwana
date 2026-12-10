using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

internal sealed class InputDialog : Form
{
    private readonly TextBox _textBox;
    private readonly Font _dialogFont;
    private readonly Font _inputFont;

    /// <summary>Gets the entered text with leading and trailing whitespace removed.</summary>
    public string Value => _textBox.Text.Trim();

    /// <summary>Creates a text-entry dialog with OK and Cancel buttons.</summary>
    /// <param name="title">Dialog window title.</param>
    /// <param name="prompt">Label describing the requested text.</param>
    /// <param name="initialValue">Initial text shown in the input box.</param>
    /// <param name="dpi">The owning window's DPI, used once to size the layout.</param>
    public InputDialog(string title, string prompt, string initialValue = "", int dpi = 96)
    {
        int Px(int logical) => (int)Math.Round(logical * dpi / 96d, MidpointRounding.AwayFromZero);

        _dialogFont = new Font("Segoe UI", 10.5f, FontStyle.Regular, GraphicsUnit.Point);
        _inputFont = new Font("Segoe UI", 11.5f, FontStyle.Regular, GraphicsUnit.Point);
        Icon = Gondwana.Tooling.Studio.Shared.WinForms.ToolingBranding.CreateIcon();
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.None; // The layout dimensions are already in physical pixels.
        Font = _dialogFont;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(Px(460), Px(168));

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 3,
            Padding = new Padding(Px(18), Px(16), Px(18), Px(18))
        };

        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Px(116)));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Px(116)));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var promptLabel = new Label
        {
            Text = prompt,
            AutoSize = true,
            Dock = DockStyle.Fill,
            MaximumSize = new Size(Px(424), 0),
            Margin = Padding.Empty
        };

        _textBox = new TextBox
        {
            Name = "InputValue",
            Text = initialValue,
            Font = _inputFont,
            Dock = DockStyle.Top,
            Margin = new Padding(0, Px(8), 0, Px(18))
        };

        var okButton = new Button
        {
            Text = "OK",
            AutoSize = false,
            Size = new Size(Px(108), Px(40)),
            Anchor = AnchorStyles.Right | AnchorStyles.Bottom,
            Margin = new Padding(0, 0, Px(6), 0),
            DialogResult = DialogResult.OK
        };

        var cancelButton = new Button
        {
            Text = "Cancel",
            AutoSize = false,
            Size = new Size(Px(108), Px(40)),
            Anchor = AnchorStyles.Right | AnchorStyles.Bottom,
            Margin = Padding.Empty,
            DialogResult = DialogResult.Cancel
        };

        ToolbarGlyphs.SetEditingGlyph(cancelButton, ToolbarGlyphs.EditingCommand.Cancel);
        layout.Controls.Add(promptLabel, 0, 0);
        layout.SetColumnSpan(promptLabel, 3);
        layout.Controls.Add(_textBox, 0, 1);
        layout.SetColumnSpan(_textBox, 3);
        layout.Controls.Add(okButton, 1, 2);
        layout.Controls.Add(cancelButton, 2, 2);
        Controls.Add(layout);

        AcceptButton = okButton;
        CancelButton = cancelButton;
        ToolingAppearance.Apply(this);

        // Scope prompts can wrap over several lines; keep their full height above the input.
        layout.PerformLayout();
        int preferredHeight = layout.GetPreferredSize(new Size(ClientSize.Width, 0)).Height;
        ClientSize = new Size(ClientSize.Width, Math.Max(ClientSize.Height, preferredHeight));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
        {
            _inputFont.Dispose();
            _dialogFont.Dispose();
        }
    }

    /// <summary>Shows a modal text-entry dialog and disposes it after closing.</summary>
    /// <param name="owner">Window owning the dialog.</param>
    /// <param name="title">Dialog window title.</param>
    /// <param name="prompt">Label describing the requested text.</param>
    /// <param name="initialValue">Initial input text.</param>
    /// <param name="password">Whether the input is masked.</param>
    /// <returns>Trimmed input on OK, including an empty string; null on cancellation.</returns>
    public static string? Show(
        IWin32Window owner,
        string title,
        string prompt,
        string initialValue = "",
        bool password = false)
    {
        int dpi = owner is Control parent ? parent.DeviceDpi : 96;
        using var dialog = new InputDialog(title, prompt, initialValue, dpi);
        dialog._textBox.UseSystemPasswordChar = password;

        return dialog.ShowDialog(owner) == DialogResult.OK
            ? dialog.Value
            : null;
    }
}
