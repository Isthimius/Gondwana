using System.Drawing;
using Gondwana.Drawing;
using Gondwana.Drawing.Direct;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using Gondwana.SkiaSharp;
using Gondwana.Timers;

namespace Gondwana.Rendering;

public sealed partial class RenderSurfaceHost<TBackbuffer>
    where TBackbuffer : BackbufferBase
{
    /// <summary>
    /// Full-surface rendering path used exclusively for GL-thread-rendered backbuffers
    /// (i.e. <see cref="GpuBackbuffer"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The standard dirty-rectangle path (<see cref="EnqueueFullSceneRefresh"/>,
    /// <see cref="CollectDirtyScreenArea"/>, and <see cref="RefreshQueue.ClearRefreshQueue"/>)
    /// relies on posting work items to the engine thread.  When
    /// <see cref="BackbufferBase.IsGlThreadRendered"/> is <see langword="true"/> this posting
    /// causes two races:
    /// </para>
    /// <list type="number">
    /// <item><description>
    ///   Full-refresh world rects enqueued by <see cref="EnqueueFullSceneRefresh"/> are not yet
    ///   present in the queue when <see cref="CollectDirtyScreenArea"/> runs in the same GL frame,
    ///   so large regions are silently skipped.
    /// </description></item>
    /// <item><description>
    ///   The posted <see cref="RefreshQueue.ClearRefreshQueue"/> may execute on the engine thread
    ///   after new dirty rects have been added by game logic, wiping those rects before the next
    ///   GL frame can render them.
    /// </description></item>
    /// </list>
    /// <para>
    /// This method bypasses the <see cref="RefreshQueue"/> entirely: it clears and re-draws the
    /// full viewport for each produced desktop snapshot (or synchronous browser frame).
    /// Desktop GL callbacks replay that completed composition without consulting this queue.
    /// </para>
    /// </remarks>
    /// <param name="tick">The timestamp for the current simulation or rendering step.</param>
    /// <param name="destination">An optional backbuffer receiving the full frame; null uses the host backbuffer.</param>
    private void RenderToBackbufferGpuFull(long tick, BackbufferBase? destination = null)
    {
        var target = destination ?? Backbuffer;
        target.BeginGridFrame();
        long telemetryGeneration = Telemetry?.BeginSample() ?? 0;
        bool legacyDiagnostics = GpuRenderFrameDiagnosticsCalculated is not null;
        bool collectDiagnostics = legacyDiagnostics || telemetryGeneration != 0;
        var metrics = new GpuFrameMetrics
        {
            TelemetryGeneration = telemetryGeneration,
            LegacyDiagnostics = legacyDiagnostics,
            CollectDiagnostics = collectDiagnostics,
            StartTick = collectDiagnostics ? HighResTimer.GetCurrentTick() : 0,
            LayerDiagnostics = legacyDiagnostics
                ? new List<GpuLayerRenderDiagnostics>(Scene.VisibleSceneLayers.Count)
                : null
        };

        // When there are no views at all, clear the whole surface and bail.
        // If there ARE views but no scene layers, we fall through so view-mode
        // DirectDrawings (e.g. a splash screen overlay) are still rendered.
        if (ViewManager.Views.Count == 0)
        {
            target.ClearRect(
                new Rectangle(
                    0,
                    0,
                    target.Width,
                    target.Height));

            Scene.FullRefreshNeeded = false;

            if (metrics.TelemetryGeneration != 0 && destination is not RecordingBackbuffer)
            {
                long diagnosticsEndTick = HighResTimer.GetCurrentTick();

                Telemetry!.Record(
                    metrics.TelemetryGeneration,
                    "build.cpu.ms",
                    HighResTimer.GetDuration(metrics.StartTick, diagnosticsEndTick) * 1000d);
            }

            return;
        }

        // A single clear lets translucent, wiped, or translated views reveal the
        // views beneath them. Each view paints its own background as part of its
        // presentation group below.
        target.ClearRect(
            new Rectangle(
                0,
                0,
                target.Width,
                target.Height));

        foreach (var view in ViewManager.Views)
            RenderGpuView(view, tick, target, ref metrics);

        Scene.FullRefreshNeeded = false;

        // Desktop snapshots record these hooks on the Engine thread; WebGL invokes
        // them synchronously against its GPU canvas.
        InvokePostSceneCanvasHooks(target);

        if (metrics.CollectDiagnostics)
            PublishGpuFrameDiagnostics(destination, in metrics);
    }

    private void RenderGpuView(View view, long tick, BackbufferBase target, ref GpuFrameMetrics metrics)
    {
        RenderContext.Push(view, tick);

        try
        {
            // 1) View overlays are drawn unconditionally by this full-frame path.
            // They must not enqueue dirty regions that GL rendering never consumes.
            var overlays = DirectDrawingManager.Instance.GetDrawingsForView(view);

            var vp = view.GetRenderViewportTargetRectPx();

            // 2) Clip to this view's viewport, excluding areas covered by higher Z-order views.
            BeginViewportClip(view, vp, target);

            int viewPresentation = BeginPresentation(
                view.GetPresentationBoundsPx(),
                view.EffectOpacity,
                view.EffectReveal,
                view.EffectRevealDirection,
                target);

            if (viewPresentation > 0)
            {
                // The view background belongs inside the group so it fades,
                // wipes, and slides with the rest of the view.
                target.ClearRect(view.GetPresentationBoundsPx().ToPixelAlignedRect());

                // 4) Render every visible layer for the full viewport extent (layers are drawn
                //    back-to-front by ascending Z-order, which VisibleSceneLayers already provides).
                var sceneLayers = Scene.VisibleSceneLayers;

                for (int i = 0; i < sceneLayers.Count; i++)
                {
                    RenderGpuLayer(view, sceneLayers[i], i, vp, target, ref metrics);
                }

                // 5) Render view-based DirectDrawings on top.
                long overlayStartTick = metrics.CollectDiagnostics ? HighResTimer.GetCurrentTick() : 0;

                for (int i = 0; i < overlays.Count; i++)
                    overlays[i].Draw(target, overlays[i].GetDrawLocationScreen(view));

                long overlayEndTick = metrics.CollectDiagnostics ? HighResTimer.GetCurrentTick() : 0;

                if (metrics.CollectDiagnostics)
                    metrics.OverlayTicks += overlayEndTick - overlayStartTick;

                EndPresentation(viewPresentation, target);
            }

            target.Canvas.Restore();
        }
        finally
        {
            RenderContext.Pop();
        }
    }

    private void RenderGpuLayer(
        View view,
        SceneLayer layer,
        int layerIndex,
        Rectangle vp,
        BackbufferBase target,
        ref GpuFrameMetrics metrics)
    {
        int layerPresentation = BeginPresentation(
            GetLayerPresentationBounds(view, layer),
            layer.EffectOpacity,
            layer.EffectReveal,
            layer.EffectRevealDirection,
            target);

        if (layerPresentation == 0)
            return;

        var (queryStartTick, queryEndTick, layerSortTicks, drawStartTick, drawEndTick, layerDrawableCount, layerTileCount) =
            DrawGpuLayerContent(view, layer, vp, target, metrics.CollectDiagnostics);

        if (metrics.CollectDiagnostics)
        {
            long layerQueryAndSortTicks = queryEndTick - queryStartTick;

            long layerQueryTicks = Math.Max(
                0L,
                layerQueryAndSortTicks - layerSortTicks);

            long layerDrawTicks = drawEndTick - drawStartTick;
            metrics.QueryAndSortTicks += layerQueryAndSortTicks;
            metrics.QueryTicks += layerQueryTicks;
            metrics.SortTicks += layerSortTicks;
            metrics.DrawTicks += layerDrawTicks;
            metrics.DrawableCount += layerDrawableCount;
            metrics.TileCount += layerTileCount;

            if (metrics.TelemetryGeneration != 0 && layerIndex < Diagnostics.RenderTelemetry.Layers.Length)
            {
                var keys = Diagnostics.RenderTelemetry.Layers[layerIndex];

                Telemetry!.Record(
                    metrics.TelemetryGeneration,
                    keys[0],
                    HighResTimer.GetDuration(0, layerQueryTicks) * 1000d);

                Telemetry.Record(
                    metrics.TelemetryGeneration,
                    keys[1],
                    HighResTimer.GetDuration(0, layerDrawTicks) * 1000d);

                Telemetry.Record(metrics.TelemetryGeneration, keys[2], layerDrawableCount);
                Telemetry.Record(metrics.TelemetryGeneration, keys[3], layerTileCount);
                Telemetry.Record(metrics.TelemetryGeneration, keys[4], layer.TransformedTileCount);
                Telemetry.Record(metrics.TelemetryGeneration, keys[5], layer.TileWidth);
                Telemetry.Record(metrics.TelemetryGeneration, keys[6], layer.TileHeight);
                Telemetry.Record(metrics.TelemetryGeneration, keys[7], layer.ZOrder);
            }

            metrics.LayerDiagnostics?.Add(
                new GpuLayerRenderDiagnostics(
                    layerIndex,
                    layer.ID,
                    layer.ZOrder,
                    layerDrawableCount,
                    layerTileCount,
                    layer.TransformedTileCount,
                    layer.TileWidth,
                    layer.TileHeight,
                    HighResTimer.GetDuration(0, layerQueryAndSortTicks) * 1000d,
                    HighResTimer.GetDuration(0, layerDrawTicks) * 1000d));
        }

        EndPresentation(layerPresentation, target);
    }

    private static (long QueryStartTick, long QueryEndTick, long SortTicks, long DrawStartTick, long DrawEndTick,
        int DrawableCount, int TileCount) DrawGpuLayerContent(
        View view,
        SceneLayer layer,
        Rectangle vp,
        BackbufferBase target,
        bool collectDiagnostics)
    {
        // Compute the world-space rect visible through this viewport for this layer,
        // expanded by one tile in each direction to cover boundary rounding.
        var layerWorldRectF = view.ScreenRectToWorldRect(layer, vp);
        layerWorldRectF.Inflate(layer.TileWidth, layer.TileHeight);
        var layerWorldRect = layerWorldRectF.ToPixelAlignedRect();

        long queryStartTick =
            collectDiagnostics ? HighResTimer.GetCurrentTick() : 0;

        long layerSortTicks = 0;
        int layerDrawableCount;
        int layerTileCount;

        var recording = target as RecordingBackbuffer;
        RecordingBackbuffer.FixedGridRenderPlan fixedGridPlan = default;

        bool streamed = recording is not null &&
                        recording.TryPrepareFixedGridLayer(
                            layer,
                            layerWorldRect,
                            out fixedGridPlan);

        long queryEndTick;
        long drawStartTick;
        long drawEndTick;

        if (streamed)
        {
            queryEndTick =
                collectDiagnostics ? HighResTimer.GetCurrentTick() : 0;

            drawStartTick =
                collectDiagnostics ? HighResTimer.GetCurrentTick() : 0;

            layerTileCount = recording!.DrawFixedGridLayer(
                view,
                fixedGridPlan,
                vp);

            layerDrawableCount = layerTileCount;

            drawEndTick =
                collectDiagnostics ? HighResTimer.GetCurrentTick() : 0;
        }
        else
        {
            List<IDrawable> drawables;

            if (collectDiagnostics)
            {
                drawables = layer.GetDrawablesInWorldRectWithDiagnostics(
                    layerWorldRect,
                    out layerSortTicks);
            }
            else
            {
                drawables = layer.GetDrawablesInWorldRect(layerWorldRect);
            }

            queryEndTick =
                collectDiagnostics ? HighResTimer.GetCurrentTick() : 0;

            layerDrawableCount = drawables.Count;
            layerTileCount = 0;

            if (collectDiagnostics)
            {
                for (int d = 0; d < drawables.Count; d++)
                {
                    IDrawable drawable = drawables[d] is WrappedDrawable wrapped
                        ? wrapped.Owner
                        : drawables[d];

                    if (drawable is Tile)
                        layerTileCount++;
                }
            }

            drawStartTick =
                collectDiagnostics ? HighResTimer.GetCurrentTick() : 0;

            target.DrawDrawables(view, drawables, vp);

            drawEndTick =
                collectDiagnostics ? HighResTimer.GetCurrentTick() : 0;
        }

        return (queryStartTick, queryEndTick, layerSortTicks, drawStartTick, drawEndTick, layerDrawableCount, layerTileCount);
    }

    private void PublishGpuFrameDiagnostics(BackbufferBase? destination, in GpuFrameMetrics metrics)
    {
        long diagnosticsEndTick = HighResTimer.GetCurrentTick();

        if (metrics.TelemetryGeneration != 0)
        {
            if (destination is not RecordingBackbuffer)
                Telemetry!.Record(
                    metrics.TelemetryGeneration,
                    "build.cpu.ms",
                    HighResTimer.GetDuration(metrics.StartTick, diagnosticsEndTick) * 1000d);

            Telemetry!.Record(metrics.TelemetryGeneration, "query.cpu.ms", HighResTimer.GetDuration(0, metrics.QueryTicks) * 1000d);
            Telemetry.Record(metrics.TelemetryGeneration, "sort.cpu.ms", HighResTimer.GetDuration(0, metrics.SortTicks) * 1000d);
            Telemetry.Record(metrics.TelemetryGeneration, "record.cpu.ms", HighResTimer.GetDuration(0, metrics.DrawTicks) * 1000d);

            Telemetry.Record(
                metrics.TelemetryGeneration,
                "overlay.cpu.ms",
                HighResTimer.GetDuration(0, metrics.OverlayTicks) * 1000d);

            Telemetry.Record(metrics.TelemetryGeneration, "visible.drawables", metrics.DrawableCount);
            Telemetry.Record(metrics.TelemetryGeneration, "visible.tiles", metrics.TileCount);

            Telemetry.Record(
                metrics.TelemetryGeneration,
                "layers.omitted",
                Math.Max(0, Scene.VisibleSceneLayers.Count - Diagnostics.RenderTelemetry.Layers.Length));

            if (Scene.VisibleSceneLayers.Count > Diagnostics.RenderTelemetry.Layers.Length)
                Telemetry.MarkTruncated(metrics.TelemetryGeneration);
        }

        if (!metrics.LegacyDiagnostics)
            return;

        var diagnostics = new GpuRenderFrameDiagnostics(
            HighResTimer.GetDuration(metrics.StartTick, diagnosticsEndTick) * 1000d,
            HighResTimer.GetDuration(0, metrics.QueryAndSortTicks) * 1000d,
            HighResTimer.GetDuration(0, metrics.DrawTicks) * 1000d,
            HighResTimer.GetDuration(0, metrics.OverlayTicks) * 1000d,
            metrics.DrawableCount,
            metrics.TileCount,
            metrics.LayerDiagnostics!)
        {
            QueryMilliseconds = HighResTimer.GetDuration(0, metrics.QueryTicks) * 1000d,
            SortMilliseconds = HighResTimer.GetDuration(0, metrics.SortTicks) * 1000d
        };

        if (destination is RecordingBackbuffer)
            _recordingDiagnostics = diagnostics;
        else
            GpuRenderFrameDiagnosticsCalculated?.Invoke(diagnostics);
    }

    private struct GpuFrameMetrics
    {
        public long TelemetryGeneration;
        public bool LegacyDiagnostics;
        public bool CollectDiagnostics;
        public long StartTick;
        public long QueryAndSortTicks;
        public long QueryTicks;
        public long SortTicks;
        public long DrawTicks;
        public long OverlayTicks;
        public int DrawableCount;
        public int TileCount;
        public List<GpuLayerRenderDiagnostics>? LayerDiagnostics;
    }
}
