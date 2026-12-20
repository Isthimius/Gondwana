using System.Drawing;
using Gondwana.Drawing;
using Gondwana.Drawing.Direct;
using Gondwana.Drawing.Sprites;
using Gondwana.Timers;

namespace Gondwana.Scenes;

/// <summary>
/// Selects and orders layer drawables without owning grid, registry, or eligibility state.
/// </summary>
internal static class SceneLayerRenderQuery
{
    private static readonly IComparer<IDrawable> Order = Comparer<IDrawable>.Create(CompareDrawables);

    /// <summary>Collects render candidates and optionally measures their ordering work.</summary>
    /// <param name="layer">The layer whose content is queried.</param>
    /// <param name="worldRect">The query rectangle in world pixels.</param>
    /// <param name="includeOverhang">Whether the ordinary tile query includes overhang.</param>
    /// <param name="collectSortDiagnostics">Whether to measure sorting and orderedness checks.</param>
    /// <param name="sortTicks">Elapsed ordering ticks, or zero when diagnostics are disabled.</param>
    /// <returns>The layer's drawables in their existing render order.</returns>
    internal static List<IDrawable> GetDrawables(
        SceneLayer layer,
        Rectangle worldRect,
        bool includeOverhang,
        bool collectSortDiagnostics,
        out long sortTicks)
    {
        if (layer.WrapHorizontally || layer.WrapVertically)
            return GetWrappedDrawables(
                layer,
                worldRect,
                collectSortDiagnostics,
                out sortTicks);

        // Make selection rect covering so we never miss the edge tile.
        // Drawing is still clipped later, so over-selecting is safe.
        var queryRect = worldRect;
        queryRect.Inflate(layer.TileWidth, layer.TileHeight);
        queryRect.Inflate(1, 1);

        // 1) Grid tiles. Every projection supplies a conservative render query whose
        // traversal follows fixed-tile depth order for that coordinate system.
        var renderTiles = layer.CoordinateSystem.GetSceneLayerTilesForRendering(
            layer,
            worldRect,
            includeOverhang);

        var sceneLayerTiles = renderTiles.Tiles;

        var list = new List<IDrawable>(sceneLayerTiles.Count);
        bool uniformGridZOrder = true;
        int? gridZOrder = null;

        for (int i = 0; i < sceneLayerTiles.Count; i++)
        {
            var tile = sceneLayerTiles[i];

            if (!tile.Visible || !HasRenderableTileContent(layer, tile))
                continue;

            int tileZ = tile.ZOrder;

            if (gridZOrder.HasValue && gridZOrder.Value != tileZ)
                uniformGridZOrder = false;
            else
                gridZOrder ??= tileZ;

            list.Add(tile);
        }

        int gridCount = list.Count;
        bool gridFirst = renderTiles.IsRenderOrdered && uniformGridZOrder;

        // 2) Sprites
        var sprites = SpriteManager.Instance.GetSpritesInWorldRectRange(
            queryRect,
            layer,
            fullEnclosures: false);

        for (int i = 0; i < sprites.Count; i++)
        {
            var sprite = sprites[i];

            if (sprite is null)
                continue;

            if (!sprite.VisualBoundsWorld.IntersectsWith(queryRect))
                continue;

            list.Add(sprite);

            // At equal Z the tile comparer puts fixed tiles ahead of sprites.
            int spriteZ = sprite.ZOrder;

            if (spriteZ < gridZOrder || (spriteZ == gridZOrder && sprite.IsPositionFixed))
                gridFirst = false;
        }

        // 3) DirectDrawing instances
        var drawings = DirectDrawingManager.Instance.GetDrawingsForLayer(layer);

        for (int i = 0; i < drawings.Count; i++)
        {
            var drawing = drawings[i];

            if (!drawing.Visible)
                continue;

            if (drawing.Mode != DirectDrawingMode.SceneLayer)
                continue;

            if (!drawing.WorldBounds.IntersectsWith(worldRect))
                continue;

            list.Add(drawing);

            // A drawing at equal Z uses the identity tie-breaker and can interleave.
            if (drawing.ZOrder <= gridZOrder)
                gridFirst = false;
        }

        long sortStartTick = collectSortDiagnostics ? HighResTimer.GetCurrentTick() : 0;

        if (gridFirst)
        {
            // The fixed prefix is already in projection depth order.
            if (list.Count - gridCount > 1)
                list.Sort(gridCount, list.Count - gridCount, Order);
        }
        else if (list.Count != gridCount || !IsSorted(list, CompareDrawables))
        {
            list.Sort(CompareDrawables);
        }

        sortTicks = collectSortDiagnostics
            ? Math.Max(0, HighResTimer.GetCurrentTick() - sortStartTick)
            : 0;

        return list;
    }

