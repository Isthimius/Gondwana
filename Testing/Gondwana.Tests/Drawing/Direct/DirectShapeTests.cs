using System.Drawing;
using Gondwana.Drawing.Direct;
using Gondwana.Rendering;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using SkiaSharp;

namespace Gondwana.Tests.Drawing.Direct;

[Collection("Global engine state")]
public sealed class DirectShapeTests
{
    [Theory]
    [InlineData("line")]
    [InlineData("polyline")]
    [InlineData("polygon")]
    [InlineData("ellipse")]
    [InlineData("path")]
    public void Shapes_DrawAgainAfterClear_AndRespectVisibility(string shape)
    {
        using var host = new TestRenderSurfaceHost();
        var bounds = new Rectangle(0, 0, 40, 40);
        host.ViewManager.AddView(bounds, zOrder: 0);
        View view = host.ViewManager.Views.Single(v => v.Viewport.TargetRectPx == bounds);
        using var backbuffer = new BitmapBackbuffer(40, 40);
        using DirectDrawingMovableBase drawing = shape switch
        {
            "line" => new DirectLine(Color.Red, host, view, bounds).SetStrokeWidth(4),
            "polyline" => new DirectPolyline(Color.Red, host, view, bounds,
                [new(0, 0), new(1, 1)]).SetStrokeWidth(4),
            "polygon" => new DirectPolygon(Color.Red, host, view, bounds,
                [new(0, 0), new(1, 0), new(1, 1), new(0, 1)]).SetFillColor(Color.Red),
            "ellipse" => new DirectEllipse(Color.Red, host, view, bounds).SetFillColor(Color.Red),
            "path" => new DirectPath(Color.Red, host, view, bounds,
                "M 0 0 L 10 0 L 10 10 L 0 10 Z").SetFillColor(Color.Red),
            _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, "Unknown shape.")
        };

        for (int i = 0; i < 2; i++)
        {
            backbuffer.Canvas.Clear(SKColors.Transparent);
            drawing.Draw(backbuffer, bounds);
            using SKImage snapshot = backbuffer.Snapshot();
            using SKBitmap pixels = SKBitmap.FromImage(snapshot);
            Assert.Equal(SKColors.Red, pixels.GetPixel(20, 20));
        }

