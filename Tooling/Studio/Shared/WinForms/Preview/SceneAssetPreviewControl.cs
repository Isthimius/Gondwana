using System.Drawing.Drawing2D;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Preview;

/// <summary>Read-only viewport over the same compositor used by the scene editor.</summary>
internal sealed class SceneAssetPreviewControl : UserControl
{
    private readonly Canvas _canvas;

    internal SceneAssetPreviewControl(SceneDefinition definition, ScenePreviewRenderer renderer, RectangleF bounds)
    {
        Dock = DockStyle.Fill;
        _canvas = new(definition, renderer, bounds);
        var bar = new PaneToolStrip("SceneAssetPreviewToolbar") { ShowItemToolTips = true };
        bar.AddCommand("Zoom out", ToolbarGlyphs.EditingCommand.ZoomOut, (_, _) => _canvas.SetZoom(_canvas.Zoom / 1.25f));
        bar.AddCommand("Zoom in", ToolbarGlyphs.EditingCommand.ZoomIn, (_, _) => _canvas.SetZoom(_canvas.Zoom * 1.25f));
        bar.Items.Add(new ToolStripButton("Fit", null, (_, _) => _canvas.Fit()));
        Controls.AddRange([_canvas, bar]);
        ToolingAppearance.Apply(this);
        bar.ShowItemToolTips = true;
    }

    private sealed class Canvas : UserControl
    {
        private readonly ScenePreviewRenderer _renderer;
        private readonly SceneLayerDefinition[] _layers;
        private readonly RectangleF _bounds;
        private bool _fit = true;
        internal float Zoom { get; private set; } = 1;

        internal Canvas(SceneDefinition definition, ScenePreviewRenderer renderer, RectangleF bounds)
        {
            _renderer = renderer;
            _bounds = bounds;
            _layers = definition.Layers.Where(layer => layer.Visible && layer.Columns > 0 && layer.Rows > 0)
                .OrderBy(layer => layer.ZOrder).ToArray();
            Dock = DockStyle.Fill;
            AutoScroll = true;
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        internal void SetZoom(float zoom)
        {
            _fit = false;
            Zoom = Math.Clamp(zoom, .01f, 16);
            AutoScrollMinSize = new((int)Math.Ceiling(_bounds.Width * Zoom + 32), (int)Math.Ceiling(_bounds.Height * Zoom + 32));
            Invalidate();
        }

        internal void Fit()
        {
            Zoom = Math.Min(Math.Max(1, ClientSize.Width - 32) / Math.Max(1, _bounds.Width),
                Math.Max(1, ClientSize.Height - 32) / Math.Max(1, _bounds.Height));
            _fit = true;
            AutoScrollMinSize = Size.Empty;
            AutoScrollPosition = Point.Empty;
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);

            if (_fit)
                Fit();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
            var offset = new PointF(Math.Max(16, (ClientSize.Width - _bounds.Width * Zoom) / 2) + AutoScrollPosition.X,
                Math.Max(16, (ClientSize.Height - _bounds.Height * Zoom) / 2) + AutoScrollPosition.Y);

            foreach (var layer in _layers)
                _renderer.DrawLayer(e.Graphics, layer, world => new(
                    (world.X - _bounds.Left) * Zoom + offset.X,
                    (world.Y - _bounds.Top) * Zoom + offset.Y,
                    world.Width * Zoom,
                    world.Height * Zoom));
        }

        protected override void OnScroll(ScrollEventArgs e)
        {
            base.OnScroll(e);
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Invalidate();
        }
    }
}