    private static List<IDrawable> GetWrappedDrawables(
        SceneLayer layer,
        Rectangle worldRect,
        bool collectSortDiagnostics,
        out long sortTicks)
    {
        var period = layer.GetPeriod();
        var instances = new List<IDrawable>();

        void Add(IDrawable drawable, RectangleF bounds)
        {
            if (!drawable.Visible)
                return;

            foreach (var offset in period.Offsets(bounds, worldRect))
            {
                if (instances.Count >= 1_000_000)
                    throw new InvalidOperationException("Too many visible wrapped instances.");

                instances.Add(new WrappedDrawable(drawable, layer, offset));
            }
        }

        // Inspect actual artwork bounds, including overhang, rather than assuming
        // a tile-sized margin can enclose all content.
        // Preserve the array's X-outer, Y-inner traversal without exposing its storage
        // or allocating a SceneLayer enumerator.
        int columns = layer.GridColumnCount;
        int rows = layer.GridRowCount;

        for (int x = 0; x < columns; x++)
        {
            for (int y = 0; y < rows; y++)
            {
                var tile = layer[x, y];

                if (tile is not null)
                    Add(tile, tile.DrawLocationWorld);
            }
        }

        foreach (var sprite in SpriteManager.Instance.AllSprites)
            if (ReferenceEquals(sprite.SceneLayer, layer))
                Add(sprite, sprite.VisualBoundsWorld);

        foreach (var drawing in DirectDrawingManager.Instance.GetDrawingsForLayer(layer))
            if (drawing.Mode == DirectDrawingMode.SceneLayer)
                Add(drawing, drawing.WorldBounds);

        long sortStartTick = collectSortDiagnostics ? HighResTimer.GetCurrentTick() : 0;
        instances.Sort(CompareWrappedDrawables);

        sortTicks = collectSortDiagnostics
            ? Math.Max(0, HighResTimer.GetCurrentTick() - sortStartTick)
            : 0;

        return instances;
    }

    private static bool HasRenderableTileContent(SceneLayer layer, SceneLayerTile tile)
    {
        // Derived tiles may provide custom Draw behavior even without a frame.
        if (tile.GetType() != typeof(SceneLayerTile))
            return true;

        if (tile.CurrentFrame.Tilesheet is not null)
            return true;

        // Empty cells still participate when a diagnostic/post-draw overlay needs
        // their geometry.
        return tile.EnableFog ||
               layer.ShowGridLines ||
               (layer.ShowCollisionBoxes && tile.CollisionsEnabled);
    }

    private static bool IsSorted(
        List<IDrawable> drawables,
        Comparison<IDrawable> comparison)
    {
        for (int i = 1; i < drawables.Count; i++)
        {
            if (comparison(drawables[i - 1], drawables[i]) > 0)
                return false;
        }

        return true;
    }

    private static int CompareWrappedDrawables(IDrawable a, IDrawable b)
    {
        var x = (WrappedDrawable)a;
        var y = (WrappedDrawable)b;
        int z = a.ZOrder.CompareTo(b.ZOrder);

        if (z != 0)
            return z;

        if (x.Owner is Tile ta && y.Owner is Tile tb)
        {
            if (ta.IsPositionFixed != tb.IsPositionFixed)
                return ta.IsPositionFixed ? -1 : 1;

            float ay =
                (ta.IsPositionFixed
                    ? ta.DrawLocationWorld.Top + ta.Overhang.Top
                    : ta.DrawLocationWorld.Bottom - ta.Overhang.Bottom - 1) +
                x.Offset.Y;

            float by =
                (tb.IsPositionFixed
                    ? tb.DrawLocationWorld.Top + tb.Overhang.Top
                    : tb.DrawLocationWorld.Bottom - tb.Overhang.Bottom - 1) +
                y.Offset.Y;

            int depth = ay.CompareTo(by);

            if (depth != 0)
                return depth;

            int horizontal =
                (ta.DrawLocationWorld.Left + x.Offset.X)
                .CompareTo(tb.DrawLocationWorld.Left + y.Offset.X);

            if (horizontal != 0)
                return horizontal;
        }

        int identity = a.Id.CompareTo(b.Id);

        return identity != 0
            ? identity
            : (x.Offset.Y, x.Offset.X).CompareTo((y.Offset.Y, y.Offset.X));
    }

    private static int CompareDrawables(IDrawable a, IDrawable b)
    {
        int z = a.ZOrder.CompareTo(b.ZOrder);

        if (z != 0)
            return z;

        if (a is Tile ta && b is Tile tb)
            return ta.CompareTo(tb);

        return a.Id.CompareTo(b.Id);
    }
}
