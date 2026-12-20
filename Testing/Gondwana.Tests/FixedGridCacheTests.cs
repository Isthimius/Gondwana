using System.Drawing;
using Gondwana.Drawing;
using Gondwana.Drawing.Direct;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Rendering;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using SkiaSharp;

namespace Gondwana.Tests;

/// <summary>Checks shared GPU batches against the ordinary per-tile renderer.</summary>
[Collection("Effects rendering")]
public sealed class FixedGridCacheTests : IDisposable
{
    private static readonly Rectangle Clip = new(0, 0, 256, 32);
    private readonly SKBitmap _bitmap = new(24, 8);
    private readonly Tilesheet _sheet;
    private readonly Scene _scene = new();
    private readonly SceneLayer _layer;
    private readonly RenderSurfaceHost<GpuBackbuffer> _host = new(new Adapter());
    private readonly GpuBackbuffer _reference = new(Clip.Width, Clip.Height);
    private readonly View _view;

    private GpuBackbuffer Target => (GpuBackbuffer)_host.Backbuffer;

    public FixedGridCacheTests()
    {
        using var canvas = new SKCanvas(_bitmap);
        using var paint = new SKPaint { Color = SKColors.Red };
        canvas.Clear(SKColors.Transparent);
        canvas.DrawRect(0, 0, 8, 8, paint);
        paint.Color = SKColors.Yellow.WithAlpha(128);
        canvas.DrawRect(8, 0, 5, 7, paint);
        paint.Color = SKColors.Blue;
        canvas.DrawRect(16, 0, 8, 8, paint);
        _sheet = new Tilesheet($"grid-{Guid.NewGuid():N}", _bitmap);
        _sheet.DefaultRegion.TileSize = new Size(8, 8);
        _layer = _scene.AddLayer(32, 4, 8, 8);

        foreach (SceneLayerTile tile in _layer)
            tile.CurrentFrame = _sheet.GetFrame(tile.GridCoordinatesAbs.X % 2, 0);

        _host.Bind(_scene, false);
        _view = _host.ViewManager.Views[0];
        _view.Camera.SnapTo(PointF.Empty);
    }

    [Fact]
    public void MixedGridReusesStripsAndRebuildsOnlyTheOneContainingAnEdit()
    {
        using var drawing = new DirectRectangle(Color.Lime, _host, _layer, new Rectangle(3, 3, 9, 9)) { ZOrder = 8 };
        drawing.SetFilled(true).SetStrokeWidth(0);

        foreach (SceneLayerTile cell in _layer)
            cell.ZOrder = 2;

        var sprite = SpriteManager.Instance.CreateSprite(_layer, _sheet.GetFrame(2, 0));

        try
        {
            sprite.Visible = true;
            sprite.ZOrder = _layer[0, 0]!.ZOrder;
            sprite.SetPosition(new(1, 1));
            var items = _layer.GetDrawablesInWorldRect(Clip);
            Assert.Equal(130, items.Count);
            Assert.Same(sprite, items[^2]);
            Assert.Same(drawing, items[^1]);
            Assert.Equal(items, _layer.GetDrawablesInWorldRectWithDiagnostics(Clip, out _));
            AssertPixels(8);
            sprite.SetPosition(new(3, 2));
            sprite.ZOrder = 10;
            Assert.Same(sprite, _layer.GetDrawablesInWorldRect(Clip)[^1]);
            AssertPixels(8);
            var tile = _layer[19, 2]!;
            tile.Visible = false;
            AssertPixels(9);
            tile.Visible = true;
            tile.CurrentFrame = _sheet.GetFrame(2, 0);
            AssertPixels(10);
            tile.CurrentFrame = default;
            AssertPixels(11);
            AssertPixels(11);
            sprite.ZOrder = 1;
            Assert.Same(sprite, _layer.GetDrawablesInWorldRect(Clip)[0]);
            AssertPixels(11);
        }
        finally
        {
            SpriteManager.Instance.RemoveImmediately(sprite);
        }
    }

    [Fact]
    public void UnsupportedGeometryOverlaysAndSamplingUseTheOriginalRenderer()
    {
        var tile = _layer[2, 1]!;
        tile.EnableFog = true;
        AssertPixels(0);
        tile.EnableFog = false;
        tile.ZOrder = 2;
        AssertPixels(0);
        tile.ZOrder = _layer[1, 1]!.ZOrder;
        _layer.ShowGridLines = true;
        AssertPixels(0);
        _layer.ShowGridLines = false;
        _layer.ShowCollisionBoxes = true;
        AssertPixels(0);
        _layer.ShowCollisionBoxes = false;
        tile.Transform = TileTransform.Rotate90;
        AssertPixels(0);
        tile.Transform = default;
        _view.Viewport.Zoom = 1.5f;
        AssertPixels(0);
        _view.Viewport.Zoom = 1;
        _view.Camera.SnapTo(new PointF(0.25f, 0));
        AssertPixels(0);
        _view.Camera.SnapTo(PointF.Empty);
        _layer.OriginPx = new Point(3, 2);
        AssertPixels(8);
    }

