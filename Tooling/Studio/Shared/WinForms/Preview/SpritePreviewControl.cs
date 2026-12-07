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
        var bar = new PaneToolStrip("GsprPreviewToolbar");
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

    private sealed class PreviewCanvas : UserControl
    {
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool AssetPreview { get; set; }
        private SpriteConfigurationDefinition? _entry;
        private SpriteFrameDefinition? _frame;
        private SpriteTilesheetSource? _source;
        private ProjectionLayer? _projection;
        private Rectangle _bounds;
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

            _anchor = Point.Empty;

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
            _collision = enabled ? adjustment : null;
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

            int x = _anchor.X + (entry?.NudgeX ?? 0), y = _anchor.Y + (entry?.NudgeY ?? 0);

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

            // Include the layer origin and rotated corners so position changes stay
            // visible relative to the layer, and rotation cannot clip the preview.
            PointF[] corners =
            [
                new(_bounds.Left, _bounds.Top), new(_bounds.Right, _bounds.Top),
                new(_bounds.Right, _bounds.Bottom), new(_bounds.Left, _bounds.Bottom)
            ];

            using var rotation = new Matrix();

            rotation.RotateAt(
                entry?.Rotation ?? 0,
                new PointF(_bounds.X + size.Width / 2f, _bounds.Y + size.Height / 2f));

            rotation.TransformPoints(corners);

            _extent = RectangleF.FromLTRB(
                Math.Min(Math.Min(corners.Min(point => point.X), _anchor.X), _origin.X) - 8,
                Math.Min(Math.Min(corners.Min(point => point.Y), _anchor.Y), _origin.Y) - 8,
                Math.Max(Math.Max(corners.Max(point => point.X), _anchor.X), _origin.X) + 8,
                Math.Max(Math.Max(corners.Max(point => point.Y), _anchor.Y), _origin.Y) + 8);

            if (AssetPreview)
                _extent = RectangleF.FromLTRB(
                    corners.Min(point => point.X) - 8,
                    corners.Min(point => point.Y) - 8,
                    corners.Max(point => point.X) + 8,
                    corners.Max(point => point.Y) + 8);

            if (_fit)
                Fit();
            else
                SetZoom(Zoom);
        }

        /// <summary>Sets explicit magnification and disables automatic fitting.</summary>
        /// <param name="zoom">Scale factor clamped to 0.05 through 16.</param>
        public void SetZoom(float zoom)
        {
            _fit = false;
            Zoom = Math.Clamp(zoom, AssetPreview ? .000001f : .05f, 16f);

            AutoScrollMinSize = new Size(
                (int)Math.Ceiling(_extent.Width * Zoom + 80),
                (int)Math.Ceiling(_extent.Height * Zoom + 80));

            Invalidate();
            ZoomChanged?.Invoke();
        }

        /// <summary>
        /// Adjusts the preview zoom to fit its content inside the viewport.
        /// </summary>
        public void Fit()
        {
            SetZoom(
                Math.Min(
                    Math.Max(1, ClientSize.Width - 80) / Math.Max(1, _extent.Width),
                    Math.Max(1, ClientSize.Height - 80) / Math.Max(1, _extent.Height)));

            _fit = true;
            AutoScrollPosition = Point.Empty;
            ZoomChanged?.Invoke();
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

            if (!AssetPreview)
            {
                g.DrawLine(Pens.SlateGray, _origin, _anchor);

                g.DrawEllipse(
                    Pens.SlateGray,
                    _origin.X - 4,
                    _origin.Y - 4,
                    8,
                    8);

                g.DrawLine(
                    Pens.Gold,
                    _anchor.X - 6,
                    _anchor.Y,
                    _anchor.X + 6,
                    _anchor.Y);

                g.DrawLine(
                    Pens.Gold,
                    _anchor.X,
                    _anchor.Y - 6,
                    _anchor.X,
                    _anchor.Y + 6);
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

            if (!AssetPreview)
                g.DrawRectangle(Pens.Gray, _bounds);

            g.Restore(state);

            // Runtime Tile.CollisionArea is axis-aligned and uses the logical draw bounds.
            if (!AssetPreview && _collision is { } adjustment)
            {
                var collision = adjustment.ApplyTo(_bounds);

                if (collision.Width > 0 && collision.Height > 0)
                    g.DrawRectangle(Pens.LimeGreen, collision);
            }
        }

        private static (Size Size, TileCollisionType Type, CollisionAdjust Adjustment) FrameDefaults(
            SpriteFrameDefinition? frame, SpriteTilesheetSource? source)
        {
            if (frame is null || source is null || !source.TryResolve(frame, out var region, out _) || region is null)
                return (Size.Empty, TileCollisionType.None, CollisionAdjust.None);

            var local = region.Frames.FirstOrDefault(value => value.XTile == frame.XTile && value.YTile == frame.YTile);
            return (region.TileSize, local?.CollisionType ?? region.CollisionType, local?.CollisionAdjust ?? region.CollisionAdjust);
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
