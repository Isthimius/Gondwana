using System.Drawing;
using Gondwana.Rendering;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using SkiaSharp;

namespace Gondwana.Drawing.Direct;

/// <summary>A retained closed polygon defined by normalized local points.</summary>
public sealed class DirectPolygon : DirectShapeBase<DirectPolygon>
{
    private PointF[] _points = [];

    /// <summary>Creates a scene-layer polygon within the supplied bounds.</summary>
    public DirectPolygon(Color color, RenderSurfaceHostBase host, SceneLayer sceneLayer, Rectangle worldBounds, IEnumerable<PointF> points, string? nickname = null)
        : this(color, host, DirectDrawingMode.SceneLayer, sceneLayer, null, worldBounds, CopyPoints(points, 3), nickname)
    {
    }

    /// <summary>Creates a view-space polygon within the supplied bounds.</summary>
    public DirectPolygon(Color color, RenderSurfaceHostBase host, View view, Rectangle screenBounds, IEnumerable<PointF> points, string? nickname = null)
        : this(color, host, DirectDrawingMode.View, null, view, screenBounds, CopyPoints(points, 3), nickname)
    {
    }

    private DirectPolygon(Color color, RenderSurfaceHostBase host, DirectDrawingMode mode,
        SceneLayer? sceneLayer, View? view, Rectangle bounds, PointF[] points, string? nickname)
        : base(color, host, mode, sceneLayer, view, bounds, nickname)
    {
        _points = points;
        ForceRefresh();
    }

    /// <summary>Replaces the point sequence with a defensive copy of normalized local points.</summary>
    public DirectPolygon SetPoints(IEnumerable<PointF> points)
    {
        _points = CopyPoints(points, 3);
        ForceRefresh();
        return this;
    }

    /// <summary>Sets the interior color, or null to disable filling.</summary>
    public DirectPolygon SetFillColor(Color? color) => SetShapeFill(color);

    /// <inheritdoc/>
    protected override void DrawGeometry(SKCanvas canvas, SKRect bounds, SKPaint paint)
    {
        PointF[] points = _points;

        if (points is not null)
            DrawPointSequence(canvas, bounds, paint, points, true);
    }
}
