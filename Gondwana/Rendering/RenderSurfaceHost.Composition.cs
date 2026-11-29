using System.Drawing;
using Gondwana.Effects;
using Gondwana.Extensibility;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using Gondwana.SkiaSharp;
using SkiaSharp;

namespace Gondwana.Rendering;

public sealed partial class RenderSurfaceHost<TBackbuffer>
    where TBackbuffer : BackbufferBase
{
    private void BeginViewportClip(View view, Rectangle viewport, BackbufferBase target)
    {
        target.Canvas.Save();
        target.Canvas.ResetMatrix();
        target.Canvas.ClipRect(viewport.ToSKRect(), SKClipOperation.Intersect, antialias: false);

        foreach (var blocker in ViewManager.GetViewsAbove(view))
        {
            if (!blocker.BlocksViewsBelow)
                continue;

            var overlap = Rectangle.Intersect(viewport, blocker.GetRenderViewportTargetRectPx());

            if (!overlap.IsEmpty)
                target.Canvas.ClipRect(overlap.ToSKRect(), SKClipOperation.Difference, antialias: false);
        }
    }

    private int BeginPresentation(
        RectangleF bounds,
        float opacity,
        float reveal,
        EffectDirection direction,
        BackbufferBase? destination = null)
    {
        var target = destination ?? Backbuffer;
        opacity = Math.Clamp(opacity, 0f, 1f);
        reveal = Math.Clamp(reveal, 0f, 1f);

        if (opacity <= 0.0001f || reveal <= 0.0001f || bounds.IsEmpty)
            return 0;

        int saveCount = 1;
        target.Canvas.Save();

        if (reveal < 0.9999f)
        {
            RectangleF revealRect = EffectGeometry.GetRevealRect(bounds, direction, reveal);

            target.Canvas.ClipRect(
                revealRect.ToSKRect(),
                SKClipOperation.Intersect,
                antialias: false);
        }

        if (opacity < 0.9999f)
        {
            using var paint = new SKPaint
            {
                Color = new SKColor(
                    255,
                    255,
                    255,
                    (byte)Math.Round(opacity * 255f))
            };

            target.Canvas.SaveLayer(bounds.ToSKRect(), paint);
            saveCount++;
        }

        return saveCount;
    }

    private void EndPresentation(int saveCount, BackbufferBase? destination = null)
    {
        var target = destination ?? Backbuffer;

        while (saveCount-- > 0)
            target.Canvas.Restore();
    }

    private static RectangleF GetLayerPresentationBounds(View view, SceneLayer layer)
    {
        RectangleF viewport = view.GetRenderViewportTargetRectPx();
        PointF offset = view.GetEffectOffsetPx(layer);

        return new RectangleF(
            viewport.Left + offset.X,
            viewport.Top + offset.Y,
            viewport.Width,
            viewport.Height);
    }

    private void InvokePostSceneCanvasHooks(BackbufferBase? destination = null)
    {
        var target = destination ?? Backbuffer;
        var hasSurfaceHandlers = RenderBackbufferPostScene is not null;
        var hasPlugins = EnginePluginRegistry.All.Count > 0;

        if (!hasSurfaceHandlers && !hasPlugins)
            return;

        if (!target.IsGlThreadRendered)
            target.AddToBackbufferDirtyRectangle(
                new Rectangle(
                    0,
                    0,
                    target.Width,
                    target.Height));

        if (hasSurfaceHandlers)
            RenderBackbufferPostScene?.Invoke(target.Canvas);

        if (hasPlugins)
            EnginePluginRegistry.InvokePostRenderCanvas(Engine.Instance, this, target.Canvas);
    }
}
