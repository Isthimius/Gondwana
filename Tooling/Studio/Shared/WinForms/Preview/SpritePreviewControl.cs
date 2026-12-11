using System.Drawing.Drawing2D;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Physics.Collisions;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

namespace Gondwana.Tooling.Studio.Sprites.WinForms;

/// <summary>Definition-only preview with an unregistered projection layer.</summary>
internal sealed class SpritePreviewControl : UserControl
{
    private readonly PreviewCanvas _canvas = new();
    private readonly ToolStripLabel _dropTarget = new() { Available = false };
    internal Control DropSurface => _canvas;
    internal PaneToolStrip Toolbar { get; } = new("GsprPreviewToolbar");
    internal HashSet<OverlayKind> Overlays { get; } =
        [OverlayKind.SelectedFrame, OverlayKind.Overhang, OverlayKind.Collision, OverlayKind.Origin, OverlayKind.Anchor];
    private OverlaySettings? _overlaySettings;

    internal void EnableAuthoringOverlays(OverlaySettings? settings = null)
    {
        if (_overlaySettings is not null)
            return;

        _overlaySettings = settings ?? OverlaySettings.Default;
        _canvas.Colors = _overlaySettings;
        _canvas.Overlays = Overlays;
        var menu = OverlayMenu.Create(this, _overlaySettings,
        [
            (OverlayKind.Regions, "Regions: atlas only (not applicable)", false),
            (OverlayKind.SelectedRegion, "Selected region: atlas only (not applicable)", false),
            (OverlayKind.Frames, "Frames: atlas grid (not applicable)", false),
            (OverlayKind.SelectedFrame, "Selected frame: rotated render bounds", true),
            (OverlayKind.Margin, "Margin: atlas layout (not applicable)", false),
            (OverlayKind.Padding, "Padding: atlas layout (not applicable)", false),
            (OverlayKind.Overhang, "Overhang: unrotated runtime footprint", true),
            (OverlayKind.Collision, "Collision: effective axis-aligned bounds", true),
            (OverlayKind.Origin, "Origin: projected layer origin", true),
            (OverlayKind.Anchor, "Anchor: sprite placement anchor", true)
        ], Overlays.Contains, SetOverlayVisible);
        Toolbar.Items.Add(menu);
        Toolbar.SetGlyph(menu, pixels => ToolbarGlyphs.CreateEditingBitmap(ToolbarGlyphs.EditingCommand.Grid, pixels) ?? new Bitmap(pixels, pixels));
        _overlaySettings.Changed += OverlayColorsChanged;
    }

    internal void SetOverlayVisible(OverlayKind kind, bool visible)
    {
        if (visible)
            Overlays.Add(kind);
        else
            Overlays.Remove(kind);

        _canvas.UpdateExtent();
    }

    private void OverlayColorsChanged(object? sender, EventArgs e) => _canvas.Invalidate();

    protected override void Dispose(bool disposing)
    {
        if (disposing && _overlaySettings is not null)
            _overlaySettings.Changed -= OverlayColorsChanged;

        base.Dispose(disposing);
    }

    internal void ShowDropTarget(string? name)
    {
        _dropTarget.Text = name is null ? "" : $"Assign to {name}";
        _dropTarget.Available = name is not null;
    }

    internal float Zoom => _canvas.Zoom;

    internal void SetAssetSelection(
        SpriteConfigurationDefinition entry,
        SpriteTilesheetSource source,
        SceneLayerDefinition layer,
        SpriteFrameDefinition frame)
    {
        _canvas.AssetPreview = true;
        _canvas.SetSelection(entry, source, layer, frame, source);
        _canvas.Fit();
    }

