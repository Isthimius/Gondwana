using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Gondwana.Drawing.Coordinates;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Preview;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>
/// Lightweight definition-driven GSCN preview. It uses SceneLayer's coordinate
/// conversion implementation but does not create or register a runtime Scene.
/// </summary>
internal sealed partial class ScenePreviewControl : UserControl, IMessageFilter
{
    internal event Func<Keys, bool>? NavigationKey;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool SampleStroke { get; set; } = true;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool SingleCellGesture { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool RequireSelectedLayer { get; set; }

    internal event Func<SceneLayerDefinition, int, int, bool>? GestureStarting;
    internal event Action<bool>? GestureEnded;
    private SceneLayerDefinition? _gestureLayer;
    private PointF _previousWorld;
    private Rectangle _selectedCells;
    private Point? _lastGestureCell;
    internal bool HasGesture => _gestureLayer is not null;

    internal void SetSelectedCells(Rectangle cells)
    {
        _selectedCells = cells;
        Invalidate();
    }

    internal void CancelGesture() => FinishGesture(cancel: true);

    private (SceneLayerDefinition Layer, Point Cell)? _resourceDrop;
    internal Point? ResourceDropCell => _resourceDrop?.Cell;

    internal void SetResourceDropCell(SceneLayerDefinition? layer, Point cell = default)
    {
        (SceneLayerDefinition Layer, Point Cell)? next = layer is null ? null : (layer, cell);

        if (_resourceDrop == next)
            return;

        _resourceDrop = next;
        Invalidate();
    }

    internal bool TryGetResourceDropCell(SceneLayerDefinition layer, Point screen, out Point cell)
    {
        cell = default;
        Point client = PointToClient(screen);

        if (!ClientRectangle.Contains(client) || _definition?.Layers.Contains(layer) != true ||
            !ReferenceEquals(layer, _selectedLayer) || !IsLayerDisplayed(layer))
            return false;

        UpdateOffset();
        return TryHitCell(layer, ScreenToWorld(client), out cell);
    }

    private const float ZoomStepFactor = 1.25f;
    private const float PreviewMargin = 28f;
    private SceneDefinition? _definition;
    private Func<SceneLayerDefinition, bool>? _showLayer;
    private SceneLayerDefinition? _selectedLayer;
    private int _selectedX;
    private int _selectedY;
    private int _zoomWheelDelta;
    private bool _fitToWindow;

    private RectangleF _worldBounds = RectangleF.Empty;
    private PointF _offset;
    private readonly ScenePreviewRenderer _renderer = new();

    // Borrowed by the selection preview; this control owns the renderer and its projections.
    internal ScenePreviewRenderer Renderer => _renderer;

    /// <summary>Gets displayed pixels per world pixel.</summary>
    public float Zoom { get; private set; } = 1f;

    /// <summary>Gets whether automatic fitting is active.</summary>
    internal bool IsFit => _fitToWindow;

    /// <summary>Occurs when magnification or Fit state changes.</summary>
    internal event Action? ZoomChanged;

    /// <summary>Gets or sets whether cell outlines are drawn during the next repaint.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowGridLines { get; set; } = true;

    /// <summary>Occurs on a successful cell hit, supplying its layer, zero-based column, and zero-based row.</summary>
    public event Action<SceneLayerDefinition, int, int>? TileSelected;

    /// <summary>Creates a scrollable scene preview with a one-to-one initial scale.</summary>
    public ScenePreviewControl()
    {
        ToolingAppearance.PreserveColors(this);
        DoubleBuffered = true;
        AutoScroll = true;
        Dock = DockStyle.Fill;
        BackColor = Color.FromArgb(24, 24, 24);
        ForeColor = Color.Gainsboro;
        ResizeRedraw = true;
        Resize += (_, _) => UpdateExtent();
    }

    /// <summary>Assigns preview content, releases projections for removed layers, and recalculates the display extent.</summary>
    /// <param name="definition">The mutable scene definition to preview without runtime scene registration.</param>
    /// <param name="findTilesheet">Resolves a logical tilesheet name to a borrowed preview source, or null.</param>
    /// <param name="findAnimation">Resolves an animation key to a borrowed preview source, or null.</param>
    /// <param name="showLayer">Optional preview-only visibility filter; without one, uses the authored Visible property.</param>
    public void Configure(
        SceneDefinition definition,
        Func<string, SceneTilesheetSource?> findTilesheet,
        Func<string, SceneAnimationSource?> findAnimation,
        Func<SceneLayerDefinition, bool>? showLayer = null)
    {
        if (HasGesture)
            CancelGesture();

        CancelSpriteGesture();
        ClearNavigation();
        _definition = definition;
        _renderer.Configure(definition, findTilesheet, findAnimation);
        _showLayer = showLayer;

        UpdateSceneBounds();
        UpdateExtent();
    }

    /// <summary>Changes magnification while preserving the viewport center as far as scrolling permits.</summary>
    /// <param name="zoom">Pixels per source pixel, clamped to the range 0.05 through 16.</param>
    public void SetZoom(float zoom)
    {
        CancelGesture();
        CancelSpriteGesture();

        PointF? centerWorld = _worldBounds.IsEmpty || Zoom <= 0
            ? null
            : new PointF(
                (ClientSize.Width / 2f - _offset.X) / Zoom,
                (ClientSize.Height / 2f - _offset.Y) / Zoom);

        _fitToWindow = false;
        Zoom = Math.Clamp(zoom, .05f, 16f);
        UpdateExtent();

        if (centerWorld is { } center)
        {
            float contentX =
                PreviewMargin +
                (center.X - _worldBounds.Left) * Zoom;

            float contentY =
                PreviewMargin +
                (center.Y - _worldBounds.Top) * Zoom;

            AutoScrollPosition = new Point(
                Math.Max(
                    0,
                    (int)Math.Round(
                        contentX - ClientSize.Width / 2f)),
                Math.Max(
                    0,
                    (int)Math.Round(
                        contentY - ClientSize.Height / 2f)));

            UpdateOffset();
        }

        Invalidate();
        ZoomChanged?.Invoke();
        UpdateSpritePlacementHover();
    }

    internal void ZoomIn() =>
        SetZoom(Zoom * ZoomStepFactor);

    internal void ZoomOut() =>
        SetZoom(Zoom / ZoomStepFactor);

    /// <summary>
    /// Adjusts the preview zoom to fit its content inside the viewport.
    /// </summary>
    public void Fit()
    {
        CancelGesture();
        CancelSpriteGesture();
        _fitToWindow = true;
        AutoScrollPosition = Point.Empty;
        UpdateExtent();
        ZoomChanged?.Invoke();
    }

    internal bool ZoomWithMouseWheel(
        Point location,
        int delta,
        bool controlPressed)
    {
        if (!controlPressed ||
            _worldBounds.IsEmpty ||
            !ClientRectangle.Contains(location))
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

    /// <inheritdoc/>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Application.AddMessageFilter(this);
    }

    /// <inheritdoc/>
    protected override void OnHandleDestroyed(EventArgs e)
    {
        CancelSpritePlacement();
        CancelSpriteGesture();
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

        var screenPoint = new Point(
            unchecked((short)position),
            unchecked((short)(position >> 16)));

        if (!Visible ||
            !IsHandleCreated ||
            WindowFromPoint(screenPoint) != Handle)
        {
            _zoomWheelDelta = 0;
            return false;
        }

        return ZoomWithMouseWheel(
            PointToClient(screenPoint),
            unchecked((short)(buttonsAndDelta >> 16)),
            controlPressed: true);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point point);

    /// <inheritdoc/>
    protected override void OnScroll(ScrollEventArgs se)
    {
        base.OnScroll(se);
        UpdateOffset();
        Invalidate();
        UpdateSpritePlacementHover();
    }

    /// <inheritdoc/>
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        // Wheel scrolling does not raise OnScroll. Recompute the viewport
        // and repaint after WinForms moves the canvas pixels.
        var previousPosition = AutoScrollPosition;
        base.OnMouseWheel(e);

        if (AutoScrollPosition != previousPosition)
        {
            UpdateOffset();
            Invalidate();
            UpdateSpritePlacementHover();
        }
    }

