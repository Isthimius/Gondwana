using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Gondwana.Tooling.Studio.Tilesheets.WinForms.Editing;

namespace Gondwana.Tooling.Studio.Tilesheets.WinForms;

internal sealed class ImageViewport : ScrollableControl, IMessageFilter
{
    private const float ZoomStepFactor = 1.25f;
    private int _zoomWheelDelta;
    private bool _fitSelected;
    private bool _updatingExtent;
    private TilesheetFrameDrag? _pendingFrameDrag;
    private Rectangle _dragThreshold;
    private bool _isPickingColor;

    internal bool SelectedFrameOnly { get; }

    internal Rectangle? SelectedFrameBounds
    {
        get
        {
            if (SelectedRegion is not { } region || SelectedFrame is not { } frame)
                return null;

            var (columns, rows) = TilesheetDefinitionValidator.GridSize(region);

            if (frame.X < 0 || frame.Y < 0 || frame.X >= columns || frame.Y >= rows ||
                region.TileSize.Width <= 0 || region.TileSize.Height <= 0)
                return null;

            try
            {
                return FrameGeometry.Bounds(region, frame.X, frame.Y);
            }
            catch (OverflowException)
            {
                return null;
            }
        }
    }

    private RectangleF ContentBounds
    {
        get
        {
            if (Image is null)
                return RectangleF.Empty;

            if (!SelectedFrameOnly)
                return new RectangleF(PointF.Empty, Image.Size);

            if (SelectedFrameBounds is not { } bounds)
                return RectangleF.Empty;

            var region = SelectedRegion!;
            RectangleF content = bounds;

            if (Overlays.Contains("Padding"))
                Include(PaddingBounds(region, bounds));

            if (Overlays.Contains("Overhang"))
                Include(OverhangBounds(region, bounds));

            if (Overlays.Contains("Collision"))
                Include((SelectedFrameMetadata()?.CollisionAdjust ?? region.CollisionAdjust).ApplyTo(bounds));

            // Leave space for the outlines even when the frame fills the viewport.
            content.Inflate(4, 4);
            return content;

            void Include(RectangleF overlay)
            {
                if (overlay.Width >= 0 && overlay.Height >= 0)
                    content = RectangleF.Union(content, overlay);
            }
        }
    }

    private PointF ImageOffset
    {
        get
        {
            if (!SelectedFrameOnly)
                return PointF.Empty;

            var content = ContentBounds;

            return new PointF(
                Math.Max(0, (ClientSize.Width / Zoom - content.Width) / 2) - content.X,
                Math.Max(0, (ClientSize.Height / Zoom - content.Height) / 2) - content.Y);
        }
    }

    private TilesheetFrameDefinition? SelectedFrameMetadata() =>
        SelectedRegion?.Frames.FirstOrDefault(frame =>
            frame is not null && frame.XTile == SelectedFrame?.X && frame.YTile == SelectedFrame?.Y);

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<TilesheetRegionDefinition, Point, TilesheetFrameDrag?>? CreateFrameDrag { get; set; }

    /// <summary>Gets or sets the borrowed preview bitmap; the owner must dispose replaced images.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Bitmap? Image { get; set; }

    /// <summary>Gets or sets the tilesheet definition supplying regions and overlays, or null when unavailable.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public TilesheetDefinition? Definition { get; set; }

    /// <summary>Gets or sets the region highlighted and prioritized for hit testing, or null for no region selection.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public TilesheetRegionDefinition? SelectedRegion { get; set; }

    /// <summary>Gets or sets the selected frame column and row within the selected region, or null for no frame selection.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Point? SelectedFrame { get; set; }

    /// <summary>Gets the mutable set of overlay-kind names enabled for painting.</summary>
    public HashSet<string> Overlays { get; } = Enum.GetValues<OverlayKind>().Where(kind => kind <= OverlayKind.Collision).Select(kind => kind.ToString()).ToHashSet();

    /// <summary>Gets or sets the shared color settings used to paint overlays.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public OverlaySettings Colors { get; set; } = OverlaySettings.Default;

    /// <summary>Occurs after a frame hit, supplying its region and zero-based column and row.</summary>
    public event Action<TilesheetRegionDefinition, Point>? FrameSelected;

    /// <summary>Gets or sets whether clicks select source pixels instead of frames.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool IsPickingColor
    {
        get => _isPickingColor;
        set
        {
            _isPickingColor = value;
            _pendingFrameDrag = null;
            Cursor = value ? Cursors.Cross : Cursors.Default;
        }
    }

