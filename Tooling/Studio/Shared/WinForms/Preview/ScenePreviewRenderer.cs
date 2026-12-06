using Gondwana.Drawing;
using Gondwana.Drawing.Coordinates;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Scenes.WinForms;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Preview;

/// <summary>Definition-only scene projection and tile compositing shared by editor and asset preview.</summary>
internal sealed class ScenePreviewRenderer : IDisposable
{
    private readonly Dictionary<SceneLayerDefinition, ProjectionCache> _projections = [];
    private Func<string, SceneTilesheetSource?>? _findTilesheet;
    private Func<string, SceneAnimationSource?>? _findAnimation;

    internal List<SceneSpriteVisual> Placements { get; } = [];
    internal SceneSpriteArtworkCache SpriteArtwork { get; } = new();

    internal void Configure(
        SceneDefinition definition,
        Func<string, SceneTilesheetSource?> findTilesheet,
        Func<string, SceneAnimationSource?> findAnimation)
    {
        _findTilesheet = findTilesheet;
        _findAnimation = findAnimation;
        var current = definition.Layers.ToHashSet();

        foreach (var stale in _projections.Keys.Where(layer => !current.Contains(layer)).ToArray())
        {
            _projections[stale].Layer.Dispose();
            _projections.Remove(stale);
        }
    }

    internal void DrawLayer(
        Graphics graphics,
        SceneLayerDefinition layer,
        Func<RectangleF, RectangleF> toScreen,
        Rectangle? cells = null)
    {
        var projection = GetProjection(layer);

        foreach (var tile in layer.Tiles)
        {
            if (!tile.Visible || cells is { } selection && !selection.Contains(tile.X, tile.Y))
                continue;

            if (tile.X < 0 || tile.Y < 0 || tile.X >= layer.Columns || tile.Y >= layer.Rows)
                continue;

            var frame = ResolvePreviewFrame(tile);

            if (frame is null)
                continue;

            var source = ResolveTilesheetSource(frame, tile.AnimationKey);

            if (source?.Image is null ||
                !source.TryResolve(frame, out var region, out var sourceBounds))
            {
                DrawMissingFrame(
                    toScreen,
                    graphics,
                    projection,
                    layer,
                    tile.X,
                    tile.Y);

                continue;
            }

            var cell = Rectangle.Round(
                TileBounds(
                    projection,
                    layer,
                    tile.X,
                    tile.Y));

            var world = TileTransformGeometry.GetVisualBounds(cell, region!.TileSize, region.Overhang, tile.Transform);
            var screen = toScreen(world);

            graphics.DrawImage(
                source.Image,
                new[]
                {
                    TileTransformGeometry.MapToDestination(new(0, 0), screen, tile.Transform),
                    TileTransformGeometry.MapToDestination(new(1, 0), screen, tile.Transform),
                    TileTransformGeometry.MapToDestination(new(0, 1), screen, tile.Transform)
                },
                sourceBounds,
                GraphicsUnit.Pixel);
        }

        foreach (var sprite in SceneSpriteVisual.InDrawOrder(Placements, layer, projection))
            sprite.Draw(graphics, toScreen(sprite.Bounds(projection, sprite.Placement.Position)));
    }

    internal RectangleF CalculateSelectionBounds(SceneLayerDefinition layer, Rectangle cells)
    {
        if (cells.Width <= 0 || cells.Height <= 0)
            return RectangleF.Empty;

        var projection = GetProjection(layer);
        var bounds = TileBounds(projection, layer, cells.Left, cells.Top);

        // Include both parities at each edge for staggered hex grids as well as
        // the four corners used by rectangular and isometric projections.
        foreach (int x in new[] { cells.Left, Math.Min(cells.Left + 1, cells.Right - 1), Math.Max(cells.Left, cells.Right - 2), cells.Right - 1 })
        {
            foreach (int y in new[] { cells.Top, Math.Min(cells.Top + 1, cells.Bottom - 1), Math.Max(cells.Top, cells.Bottom - 2), cells.Bottom - 1 })
                bounds = RectangleF.Union(bounds, TileBounds(projection, layer, x, y));
        }

        foreach (var tile in layer.Tiles.Where(tile => tile.Visible && cells.Contains(tile.X, tile.Y)))
        {
            var frame = ResolvePreviewFrame(tile);
            var source = frame is null ? null : ResolveTilesheetSource(frame, tile.AnimationKey);

            if (frame is not null && source?.TryResolve(frame, out var region, out _) == true)
                bounds = RectangleF.Union(
                    bounds,
                    TileTransformGeometry.GetVisualBounds(
                        Rectangle.Round(TileBounds(projection, layer, tile.X, tile.Y)),
                        region!.TileSize,
                        region.Overhang,
                        tile.Transform));
        }

        return bounds;
    }

