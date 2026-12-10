using System.Drawing.Drawing2D;
using Gondwana.Drawing;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Animations.WinForms;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

public sealed partial class SceneEditorControl
{
    private readonly AnimationPreviewControl _selectionPreview = new() { AccessibleName = "Selected scene cells" };
    private readonly ToolStripButton _selectionPlay = new("Play");
    private readonly List<ToolStripButton> _applyToSelectionButtons = [];
    private readonly Dictionary<(string, string, int, int, TileTransform), Bitmap> _selectionFrames = [];
    private Bitmap? _selectionImage;
    private SceneAnimationSource? _selectionAnimation;
    private SceneLayerDefinition? _previewedLayer;
    private Rectangle _previewedCells;
    private bool _selectionPlaybackRequested = true;
    private bool _selectionPreviewNeedsRefresh;

    private void UpdateApplyToSelectionCommands()
    {
        bool hasPaintSource = _paintSourceKind switch
        {
            PaintSourceKind.Frame => SelectedPaintFrame() is not null,
            PaintSourceKind.Animation => SelectedPaintAnimation() is not null,
            _ => false
        };

        foreach (var button in _applyToSelectionButtons)
            button.Enabled = hasPaintSource;
    }

    private ToolStrip BuildSelectionPreviewToolbar()
    {
        var bar = BuildFramePreviewToolbar(
            "GscnSelectionPreviewToolbar",
            _selectionPreview,
            _selectionPlay,
            playing => _selectionPlaybackRequested = playing);
        bar.LayoutStyle = ToolStripLayoutStyle.Flow;
        bar.AutoSize = true;
        bar.CanOverflow = false;
        bar.ShowItemToolTips = true;
        ((FlowLayoutSettings)bar.LayoutSettings!).WrapContents = true;
        bar.Items.Add(new ToolStripSeparator());
        AddApplyToSelectionCommand(bar);
        AddEraseSelectionCommand(bar);
        _selectionPreview.VisibleChanged += (_, _) => UpdateSelectionPreviewVisibility();
        return bar;
    }

    private void UpdateSelectionPreviewVisibility()
    {
        if (IsDisposed || Disposing)
            return;

        if (!IsFramePreviewVisible(_selectionPreview))
            _selectionPreview.Pause();
        else
        {
            if (_selectionPreviewNeedsRefresh)
                RefreshSelectionPreview();

            if (_selectionAnimation is not null && _selectionPlaybackRequested)
                _selectionPreview.Play();
        }
    }

    private void ClearSelectionImages()
    {
        _selectionImage?.Dispose();
        _selectionImage = null;

        foreach (var image in _selectionFrames.Values)
            image.Dispose();

        _selectionFrames.Clear();
    }

