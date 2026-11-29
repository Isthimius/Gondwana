using System.Drawing;
using Gondwana.Rendering;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using SkiaSharp;

namespace Gondwana.Drawing.Direct;

/// <summary>A retained open connected line sequence defined by normalized local points.</summary>
public sealed class DirectPolyline : DirectShapeBase<DirectPolyline>
{
    private PointF[] _points = [];

    /// <summary>Creates a scene-layer polyline within the supplied bounds.</summary>
    public DirectPolyline(Color color, RenderSurfaceHostBase host, SceneLayer sceneLayer, Rectangle worldBounds, IEnumerable<PointF> points, string? nickname = null)
        : this(color, host, DirectDrawingMode.SceneLayer, sceneLayer, null, worldBounds, CopyPoints(points, 2), nickname)
    {
    }

    /// <summary>Creates a view-space polyline within the supplied bounds.</summary>
    public DirectPolyline(Color color, RenderSurfaceHostBase host, View view, Rectangle screenBounds, IEnumerable<PointF> points, string? nickname = null)
        : this(color, host, DirectDrawingMode.View, null, view, screenBounds, CopyPoints(points, 2), nickname)
    {
    }

    private DirectPolyline(Color color, RenderSurfaceHostBase host, DirectDrawingMode mode,
        SceneLayer? sceneLayer, View? view, Rectangle bounds, PointF[] points, string? nickname)
        : base(color, host, mode, sceneLayer, view, bounds, nickname)
    {
        _points = points;
        ForceRefresh();
    }

    /// <summary>Replaces the point sequence with a defensive copy of normalized local points.</summary>
    public DirectPolyline SetPoints(IEnumerable<PointF> points)
    {
        _points = CopyPoints(points, 2);
        ForceRefresh();
        return this;
    }

    /// <inheritdoc/>
    protected override void DrawGeometry(SKCanvas canvas, SKRect bounds, SKPaint paint)
    {
        PointF[] points = _points;

        if (points is not null)
            DrawPointSequence(canvas, bounds, paint, points, false);
    }
}