    /// <summary>Updates the highlighted scene cell and requests a repaint.</summary>
    /// <param name="layer">Layer containing the selected cell, or null to clear the highlight.</param>
    /// <param name="x">Zero-based cell column.</param>
    /// <param name="y">Zero-based cell row.</param>
    public void SetSelection(
        SceneLayerDefinition? layer,
        int x,
        int y)
    {
        _selectedLayer = layer;
        _selectedX = x;
        _selectedY = y;
        Invalidate();
    }

    private bool IsLayerDisplayed(SceneLayerDefinition layer) =>
        _showLayer?.Invoke(layer) ?? layer.Visible;

    internal string StatusText
    {
        get
        {
            int visibleLayers = _definition?.Layers.Count(layer =>
                IsLayerDisplayed(layer) && layer.Columns > 0 && layer.Rows > 0) ?? 0;

            if (visibleLayers == 0 || _worldBounds.Width <= 0 || _worldBounds.Height <= 0)
                return string.Empty;

            long count = (long)_selectedCells.Width * _selectedCells.Height;
            string cellStatus = count > 1
                ? $"Tile property fields edit active cell ({_selectedX},{_selectedY}) only"
                : $"Active cell ({_selectedX},{_selectedY})";

            return $"Active layer: {_selectedLayer?.ID ?? "(none)"} - {visibleLayers} visible layer(s)\n" +
                   $"{count} cell(s) selected - {cellStatus}" +
                   (SpriteStatus is { Length: > 0 } status ? $"\n{status}" : string.Empty);
        }
    }