    /// <summary>Creates a sprite preview with explicit zoom and fit controls.</summary>
    public SpritePreviewControl()
    {
        Dock = DockStyle.Fill;
        var bar = Toolbar;
        var zoom = new ToolStripComboBox { Width = 80, DropDownStyle = ComboBoxStyle.DropDownList };

        var zoomSelector = new ZoomSelector(
            zoom.ComboBox,
            requested =>
            {
                if (requested is { } value)
                    _canvas.SetZoom(value);
                else
                    _canvas.Fit();
            });

        _canvas.ZoomChanged += () => zoomSelector.Show(_canvas.Zoom, _canvas.IsFit);
        bar.AddCommand("Zoom out", ToolbarGlyphs.EditingCommand.ZoomOut, (_, _) => _canvas.SetZoom(_canvas.Zoom / 1.25f));
        bar.Items.Add(zoom);
        bar.SetLogicalWidth(zoom, 80);
        bar.AddCommand("Zoom in", ToolbarGlyphs.EditingCommand.ZoomIn, (_, _) => _canvas.SetZoom(_canvas.Zoom * 1.25f));
        bar.Items.Add(_dropTarget);
        Controls.Add(_canvas);
        Controls.Add(bar);
        ToolingAppearance.Apply(bar);
        bar.ShowItemToolTips = true;
    }

    /// <summary>Updates the sprite preview and its projection without modifying the sprite definition.</summary>
    /// <param name="entry">Sprite to preview, or null to clear the selection.</param>
    /// <param name="source">Borrowed tilesheet and bitmap for the selected frame, or null when unavailable.</param>
    /// <param name="layer">Layer geometry for an unregistered preview projection, or null when unavailable.</param>
    /// <param name="frame">Optional animation preview frame; null uses the sprite's assigned frame.</param>
    /// <param name="initialSource">Tilesheet of the initially assigned frame, before animation playback.</param>
    public void SetSelection(
        SpriteConfigurationDefinition? entry,
        SpriteTilesheetSource? source,
        SceneLayerDefinition? layer,
        SpriteFrameDefinition? frame = null,
        SpriteTilesheetSource? initialSource = null) => _canvas.SetSelection(
        entry,
        source,
        layer,
        frame,
        initialSource);

    /// <summary>Resolves effective GTS metadata for both preview geometry and authoring properties.</summary>
    internal static (Size Size, TileCollisionType Type, CollisionAdjust Adjustment) FrameDefaults(
        SpriteFrameDefinition? frame, SpriteTilesheetSource? source)
    {
        if (frame is null || source is null || !source.TryResolve(frame, out var region, out _) || region is null)
            return (Size.Empty, TileCollisionType.None, CollisionAdjust.None);

        var local = region.Frames.FirstOrDefault(value => value.XTile == frame.XTile && value.YTile == frame.YTile);
        return (region.TileSize, local?.CollisionType ?? region.CollisionType, local?.CollisionAdjust ?? region.CollisionAdjust);
    }

    private sealed class PreviewCanvas : UserControl
    {
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool AssetPreview { get; set; }
        private SpriteConfigurationDefinition? _entry;
        private SpriteFrameDefinition? _frame;
        private SpriteTilesheetSource? _source;
        private ProjectionLayer? _projection;
        private Rectangle _bounds;
        private Rectangle? _footprint;
        internal OverlaySettings? Colors;
        internal HashSet<OverlayKind>? Overlays;

        private bool ShowOverlay(OverlayKind kind) => !AssetPreview && (Overlays?.Contains(kind) ?? true);
        private Color OverlayColor(OverlayKind kind, Color fallback) => Colors?[kind] ?? fallback;
        private CollisionAdjust? _collision;
        private Point _anchor;
        private PointF _origin;
        private RectangleF _extent;
        private bool _fit;

        /// <summary>Gets displayed pixels per world pixel.</summary>
        public float Zoom { get; private set; } = 1;

        /// <summary>Gets whether automatic fitting is active.</summary>
        public bool IsFit => _fit;

        /// <summary>Occurs when magnification or Fit state changes.</summary>
        public event Action? ZoomChanged;

        /// <summary>Creates a scrollable sprite canvas that refits on resize when fit mode is active.</summary>
        public PreviewCanvas()
        {
            ToolingAppearance.PreserveColors(this);
            ForeColor = ToolingAppearance.Palette.Foreground;
            Dock = DockStyle.Fill;
            DoubleBuffered = true;
            AutoScroll = true;
            BackColor = ToolingAppearance.Palette.Surface;

            Resize += (_, _) =>
            {
                if (_fit)
                    Fit();
            };
        }

