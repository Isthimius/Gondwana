using System.ComponentModel;
using System.Drawing.Drawing2D;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Tilesheets.WinForms;

/// <summary>Keeps a one-click eyedropper inside the mask Color row without replacing its native editor.</summary>
internal sealed class MaskColorPropertyGrid : PropertyGrid
{
    private readonly Button _pickButton = new()
    {
        Name = "PickMaskColor",
        AccessibleName = "Pick mask color from Preview",
        AccessibleDescription = "Choose the original RGBA color of a pixel in Preview or Image. Press Escape to cancel.",
        FlatStyle = FlatStyle.Flat,
        TabStop = true,
        Visible = false
    };

    private readonly ToolTip _tooltip = new();
    private Control? _table;
    private bool _canPick;
    private bool _picking;
    private bool _positionPending;
    private bool _positioning;
    private int? _colorValueLeft;
    private int _glyphSize;
    private Color _glyphColor;

    internal event EventHandler? PickMaskColorRequested;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool CanPickMaskColor
    {
        get => _canPick;
        set
        {
            if (_canPick == value)
                return;

            _canPick = value;
            RefreshButtonAppearance();
            QueuePosition();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool IsPickingMaskColor
    {
        get => _picking;
        set
        {
            if (_picking == value)
                return;

            _picking = value;
            RefreshButtonAppearance();
        }
    }

    internal Button PickButton => _pickButton;

    internal MaskColorPropertyGrid()
    {
        Dock = DockStyle.Fill;
        ToolbarVisible = false;
        HelpVisible = true;
        PropertySort = PropertySort.Categorized;
        Controls.Add(_pickButton);
        ToolingAppearance.Apply(_pickButton);
        ToolingAppearance.Apply(_tooltip);
        _pickButton.Click += (_, _) => PickMaskColorRequested?.Invoke(this, EventArgs.Empty);
        _pickButton.SizeChanged += (_, _) => RefreshButtonAppearance();
        SelectedObjectsChanged += (_, _) => ResetColorValueOrigin();
        SelectedGridItemChanged += (_, _) => QueuePosition();
        PropertySortChanged += (_, _) => ResetColorValueOrigin();
        RefreshButtonAppearance();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        QueuePosition();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        _positionPending = false;
        _colorValueLeft = null;
        base.OnHandleDestroyed(e);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ResetColorValueOrigin();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        QueuePosition();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);

        if (_pickButton is not null)
            RefreshButtonAppearance();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        RefreshButtonAppearance();
        ResetColorValueOrigin();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        ResetColorValueOrigin();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        QueuePosition();
    }

    /// <summary>Receives the native value-cell origin from the Color editor's paint callback.</summary>
    internal void ObserveColorValueOrigin(Control table, PointF origin)
    {
        if (!ReferenceEquals(table.Parent, this) || !float.IsFinite(origin.X))
            return;

        BindTable(table);
        _colorValueLeft = (int)MathF.Round(origin.X);

        // Move the real button after native painting finishes, using the actual
        // divider position instead of assuming a column ratio or resizing the grid.
        QueuePosition();
    }

    private void ResetColorValueOrigin()
    {
        _colorValueLeft = null;

        if (_pickButton is not null)
            _pickButton.Visible = false;

        _table?.Invalidate();
        QueuePosition();
    }

    private void QueuePosition()
    {
        if (_positionPending || _positioning || !IsHandleCreated || IsDisposed || Disposing)
            return;

        _positionPending = true;

        BeginInvoke(() =>
        {
            _positionPending = false;

            if (!IsDisposed && !Disposing)
                RefreshPickButton();
        });
    }

    /// <summary>Repositions after rebinding or restoring expanded property rows.</summary>
    internal void RefreshPickButton()
    {
        if (_positioning || !IsHandleCreated || IsDisposed || Disposing)
            return;

        _positioning = true;

        try
        {
            var table = Controls.Cast<Control>().FirstOrDefault(control =>
                control != _pickButton && control.IsHandleCreated &&
                control.AccessibilityObject.Role == AccessibleRole.Table);

            BindTable(table);

            if (table is null || !Visible || !table.Visible)
            {
                _pickButton.Visible = false;
                return;
            }

            PropertyDescriptor? color = SelectedObject is null
                ? null
                : TypeDescriptor.GetProperties(SelectedObject)["Color"];

            bool hasColor = color?.Category == "Mask";
            var row = hasColor ? FindColorRow(table.AccessibilityObject, color!.DisplayName) : null;
            Rectangle bounds = row is null ? Rectangle.Empty : RectangleToClient(row.Bounds);

            if (_colorValueLeft is not { } valueLeft || bounds.IsEmpty ||
                bounds.Top < table.Top || bounds.Bottom > table.Bottom ||
                bounds.Height < ToolbarSizing.Pixels(12, DeviceDpi))
            {
                _pickButton.Visible = false;
                return;
            }

            int size = bounds.Height;
            int left = table.Left + valueLeft - ToolbarSizing.Pixels(5, DeviceDpi) - size;

            int labelEnd = bounds.Left + ToolbarSizing.Pixels(24, DeviceDpi) + TextRenderer.MeasureText(
                color!.DisplayName,
                Font,
                Size.Empty,
                TextFormatFlags.NoPadding).Width;

            // Leave the label, expansion glyph and native divider usable even
            // when the user makes the label column very narrow.
            if (left < labelEnd || left + size > bounds.Right)
            {
                _pickButton.Visible = false;
                return;
            }

            _pickButton.Bounds = new Rectangle(
                left,
                bounds.Top,
                size,
                size);

            _pickButton.Visible = true;
            _pickButton.BringToFront();
            RefreshButtonAppearance();
        }
        finally
        {
            _positioning = false;
        }
    }

    private static AccessibleObject? FindColorRow(AccessibleObject table, string label)
    {
        for (int index = 0; index < table.GetChildCount(); index++)
        {
            var row = table.GetChild(index);

            if (row?.Role == AccessibleRole.Cell && row.Name == label &&
                (row.State & (AccessibleStates.Invisible | AccessibleStates.Offscreen)) == 0 &&
                !row.Bounds.IsEmpty)
            {
                return row;
            }
        }

        return null;
    }

    private void BindTable(Control? table)
    {
        if (ReferenceEquals(_table, table))
            return;

        if (_table is not null)
        {
            _table.Paint -= TablePainted;
            _table.SizeChanged -= TableChanged;
            _table.LocationChanged -= TableChanged;
            _table.MouseWheel -= TableMouseChanged;
            _table.MouseUp -= TableMouseChanged;
            _table.KeyUp -= TableKeyChanged;
        }

        _table = table;
        _colorValueLeft = null;

        if (_table is not null)
        {
            _table.Paint += TablePainted;
            _table.SizeChanged += TableChanged;
            _table.LocationChanged += TableChanged;
            _table.MouseWheel += TableMouseChanged;
            _table.MouseUp += TableMouseChanged;
            _table.KeyUp += TableKeyChanged;
        }
    }

    private void TablePainted(object? sender, PaintEventArgs e) => QueuePosition();
    private void TableChanged(object? sender, EventArgs e) => ResetColorValueOrigin();
    private void TableMouseChanged(object? sender, MouseEventArgs e) => QueuePosition();
    private void TableKeyChanged(object? sender, KeyEventArgs e) => QueuePosition();

    private void RefreshButtonAppearance()
    {
        var palette = ToolingAppearance.Palette;
        _pickButton.Enabled = Enabled && (_canPick || _picking);
        _pickButton.BackColor = _picking ? palette.Selection : palette.Surface;
        _pickButton.FlatAppearance.BorderColor = _picking ? palette.Accent : palette.Border;
        _tooltip.SetToolTip(
            _pickButton,
            _picking
                ? "Cancel color picking (Esc). Click a pixel in Preview or Image to use its original RGBA color."
                : "Pick mask color from Preview or Image.");

        Color color = !_pickButton.Enabled
            ? palette.DisabledForeground
            : _picking ? palette.SelectionForeground : palette.Foreground;

        int size = Math.Max(8, Math.Min(_pickButton.Width, _pickButton.Height) - ToolbarSizing.Pixels(4, DeviceDpi));

        if (_glyphSize == size && _glyphColor == color)
            return;

        var oldImage = _pickButton.Image;
        _pickButton.Image = CreateDropperGlyph(size, color);
        _glyphSize = size;
        _glyphColor = color;
        oldImage?.Dispose();
    }

    private static Bitmap CreateDropperGlyph(int pixels, Color color)
    {
        var image = new Bitmap(pixels, pixels);
        using var graphics = Graphics.FromImage(image);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.ScaleTransform(pixels / 16f, pixels / 16f);
        using var pen = new Pen(color, 1.4f) { LineJoin = LineJoin.Round };
        using var brush = new SolidBrush(color);
        PointF[] tube = [new(2, 11), new(9, 4), new(12, 7), new(5, 14), new(2, 14)];

        graphics.DrawPolygon(pen, tube);
        graphics.DrawLine(pen, 1, 15, 3, 13);
        graphics.FillEllipse(brush, 10, 0, 5, 5);
        graphics.DrawLine(pen, 7, 3, 13, 9);
        return image;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            BindTable(null);
            _tooltip.Dispose();
            var image = _pickButton.Image;
            _pickButton.Image = null;
            image?.Dispose();
        }

        base.Dispose(disposing);
    }
}
