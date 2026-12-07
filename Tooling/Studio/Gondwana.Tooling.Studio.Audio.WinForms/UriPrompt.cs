using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Audio.WinForms;

internal sealed class UriPrompt : Form
{
    private readonly TextBox _key = new() { Dock = DockStyle.Top, Margin = Padding.Empty, TabIndex = 0 };
    private readonly TextBox _uri = new() { Dock = DockStyle.Top, Margin = Padding.Empty, TabIndex = 1 };

    /// <summary>Gets the trimmed audio resource key entered by the user; the dialog does not validate it.</summary>
    public string ResourceKey => _key.Text.Trim();

    /// <summary>Gets the trimmed URI text entered by the user; the dialog does not parse it or contact the resource.</summary>
    public string SourceUri => _uri.Text.Trim();

    /// <summary>Creates a dialog for entering an audio key and URI without accessing the resource.</summary>
    /// <param name="dpi">The owning editor's current DPI.</param>
    public UriPrompt(int dpi)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dpi);
        int Px(int logical) => (int)Math.Round(logical * dpi / 96d, MidpointRounding.AwayFromZero);

        Icon = Gondwana.Tooling.Studio.Shared.WinForms.ToolingBranding.CreateIcon();
        Text = "Add URI audio";
        // Scale once using the owner DPI, as in the shared definition rename dialog.
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(Px(560), Px(218));
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 5,
            Padding = new Padding(Px(16), Px(12), Px(16), Px(16))
        };

        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Px(128)));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Px(120)));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Px(24)));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Px(38)));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Px(24)));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Px(40)));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var keyLabel = new Label
        {
            Text = "Resource key",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = Padding.Empty
        };

        var uriLabel = new Label
        {
            Text = "URI",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = Padding.Empty
        };

        var cancel = new Button
        {
            Text = "Cancel",
            DialogResult = DialogResult.Cancel,
            Size = new Size(Px(112), Px(40)),
            Anchor = AnchorStyles.Right | AnchorStyles.Bottom,
            Margin = new Padding(0, 0, Px(8), 0),
            TabIndex = 3
        };

        var ok = new Button
        {
            Text = "Add",
            DialogResult = DialogResult.OK,
            Size = new Size(Px(112), Px(40)),
            Anchor = AnchorStyles.Right | AnchorStyles.Bottom,
            Margin = Padding.Empty,
            TabIndex = 2
        };

        layout.Controls.Add(keyLabel, 0, 0);
        layout.SetColumnSpan(keyLabel, 3);
        layout.Controls.Add(_key, 0, 1);
        layout.SetColumnSpan(_key, 3);
        layout.Controls.Add(uriLabel, 0, 2);
        layout.SetColumnSpan(uriLabel, 3);
        layout.Controls.Add(_uri, 0, 3);
        layout.SetColumnSpan(_uri, 3);
        layout.Controls.Add(cancel, 1, 4);
        layout.Controls.Add(ok, 2, 4);

        Controls.Add(layout);
        ToolbarGlyphs.SetEditingGlyph(ok, ToolbarGlyphs.EditingCommand.Add);
        ToolbarGlyphs.SetEditingGlyph(cancel, ToolbarGlyphs.EditingCommand.Cancel);
        AcceptButton = ok;
        CancelButton = cancel;
        ToolingAppearance.Apply(this);
    }
}
