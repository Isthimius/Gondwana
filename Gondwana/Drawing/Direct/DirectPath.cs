using System.Drawing;
using Gondwana.Rendering;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using SkiaSharp;

namespace Gondwana.Drawing.Direct;

/// <summary>A retained vector path described using SVG path-data syntax, fitted to the drawing bounds.</summary>
public sealed class DirectPath : DirectShapeBase<DirectPath>
{
    private string? _pathData;

    /// <summary>Creates a scene-layer path within the supplied bounds.</summary>
    public DirectPath(Color color, RenderSurfaceHostBase host, SceneLayer sceneLayer, Rectangle worldBounds, string pathData, string? nickname = null)
        : this(color, host, DirectDrawingMode.SceneLayer, sceneLayer, null, worldBounds, ValidatePath(pathData), nickname)
    {
    }

    /// <summary>Creates a view-space path within the supplied bounds.</summary>
    public DirectPath(Color color, RenderSurfaceHostBase host, View view, Rectangle screenBounds, string pathData, string? nickname = null)
        : this(color, host, DirectDrawingMode.View, null, view, screenBounds, ValidatePath(pathData), nickname)
    {
    }

    private DirectPath(Color color, RenderSurfaceHostBase host, DirectDrawingMode mode,
        SceneLayer? sceneLayer, View? view, Rectangle bounds, string pathData, string? nickname)
        : base(color, host, mode, sceneLayer, view, bounds, nickname)
    {
        _pathData = pathData;
        ForceRefresh();
    }

    /// <summary>Replaces the SVG path data. Invalid data leaves the existing path unchanged.</summary>
    public DirectPath SetPathData(string pathData)
    {
        _pathData = ValidatePath(pathData);
        ForceRefresh();
        return this;
    }

    /// <summary>Sets the interior color, or null to disable filling.</summary>
    public DirectPath SetFillColor(Color? color) => SetShapeFill(color);

    private static string ValidatePath(string pathData)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pathData);
        using SKPath? path = SKPath.ParseSvgPathData(pathData);

        if (path is null || path.IsEmpty)
            throw new ArgumentException("Expected nonempty SVG path data.", nameof(pathData));

        SKRect bounds = path.Bounds;

        if (!float.IsFinite(bounds.Left) || !float.IsFinite(bounds.Top) ||
            !float.IsFinite(bounds.Right) || !float.IsFinite(bounds.Bottom) ||
            !float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height))
            throw new ArgumentException("Path bounds must be finite.", nameof(pathData));

        return pathData;
    }

    /// <inheritdoc/>
    protected override void DrawGeometry(SKCanvas canvas, SKRect bounds, SKPaint paint)
    {
        string? data = _pathData;

        if (data is null)
            return;

        using SKPath path = SKPath.ParseSvgPathData(data)!;
        SKRect source = path.Bounds;
        float sx = source.Width > 0 ? bounds.Width / source.Width : 1f;
        float sy = source.Height > 0 ? bounds.Height / source.Height : 1f;
        float tx = (source.Width > 0 ? bounds.Left : bounds.MidX) - source.Left * sx;
        float ty = (source.Height > 0 ? bounds.Top : bounds.MidY) - source.Top * sy;
        var matrix = SKMatrix.CreateScaleTranslation(sx, sy, tx, ty);
        path.Transform(in matrix);
        canvas.DrawPath(path, paint);
    }
}