    /// <inheritdoc/>
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        e.Graphics.Clear(BackColor);
        e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
        e.Graphics.SmoothingMode = SmoothingMode.None;

        if (_definition is null || _definition.Layers.Count == 0)
        {
            DrawCenteredMessage(e.Graphics, "Add a SceneLayer to begin editing.");
            return;
        }

        var visibleLayers = _definition.Layers
            .Where(layer => IsLayerDisplayed(layer) && layer.Columns > 0 && layer.Rows > 0)
            .OrderBy(layer => layer.ZOrder)
            .ToList();

        if (visibleLayers.Count == 0)
        {
            DrawCenteredMessage(e.Graphics, "No visible SceneLayers.");
            return;
        }

        if (_worldBounds.Width <= 0 || _worldBounds.Height <= 0)
        {
            DrawCenteredMessage(e.Graphics, "Scene bounds are empty.");
            return;
        }

        UpdateOffset();

        foreach (var layer in visibleLayers)
            DrawLayer(e.Graphics, layer);

        if (Navigation is { } navigation && ReferenceEquals(_selectedLayer, navigation.Layer) &&
            visibleLayers.Contains(navigation.Layer))
            DrawNavigation(e.Graphics, navigation);

        if (_spriteGhost is { } ghost)
            DrawSprite(
                e.Graphics,
                ghost.Visual,
                ghost.Position,
                ghost: true);

        if (_resourceDrop is { } drop && visibleLayers.Contains(drop.Layer) &&
            ReferenceEquals(_selectedLayer, drop.Layer))
        {
            var points = TileOutline(
                    GetProjection(drop.Layer),
                    drop.Layer,
                    drop.Cell.X,
                    drop.Cell.Y)
                .Select(ToScreen).ToArray();

            if (points.Length >= 3)
            {
                using var fill = new SolidBrush(Color.FromArgb(55, Color.DeepSkyBlue));
                using var border = new Pen(Color.DeepSkyBlue, 2f) { DashStyle = DashStyle.Dash };
                e.Graphics.FillPolygon(fill, points);
                e.Graphics.DrawPolygon(border, points);
            }
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);

        if (e.Button != MouseButtons.Left || _definition is null)
            return;

        if (HasSpritePlacement)
        {
            RequestSpritePlacement(e.Location, snap: (ModifierKeys & Keys.Alt) == 0);
            return;
        }