    [Fact]
    public void UnchangedLayersExceedingCombinedBudgetDoNotEvictEachOtherEveryFrame()
    {
        // Each grid needs 36 strips of 256 KiB. Only one fits in the 16 MiB cache.
        var first = _scene.AddLayer(32, 18, 64, 64);
        var second = _scene.AddLayer(32, 18, 64, 64);

        foreach (SceneLayerTile cell in first)
            cell.CurrentFrame = _sheet.GetFrame(0, 0);

        foreach (SceneLayerTile cell in second)
            cell.CurrentFrame = _sheet.GetFrame(2, 0);

        var bounds = new Rectangle(0, 0, 2048, 1152);
        var back = first.GetDrawablesInWorldRect(bounds);
        var front = second.GetDrawablesInWorldRect(bounds);
        var expected = Render(_reference, front.ToArray());

        for (int frame = 0; frame < 3; frame++)
        {
            Target.BeginGridFrame();
            Target.DrawDrawables(_view, back, Clip);
            Target.DrawDrawables(_view, front, Clip);
            Assert.Equal(expected, Pixels(Target));
            Assert.Equal(36, Target.GridChunkBuilds);
        }

        // Once the first grid is gone its entries can be evicted.
        Target.BeginGridFrame();
        Target.DrawDrawables(_view, front, Clip);
        Assert.Equal(72, Target.GridChunkBuilds);
        Target.BeginGridFrame();
        Target.DrawDrawables(_view, front, Clip);
        Assert.Equal(72, Target.GridChunkBuilds);
    }

    [Fact]
    public void OversizedWorkingSetFallsBackBeforeBuildingAnyStrips()
    {
        // Eight 4096 x 256 strips would need 32 MiB of cached pixels.
        var large = _scene.AddLayer(32, 4, 256, 256);

        foreach (SceneLayerTile cell in large)
            cell.CurrentFrame = _sheet.GetFrame(0, 0);

        var items = large.GetDrawablesInWorldRect(new Rectangle(0, 0, 8192, 1024));
        Assert.Equal(128, items.Count);
        Assert.Equal(Render(_reference, items.ToArray()), Render(Target, items));
        Assert.Equal(0, Target.GridChunkBuilds);
    }

    [Fact]
    public void RecordedFrameKeepsOriginalPixelsAfterChunkReplacementAndDisposal()
    {
        using var drawing = new DirectRectangle(Color.Lime, _host, _layer, new Rectangle(7, 1, 8, 8)) { ZOrder = 3 };
        drawing.SetFilled(true).SetStrokeWidth(0);
        var items = _layer.GetDrawablesInWorldRect(Clip);
        var expected = Render(_reference, items.ToArray());
        SKPicture picture;

        using (var recording = new RecordingBackbuffer())
        {
            recording.Start(Target);
            recording.DrawDrawables(_view, items, Clip);
            picture = recording.Complete();
            Assert.Equal(8, recording.GridChunkBuilds);
            _layer[4, 2]!.CurrentFrame = _sheet.GetFrame(2, 0);
            recording.Start(Target);
            recording.DrawDrawables(_view, items, Clip);
            using var changed = recording.Complete();
            Assert.Equal(9, recording.GridChunkBuilds);
        }

        using (picture)
        {
            Target.Canvas.Clear(SKColors.Black);
            Target.Canvas.DrawPicture(picture);
            Assert.Equal(expected, Pixels(Target));
        }
    }

    private void AssertPixels(int builds)
    {
        var items = _layer.GetDrawablesInWorldRect(Clip);
        // The query returns a List. Supply a different enumerable to force ordinary drawing.
        Assert.Equal(Render(_reference, items.ToArray()), Render(Target, items));
        Assert.Equal(builds, Target.GridChunkBuilds);
    }

    private SKColor[] Render(GpuBackbuffer buffer, IEnumerable<IDrawable> items)
    {
        buffer.Canvas.Clear(SKColors.Black);
        buffer.DrawDrawables(_view, items, Clip);
        return Pixels(buffer);
    }

    private static SKColor[] Pixels(GpuBackbuffer buffer)
    {
        using var image = buffer.Snapshot();
        using var bitmap = SKBitmap.FromImage(image);
        return bitmap.Pixels;
    }

    public void Dispose()
    {
        _reference.Dispose();
        Target.Dispose();
        _host.Dispose();
        _scene.Dispose();
        _sheet.Dispose();
        _bitmap.Dispose();
    }

    private sealed class Adapter() : RenderSurfaceAdapterBase(256, 32)
    {
        public override void Present(SKImage image, SKRectI source, SKRect destination)
        {
        }
    }
}
