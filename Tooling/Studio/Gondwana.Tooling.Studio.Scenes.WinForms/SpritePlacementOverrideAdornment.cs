using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.CompilerServices;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>
/// Subtly marks visible sprite instance overrides and draws an inline reset glyph
/// without replacing the WinForms PropertyGrid or intercepting its value editors.
/// </summary>
/// <remarks>
/// The stock PropertyGrid has no public per-row painting API. The optional adornment
/// uses its internal GridView's row geometry and fails closed if WinForms changes
/// those implementation details. All property editing and resetting still use
/// the public PropertyGrid / SpritePlacementProperties contract.
/// </remarks>
internal sealed class SpritePlacementOverrideAdornment : IDisposable
{
    private const int WmPaint = 0x000F;
    private const int WmPrint = 0x0317;
    private const int WmPrintClient = 0x0318;
    private const int WmMouseLeave = 0x02A3;
    private const int WmMouseMove = 0x0200;
    private const int WmLeftDown = 0x0201;
    private const int WmLeftUp = 0x0202;
    private const int WmLeftDoubleClick = 0x0203;
    private const int RowLabel = 1;
    private const int RowEntire = 3;

    private static readonly ConditionalWeakTable<PropertyGrid, SpritePlacementOverrideAdornment> Instances = new();

    private readonly PropertyGrid _grid;
    private readonly ToolTip _resetToolTip = new();
    private readonly System.Windows.Forms.Timer _hoverDelay = new();
    private Bitmap? _resetGlyph;
    private int _resetGlyphPixels;
    private Control? _view;
    private ViewHook? _hook;
    private MethodInfo? _entryAtRow;
    private MethodInfo? _rectangleAtRow;
    private FieldInfo? _visibleRows;
    private string? _hoveredProperty;
    private bool _disposed;

    private readonly record struct OverrideRow(string Property, Rectangle Row, Rectangle Button);

    private SpritePlacementOverrideAdornment(PropertyGrid grid)
    {
        _grid = grid;
        ToolingAppearance.Apply(_resetToolTip);
        _hoverDelay.Interval = _resetToolTip.InitialDelay;
        _hoverDelay.Tick += ShowResetToolTip;
        _grid.ControlAdded += GridControlAdded;
        _grid.HandleCreated += GridHandleCreated;
        _grid.Layout += GridLayout;
        _grid.SelectedObjectsChanged += GridChanged;
        _grid.SelectedGridItemChanged += GridItemChanged;
        _grid.PropertyValueChanged += GridPropertyChanged;
        _grid.Disposed += GridDisposed;
        EnsureAttached();
    }

    internal static SpritePlacementOverrideAdornment Attach(PropertyGrid grid)
    {
        if (Instances.TryGetValue(grid, out var existing))
            return existing;

        var adornment = new SpritePlacementOverrideAdornment(grid);
        Instances.Add(grid, adornment);
        return adornment;
    }

    internal static SpritePlacementOverrideAdornment? For(PropertyGrid grid) =>
        Instances.TryGetValue(grid, out var adornment) ? adornment : null;

    private void GridControlAdded(object? sender, ControlEventArgs e) => EnsureAttached();
    private void GridHandleCreated(object? sender, EventArgs e) => EnsureAttached();
    private void GridLayout(object? sender, LayoutEventArgs e) => EnsureAttached();
    private void GridChanged(object? sender, EventArgs e) => Invalidate();
    private void GridItemChanged(object? sender, SelectedGridItemChangedEventArgs e) => Invalidate();
    private void GridPropertyChanged(object? sender, PropertyValueChangedEventArgs e) => Invalidate();
    private void GridDisposed(object? sender, EventArgs e) => Dispose();
    private void ViewHandleCreated(object? sender, EventArgs e) => AttachHandle();

    private void ViewHandleDestroyed(object? sender, EventArgs e)
    {
        ClearHover();
        _hook?.ReleaseHandle();
    }

    private void EnsureAttached()
    {
        if (_disposed || _grid.IsDisposed)
            return;

        Control? found = FindView(_grid);

        if (found is null)
            return;

        if (!ReferenceEquals(_view, found))
        {
            DetachView();
            _view = found;
            var type = found.GetType();
            _entryAtRow = type.GetMethod("GetGridEntryFromRow", BindingFlags.NonPublic | BindingFlags.Instance);
            _rectangleAtRow = type.GetMethod("GetRectangle", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            _visibleRows = type.GetField("_visibleRows", BindingFlags.NonPublic | BindingFlags.Instance);
            found.HandleCreated += ViewHandleCreated;
            found.HandleDestroyed += ViewHandleDestroyed;
        }

        AttachHandle();
    }

    private void AttachHandle()
    {
        if (_view is not { IsHandleCreated: true } || _entryAtRow is null || _rectangleAtRow is null ||
            _hook is not null && _hook.Handle == _view.Handle)
            return;

        _hook?.ReleaseHandle();
        _hook = new ViewHook(this);
        _hook.AssignHandle(_view.Handle);
        _view.Invalidate();
    }

    private static Control? FindView(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (child.GetType().Name == "PropertyGridView")
                return child;

            if (FindView(child) is { } nested)
                return nested;
        }

        return null;
    }

