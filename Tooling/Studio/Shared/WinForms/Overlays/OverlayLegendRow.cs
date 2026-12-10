using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Independent visibility and color controls within the overlay dropdown.</summary>
internal sealed class OverlayLegendRow : UserControl
{
    private readonly OverlaySettings _settings;
    private readonly OverlayKind _kind;
    private readonly TableLayoutPanel _layout;
    private readonly CheckBox _toggle;
    private readonly Panel _swatch;
    private readonly Button _colorButton;

    /// <summary>Creates an initially checked visibility toggle and a color swatch that follows shared settings.</summary>
    /// <param name="kind">Overlay whose color the swatch displays.</param>
    /// <param name="label">Text beside the visibility toggle.</param>
    /// <param name="settings">Borrowed settings observed until this row is disposed.</param>
    /// <param name="visibilityChanged">Callback receiving the toggle's new checked state.</param>
    /// <param name="chooseColor">Callback invoked by the color-selection button.</param>
    /// <param name="visible">Initial visibility toggle state.</param>
    public OverlayLegendRow(
        OverlayKind kind,
        string label,
        OverlaySettings settings,
        Action<bool> visibilityChanged,
        Action chooseColor,
        bool visible = true)
    {
        _kind = kind;
        _settings = settings;
        AutoScaleMode = AutoScaleMode.None; // The menu measures physical sizes for its current DPI and font.

        _layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1
        };

        _layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30));
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));

        _toggle = new OverlayCheckBox
        {
            Text = label,
            Checked = visible,
            Dock = DockStyle.Fill,
            AutoSize = false
        };

        _toggle.CheckedChanged += (_, _) => visibilityChanged(_toggle.Checked);

        _swatch = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(
                4,
                7,
                4,
                7),
            BorderStyle = BorderStyle.FixedSingle
        };

        _swatch.Paint += (_, e) =>
        {
            using var brush = new SolidBrush(_settings[_kind]);
            e.Graphics.FillRectangle(brush, _swatch.ClientRectangle);
        };

        _colorButton = new Button
        {
            Text = "...",
            UseCompatibleTextRendering = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(2),
            AccessibleName = $"Choose {label} color"
        };

        ToolbarGlyphs.SetEditingGlyph(_colorButton, ToolbarGlyphs.EditingCommand.Color);
        _colorButton.Click += (_, _) => chooseColor();

        _layout.Controls.Add(_toggle, 0, 0);
        _layout.Controls.Add(_swatch, 1, 0);
        _layout.Controls.Add(_colorButton, 2, 0);
        Controls.Add(_layout);

        ToolingAppearance.Apply(this);
        Size = MeasureLayout(DeviceDpi, Font);
        _settings.Changed += SettingsChanged;
        SettingsChanged(this, EventArgs.Empty);
    }

    private void SettingsChanged(object? sender, EventArgs e) => _swatch.Invalidate();

    internal Size MeasureLayout(int dpi, Font font)
    {
        int Px(int logical) => ToolbarSizing.Pixels(logical, dpi);
        Font = font;
        _layout.ColumnStyles[1].Width = Px(30);
        _layout.ColumnStyles[2].Width = Px(42);
        _toggle.Margin = new Padding(Px(3));
        _swatch.Margin = new Padding(Px(4), Px(7), Px(4), Px(7));
        _colorButton.Margin = new Padding(Px(2));
        var toggleSize = _toggle.GetPreferredSize(Size.Empty);

        return new Size(
            Math.Max(Px(450), toggleSize.Width + _toggle.Margin.Horizontal + Px(30) + Px(42)),
            Math.Max(Px(32), toggleSize.Height + _toggle.Margin.Vertical));
    }

    private sealed class OverlayCheckBox : CheckBox
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Enabled)
            {
                base.OnPaint(e);
                return;
            }

            // WinForms' flat checkbox paints disabled text with a shadow derived from
            // BackColor, ignoring the disabled ForeColor supplied by ToolingAppearance.
            // Keep this correction local to the shared legend's left-aligned toggles.
            // ButtonBase is opaque: replacing its paint path must also erase the reused
            // buffer, otherwise old labels and neighboring control images remain visible.
            using var background = new SolidBrush(BackColor);
            e.Graphics.FillRectangle(background, ClientRectangle);
            int glyphSize = ToolbarSizing.Pixels(11, DeviceDpi);
            int textLeft = glyphSize + ToolbarSizing.Pixels(4, DeviceDpi);
            var glyphBounds = new Rectangle(0, (Height - glyphSize) / 2, glyphSize, glyphSize);
            var state = ButtonState.Flat | ButtonState.Inactive;

            if (Checked)
                state |= ButtonState.Checked;

            ControlPaint.DrawCheckBox(e.Graphics, glyphBounds, state);
            TextRenderer.DrawText(e.Graphics, Text, Font,
                new Rectangle(textLeft, 0, Math.Max(0, Width - textLeft), Height),
                ForeColor, BackColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.HidePrefix | TextFormatFlags.EndEllipsis);
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _settings.Changed -= SettingsChanged;

        base.Dispose(disposing);
    }
}