    internal RectangleF CalculateWorldBounds(
        IReadOnlyList<SceneLayerDefinition> layers)
    {
        RectangleF bounds = RectangleF.Empty;
        bool hasBounds = false;

        foreach (var layer in layers)
        {
            var projection = GetProjection(layer);
            var rect = projection.GetLayerBoundsPx();

            foreach (var tile in layer.Tiles.Where(tile =>
                         tile.Visible &&
                         tile.X >= 0 &&
                         tile.Y >= 0 &&
                         tile.X < layer.Columns &&
                         tile.Y < layer.Rows))
            {
                var frame = ResolvePreviewFrame(tile);
                var source = frame is null ? null : ResolveTilesheetSource(frame, tile.AnimationKey);

                if (frame is not null && source?.TryResolve(frame, out var region, out _) == true)
                    rect = RectangleF.Union(
                        rect,
                        TileTransformGeometry.GetVisualBounds(
                            Rectangle.Round(
                                TileBounds(
                                    projection,
                                    layer,
                                    tile.X,
                                    tile.Y)),
                            region!.TileSize,
                            region.Overhang,
                            tile.Transform));
            }

            foreach (var sprite in Placements.Where(sprite => ReferenceEquals(sprite.Layer, layer)))
                rect = RectangleF.Union(rect, sprite.RotatedBounds(projection));

            if (rect.IsEmpty)
                continue;

            bounds = hasBounds
                ? RectangleF.Union(bounds, rect)
                : rect;

            hasBounds = true;
        }

        if (!hasBounds)
            return RectangleF.Empty;

        bounds.Inflate(8, 8);
        return bounds;
    }

    internal SceneFrameDefinition? ResolvePreviewFrame(
        SceneLayerTileDefinition tile)
    {
        if (!string.IsNullOrWhiteSpace(tile.AnimationKey))
        {
            var animation = _findAnimation?.Invoke(tile.AnimationKey);
            var frame = animation?.FirstPreviewFrame();

            if (frame is not null)
                return frame;
        }

        return tile.Frame;
    }

    internal SceneTilesheetSource? ResolveTilesheetSource(
        SceneFrameDefinition frame,
        string? animationKey)
    {
        var animation = string.IsNullOrWhiteSpace(animationKey) ? null : _findAnimation?.Invoke(animationKey);

        // An animation's explicit source belongs to that animation, even when the
        // scene declares a different archive/loose source with the same logical name.
        if (animation?.Definition.TilesheetSources.Any(source => source.Tilesheet == frame.Tilesheet) == true)
            return animation.FindTilesheet(frame.Tilesheet);

        var source = _findTilesheet?.Invoke(frame.Tilesheet);

        if (source is not null)
            return source;

        if (string.IsNullOrWhiteSpace(animationKey))
            return null;

        return _findAnimation?
            .Invoke(animationKey)?
            .FindTilesheet(frame.Tilesheet);
    }

    private static void DrawMissingFrame(
        Func<RectangleF, RectangleF> toScreen,
        Graphics graphics,
        SceneLayer projection,
        SceneLayerDefinition layer,
        int x,
        int y)
    {
        var screen = Rectangle.Round(
            toScreen(
                TileBounds(
                    projection,
                    layer,
                    x,
                    y)));

        using var brush = new SolidBrush(
            Color.FromArgb(
                55,
                80,
                80,
                80));

        using var pen = new Pen(Color.DarkGray);
        graphics.FillRectangle(brush, screen);
        graphics.DrawRectangle(pen, screen);
    }

    internal static RectangleF TileBounds(
        SceneLayer projection,
        SceneLayerDefinition definition,
        int x,
        int y)
    {
        var tile = projection[x, y];

        return tile is null
            ? RectangleF.Empty
            : tile.DrawLocationWorld;
    }

    internal SceneLayer GetProjection(SceneLayerDefinition definition)
    {
        var fingerprint = new ProjectionFingerprint(
            definition.Columns,
            definition.Rows,
            definition.TileWidth,
            definition.TileHeight,
            definition.CoordinateSystemType,
            definition.OriginPx);

        if (_projections.TryGetValue(definition, out var cached) &&
            cached.Fingerprint == fingerprint)
        {
            return cached.Layer;
        }

        if (cached is not null)
            cached.Layer.Dispose();

        var projection = ProjectionLayer.Create(definition);

        _projections[definition] = new ProjectionCache(
            fingerprint,
            projection);

        return projection;
    }

    private sealed record ProjectionCache(
        ProjectionFingerprint Fingerprint,
        ProjectionLayer Layer);

    private readonly record struct ProjectionFingerprint(
        int Columns,
        int Rows,
        int TileWidth,
        int TileHeight,
        CoordinateSystemTypes CoordinateSystemType,
        Point OriginPx);

    private sealed class ProjectionLayer : SceneLayer
    {
        private ProjectionLayer(
            int columns,
            int rows,
            int width,
            int height,
            CoordinateSystemTypes coordinateSystem)
            : base(
                Math.Max(1, columns),
                Math.Max(1, rows),
                width,
                height,
                1f,
                coordinateSystem)
        {
        }

        /// <summary>
        /// Creates a new projection layer.
        /// </summary>
        /// <param name="definition">The persisted definition to process.</param>
        /// <returns>The resulting projection layer.</returns>
        public static ProjectionLayer Create(SceneLayerDefinition definition)
        {
            var layer = new ProjectionLayer(
                definition.Columns,
                definition.Rows,
                Math.Max(1, definition.TileWidth),
                Math.Max(1, definition.TileHeight),
                definition.CoordinateSystemType)
            {
                OriginPx = definition.OriginPx
            };

            return layer;
        }
    }

    public void Dispose()
    {
        foreach (var cached in _projections.Values)
            cached.Layer.Dispose();

        _projections.Clear();
        Placements.Clear();
        SpriteArtwork.Dispose();
    }
}
