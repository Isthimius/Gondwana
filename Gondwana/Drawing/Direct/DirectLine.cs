using System.Drawing;
using Gondwana.Rendering;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using SkiaSharp;

namespace Gondwana.Drawing.Direct;

/// <summary>A retained line between two normalized local endpoints.</summary>
public sealed class DirectLine : DirectShapeBase<DirectLine>
{
    private PointF[] _points = [new(0, 0), new(1, 1)];

    /// <summary>Creates a scene-layer line within the supplied bounds.</summary>
    public DirectLine(Color color, RenderSurfaceHostBase host, SceneLayer sceneLayer, Rectangle worldBounds, string? nickname = null)
        : base(color, host, DirectDrawingMode.SceneLayer, sceneLayer, null, worldBounds, nickname)
    {
    }

    /// <summary>Creates a view-space line within the supplied bounds.</summary>
    public DirectLine(Color color, RenderSurfaceHostBase host, View view, Rectangle screenBounds, string? nickname = null)
        : base(color, host, DirectDrawingMode.View, null, view, screenBounds, nickname)
    {
    }

    /// <summary>Sets endpoints in normalized local coordinates (0 to 1 on each axis).</summary>
    public DirectLine SetEndpoints(PointF start, PointF end)
    {
        _points = CopyPoints([start, end], 2);
        ForceRefresh();
        return this;
    }

    /// <inheritdoc/>
    protected override void DrawGeometry(SKCanvas canvas, SKRect bounds, SKPaint paint)
    {
        PointF[] points = _points;

        if (points is null)
            return;

        canvas.DrawLine(MapPoint(points[0], bounds), MapPoint(points[1], bounds), paint);
    }
}