        /// <summary>Updates the sprite preview and its projection without modifying the sprite definition.</summary>
        /// <param name="entry">Sprite to preview, or null to clear the selection.</param>
        /// <param name="source">Borrowed tilesheet and bitmap for the selected frame, or null when unavailable.</param>
        /// <param name="layer">Layer geometry for an unregistered preview projection, or null when unavailable.</param>
        /// <param name="previewFrame">Optional animation preview frame; null uses the sprite's assigned frame.</param>
        /// <param name="initialSource">Tilesheet of the standalone template frame.</param>
        public void SetSelection(
            SpriteConfigurationDefinition? entry,
            SpriteTilesheetSource? source,
            SceneLayerDefinition? layer,
            SpriteFrameDefinition? previewFrame,
            SpriteTilesheetSource? initialSource)
        {
            _projection?.Dispose();
            _projection = layer is null ? null : new ProjectionLayer(layer);
            _entry = entry;
            _frame = previewFrame ?? entry?.Frame;
            _source = source;

            if (entry is not null && (!float.IsFinite(entry.Rotation) || entry.RenderSize.Width < 0 ||
                                      entry.RenderSize.Height < 0))
            {
                _entry = null;
                _bounds = Rectangle.Empty;
                SetZoom(Zoom);
                return;
            }

            _anchor = AssetPreview || _projection is null
                ? Point.Empty
                : Point.Round(_projection.GridToWorldPx(PointF.Empty));

            _origin = AssetPreview ? PointF.Empty : _projection?.GridToWorldPx(PointF.Empty) ?? PointF.Empty;
            var initial = FrameDefaults(entry?.Frame, initialSource ?? (Equals(entry?.Frame, _frame) ? source : null));
            var displayed = FrameDefaults(_frame, source);
            bool followsFrame = entry?.CollisionTypeByFrame == true;
            var type = followsFrame && !initial.Size.IsEmpty ? initial.Type : entry?.CollisionType ?? initial.Type;
            bool enabled = entry?.CollisionsEnabled ?? type != TileCollisionType.None;

            if (followsFrame && !Equals(entry?.Frame, _frame) && !displayed.Size.IsEmpty)
                enabled = displayed.Type != TileCollisionType.None;

            var adjustment = entry?.AdjustCollisionAreaByFrame == true && !displayed.Size.IsEmpty
                ? displayed.Adjustment
                : entry?.AdjustCollisionArea ?? initial.Adjustment;
            var frameSize = AssetPreview || initial.Size.IsEmpty ? displayed.Size : initial.Size;

            var sceneLayerSize =
                _projection is null ? Size.Empty : new Size(_projection.TileWidth, _projection.TileHeight);

            var size = entry is null
                ? Size.Empty
                : entry.RenderSize != Size.Empty
                    ? entry.RenderSize
                    : !sceneLayerSize.IsEmpty && !AssetPreview && SpriteManager.Instance.SizeNewSpritesToSceneLayer
                        ? sceneLayerSize
                        : frameSize;

            // Store world-pixel insets once so painting and extent calculation use
            // the same source-to-render scaling as runtime Tile.CollisionArea.
            _collision = enabled ? adjustment.Scale(displayed.Size, size) : null;

            int x = _anchor.X + (entry?.NudgeX ?? 0);
            int y = _anchor.Y + (entry?.NudgeY ?? 0);

            if (entry is not null && _projection is not null)
            {
                x += entry.HorizAlign switch
                {
                    Gondwana.Drawing.Sprites.HorizontalAlignment.Center => (_projection.TileWidth - size.Width) / 2,
                    Gondwana.Drawing.Sprites.HorizontalAlignment.Right => _projection.TileWidth - size.Width,
                    _ => 0
                };

                y += entry.VertAlign switch
                {
                    VerticalAlignment.Middle => (_projection.TileHeight - size.Height) / 2,
                    VerticalAlignment.Bottom => _projection.TileHeight - size.Height,
                    _ => 0
                };
            }

            _bounds = new Rectangle(
                x,
                y,
                size.Width,
                size.Height);

            _footprint = null;

            if (_frame is not null && source is not null && source.TryResolve(_frame, out var region, out _) &&
                region is not null && !region.Overhang.IsEmpty)
            {
                // Sprite.DrawLocationWorld already contains the complete rendered image.
                // Runtime sorting subtracts the frame's unscaled overhang from these bounds.
                var overhang = region.Overhang;
                _footprint = Rectangle.FromLTRB(_bounds.Left + overhang.Left, _bounds.Top + overhang.Top,
                    _bounds.Right - overhang.Right, _bounds.Bottom - overhang.Bottom);
            }

            UpdateExtent();
        }