        UpdateOffset();

        if (!PaintingNavigation && TryStartSpriteGesture(e.Location))
            return;

        if (RequireSelectedLayer && (_selectedLayer is null ||
                                     !_definition.Layers.Contains(_selectedLayer) || !IsLayerDisplayed(_selectedLayer)))
            return;

        var layer = _selectedLayer is not null && _definition.Layers.Contains(_selectedLayer) &&
                    IsLayerDisplayed(_selectedLayer)
            ? _selectedLayer
            : _definition.Layers
                .Where(candidate => IsLayerDisplayed(candidate))
                .OrderByDescending(candidate => candidate.ZOrder)
                .FirstOrDefault();

        if (layer is null ||
            layer.Columns <= 0 ||
            layer.Rows <= 0 ||
            Zoom <= 0)
        {
            return;
        }

        CancelGesture();
        Focus();
        var world = ScreenToWorld(e.Location);

        if (!TryHitCell(layer, world, out var cell))
            return;

        if (GestureStarting is not null && !GestureStarting(layer, cell.X, cell.Y))
            return;

        _gestureLayer = layer;
        _lastGestureCell = null;
        _previousWorld = world;

        try
        {
            Capture = true;

            if (!Capture)
            {
                CancelGesture();
                return;
            }

            VisitCell(layer, cell);
        }
        catch
        {
            CancelGesture();
            throw;
        }
    }

    private PointF ScreenToWorld(Point point) => new((point.X - _offset.X) / Zoom, (point.Y - _offset.Y) / Zoom);

    private bool TryHitCell(SceneLayerDefinition layer, PointF world, out Point cell)
    {
        var grid = GetProjection(layer).WorldPxToGrid(world);
        cell = new((int)Math.Floor(grid.X + .0001f), (int)Math.Floor(grid.Y + .0001f));
        return cell.X >= 0 && cell.Y >= 0 && cell.X < layer.Columns && cell.Y < layer.Rows;
    }

    private void VisitCell(SceneLayerDefinition layer, Point cell)
    {
        if (_lastGestureCell == cell)
            return;

        _lastGestureCell = cell;
        _selectedLayer = layer;
        _selectedX = cell.X;
        _selectedY = cell.Y;
        TileSelected?.Invoke(layer, cell.X, cell.Y);
        Invalidate();
    }

    private void ContinueGesture(Point location)
    {
        if (_gestureLayer is not { } layer)
            return;

        if (_definition?.Layers.Contains(layer) != true || !IsLayerDisplayed(layer))
        {
            CancelGesture();
            return;
        }

        if (SingleCellGesture)
            return;

        UpdateOffset();
        var world = ScreenToWorld(location);
        var start = _previousWorld;
        _previousWorld = world;

        if (!SampleStroke && TryHitCell(layer, world, out var target))
        {
            VisitCell(layer, target);
            return;
        }

        foreach (var cell in CellsAlongSegment(layer, start, world))
        {
            if (!ReferenceEquals(_gestureLayer, layer))
                break;

            VisitCell(layer, cell);
        }
    }

    internal IEnumerable<Point> CellsAlongSegment(SceneLayerDefinition layer, PointF start, PointF end)
    {
        bool hex = layer.CoordinateSystemType is CoordinateSystemTypes.HexAxialFlatTop
            or CoordinateSystemTypes.HexAxialPointedTop;

        var projection = GetProjection(layer);
        double previous = 0;
        Point first = CellAt(0);
        Point? yielded = null;

        foreach (var cell in Trace())
        {
            if (cell.X < 0 || cell.Y < 0 || cell.X >= layer.Columns || cell.Y >= layer.Rows || yielded == cell)
                continue;

            yielded = cell;
            yield return cell;
        }

        IEnumerable<Point> Trace()
        {
            yield return first;

            foreach (double stop in SegmentBoundaries(layer, start, end))
            {
                Point last = CellAt(stop);

                if (hex)
                {
                    // Boundary points can belong to a different rounded pixel or search
                    // neighborhood than the open interval. Inspect both interior sides.
                    double left = Interior(previous, stop), right = Interior(stop, previous);
                    Point insideLeft = CellAt(left), insideRight = CellAt(right);

                    foreach (var cell in Refine(
                                 previous,
                                 left,
                                 first,
                                 insideLeft))
                        yield return cell;

                    foreach (var cell in Refine(
                                 left,
                                 right,
                                 insideLeft,
                                 insideRight))
                        yield return cell;

                    foreach (var cell in Refine(
                                 right,
                                 stop,
                                 insideRight,
                                 last))
                        yield return cell;
                }
                else
                {
                    yield return CellAt((previous + stop) / 2);
                    yield return last;
                }

                previous = stop;
                first = last;
            }
        }

        IEnumerable<Point> Refine(
            double from,
            double to,
            Point left,
            Point right)
        {
            // Within a fixed rounded pixel and candidate neighborhood, polygon choice is
            // constant; nearest-center fallback has convex cells. Refine differing cells
            // to representable parameter precision, including endpoint rounding transitions.
            double middle = (from + to) / 2;

            if (middle == from || middle == to)
            {
                yield return right;
                yield break;
            }

            Point center = CellAt(middle);

            if (left == right && center == left)
            {
                yield return right;
                yield break;
            }

            foreach (var cell in Refine(
                         from,
                         middle,
                         left,
                         center))
                yield return cell;

            foreach (var cell in Refine(
                         middle,
                         to,
                         center,
                         right))
                yield return cell;
        }

        double Interior(double boundary, double toward)
        {
            var point = WorldAt(boundary);
            double direction = Math.Sign(toward - boundary);
            double dx = end.X - start.X, dy = end.Y - start.Y;
            double inset = 0;

            if (dx != 0)
                inset = Math.Max(inset, ParameterStep(point.X, dx));

            if (dy != 0)
                inset = Math.Max(inset, ParameterStep(point.Y, dy));

            // Move off a float-rounded boundary without stepping over a narrow interval.
            return boundary + direction * Math.Min(inset * 2, Math.Abs(toward - boundary) / 4);

            double ParameterStep(float value, double delta)
            {
                float next = delta * direction > 0 ? MathF.BitIncrement(value) : MathF.BitDecrement(value);
                return Math.Abs((next - value) / delta);
            }
        }

        PointF WorldAt(double t) => new(
            (float)(start.X + (end.X - start.X) * t),
            (float)(start.Y + (end.Y - start.Y) * t));

        Point CellAt(double t)
        {
            var grid = projection.WorldPxToGrid(WorldAt(t));
            return new((int)Math.Floor(grid.X + .0001f), (int)Math.Floor(grid.Y + .0001f));
        }
    }

    private SortedSet<double> SegmentBoundaries(SceneLayerDefinition layer, PointF start, PointF end)
    {
        var stops = new SortedSet<double> { 1 };
        var projection = GetProjection(layer);
        int width = projection.TileWidth, height = projection.TileHeight;

        if (layer.CoordinateSystemType is CoordinateSystemTypes.HexAxialFlatTop
            or CoordinateSystemTypes.HexAxialPointedTop)
        {
            // Hex lookup has two kinds of discontinuity: rounded polygon pixels and
            // changes to its coarse candidate search. Partition both before refining the
            // continuous nearest-center fallback. WorldPxToGrid remains the cell selector.
            var bounds = projection.GetLayerBoundsPx();
            bounds.Inflate(width, height);

            AddBoundaries(
                stops,
                start.X + .5,
                end.X + .5,
                bounds.Left + .5,
                bounds.Right + .5);

            AddBoundaries(
                stops,
                start.Y + .5,
                end.Y + .5,
                bounds.Top + .5,
                bounds.Bottom + .5);

            if (layer.CoordinateSystemType == CoordinateSystemTypes.HexAxialFlatTop)
            {
                // See HexAxialFlatTopCoordinates.GetSceneLayerCoordinatesAtPixel.
                SearchX(width * .75, -projection.OriginPx.X + width * .875);
                SearchY(height * .5, -projection.OriginPx.Y);
            }
            else
            {
                // See HexAxialPointedTop.GetSceneLayerCoordinatesAtPixel. Candidate columns
                // have a separate rounding boundary for each row parity (including odd widths).
                SearchY(height * .75, -projection.OriginPx.Y + height * .375);
                SearchX(width, -projection.OriginPx.X + width * .5);
                SearchX(width, -projection.OriginPx.X + width / 2 + width * .5);
            }

            void SearchX(double spacing, double origin) => AddBoundaries(
                stops,
                (start.X - origin) / spacing,
                (end.X - origin) / spacing,
                (bounds.Left - origin) / spacing,
                (bounds.Right - origin) / spacing);

            void SearchY(double spacing, double origin) => AddBoundaries(
                stops,
                (start.Y - origin) / spacing,
                (end.Y - origin) / spacing,
                (bounds.Top - origin) / spacing,
                (bounds.Bottom - origin) / spacing);
        }
        else
        {
            // The five affine projections return continuous grid coordinates. Intersect the
            // segment with grid boundaries using that inverse, including click hit-test tolerance.
            var first = projection.WorldPxToGrid(start);
            var last = projection.WorldPxToGrid(end);

            AddBoundaries(
                stops,
                first.X + .0001f,
                last.X + .0001f,
                0,
                layer.Columns);

            AddBoundaries(
                stops,
                first.Y + .0001f,
                last.Y + .0001f,
                0,
                layer.Rows);
        }

        return stops;
    }

    private static void AddBoundaries(
        SortedSet<double> stops,
        double start,
        double end,
        double minimum,
        double maximum)
    {
        if (start == end)
            return;

        double first = Math.Ceiling(Math.Max(Math.Min(start, end), minimum));
        double last = Math.Floor(Math.Min(Math.Max(start, end), maximum));

        for (double boundary = first; boundary <= last; boundary++)
        {
            double t = (boundary - start) / (end - start);

            if (t > 0 && t < 1)
                stops.Add(t);
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (HasSpritePlacement)
        {
            HoverSpritePlacement(e.Location, snap: (ModifierKeys & Keys.Alt) == 0);
            return;
        }

        if (HasSpriteGesture)
        {
            if ((e.Button & MouseButtons.Left) == 0)
                CancelSpriteGesture();
            else
                ContinueSpriteGesture(e.Location, snap: (ModifierKeys & Keys.Alt) == 0);

            return;
        }

        if (!HasGesture)
            return;

        if ((e.Button & MouseButtons.Left) == 0)
        {
            CancelGesture();
            return;
        }

        try
        {
            ContinueGesture(e.Location);
        }
        catch
        {
            CancelGesture();
            throw;
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);

        if (e.Button == MouseButtons.Left && HasSpriteGesture)
        {
            FinishSpriteGesture(e.Location, snap: (ModifierKeys & Keys.Alt) == 0);
            return;
        }

        if (e.Button != MouseButtons.Left || !HasGesture)
            return;

        try
        {
            ContinueGesture(e.Location);
            FinishGesture(cancel: false);
        }
        catch
        {
            CancelGesture();
            throw;
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);

        if (HasSpritePlacement)
            SetSpriteGhost(null);
    }

    private void FinishGesture(bool cancel)
    {
        if (!HasGesture)
            return;

        _gestureLayer = null;

        try
        {
            GestureEnded?.Invoke(cancel);
        }
        finally
        {
            Capture = false;
            Invalidate();
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);

        if (!Capture)
        {
            CancelGesture();
            CancelSpriteGesture();
        }
    }

    /// <inheritdoc/>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && HasSpritePlacement)
        {
            CancelSpritePlacement();
            return true;
        }

        if (keyData == Keys.Escape && HasSpriteGesture)
        {
            CancelSpriteGesture();
            return true;
        }

        if (keyData == Keys.Escape && HasGesture)
        {
            CancelGesture();
            return true;
        }

        if (Focused && NavigationKey?.Invoke(keyData) == true)
            return true;

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private RectangleF CalculateWorldBounds(IReadOnlyList<SceneLayerDefinition> layers) =>
        _renderer.CalculateWorldBounds(layers);

    private RectangleF _tileBounds;
    private RectangleF _spriteBounds;

    internal void RefreshContent(bool tiles, bool placements)
    {
        UpdateSceneBounds(tiles, placements);
        UpdateExtent();
    }

    private void UpdateSceneBounds(bool tiles = true, bool placements = true)
    {
        if (_definition is null)
        {
            _worldBounds = RectangleF.Empty;
            return;
        }

        var visibleLayers = _definition.Layers
            .Where(layer =>
                IsLayerDisplayed(layer) &&
                layer.Columns > 0 &&
                layer.Rows > 0)
            .OrderBy(layer => layer.ZOrder)
            .ToList();

        if (tiles)
            _tileBounds = CalculateWorldBounds(visibleLayers);

        if (placements)
        {
            _spriteBounds = RectangleF.Empty;
            IncludeSpriteBounds(visibleLayers);
        }

        _worldBounds = _spriteBounds.IsEmpty ? _tileBounds : RectangleF.Union(_tileBounds, _spriteBounds);
    }

    private float CalculateFitZoom()
    {
        if (_worldBounds.IsEmpty)
            return 1f;

        float availableWidth =
            Math.Max(1, ClientSize.Width - PreviewMargin * 2);

        float availableHeight =
            Math.Max(1, ClientSize.Height - PreviewMargin * 2);

        return Math.Clamp(
            Math.Min(
                availableWidth / Math.Max(1, _worldBounds.Width),
                availableHeight / Math.Max(1, _worldBounds.Height)),
            .05f,
            16f);
    }

    private void UpdateExtent()
    {
        if (_worldBounds.IsEmpty)
        {
            AutoScrollMinSize = Size.Empty;
            AutoScrollPosition = Point.Empty;
            _offset = Point.Empty;
            Invalidate();
            UpdateSpritePlacementHover();
            return;
        }

        if (_fitToWindow)
        {
            Zoom = CalculateFitZoom();
            AutoScrollPosition = Point.Empty;
        }

        AutoScrollMinSize = new Size(
            Math.Max(
                1,
                (int)Math.Ceiling(
                    _worldBounds.Width * Zoom +
                    PreviewMargin * 2)),
            Math.Max(
                1,
                (int)Math.Ceiling(
                    _worldBounds.Height * Zoom +
                    PreviewMargin * 2)));

        UpdateOffset();
        Invalidate();
        UpdateSpritePlacementHover();
    }

    private void UpdateOffset()
    {
        if (_worldBounds.IsEmpty)
        {
            _offset = Point.Empty;
            return;
        }

        float renderedWidth = _worldBounds.Width * Zoom;
        float renderedHeight = _worldBounds.Height * Zoom;

        float baseX =
            renderedWidth + PreviewMargin * 2 <= ClientSize.Width
                ? (ClientSize.Width - renderedWidth) / 2f
                : PreviewMargin;

        float baseY =
            renderedHeight + PreviewMargin * 2 <= ClientSize.Height
                ? (ClientSize.Height - renderedHeight) / 2f
                : PreviewMargin;

        // At native zoom keep drawn pixels and integer mouse coordinates on the
        // same grid even when an odd client dimension leaves a half-pixel margin.
        if (Zoom == 1f)
        {
            baseX = MathF.Round(baseX);
            baseY = MathF.Round(baseY);
        }

        _offset = new PointF(
            baseX +
            AutoScrollPosition.X -
            _worldBounds.Left * Zoom,
            baseY +
            AutoScrollPosition.Y -
            _worldBounds.Top * Zoom);
    }

    private void DrawLayer(Graphics graphics, SceneLayerDefinition layer)
    {
        var projection = GetProjection(layer);

        using var gridPen = new Pen(
            ReferenceEquals(layer, _selectedLayer)
                ? Color.FromArgb(115, 160, 190)
                : Color.FromArgb(65, 65, 70),
            1f);

        _renderer.DrawLayer(graphics, layer, ToScreen);

        // Authored tiles materialize at Z=0. Sprite placements start at Z=1.
        foreach (var sprite in SpritesInDrawOrder(layer))
            DrawSprite(graphics, sprite, sprite.Placement.Position);

        if (ShowGridLines &&
            (layer.ShowGridLines || ReferenceEquals(layer, _selectedLayer)))
        {
            int maxCells = 20000;
            int count = 0;

            for (int y = 0; y < layer.Rows && count < maxCells; y++)
                for (int x = 0; x < layer.Columns && count < maxCells; x++, count++)
                {
                    var points = TileOutline(
                            projection,
                            layer,
                            x,
                            y)
                        .Select(ToScreen)
                        .ToArray();

                    if (points.Length >= 3)
                        graphics.DrawPolygon(gridPen, points);
                    else
                        graphics.DrawRectangle(
                            gridPen,
                            Rectangle.Round(
                                ToScreen(
                                    TileBounds(
                                        projection,
                                        layer,
                                        x,
                                        y))));
                }
        }

        if (ReferenceEquals(layer, _selectedLayer))
        {
            var cells = _selectedCells.IsEmpty
                ? new Rectangle(
                    _selectedX,
                    _selectedY,
                    1,
                    1)
                : _selectedCells;

            cells.Intersect(
                new Rectangle(
                    0,
                    0,
                    layer.Columns,
                    layer.Rows));

            cells.Intersect(VisibleCells(projection));

            using var selectedPen = new Pen(Color.Gold, 2f);

            for (int y = cells.Top; y < cells.Bottom; y++)
                for (int x = cells.Left; x < cells.Right; x++)
                {
                    var points = TileOutline(
                        projection,
                        layer,
                        x,
                        y).Select(ToScreen).ToArray();

                    if (points.Length >= 3)
                    {
                        graphics.DrawPolygon(selectedPen, points);
                    }
                }
        }
    }

    // Cull off-screen selections and navigation marks using the existing inverse projection.
    private Rectangle VisibleCells(SceneLayer projection)
    {
        var corners = new[]
            {
                Point.Empty, new Point(ClientSize.Width, 0),
                new Point(0, ClientSize.Height), new Point(ClientSize.Width, ClientSize.Height)
            }
            .Select(point => projection.WorldPxToGrid(ScreenToWorld(point))).ToArray();

        return Rectangle.FromLTRB(
            (int)Math.Floor(corners.Min(point => point.X)) - 2,
            (int)Math.Floor(corners.Min(point => point.Y)) - 2,
            (int)Math.Ceiling(corners.Max(point => point.X)) + 3,
            (int)Math.Ceiling(corners.Max(point => point.Y)) + 3);
    }

    private static RectangleF TileBounds(SceneLayer projection, SceneLayerDefinition definition, int x, int y) =>
        ScenePreviewRenderer.TileBounds(projection, definition, x, y);

    private static PointF[] TileOutline(
        SceneLayer projection,
        SceneLayerDefinition definition,
        int x,
        int y)
    {
        var tile = projection[x, y];

        return tile is null
            ? []
            : tile.OutlinePointsWorld
                .Select(point => new PointF(point.X, point.Y))
                .ToArray();
    }

    private SceneLayer GetProjection(SceneLayerDefinition definition) => _renderer.GetProjection(definition);

    private RectangleF ToScreen(RectangleF world) =>
        new(
            world.X * Zoom + _offset.X,
            world.Y * Zoom + _offset.Y,
            world.Width * Zoom,
            world.Height * Zoom);

    private PointF ToScreen(PointF world) =>
        new(
            world.X * Zoom + _offset.X,
            world.Y * Zoom + _offset.Y);

    private void DrawCenteredMessage(Graphics graphics, string text)
    {
        using var brush = new SolidBrush(ForeColor);
        var size = graphics.MeasureString(text, Font);

        graphics.DrawString(
            text,
            Font,
            brush,
            new PointF(
                (ClientSize.Width - size.Width) / 2f,
                (ClientSize.Height - size.Height) / 2f));
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CancelGesture();
            CancelSpriteGesture();

            _renderer.Dispose();
        }

        base.Dispose(disposing);
    }

}