        drawing.Visible = false;
        backbuffer.Canvas.Clear(SKColors.Transparent);
        drawing.Draw(backbuffer, bounds);
        using SKImage hiddenSnapshot = backbuffer.Snapshot();
        using SKBitmap hiddenPixels = SKBitmap.FromImage(hiddenSnapshot);
        Assert.Equal((byte)0, hiddenPixels.GetPixel(20, 20).Alpha);
    }

    [Fact]
    public void Polygon_CopiesPoints_AndRejectsInvalidReplacement()
    {
        using var host = new TestRenderSurfaceHost();
        var bounds = new Rectangle(0, 0, 40, 40);
        host.ViewManager.AddView(bounds, zOrder: 0);
        View view = host.ViewManager.Views.Single(v => v.Viewport.TargetRectPx == bounds);
        PointF[] points = [new(0, 0), new(1, 0), new(1, 1), new(0, 1)];
        using var polygon = new DirectPolygon(Color.Red, host, view, bounds, points).SetFillColor(Color.Red);
        Array.Fill(points, PointF.Empty);
        Assert.Throws<ArgumentException>(() => polygon.SetPoints([new(0, 0), new(1, 1)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => polygon.SetStrokeWidth(float.NaN));

        using var backbuffer = new BitmapBackbuffer(40, 40);
        polygon.Draw(backbuffer, bounds);
        using SKImage snapshot = backbuffer.Snapshot();
        using SKBitmap pixels = SKBitmap.FromImage(snapshot);
        Assert.Equal(SKColors.Red, pixels.GetPixel(20, 20));
    }

    [Fact]
    public void BitmapRendering_RepaintsChangedShapeAndClearsOldBounds()
    {
        Engine.Instance.EngineDispatcher.BindToCurrentThread();
        Engine.Instance.EngineDispatcher.Drain();
        float originalScale = Engine.Instance.Configuration.RenderScale;
        Engine.Instance.Configuration.RenderScale = 1f;

        try
        {
            var adapter = new ViewportScalingTests.Adapter(64, 64);
            using var scene = new Scene();
            using var host = new RenderSurfaceHost<BitmapBackbuffer>(adapter);
            using var buffer = host.Backbuffer;
            host.Bind(scene, false);
            buffer.ClearColor = SKColors.Black;
            View view = Assert.Single(host.ViewManager.Views);
            using var ellipse = new DirectEllipse(Color.Red, host, view, new Rectangle(4, 4, 20, 20))
                .SetFillColor(Color.Red)
                .SetStrokeWidth(0);
            host.RenderToBackbuffer(1);

            using (SKImage snapshot = buffer.Snapshot())
            using (SKBitmap pixels = SKBitmap.FromImage(snapshot))
            {
                Assert.Equal(SKColors.Red, pixels.GetPixel(14, 14));
            }

            ellipse.SetFillColor(Color.Blue);
            host.RenderToBackbuffer(2);

            using (SKImage snapshot = buffer.Snapshot())
            using (SKBitmap pixels = SKBitmap.FromImage(snapshot))
            {
                Assert.Equal(SKColors.Blue, pixels.GetPixel(14, 14));
            }

            ellipse.ScreenBounds = new Rectangle(32, 32, 20, 20);
            host.RenderToBackbuffer(3);

            using (SKImage snapshot = buffer.Snapshot())
            using (SKBitmap pixels = SKBitmap.FromImage(snapshot))
            {
                Assert.Equal(SKColors.Black, pixels.GetPixel(14, 14));
                Assert.Equal(SKColors.Blue, pixels.GetPixel(42, 42));
            }
        }
        finally
        {
            Engine.Instance.Configuration.RenderScale = originalScale;
        }
    }

    [Fact]
    public void Path_RedrawsAndUpdatesAfterReplacementOrBoundsChange()
    {
        using var host = new TestRenderSurfaceHost();
        var bounds = new Rectangle(0, 0, 40, 40);
        host.ViewManager.AddView(bounds, zOrder: 0);
        View view = host.ViewManager.Views.Single(v => v.Viewport.TargetRectPx == bounds);
        using var backbuffer = new BitmapBackbuffer(40, 40);
        using var path = new DirectPath(Color.Red, host, view, bounds,
            "M 0 0 L 10 0 L 10 10 L 0 10 Z").SetFillColor(Color.Blue).SetStrokeWidth(2);

        Assert.Equal(SKColors.Blue, DrawPathPixel(path, backbuffer, bounds, 5, 20));
        Assert.Equal(SKColors.Blue, DrawPathPixel(path, backbuffer, bounds, 5, 20));

        path.SetFillColor(Color.Green);
        Assert.Equal(SKColors.Green, DrawPathPixel(path, backbuffer, bounds, 5, 20));

        path.SetStrokeWidth(16);
        Assert.Equal(SKColors.Red, DrawPathPixel(path, backbuffer, bounds, 5, 20));
        Assert.Equal(SKColors.Green, DrawPathPixel(path, backbuffer, bounds, 20, 20));

        path.SetStrokeWidth(0);
        Assert.Equal(SKColors.Green, DrawPathPixel(path, backbuffer, bounds, 32, 32));

        path.SetPathData("M 0 0 L 10 0 L 0 10 Z");
        Assert.Equal(SKColors.Green, DrawPathPixel(path, backbuffer, bounds, 5, 5));
        Assert.Equal(SKColors.Black, DrawPathPixel(path, backbuffer, bounds, 32, 32));

        Assert.Throws<ArgumentException>(() => path.SetPathData(""));
        Assert.Equal(SKColors.Green, DrawPathPixel(path, backbuffer, bounds, 5, 5));

        var moved = new Rectangle(10, 10, 20, 20);
        path.ScreenBounds = moved;
        Assert.Equal(SKColors.Green, DrawPathPixel(path, backbuffer, moved, 13, 13));
        Assert.Equal(SKColors.Black, DrawPathPixel(path, backbuffer, moved, 5, 5));
    }

    [Fact]
    public void Path_DisposeIsIdempotentAndPreventsReplacingOwnedGeometry()
    {
        using var host = new TestRenderSurfaceHost();
        var bounds = new Rectangle(0, 0, 40, 40);
        host.ViewManager.AddView(bounds, zOrder: 0);
        View view = host.ViewManager.Views.Single(v => v.Viewport.TargetRectPx == bounds);
        using var backbuffer = new BitmapBackbuffer(40, 40);
        using var path = new DirectPath(Color.Red, host, view, bounds, "M 0 0 L 10 10").SetStrokeWidth(4);
        Assert.Equal(SKColors.Red, DrawPathPixel(path, backbuffer, bounds, 20, 20));

        path.Dispose();
        path.Dispose();
        Assert.Throws<ObjectDisposedException>(() => path.SetPathData("M 0 0 L 10 10"));
    }

    private static SKColor DrawPathPixel(DirectPath path, BitmapBackbuffer backbuffer, Rectangle bounds, int x, int y)
    {
        backbuffer.Canvas.Clear(SKColors.Black);
        path.Draw(backbuffer, bounds);
        using SKImage snapshot = backbuffer.Snapshot();
        using SKBitmap pixels = SKBitmap.FromImage(snapshot);
        return pixels.GetPixel(x, y);
    }
}
