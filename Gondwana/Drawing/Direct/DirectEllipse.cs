using System.Drawing;
using Gondwana.Rendering;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using SkiaSharp;

namespace Gondwana.Drawing.Direct;

/// <summary>A retained ellipse; equal width and height produce a circle.</summary>
public sealed class DirectEllipse : DirectShapeBase<DirectEllipse>
{
    /// <summary>Creates a scene-layer ellipse within the supplied bounds.</summary>
    public DirectEllipse(Color color, RenderSurfaceHostBase host, SceneLayer sceneLayer, Rectangle worldBounds, string? nickname = null)
        : base(color, host, DirectDrawingMode.SceneLayer, sceneLayer, null, worldBounds, nickname)
    {
    }

    /// <summary>Creates a view-space ellipse within the supplied bounds.</summary>
    public DirectEllipse(Color color, RenderSurfaceHostBase host, View view, Rectangle screenBounds, string? nickname = null)
        : base(color, host, DirectDrawingMode.View, null, view, screenBounds, nickname)
    {
    }

    /// <summary>Sets the interior color, or null to disable filling.</summary>
    public DirectEllipse SetFillColor(Color? color) => SetShapeFill(color);

    /// <inheritdoc/>
    protected override void DrawGeometry(SKCanvas canvas, SKRect bounds, SKPaint paint) =>
        canvas.DrawOval(bounds, paint);
}
