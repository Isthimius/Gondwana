using System.Drawing;
using Gondwana.Rendering;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using SkiaSharp;

namespace Gondwana.Drawing.Direct;

/// <summary>A retained vector path described using SVG path-data syntax, fitted to the drawing bounds.</summary>
public sealed class DirectPath : DirectShapeBase<DirectPath>
{
    private SKPath? _sourcePath;
    private SKPath? _transformedPath;
    private SKRect? _transformedBounds;
    private bool _resourcesDisposed;

    /// <summary>Creates a scene-layer path within the supplied bounds.</summary>
    public DirectPath(Color color, RenderSurfaceHostBase host, SceneLayer sceneLayer, Rectangle worldBounds, string pathData, string? nickname = null)
        : this(color, host, DirectDrawingMode.SceneLayer, sceneLayer, null, worldBounds, ParsePath(pathData), nickname)
    {
    }

    /// <summary>Creates a view-space path within the supplied bounds.</summary>
    public DirectPath(Color color, RenderSurfaceHostBase host, View view, Rectangle screenBounds, string pathData, string? nickname = null)
        : this(color, host, DirectDrawingMode.View, null, view, screenBounds, ParsePath(pathData), nickname)
    {
    }

    private DirectPath(Color color, RenderSurfaceHostBase host, DirectDrawingMode mode,
        SceneLayer? sceneLayer, View? view, Rectangle bounds, SKPath path, string? nickname)
        : base(color, host, mode, sceneLayer, view, bounds, nickname)
    {
        lock (RenderStateSynchronization.SyncRoot)
        {
            if (_resourcesDisposed)
            {
                path.Dispose();
                throw new ObjectDisposedException(nameof(DirectPath));
            }

            _sourcePath = path;
            ForceRefresh();
        }
    }

    /// <summary>Replaces the SVG path data. Invalid data leaves the existing path unchanged.</summary>
    public DirectPath SetPathData(string pathData)
    {
        lock (RenderStateSynchronization.SyncRoot)
        {
            ObjectDisposedException.ThrowIf(_resourcesDisposed, this);

            SKPath replacement = ParsePath(pathData);
            _sourcePath?.Dispose();
            _sourcePath = replacement;
            _transformedBounds = null;
            ForceRefresh();
        }

        return this;
    }

    /// <summary>Sets the interior color, or null to disable filling.</summary>
    public DirectPath SetFillColor(Color? color) => SetShapeFill(color);

    private static SKPath ParsePath(string pathData)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pathData);
        SKPath? path = SKPath.ParseSvgPathData(pathData);

        if (path is null)
            throw new ArgumentException("Expected nonempty SVG path data.", nameof(pathData));

        if (path.IsEmpty)
        {
            path.Dispose();
            throw new ArgumentException("Expected nonempty SVG path data.", nameof(pathData));
        }

        SKRect bounds = path.Bounds;

        if (!float.IsFinite(bounds.Left) || !float.IsFinite(bounds.Top) ||
            !float.IsFinite(bounds.Right) || !float.IsFinite(bounds.Bottom) ||
            !float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height))
        {
            path.Dispose();
            throw new ArgumentException("Path bounds must be finite.", nameof(pathData));
        }

        return path;
    }

    /// <inheritdoc/>
    protected override void DrawGeometry(SKCanvas canvas, SKRect bounds, SKPaint paint)
    {
        lock (RenderStateSynchronization.SyncRoot)
        {
            SKPath? source = _sourcePath;

            if (source is null)
                return;

            // The geometry bounds already include the stroke inset. Both fill and
            // outline use the same cache entry; color-only changes do not affect it.
            if (_transformedBounds != bounds || _transformedPath is null)
            {
                SKRect sourceBounds = source.Bounds;
                float sx = sourceBounds.Width > 0 ? bounds.Width / sourceBounds.Width : 1f;
                float sy = sourceBounds.Height > 0 ? bounds.Height / sourceBounds.Height : 1f;
                float tx = (sourceBounds.Width > 0 ? bounds.Left : bounds.MidX) - sourceBounds.Left * sx;
                float ty = (sourceBounds.Height > 0 ? bounds.Top : bounds.MidY) - sourceBounds.Top * sy;
                var matrix = SKMatrix.CreateScaleTranslation(sx, sy, tx, ty);
                _transformedPath ??= new SKPath();
                source.Transform(in matrix, _transformedPath);
                _transformedBounds = bounds;
            }

            canvas.DrawPath(_transformedPath, paint);
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        // Explicit disposal is already synchronized by DirectDrawingBase.Dispose().
        if (disposing && !_resourcesDisposed)
        {
            _resourcesDisposed = true;
            _sourcePath?.Dispose();
            _sourcePath = null;
            _transformedPath?.Dispose();
            _transformedPath = null;
            _transformedBounds = null;
        }

        base.Dispose(disposing);
    }
}