    /// <summary>Occurs when a visible image pixel is clicked while color picking is active.</summary>
    internal event Action<Point>? SourcePixelPicked;

    /// <summary>Occurs when Escape or a right click cancels color picking.</summary>
    internal event Action? ColorPickingCancelled;

    /// <summary>Gets the displayed pixels per source-image pixel.</summary>
    public float Zoom { get; private set; } = 1;

    /// <summary>Gets whether Fit is currently selected.</summary>
    internal bool IsFit => _fitSelected;

    /// <summary>Occurs when magnification or Fit state changes.</summary>
    internal event Action? ZoomChanged;

    /// <summary>Gets or sets the placeholder text displayed when no preview image is available.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Message { get; set; } = "Choose a loose image to preview.";

    /// <summary>Creates a scrollable image viewport, optionally fitting only the selected frame.</summary>
    public ImageViewport(bool selectedFrameOnly = false)
    {
        SelectedFrameOnly = selectedFrameOnly;
        _fitSelected = selectedFrameOnly;
        ToolingAppearance.PreserveColors(this);
        DoubleBuffered = true;
        AutoScroll = true;
        Dock = DockStyle.Fill;
        BackColor = Color.FromArgb(30, 30, 30);
        ResizeRedraw = true;
    }

    /// <summary>Changes magnification while preserving the viewport center as far as scrolling permits.</summary>
    /// <param name="zoom">Pixels per source pixel, clamped to the range 0.05 through 16.</param>
    public void SetZoom(float zoom)
    {
        var content = ContentBounds;
        var offset = SelectedFrameOnly
            ? new PointF(
                Math.Max(0, (ClientSize.Width - content.Width * Zoom) / 2),
                Math.Max(0, (ClientSize.Height - content.Height * Zoom) / 2))
            : PointF.Empty;

        var center = new PointF(
            (ClientSize.Width / 2f - AutoScrollPosition.X - offset.X) / Zoom,
            (ClientSize.Height / 2f - AutoScrollPosition.Y - offset.Y) / Zoom);

        _fitSelected = false;
        Zoom = Math.Clamp(zoom, .05f, 16f);
        UpdateExtent();

        AutoScrollPosition = new Point(
            Math.Max(0, (int)(center.X * Zoom - ClientSize.Width / 2f)),
            Math.Max(0, (int)(center.Y * Zoom - ClientSize.Height / 2f)));

        Invalidate();
        ZoomChanged?.Invoke();
    }

    internal void ZoomIn() => SetZoom(Zoom * ZoomStepFactor);

    internal void ZoomOut() => SetZoom(Zoom / ZoomStepFactor);

