using System.Drawing;
using Gondwana.Drawing;
using Gondwana.Drawing.Direct;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using Gondwana.SkiaSharp;

namespace Gondwana.Rendering;

public sealed partial class RenderSurfaceHost<TBackbuffer>
    where TBackbuffer : BackbufferBase
{
    /// <summary>
    /// Dirty-region rendering path used exclusively for non-GL backbuffers
    /// (typically <see cref="BitmapBackbuffer"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// This method runs on the engine thread as part of the normal
    /// <see cref="Engine"/> foreground cycle. Unlike the full-frame GPU path, it
    /// uses each visible <see cref="SceneLayer"/>'s <see cref="RefreshQueue"/> to
    /// identify the world regions that have changed and redraw only the corresponding
    /// screen regions.
    /// </para>
    /// <para>
    /// When <see cref="Scene.FullRefreshNeeded"/> is set, the visible world extent
    /// of every view is added to each layer's refresh queue. Otherwise, a clean
    /// scene may return without performing any drawing.
    /// </para>
    /// <para>
    /// For each configured view, dirty world rectangles are projected into screen
    /// coordinates, clipped to the view's viewport, and excluded from areas occupied
    /// by higher-Z-order views. Cleared screen regions are propagated back to
    /// overlapping scene layers so that removing or moving foreground content does
    /// not erase unchanged background content.
    /// </para>
    /// <para>
    /// After all views have been processed, the consumed refresh queues are cleared,
    /// <see cref="Scene.FullRefreshNeeded"/> is reset, and post-scene canvas hooks
    /// are invoked. Presentation is performed separately by
    /// <see cref="PresentBackbufferToAdapter"/> after this method returns.
    /// </para>
    /// </remarks>
    /// <param name="tick">
    /// The current high-resolution engine tick used to establish the
    /// <see cref="RenderContext"/> for this frame.
    /// </param>
    private void RenderToBackbufferBitmap(long tick)
    {
        if (ViewManager.Views.Count == 0)
        {
            Backbuffer.ClearRect(
                new Rectangle(
                    0,
                    0,
                    Backbuffer.Width,
                    Backbuffer.Height));

            Scene.FullRefreshNeeded = false;
            return;
        }

        bool fullViewComposition = ViewManager.Views.Any(view => view.HasPresentationEffect)
                                   || Scene.VisibleSceneLayers.Any(layer =>
                                       layer.WrapHorizontally || layer.WrapVertically);

        if (!PrepareBitmapFrame(fullViewComposition))
            return;

        if (fullViewComposition)
            Backbuffer.ClearRect(
                new Rectangle(
                    0,
                    0,
                    Backbuffer.Width,
                    Backbuffer.Height));

        // Render all views to Backbuffer. Draw layers back -> front (ascending Z).
        foreach (var view in ViewManager.Views)
            RenderBitmapView(view, tick, fullViewComposition);

        // 3) Clear layer queues now that we've consumed them (avoids re-drawing same tiles next frame)
        for (int i = 0; i < Scene.CountOfVisibleLayers; i++)
            Scene.VisibleSceneLayers[i].RefreshQueue.ClearRefreshQueue();

        Scene.FullRefreshNeeded = false;

        // Notify subscribers that all scene content has been drawn and the canvas is ready for
        // post-scene effects.  Fires before RenderBackbufferEnd so subscribers still have a
        // chance to draw into the canvas before it is presented to the adapter.
        InvokePostSceneCanvasHooks();
    }

    private bool PrepareBitmapFrame(bool fullViewComposition)
    {
        // 0) If there are no visible SceneLayers, just clear and publish the full frame.
        if (Scene.CountOfVisibleLayers == 0)
        {
            Backbuffer.ClearRect(
                new Rectangle(
                    0,
                    0,
                    Backbuffer.Width,
                    Backbuffer.Height));

            Scene.FullRefreshNeeded = false;
        }
        else
        {
            // 1) Handle full scene refresh once (camera moved, zoom changed, etc.): clear and mark all layers as dirty.
            //    This already clears the whole backbuffer and enqueues a full rect per layer.
            if (Scene.FullRefreshNeeded || (fullViewComposition && Scene.IsDirty))
            {
                // this will mark the Scene.IsDirty flag as true
                EnqueueFullSceneRefresh();
            }
            else
            {
                // scene is not dirty, this frame is done...
                if (!Scene.IsDirty)
                {
                    RenderBackbufferNoOp?.Invoke();
                    return false;
                }
            }
        }

        return true;
    }

    private void RenderBitmapView(View view, long tick, bool fullViewComposition)
    {
        RenderContext.Push(view, tick);

        try
        {
            // 2.1) Force-refresh all DirectDrawings that overlay this view
            var overlays = DirectDrawingManager.Instance.GetDrawingsForView(view);

            foreach (var overlay in overlays)
            {
                overlay.ForceRefresh();
            }

            // 2.2) identify dirty SCREEN areas across all layers for this view
            var dirtyScreenRects = CollectDirtyScreenArea(view);

            // 2.3) Clip to this view's viewport
            var vp = view.GetRenderViewportTargetRectPx();

            BeginViewportClip(view, vp, Backbuffer);

            int viewPresentation = BeginPresentation(
                view.GetPresentationBoundsPx(),
                view.EffectOpacity,
                view.EffectReveal,
                view.EffectRevealDirection);

            if (viewPresentation > 0)
            {
                if (fullViewComposition)
                {
                    Backbuffer.ClearRect(view.GetPresentationBoundsPx().ToPixelAlignedRect());
                }
                else
                {
                    // 2.4) Pre-clear dirty areas on backbuffer to Backbuffer.ClearColor
                    PreclearScreenAreas(view, dirtyScreenRects);
                }

                RenderBitmapLayers(view);

                // 2.6) draw all View-based DirectDrawings for this view
                for (int i = 0; i < overlays.Count; i++)
                    overlays[i].Draw(Backbuffer, overlays[i].GetDrawLocationScreen(view));

                EndPresentation(viewPresentation);
            }

            // 2.7) Restore from viewport clip
            Backbuffer.Canvas.Restore();
        }
        finally
        {
            RenderContext.Pop();
        }
    }

    private void RenderBitmapLayers(View view)
    {
        // 2.5) Render each visible layer's dirty regions for this view
        //      this will draw SceneLayerTiles, Sprites, and SceneLayer-based DirectDrawings
        var sceneLayers = Scene.VisibleSceneLayers;

        for (int i = 0; i < sceneLayers.Count; i++)
        {
            var layer = sceneLayers[i];

            int layerPresentation = BeginPresentation(
                GetLayerPresentationBounds(view, layer),
                layer.EffectOpacity,
                layer.EffectReveal,
                layer.EffectRevealDirection);

            if (layerPresentation == 0)
                continue;

            RenderLayerDirtyRegions(view, layer);
            EndPresentation(layerPresentation);
        }
    }

    private void EnqueueFullSceneRefresh()
    {
        foreach (var view in ViewManager.Views)
        {
            var viewport = view.Viewport;
            var screenRect = viewport.TargetRectPx;

            for (int i = 0; i < Scene.CountOfVisibleLayers; i++)
            {
                var layer = Scene.VisibleSceneLayers[i];

                // 1) Compute layer-specific visible world rect
                var layerWorldRect = view.ScreenRectToWorldRect(layer, screenRect);

                // 2) Expand world rect by **one full tile** in all directions.
                //    This compensates for fractional-layer motion (parallax),
                //    camera motion, and tile boundaries.
                int expandX = layer.TileWidth;
                int expandY = layer.TileHeight;

                layerWorldRect.Inflate(expandX, expandY);

                // 3) Round to ints and enqueue
                var worldRectInt = layerWorldRect.ToPixelAlignedRect();

                layer.RefreshQueue.AddWorldRect(worldRectInt);
            }
        }
    }

    private List<Rectangle> CollectDirtyScreenArea(View view)
    {
        var dirty = new List<Rectangle>(64);
        var viewportRect = view.GetRenderViewportTargetRectPx();

        foreach (var sceneLayer in Scene.VisibleSceneLayers)
        {
            var refreshQueue = sceneLayer.RefreshQueue;

            if (!refreshQueue.IsDirty)
                continue;

            foreach (var worldRect in refreshQueue.SnapshotWorldRects())
            {
                var screenRectF = view.WorldRectToScreenRect(sceneLayer, worldRect);

                var rect = Rectangle.Intersect(
                    screenRectF.ToPixelAlignedRect(),
                    viewportRect);

                if (rect.IsEmpty)
                    continue;

                dirty.AddDeduped(rect);
            }
        }

        return dirty;
    }

    private void PreclearScreenAreas(View view, List<Rectangle> screenRects)
    {
        if (Backbuffer is null || screenRects is null || screenRects.Count == 0)
            return;

        foreach (var screenRect in screenRects)
        {
            var screenRectViewport = Rectangle.Intersect(screenRect, view.GetRenderViewportTargetRectPx());

            if (screenRectViewport.IsEmpty || screenRectViewport.Width <= 0 || screenRectViewport.Height <= 0)
                continue;

            // Clear just this patch (overwrite with Backbuffer.ClearColor)
            Backbuffer.ClearRect(screenRectViewport);

            EnqueueForOverlappingSceneLayers(view, screenRectViewport);
        }
    }

    private void EnqueueForOverlappingSceneLayers(View sourceView, Rectangle clearedScreenRect)
    {
        var overlap = Rectangle.Intersect(clearedScreenRect, sourceView.GetRenderViewportTargetRectPx());

        if (overlap.IsEmpty)
            return;

        foreach (var sceneLayer in Scene.VisibleSceneLayers)
        {
            var worldRectF = sourceView.ScreenRectToWorldRect(sceneLayer, overlap);
            var worldRect = worldRectF.ToPixelAlignedRect();

            if (!worldRect.IsEmpty)
                sceneLayer.RefreshQueue.AddWorldRect(worldRect);
        }
    }

    private void RenderLayerDirtyRegions(View view, SceneLayer layer)
    {
        var refreshQueue = layer.RefreshQueue;

        // if this layer has no dirty regions and we are not forcing a full redraw, skip it.
        if (!refreshQueue.IsDirty)
            return;

        foreach (var worldRect in refreshQueue.SnapshotWorldRects())
        {
            // draw tiles/sprites/direct drawings in this world rect
            var drawables = layer.GetDrawablesInWorldRect(worldRect);

            // project world → screen for adapter dirty
            var screenRect = view.WorldRectToScreenRect(layer, worldRect).ToPixelAlignedRect();

            Backbuffer.DrawDrawables(view, drawables, screenRect);
        }
    }
}