        internal void UpdateExtent()
        {
            PointF[] corners =
            [
                new(_bounds.Left, _bounds.Top), new(_bounds.Right, _bounds.Top),
                new(_bounds.Right, _bounds.Bottom), new(_bounds.Left, _bounds.Bottom)
            ];
            using var rotation = new Matrix();
            rotation.RotateAt(_entry?.Rotation ?? 0,
                new PointF(_bounds.X + _bounds.Width / 2f, _bounds.Y + _bounds.Height / 2f));
            rotation.TransformPoints(corners);
            var extent = RectangleF.FromLTRB(corners.Min(point => point.X), corners.Min(point => point.Y),
                corners.Max(point => point.X), corners.Max(point => point.Y));

            if (ShowOverlay(OverlayKind.Origin))
                extent = RectangleF.Union(extent, new RectangleF(_origin.X - 4, _origin.Y - 4, 8, 8));

            if (ShowOverlay(OverlayKind.Anchor))
                extent = RectangleF.Union(extent, new RectangleF(_anchor.X - 6, _anchor.Y - 6, 12, 12));

            if (Colors is not null && ShowOverlay(OverlayKind.Overhang) &&
                _footprint is { Width: > 0, Height: > 0 } footprint)
                extent = RectangleF.Union(extent, footprint);

            if (Colors is not null && ShowOverlay(OverlayKind.Collision) && _collision is { } adjustment)
            {
                var collision = adjustment.ApplyTo(_bounds);

                if (collision.Width > 0 && collision.Height > 0)
                    extent = RectangleF.Union(extent, collision);
            }

            extent.Inflate(8, 8);
            _extent = extent;

            if (_fit)
                Fit();
            else
                SetZoom(Zoom);
        }

        /// <summary>Sets explicit magnification and disables automatic fitting.</summary>
        /// <param name="zoom">Scale factor clamped to 0.05 through 16.</param>
        public void SetZoom(float zoom) => ApplyZoom(zoom, fit: false);

        private void ApplyZoom(float zoom, bool fit)
        {
            float nextZoom = Math.Clamp(zoom, AssetPreview ? .000001f : .05f, 16f);
            bool changed = Zoom != nextZoom || _fit != fit;

            // Scrollbar layout can raise Resize; publish the final Fit state after layout.
            _fit = false;
            Zoom = nextZoom;

            AutoScrollMinSize = new Size(
                (int)Math.Ceiling(_extent.Width * Zoom + 80),
                (int)Math.Ceiling(_extent.Height * Zoom + 80));

            if (fit)
                AutoScrollPosition = Point.Empty;

            _fit = fit;
            Invalidate();

            if (changed)
                ZoomChanged?.Invoke();
        }

        /// <summary>
        /// Adjusts the preview zoom to fit its content inside the viewport.
        /// </summary>
        public void Fit()
        {
            ApplyZoom(
                Math.Min(
                    Math.Max(1, ClientSize.Width - 80) / Math.Max(1, _extent.Width),
                    Math.Max(1, ClientSize.Height - 80) / Math.Max(1, _extent.Height)),
                fit: true);
        }

        /// <inheritdoc/>
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if ((ModifierKeys & Keys.Control) != 0)
                SetZoom(Zoom * MathF.Pow(1.25f, e.Delta / 120f));
            else
                base.OnMouseWheel(e);
        }