    private void DetachView()
    {
        ClearHover();
        _hook?.ReleaseHandle();
        _hook = null;

        if (_view is not null)
        {
            _view.HandleCreated -= ViewHandleCreated;
            _view.HandleDestroyed -= ViewHandleDestroyed;
        }

        _view = null;
        _entryAtRow = null;
        _rectangleAtRow = null;
        _visibleRows = null;
    }

    private void Invalidate()
    {
        if (!_disposed && _view is { IsDisposed: false, IsHandleCreated: true })
            _view.Invalidate();
    }

    /// <summary>Gets the visible reset glyph bounds in grid-view coordinates.</summary>
    internal bool TryGetResetButton(string property, out Rectangle bounds)
    {
        foreach (var row in OverrideRows())
        {
            if (!string.Equals(row.Property, property, StringComparison.Ordinal))
                continue;

            bounds = row.Button;
            return true;
        }

        bounds = Rectangle.Empty;
        return false;
    }

    private IEnumerable<OverrideRow> OverrideRows()
    {
        if (_view is not { IsDisposed: false } view || _grid.SelectedObject is not SpritePlacementProperties properties)
            yield break;

        int count = _visibleRows?.GetValue(view) is int rows
            ? Math.Clamp(rows, 0, 512)
            : Math.Clamp(view.ClientSize.Height / Math.Max(1, view.Font.Height) + 2, 0, 512);

        for (int index = 0; index < count; index++)
        {
            if (!TryRow(index, out var item, out var label, out var row))
                yield break;

            if (row.Top >= view.ClientSize.Height)
                yield break;

            if (row.Bottom <= 0 || row.Width <= 0 || row.Height <= 0 ||
                item.PropertyDescriptor?.Name is not { } name || !properties.CanInherit(name))
                continue;

            int iconSize = Math.Clamp((int)Math.Round(16f * view.DeviceDpi / 96f), 12, Math.Max(12, row.Height - 2));
            iconSize = Math.Min(iconSize, Math.Max(1, row.Height - 2));
            var button = new Rectangle(
                label.Right - iconSize - 4,
                row.Top + (row.Height - iconSize) / 2,
                iconSize,
                iconSize);

            if (button.X < label.Left + 5)
                continue;

            yield return new OverrideRow(name, row, button);
        }
    }

    private bool TryRow(int index, out GridItem item, out Rectangle label, out Rectangle row)
    {
        item = null!;
        label = row = Rectangle.Empty;

        if (_view is not { IsDisposed: false } view || _entryAtRow is null || _rectangleAtRow is null)
            return false;

        try
        {
            if (_entryAtRow.Invoke(view, [index]) is not GridItem entry ||
                _rectangleAtRow.Invoke(view, [index, RowLabel]) is not Rectangle labelRect ||
                _rectangleAtRow.Invoke(view, [index, RowEntire]) is not Rectangle rowRect)
                return false;

            item = entry;
            label = labelRect;
            row = Rectangle.Intersect(rowRect, view.ClientRectangle);
            return true;
        }
        catch (Exception ex) when (ex is TargetInvocationException or MemberAccessException or
                                   ArgumentException or InvalidOperationException or ObjectDisposedException)
        {
            // A changed internal grid implementation must not prevent Studio editing.
            return false;
        }
    }

    private bool HitButton(Point point, out string property)
    {
        foreach (var row in OverrideRows())
        {
            if (row.Button.Contains(point))
            {
                property = row.Property;
                return true;
            }
        }

        property = string.Empty;
        return false;
    }

    private void ResetAt(Point point)
    {
        if (!HitButton(point, out string property) || _grid.SelectedObject is not SpritePlacementProperties model)
            return;

        ClearHover();
        model.Inherit(property);
        _grid.Refresh();
        Invalidate();
    }

    private void HoverAt(Point point)
    {
        string? next = HitButton(point, out string property) ? property : null;

        if (next != _hoveredProperty)
        {
            ClearHover();
            _hoveredProperty = next;

            if (next is not null)
                _hoverDelay.Start();

            Invalidate();
        }

        if (next is not null && _view is not null)
            _view.Cursor = Cursors.Hand;
    }