    private void RefreshSelectionPreview()
    {
        if (IsDisposed || Disposing)
            return;

        if (!IsFramePreviewVisible(_selectionPreview))
        {
            _selectionPreviewNeedsRefresh = true;
            _selectionPreview.Pause();
            return;
        }

        _selectionPreviewNeedsRefresh = false;
        ClearSelectionImages();
        _preview.Renderer.Configure(Definition, FindTilesheet, FindAnimation);
        var layer = _selectedLayer;
        var cells = layer is null ? Rectangle.Empty : Rectangle.Intersect(
            _selectedCells, new Rectangle(0, 0, layer.Columns, layer.Rows));
        bool changedSelection = !ReferenceEquals(_previewedLayer, layer) || _previewedCells != cells;
        _previewedLayer = layer;
        _previewedCells = cells;

        if (layer is null || cells.Width <= 0 || cells.Height <= 0)
        {
            _selectionAnimation = null;
            _selectionPlay.Enabled = false;
            _selectionPreview.ShowSourceFrame(null, "selected cells");
            return;
        }

        var tile = Document.FindTile(layer, cells.X, cells.Y);
        var animation = cells.Width == 1 && cells.Height == 1 && tile?.AnimationKey is { } key
            ? FindAnimation(key)
            : null;

        _selectionPlay.Enabled = animation?.Definition.Frames.Count > 0;

        if (animation is not null)
        {
            bool restart = changedSelection || !ReferenceEquals(animation, _selectionAnimation);
            _selectionAnimation = animation;
            _selectionPreview.Configure(animation.Definition,
                frame => ResolveSelectionFrame(new SceneFrameDefinition
                {
                    Tilesheet = frame.Tilesheet,
                    RegionName = frame.RegionName,
                    XTile = frame.XTile,
                    YTile = frame.YTile
                }, animation.Definition.Key, tile!.Transform),
                $"{layer.ID} ({cells.X},{cells.Y}) · {animation.Definition.Key}");
            _selectionPreview.ClearSourceFrame();

            if (restart)
            {
                _selectionPreview.Restart();

                if (_selectionPlaybackRequested && IsFramePreviewVisible(_selectionPreview))
                    _selectionPreview.Play();
                else
                    _selectionPreview.Pause();
            }

            return;
        }

        _selectionAnimation = null;

        if (cells.Width == 1 && cells.Height == 1)
        {
            var frame = tile?.Frame;
            var caption = $"{layer.ID} ({cells.X},{cells.Y}) · " + (frame is null
                ? "Empty cell"
                : $"{frame.Tilesheet}:{frame.RegionName} ({frame.XTile},{frame.YTile})");

            _selectionPreview.ShowSourceFrame(
                frame is null ? null : ResolveSelectionFrame(frame, tile?.AnimationKey, tile!.Transform), caption);
            return;
        }

        var bounds = _preview.Renderer.CalculateSelectionBounds(layer, cells);

        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            _selectionPreview.ShowSourceFrame(null, "selected cells");
            return;
        }

        // Bound the bitmap allocation even for very large selections. All cells
        // still participate in the static composite and in drops onto this pane.
        float scale = Math.Min(1f, 2048f / Math.Max(bounds.Width, bounds.Height));
        _selectionImage = new Bitmap(
            Math.Max(1, (int)Math.Ceiling(bounds.Width * scale)),
            Math.Max(1, (int)Math.Ceiling(bounds.Height * scale)));

        using (var graphics = Graphics.FromImage(_selectionImage))
        {
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            _preview.Renderer.DrawLayer(graphics, layer,
                rect => new RectangleF((rect.X - bounds.X) * scale, (rect.Y - bounds.Y) * scale,
                    rect.Width * scale, rect.Height * scale), cells);
        }

        _selectionPreview.ShowSourceFrame(new FramePreview(_selectionImage, new Rectangle(Point.Empty, _selectionImage.Size)),
            $"{layer.ID} · ({cells.Left},{cells.Top})–({cells.Right - 1},{cells.Bottom - 1}) · {cells.Width} × {cells.Height} cells (static)");
    }

    private FramePreview? ResolveSelectionFrame(SceneFrameDefinition frame, string? animationKey, TileTransform transform)
    {
        var source = _preview.Renderer.ResolveTilesheetSource(frame, animationKey);

        if (source?.Image is null || !source.TryResolve(frame, out _, out var bounds))
            return null;

        if (transform == TileTransform.Identity)
            return new(source.Image, bounds);

        var key = (frame.Tilesheet, frame.RegionName, frame.XTile, frame.YTile, transform);

        if (!_selectionFrames.TryGetValue(key, out var image))
        {
            image = new Bitmap(TileTransformGeometry.TransformSize(bounds.Size, transform).Width,
                TileTransformGeometry.TransformSize(bounds.Size, transform).Height);
            using var graphics = Graphics.FromImage(image);
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            var destination = new RectangleF(PointF.Empty, image.Size);
            graphics.DrawImage(source.Image,
                [TileTransformGeometry.MapToDestination(new(0, 0), destination, transform),
                 TileTransformGeometry.MapToDestination(new(1, 0), destination, transform),
                 TileTransformGeometry.MapToDestination(new(0, 1), destination, transform)],
                bounds, GraphicsUnit.Pixel);
            _selectionFrames.Add(key, image);
        }

        return new(image, new Rectangle(Point.Empty, image.Size));
    }
}