    /// <inheritdoc/>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Application.AddMessageFilter(this);
    }

    /// <inheritdoc/>
    protected override void OnHandleDestroyed(EventArgs e)
    {
        Application.RemoveMessageFilter(this);
        base.OnHandleDestroyed(e);
    }

    bool IMessageFilter.PreFilterMessage(ref Message message)
    {
        const int MouseWheel = 0x020A;
        const int ControlKey = 0x0008;

        if (message.Msg != MouseWheel)
            return false;

        long buttonsAndDelta = message.WParam.ToInt64();

        if ((buttonsAndDelta & ControlKey) == 0)
        {
            _zoomWheelDelta = 0;
            return false;
        }

        long position = message.LParam.ToInt64();
        var screenPoint = new Point(unchecked((short)position), unchecked((short)(position >> 16)));

        // Wheel messages can target the focused property editor. Route Ctrl+wheel
        // by the window under the pointer without taking focus or committing edits.
        if (!Visible || !IsHandleCreated || WindowFromPoint(screenPoint) != Handle)
        {
            _zoomWheelDelta = 0;
            return false;
        }

        return ZoomWithMouseWheel(PointToClient(screenPoint), unchecked((short)(buttonsAndDelta >> 16)), true);
    }

    internal bool ZoomWithMouseWheel(Point location, int delta, bool controlPressed)
    {
        if (!controlPressed || ContentBounds.IsEmpty || !ClientRectangle.Contains(location))
        {
            _zoomWheelDelta = 0;
            return false;
        }

        _zoomWheelDelta += delta;
        const int WheelNotch = 120;

        while (_zoomWheelDelta >= WheelNotch)
        {
            ZoomIn();
            _zoomWheelDelta -= WheelNotch;
        }

        while (_zoomWheelDelta <= -WheelNotch)
        {
            ZoomOut();
            _zoomWheelDelta += WheelNotch;
        }

        return true;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point point);

    /// <summary>
    /// Adjusts the preview zoom to fit its content inside the viewport.
    /// </summary>
    public void Fit()
    {
        if (SelectedFrameOnly)
        {
            _fitSelected = true;
            UpdateExtent();
            AutoScrollPosition = Point.Empty;
            ZoomChanged?.Invoke();
            return;
        }

        if (Image is null)
            return;

        SetZoom(Math.Min((ClientSize.Width - 24f) / Image.Width, (ClientSize.Height - 24f) / Image.Height));
        AutoScrollPosition = Point.Empty;
        _fitSelected = true;
        ZoomChanged?.Invoke();
    }

    /// <summary>
    /// Recomputes the scrollable extent from the image size and zoom.
    /// </summary>
    public void UpdateExtent()
    {
        if (_updatingExtent)
            return;

        _updatingExtent = true;

        try
        {
            var bounds = ContentBounds;

            if (SelectedFrameOnly && IsFit && !bounds.IsEmpty)
            {
                Zoom = Math.Clamp(Math.Min(
                    (ClientSize.Width - 24f) / bounds.Width,
                    (ClientSize.Height - 24f) / bounds.Height), .05f, 16f);

                ZoomChanged?.Invoke();
            }

            AutoScrollMinSize = bounds.IsEmpty
                ? Size.Empty
                : new Size(Extent(bounds.Width), Extent(bounds.Height));
        }
        finally
        {
            _updatingExtent = false;
        }

        Invalidate();

        int Extent(float length) => (int)Math.Clamp(Math.Ceiling((double)length * Zoom), 0, int.MaxValue);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);

        if (SelectedFrameOnly && IsFit)
            UpdateExtent();
    }

    /// <summary>
    /// Scrolls the viewport to reveal the selected frame.
    /// </summary>
    public void RevealSelectedFrame()
    {
        if (SelectedRegion is not { } region || SelectedFrame is not { } frame)
            return;

        Rectangle bounds;

        try
        {
            bounds = FrameGeometry.Bounds(region, frame.X, frame.Y);
        }
        catch (OverflowException)
        {
            return;
        }

        float left = bounds.X * Zoom, top = bounds.Y * Zoom;
        float currentX = -AutoScrollPosition.X, currentY = -AutoScrollPosition.Y;

        if (left < currentX || left + bounds.Width * Zoom > currentX + ClientSize.Width)
            currentX = left;

        if (top < currentY || top + bounds.Height * Zoom > currentY + ClientSize.Height)
            currentY = top;

        AutoScrollPosition = new Point(
            (int)Math.Clamp(currentX, 0, int.MaxValue),
            (int)Math.Clamp(currentY, 0, int.MaxValue));
    }

    /// <inheritdoc/>
    protected override void OnScroll(ScrollEventArgs se)
    {
        base.OnScroll(se);
        Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        _pendingFrameDrag = null;
        Focus();

        if (IsPickingColor)
        {
            if (e.Button == MouseButtons.Right)
                ColorPickingCancelled?.Invoke();
            else if (e.Button == MouseButtons.Left && TryGetSourcePixel(e.Location, out var pixel))
                SourcePixelPicked?.Invoke(pixel);

            return;
        }

        if (SelectedFrameOnly || Definition is null || e.Button != MouseButtons.Left)
            return;

        var point = new PointF((e.X - AutoScrollPosition.X) / Zoom, (e.Y - AutoScrollPosition.Y) / Zoom);

        if (FrameGeometry.HitTest(Definition, SelectedRegion, point) is not { } hit)
            return;

        FrameSelected?.Invoke(hit.Region, hit.Frame);

        if (Image is null)
            return;

        _pendingFrameDrag = CreateFrameDrag?.Invoke(hit.Region, hit.Frame);
        Size threshold = SystemInformation.DragSize;

        _dragThreshold = new Rectangle(
            e.X - threshold.Width / 2,
            e.Y - threshold.Height / 2,
            threshold.Width,
            threshold.Height);
    }

    /// <summary>Maps a viewport click to an original image pixel, excluding checkerboard outside the displayed slice.</summary>
    internal bool TryGetSourcePixel(Point location, out Point pixel)
    {
        pixel = Point.Empty;

        if (Image is null || !ClientRectangle.Contains(location) ||
            (SelectedFrameOnly && SelectedFrameBounds is null))
        {
            return false;
        }

        var offset = ImageOffset;
        float x = (location.X - AutoScrollPosition.X) / Zoom - offset.X;
        float y = (location.Y - AutoScrollPosition.Y) / Zoom - offset.Y;

        if (x < 0 || y < 0 || x >= Image.Width || y >= Image.Height)
            return false;

        var candidate = new Point((int)MathF.Floor(x), (int)MathF.Floor(y));

        if (SelectedFrameOnly && !SelectedFrameBounds!.Value.Contains(candidate))
            return false;

        pixel = candidate;
        return true;
    }

    /// <inheritdoc/>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (IsPickingColor && keyData == Keys.Escape)
        {
            ColorPickingCancelled?.Invoke();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (e.Button == MouseButtons.Left && TakeFrameDrag(e.Location) is { } frame)
            DoDragDrop(new ResourceDragData<TilesheetFrameDrag>(frame), DragDropEffects.Copy);
    }

    internal TilesheetFrameDrag? TakeFrameDrag(Point location)
    {
        if (_dragThreshold.Contains(location))
            return null;

        var frame = _pendingFrameDrag;
        _pendingFrameDrag = null;
        return frame;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pendingFrameDrag = null;
        base.OnMouseUp(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        _pendingFrameDrag = null;
        base.OnMouseCaptureChanged(e);
    }

    /// <inheritdoc/>
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;

        if (Image is null || (SelectedFrameOnly && SelectedFrameBounds is null))
        {
            TextRenderer.DrawText(
                g,
                Message,
                Font,
                ClientRectangle,
                Color.Silver,
                TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            return;
        }

        using (var checker = new HatchBrush(
                   HatchStyle.LargeCheckerBoard,
                   Color.FromArgb(52, 52, 52),
                   Color.FromArgb(40, 40, 40)))
            g.FillRectangle(checker, ClientRectangle);

        g.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);
        g.ScaleTransform(Zoom, Zoom);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.SmoothingMode = SmoothingMode.None;

        if (SelectedFrameOnly)
        {
            var bounds = SelectedFrameBounds!.Value;
            var offset = ImageOffset;

            g.TranslateTransform(offset.X, offset.Y);

            // Draw only the selected slice. Padding and outward overlays must not
            // reveal neighboring source pixels, including for invalid image bounds.
            var source = Rectangle.Intersect(bounds, new Rectangle(Point.Empty, Image.Size));

            if (source.Width > 0 && source.Height > 0)
                g.DrawImage(Image, source, source, GraphicsUnit.Pixel);

            DrawFrameOverlays(g, SelectedRegion!, bounds, SelectedFrameMetadata(), selected: true);
            return;
        }

        g.DrawImage(
            Image,
            new Rectangle(
                0,
                0,
                Image.Width,
                Image.Height));

        if (Definition is null)
            return;

        if (Overlays.Contains("Regions") || Overlays.Contains("SelectedRegion"))
            foreach (var region in Definition.Regions)
                if (Overlays.Contains(region == SelectedRegion ? "SelectedRegion" : "Regions"))
                    Outline(
                        g,
                        region.Area,
                        Colors[region == SelectedRegion ? OverlayKind.SelectedRegion : OverlayKind.Regions],
                        region == SelectedRegion ? 2 : 1);

        if (SelectedRegion is not { } r)
            return;

        if (Overlays.Contains("Margin"))
            Outline(
                g,
                RectangleF.FromLTRB(
                    (float)r.Area.X + r.RegionMargin.Left,
                    (float)r.Area.Y + r.RegionMargin.Top,
                    (float)r.Area.X + r.Area.Width - r.RegionMargin.Right,
                    (float)r.Area.Y + r.Area.Height - r.RegionMargin.Bottom),
                Colors[OverlayKind.Margin],
                1,
                DashStyle.Dash);

        var (columns, rows) = TilesheetDefinitionValidator.GridSize(r);
        long pitchX = (long)r.TileSize.Width + r.TilePadding.Left + r.TilePadding.Right;
        long pitchY = (long)r.TileSize.Height + r.TilePadding.Top + r.TilePadding.Bottom;

        if (columns <= 0 || rows <= 0 || pitchX <= 0 || pitchY <= 0)
            return;

        // Only visit visible cells. Very dense grids are sampled visually; every coordinate
        // remains selectable with the frame navigator and the selected frame is always drawn.
        var left = -AutoScrollPosition.X / Zoom;
        var top = -AutoScrollPosition.Y / Zoom;
        int firstX = (int)Math.Clamp(Math.Floor((left - r.Area.X - r.RegionMargin.Left) / pitchX) - 1, 0, columns - 1);
        int firstY = (int)Math.Clamp(Math.Floor((top - r.Area.Y - r.RegionMargin.Top) / pitchY) - 1, 0, rows - 1);

        int lastX = (int)Math.Clamp(
            Math.Ceiling((left + ClientSize.Width / Zoom - r.Area.X - r.RegionMargin.Left) / pitchX) + 1,
            0,
            columns - 1);

        int lastY = (int)Math.Clamp(
            Math.Ceiling((top + ClientSize.Height / Zoom - r.Area.Y - r.RegionMargin.Top) / pitchY) + 1,
            0,
            rows - 1);

        int step = Math.Max(
            1,
            (int)Math.Ceiling(Math.Sqrt((long)(lastX - firstX + 1) * (lastY - firstY + 1) / 10000d)));

        var metadata = r.Frames.Where(f => f is not null).GroupBy(f => (f.XTile, f.YTile))
            .ToDictionary(f => f.Key, f => f.First());

        for (long y = firstY; y <= lastY; y += step)
            for (long x = firstX; x <= lastX; x += step)
                DrawFrame((int)x, (int)y, false);

        if (SelectedFrame is { } selected && selected.X < columns && selected.Y < rows)
            DrawFrame(selected.X, selected.Y, true);

        void DrawFrame(int x, int y, bool selected)
        {
            Rectangle bounds;

            try
            {
                bounds = FrameGeometry.Bounds(r, x, y);
            }
            catch (OverflowException)
            {
                return;
            }

            metadata.TryGetValue((x, y), out var frame);
            DrawFrameOverlays(g, r, bounds, frame, selected);
        }
    }

    private static RectangleF PaddingBounds(TilesheetRegionDefinition region, Rectangle bounds) =>
        RectangleF.FromLTRB(
            (float)bounds.X - region.TilePadding.Left,
            (float)bounds.Y - region.TilePadding.Top,
            (float)bounds.X + bounds.Width + region.TilePadding.Right,
            (float)bounds.Y + bounds.Height + region.TilePadding.Bottom);

    private static RectangleF OverhangBounds(TilesheetRegionDefinition region, Rectangle bounds) =>
        RectangleF.FromLTRB(
            (float)bounds.X - region.Overhang.Left,
            (float)bounds.Y - region.Overhang.Top,
            (float)bounds.X + bounds.Width + region.Overhang.Right,
            (float)bounds.Y + bounds.Height + region.Overhang.Bottom);

    private void DrawFrameOverlays(
        Graphics g,
        TilesheetRegionDefinition r,
        Rectangle bounds,
        TilesheetFrameDefinition? frame,
        bool selected)
    {
        if (Overlays.Contains("Padding"))
            Outline(
                g,
                PaddingBounds(r, bounds),
                Colors[OverlayKind.Padding],
                1,
                DashStyle.Dot);

        if (Overlays.Contains("Overhang"))
            Outline(
                g,
                OverhangBounds(r, bounds),
                Colors[OverlayKind.Overhang],
                1,
                DashStyle.Dash);

        if (Overlays.Contains("Frames"))
            Outline(g, bounds, Colors[OverlayKind.Frames]);

        if (Overlays.Contains("Collision"))
        {
            Outline(
                g,
                (frame?.CollisionAdjust ?? r.CollisionAdjust).ApplyTo(bounds),
                Colors[OverlayKind.Collision],
                1,
                DashStyle.DashDot);
        }

        if (selected && Overlays.Contains("SelectedFrame"))
            Outline(
                g,
                bounds,
                Colors[OverlayKind.SelectedFrame],
                3);
    }

    private void Outline(
        Graphics graphics,
        RectangleF rectangle,
        Color color,
        float width = 1,
        DashStyle style = DashStyle.Solid)
    {
        if (rectangle.Width < 0 || rectangle.Height < 0)
            return;

        using var pen = new Pen(color, width / Zoom) { DashStyle = style };

        graphics.DrawRectangle(
            pen,
            rectangle.X,
            rectangle.Y,
            rectangle.Width,
            rectangle.Height);
    }
}