    private void ShowResetToolTip(object? sender, EventArgs e)
    {
        _hoverDelay.Stop();

        if (_view is not { IsHandleCreated: true, IsDisposed: false } view ||
            _hoveredProperty is not { } property || !TryGetResetButton(property, out var button) ||
            !button.Contains(view.PointToClient(Cursor.Position)))
            return;

        _resetToolTip.Show("Restore to template default", view, button.Left, button.Bottom + 2, _resetToolTip.AutoPopDelay);
    }

    private void ClearHover()
    {
        if (_hoveredProperty is null)
            return;

        _hoveredProperty = null;
        _hoverDelay.Stop();

        if (_view is { IsHandleCreated: true, IsDisposed: false } view)
            _resetToolTip.Hide(view);
    }

    private void Paint(nint printHdc = default)
    {
        if (_view is not { IsHandleCreated: true, IsDisposed: false } view)
            return;

        var rows = OverrideRows().ToArray();

        if (_hoveredProperty is { } property)
        {
            var pointer = view.PointToClient(Cursor.Position);

            if (!rows.Any(row => row.Property == property && row.Button.Contains(pointer)))
                ClearHover();
        }

        if (rows.Length == 0)
            return;

        using var graphics = printHdc != nint.Zero
            ? Graphics.FromHdc(printHdc)
            : Graphics.FromHwnd(view.Handle);
        var state = graphics.Save();
        graphics.SetClip(view.ClientRectangle);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color accent = ToolingAppearance.Palette.Accent;

        foreach (var row in rows)
        {
            if (row.Row.Width <= 0 || row.Row.Height <= 0)
                continue;

            // A slight translucent wash keeps theme colors and text legible.
            using (var shade = new LinearGradientBrush(row.Row,
                       Color.FromArgb(26, accent),
                       Color.FromArgb(4, accent),
                       LinearGradientMode.Horizontal))
                graphics.FillRectangle(shade, row.Row);

            bool hover = string.Equals(_hoveredProperty, row.Property, StringComparison.Ordinal);
            using (var background = new SolidBrush(Color.FromArgb(hover ? 67 : 31, accent)))
                graphics.FillEllipse(background, row.Button);

            graphics.DrawImageUnscaled(GetResetGlyph(row.Button.Width), row.Button.Location);
        }

        graphics.Restore(state);
    }

    private Bitmap GetResetGlyph(int pixels)
    {
        if (_resetGlyph is not null && _resetGlyphPixels == pixels)
            return _resetGlyph;

        _resetGlyph?.Dispose();
        _resetGlyph = ToolingIconResources.TryCreateBitmap(IconProvider.Oxygen, "edit-undo.png", pixels)
            ?? ToolingIconResources.CreateBitmap(IconProvider.Icons8, "icons8-reset.png", pixels);
        _resetGlyphPixels = pixels;
        return _resetGlyph;
    }

    private static Point MousePoint(nint parameter)
    {
        long packed = parameter.ToInt64();
        return new Point(unchecked((short)(packed & 0xFFFF)), unchecked((short)((packed >> 16) & 0xFFFF)));
    }

    private sealed class ViewHook(SpritePlacementOverrideAdornment owner) : NativeWindow
    {
        private bool _pressed;

        protected override void WndProc(ref Message message)
        {
            if ((message.Msg == WmLeftDown || message.Msg == WmLeftDoubleClick) &&
                owner.HitButton(MousePoint(message.LParam), out _))
            {
                _pressed = true;
                return;
            }

            if (message.Msg == WmLeftUp && _pressed)
            {
                _pressed = false;
                owner.ResetAt(MousePoint(message.LParam));
                return;
            }

            base.WndProc(ref message);

            if (message.Msg == WmPaint)
                owner.Paint();
            else if ((message.Msg == WmPrint || message.Msg == WmPrintClient) && message.WParam != nint.Zero)
                owner.Paint(message.WParam);
            else if (message.Msg == WmMouseMove)
                owner.HoverAt(MousePoint(message.LParam));
            else if (message.Msg == WmMouseLeave)
                owner.HoverAt(new Point(-1, -1));
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _grid.ControlAdded -= GridControlAdded;
        _grid.HandleCreated -= GridHandleCreated;
        _grid.Layout -= GridLayout;
        _grid.SelectedObjectsChanged -= GridChanged;
        _grid.SelectedGridItemChanged -= GridItemChanged;
        _grid.PropertyValueChanged -= GridPropertyChanged;
        _grid.Disposed -= GridDisposed;
        _resetGlyph?.Dispose();
        _resetGlyph = null;
        DetachView();
        _hoverDelay.Dispose();
        _resetToolTip.Dispose();
    }
}