        /// <inheritdoc/>
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            if (_entry is null)
                return;

            var g = e.Graphics;
            float insetX = AssetPreview ? Math.Max(40, (ClientSize.Width - _extent.Width * Zoom) / 2) : 40;
            float insetY = AssetPreview ? Math.Max(40, (ClientSize.Height - _extent.Height * Zoom) / 2) : 40;
            g.TranslateTransform(AutoScrollPosition.X + insetX, AutoScrollPosition.Y + insetY);
            g.ScaleTransform(Zoom, Zoom);
            g.TranslateTransform(-_extent.Left, -_extent.Top);

            if (ShowOverlay(OverlayKind.Origin))
            {
                using var origin = new Pen(OverlayColor(OverlayKind.Origin, Color.SlateGray));

                if (ShowOverlay(OverlayKind.Anchor))
                    g.DrawLine(origin, _origin, _anchor);

                g.DrawEllipse(origin, _origin.X - 4, _origin.Y - 4, 8, 8);
            }

            if (ShowOverlay(OverlayKind.Anchor))
            {
                using var anchor = new Pen(OverlayColor(OverlayKind.Anchor, Color.Gold));
                g.DrawLine(anchor, _anchor.X - 6, _anchor.Y, _anchor.X + 6, _anchor.Y);
                g.DrawLine(anchor, _anchor.X, _anchor.Y - 6, _anchor.X, _anchor.Y + 6);
            }

            var state = g.Save();
            g.TranslateTransform(_bounds.X + _bounds.Width / 2f, _bounds.Y + _bounds.Height / 2f);
            g.RotateTransform(_entry.Rotation);
            g.TranslateTransform(-_bounds.X - _bounds.Width / 2f, -_bounds.Y - _bounds.Height / 2f);
            g.InterpolationMode = InterpolationMode.NearestNeighbor;

            if (_entry.Visible && _frame is { } frame && _source?.Image is { } image &&
                _source.TryResolve(frame, out _, out var bounds) &&
                bounds.Width > 0 && bounds.Height > 0 && bounds.X >= 0 && bounds.Y >= 0 &&
                bounds.Right <= image.Width && bounds.Bottom <= image.Height)
                g.DrawImage(
                    image,
                    _bounds,
                    bounds,
                    GraphicsUnit.Pixel);

            if (ShowOverlay(OverlayKind.SelectedFrame))
            {
                using var outline = new Pen(OverlayColor(OverlayKind.SelectedFrame, Color.Gray));
                g.DrawRectangle(outline, _bounds);
            }

            g.Restore(state);

            if (Colors is not null && ShowOverlay(OverlayKind.Overhang) &&
                _footprint is { Width: > 0, Height: > 0 } footprint)
            {
                using var overhang = new Pen(Colors[OverlayKind.Overhang]) { DashStyle = DashStyle.Dash };
                g.DrawRectangle(overhang, footprint);
            }

            // Runtime Tile.CollisionArea is axis-aligned and uses the logical draw bounds.
            if (ShowOverlay(OverlayKind.Collision) && _collision is { } adjustment)
            {
                var collision = adjustment.ApplyTo(_bounds);

                if (collision.Width > 0 && collision.Height > 0)
                {
                    using var outline = new Pen(OverlayColor(OverlayKind.Collision, Color.LimeGreen));
                    g.DrawRectangle(outline, collision);
                }
            }
        }

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _projection?.Dispose();

            base.Dispose(disposing);
        }
    }

    private sealed class ProjectionLayer : SceneLayer
    {
        /// <summary>Creates a one-cell preview projection using the source layer's origin and coordinate system, with tile dimensions clamped to at least one pixel.</summary>
        /// <param name="layer">Layer supplying projection geometry.</param>
        public ProjectionLayer(SceneLayerDefinition layer) : base(
            1,
            1,
            Math.Max(1, layer.TileWidth),
            Math.Max(1, layer.TileHeight),
            1f,
            layer.CoordinateSystemType)
        {
            OriginPx = layer.OriginPx;
        }
    }
}
