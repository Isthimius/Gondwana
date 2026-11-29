using System.Drawing;
using Gondwana.Rendering;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using Gondwana.SkiaSharp;
using SkiaSharp;

namespace Gondwana.Drawing.Direct;

/// <summary>
/// Common retained-mode styling and rendering for geometric direct drawings.
/// Geometry fits inside the drawing bounds; stroke widths are screen pixels.
/// </summary>
public abstract class DirectShapeBase<TShape> : DirectDrawingMovableBase
    where TShape : DirectShapeBase<TShape>
{
    private sealed record ShapeStyle(Color Color, Color? FillColor, float StrokeWidth);

    private ShapeStyle _style = new(Color.Black, null, 1f);

    protected DirectShapeBase(
        Color color,
        RenderSurfaceHostBase host,
        DirectDrawingMode mode,
        SceneLayer? sceneLayer,
        View? view,
        Rectangle bounds,
        string? nickname)
        : base(host, mode, sceneLayer, view,
            mode == DirectDrawingMode.View ? bounds : null,
            mode == DirectDrawingMode.SceneLayer ? bounds : null,
            nickname)
    {
        _style = new ShapeStyle(color, null, 1f);
        ForceRefresh();
    }

    /// <summary>Gets the outline color.</summary>
    public Color StrokeColor => _style.Color;

    /// <summary>Gets the optional fill color.</summary>
    public Color? FillColor => _style.FillColor;

    /// <summary>Gets the outline width in screen pixels.</summary>
    public float StrokeWidth => _style.StrokeWidth;

    /// <summary>Sets the outline color.</summary>
    public TShape SetColor(Color color)
    {
        _style = _style with { Color = color };
        ForceRefresh();
        return (TShape)this;
    }

    /// <summary>Sets the outline width in screen pixels; zero disables the outline.</summary>
    public TShape SetStrokeWidth(float width)
    {
        if (!float.IsFinite(width) || width < 0)
            throw new ArgumentOutOfRangeException(nameof(width));

        _style = _style with { StrokeWidth = width };
        ForceRefresh();
        return (TShape)this;
    }

    /// <summary>Sets or clears the fill of a fillable shape.</summary>
    protected TShape SetShapeFill(Color? color)
    {
        _style = _style with { FillColor = color };
        ForceRefresh();
        return (TShape)this;
    }

    /// <inheritdoc/>
    protected sealed override void OnDraw(BackbufferBase backbuffer, RectangleF destRectScreen)
    {
        if (destRectScreen.Width <= 0 || destRectScreen.Height <= 0)
            return;

        ShapeStyle style = _style;

        if (style is null)
            return;

        // Keep all painted pixels inside the registered dirty-region bounds.
        float strokeWidth = Math.Min(style.StrokeWidth, Math.Min(destRectScreen.Width, destRectScreen.Height));
        float inset = strokeWidth / 2f;
        var geometryBounds = new SKRect(
            destRectScreen.Left + inset,
            destRectScreen.Top + inset,
            destRectScreen.Right - inset,
            destRectScreen.Bottom - inset);

        var canvas = backbuffer.Canvas;
        canvas.Save();
        try
        {
            canvas.ClipRect(new SKRect(destRectScreen.Left, destRectScreen.Top, destRectScreen.Right, destRectScreen.Bottom));

            if (style.FillColor is Color fill)
            {
                using var paint = new SKPaint { Color = fill.ToSKColor(), IsAntialias = true, Style = SKPaintStyle.Fill };
                DrawGeometry(canvas, geometryBounds, paint);
            }

            if (strokeWidth > 0)
            {
                using var paint = new SKPaint
                {
                    Color = style.Color.ToSKColor(),
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = strokeWidth,
                    StrokeJoin = SKStrokeJoin.Round,
                    StrokeCap = SKStrokeCap.Round
                };
                DrawGeometry(canvas, geometryBounds, paint);
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    /// <summary>Renders geometry within the supplied stroke-inset bounds.</summary>
    protected abstract void DrawGeometry(SKCanvas canvas, SKRect bounds, SKPaint paint);

    /// <summary>Copies and validates a sequence of normalized local points.</summary>
    protected static PointF[] CopyPoints(IEnumerable<PointF> points, int minimumCount)
    {
        ArgumentNullException.ThrowIfNull(points);
        PointF[] copy = points.ToArray();

        if (copy.Length < minimumCount || copy.Any(p =>
            !float.IsFinite(p.X) || !float.IsFinite(p.Y) ||
            p.X < 0 || p.X > 1 || p.Y < 0 || p.Y > 1))
            throw new ArgumentException("Expected enough finite points in the normalized range [0, 1].", nameof(points));

        return copy;
    }

    /// <summary>Maps a normalized local point into the drawing bounds.</summary>
    protected static SKPoint MapPoint(PointF point, SKRect bounds) =>
        new(bounds.Left + point.X * bounds.Width, bounds.Top + point.Y * bounds.Height);

    /// <summary>Draws a point sequence as an open or closed path.</summary>
    protected static void DrawPointSequence(SKCanvas canvas, SKRect bounds, SKPaint paint, PointF[] points, bool closed)
    {
        if (points.Length == 0)
            return;

        using var path = new SKPath();
        path.AddPoly(points.Select(p => MapPoint(p, bounds)).ToArray(), closed);
        canvas.DrawPath(path, paint);
    }
}
