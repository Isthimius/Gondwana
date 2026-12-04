using System.Drawing;
using Gondwana.Drawing.Direct;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Scenes;
using Gondwana.Timers;
using SkiaSharp;

namespace Gondwana.Tests.Drawing.Direct;

[Collection("Global engine state")]
public sealed class DirectRectangleImageFillCharacterizationTests
{
    public static IEnumerable<object[]> FillCases()
    {
        foreach (var mode in Enum.GetValues<DirectRectangle.ImageFillMode>())
        {
            foreach (bool imageSource in new[] { false, true })
            {
                foreach (string path in new[] { "bitmap", "gpu", "recording" })
                    yield return [mode, imageSource, path];
            }
        }
    }

    [Theory]
    [MemberData(nameof(FillCases))]
    public void FillModesKeepTheirPlacementAndClipping(DirectRectangle.ImageFillMode mode, bool imageSource, string path)
    {
        using var fixture = new Fixture();
        using var bitmap = SolidBitmap(4, 2, SKColors.Red);
        using var image = SKImage.FromBitmap(bitmap);
        SetImage(fixture.Drawing, bitmap, image, imageSource, mode);
        using var pixels = fixture.Render(path);
        var painted = mode switch
        {
            DirectRectangle.ImageFillMode.Fit or DirectRectangle.ImageFillMode.PixelPerfect => new Rectangle(4, 5, 12, 6),
            DirectRectangle.ImageFillMode.Center => new Rectangle(8, 7, 4, 2),
            _ => Fixture.Bounds
        };

        for (int y = 0; y < pixels.Height; y++)
        {
            for (int x = 0; x < pixels.Width; x++)
                Assert.Equal(painted.Contains(x, y) ? SKColors.Red : default(SKColor), pixels.GetPixel(x, y));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FillCropsOverflowWhileStretchKeepsTheWholeSource(bool imageSource)
    {
        using var fixture = new Fixture();
        using var bitmap = SolidBitmap(8, 2, SKColors.Blue);
        bitmap.SetPixel(0, 0, SKColors.Red);
        bitmap.SetPixel(0, 1, SKColors.Red);
        bitmap.SetPixel(7, 0, SKColors.Red);
        bitmap.SetPixel(7, 1, SKColors.Red);
        using var image = SKImage.FromBitmap(bitmap);
        SetImage(fixture.Drawing, bitmap, image, imageSource, DirectRectangle.ImageFillMode.Fill);

        using (var pixels = fixture.Render())
        {
            Assert.Equal(SKColors.Blue, pixels.GetPixel(4, 8));
            Assert.Equal(SKColors.Blue, pixels.GetPixel(15, 8));
        }

        SetImage(fixture.Drawing, bitmap, image, imageSource, DirectRectangle.ImageFillMode.Stretch);
        using var stretched = fixture.Render();
        Assert.Equal(SKColors.Red, stretched.GetPixel(4, 8));
        Assert.Equal(SKColors.Red, stretched.GetPixel(15, 8));
    }

    [Theory]
    [InlineData(false, 4, 2, 5, 6, 8, 4)]
    [InlineData(true, 4, 2, 5, 6, 8, 4)]
    [InlineData(false, 20, 20, 4, 4, 10, 8)]
    [InlineData(true, 20, 20, 4, 4, 10, 8)]
    public void PixelPerfectUsesWholeScalesAndNeverShrinks(bool imageSource, int width, int height, int x, int y, int paintedWidth, int paintedHeight)
    {
        using var fixture = new Fixture();
        fixture.Drawing.WorldBounds = new Rectangle(4, 4, 10, 8);
        using var bitmap = SolidBitmap(width, height, SKColors.Red);
        using var image = SKImage.FromBitmap(bitmap);
        SetImage(fixture.Drawing, bitmap, image, imageSource, DirectRectangle.ImageFillMode.PixelPerfect);
        using var pixels = fixture.Render();
        var painted = new Rectangle(x, y, paintedWidth, paintedHeight);

        for (int row = 0; row < pixels.Height; row++)
        {
            for (int column = 0; column < pixels.Width; column++)
                Assert.Equal(painted.Contains(column, row) ? SKColors.Red : default(SKColor), pixels.GetPixel(column, row));
        }
    }

    [Theory]
    [InlineData(false, -6f, -2f)]
    [InlineData(true, -6f, -2f)]
    [InlineData(false, 6f, 2f)]
    [InlineData(true, 6f, 2f)]
    public void RepeatScalesTilesAndNormalizesOffsetsRelativeToBounds(bool imageSource, float offsetX, float offsetY)
    {
        using var fixture = new Fixture();
        using var bitmap = CheckerBitmap();
        using var image = SKImage.FromBitmap(bitmap);
        SetImage(fixture.Drawing, bitmap, image, imageSource, DirectRectangle.ImageFillMode.Repeat, 2f, new SKPoint(offsetX, offsetY));
        using var pixels = fixture.Render();
        Assert.Equal(SKColors.Yellow, pixels.GetPixel(4, 4));
        Assert.Equal(SKColors.Green, pixels.GetPixel(6, 4));
        Assert.Equal(SKColors.Blue, pixels.GetPixel(4, 6));
        Assert.Equal(SKColors.Red, pixels.GetPixel(6, 6));
        Assert.Equal(SKColors.Yellow, pixels.GetPixel(8, 8));
        Assert.Equal((byte)0, pixels.GetPixel(3, 4).Alpha);
        Assert.Equal((byte)0, pixels.GetPixel(16, 8).Alpha);
    }

    [Theory]
    [InlineData(DirectRectangle.ImageFillMode.Stretch)]
    [InlineData(DirectRectangle.ImageFillMode.Fit)]
    [InlineData(DirectRectangle.ImageFillMode.Fill)]
    [InlineData(DirectRectangle.ImageFillMode.Center)]
    [InlineData(DirectRectangle.ImageFillMode.PixelPerfect)]
    public void NonrepeatModesIgnoreScaleAndOffset(DirectRectangle.ImageFillMode mode)
    {
        using var fixture = new Fixture();
        using var bitmap = CheckerBitmap();
        fixture.Drawing.SetFillImage(bitmap, mode, filterQuality: SKFilterQuality.None);
        using var expected = fixture.Render();
        fixture.Drawing.SetFillImage(bitmap, mode, 3f, new SKPoint(17f, -8f), SKFilterQuality.None);
        using var actual = fixture.Render();
        Assert.Equal(expected.Pixels, actual.Pixels);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RoundedImageClipRestoresCanvasStateAndSupportsOpacity(bool imageSource)
    {
        using var fixture = new Fixture();
        using var bitmap = SolidBitmap(2, 2, SKColors.Red);
        using var image = SKImage.FromBitmap(bitmap);
        SetImage(fixture.Drawing, bitmap, image, imageSource, DirectRectangle.ImageFillMode.Stretch);
        fixture.Drawing.SetCornerRadius(4f).SetOpacity(0.5f);
        using var buffer = new BitmapBackbuffer(24, 20);
        var canvas = buffer.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.Translate(2f, 2f);
        var matrix = canvas.TotalMatrix;
        var clip = canvas.DeviceClipBounds;
        int saves = canvas.SaveCount;
        fixture.Drawing.Draw(buffer, Fixture.Bounds);
        Assert.Equal(matrix, canvas.TotalMatrix);
        Assert.Equal(clip, canvas.DeviceClipBounds);
        Assert.Equal(saves, canvas.SaveCount);
        using var imageAfterDraw = buffer.Snapshot();
        using var pixels = SKBitmap.FromImage(imageAfterDraw);
        Assert.Equal((byte)0, pixels.GetPixel(6, 6).Alpha);
        Assert.Equal(new SKColor(255, 0, 0, 127), pixels.GetPixel(12, 10));
        canvas.ResetMatrix();
        using var paint = new SKPaint { Color = SKColors.Blue };
        canvas.DrawRect(0, 0, 2, 2, paint);
        using var restoredImage = buffer.Snapshot();
        using var restoredPixels = SKBitmap.FromImage(restoredImage);
        Assert.Equal(SKColors.Blue, restoredPixels.GetPixel(0, 0));
    }

    [Theory]
    [InlineData(DirectRectangle.StrokeAlign.Inside, false)]
    [InlineData(DirectRectangle.StrokeAlign.Inside, true)]
    [InlineData(DirectRectangle.StrokeAlign.Center, false)]
    [InlineData(DirectRectangle.StrokeAlign.Center, true)]
    [InlineData(DirectRectangle.StrokeAlign.Outside, false)]
    [InlineData(DirectRectangle.StrokeAlign.Outside, true)]
    public void ImageFillKeepsBorderAlignmentAndDashes(DirectRectangle.StrokeAlign alignment, bool dashed)
    {
        using var fixture = new Fixture();
        using var bitmap = SolidBitmap(2, 2, SKColors.Red);
        fixture.Drawing.SetColor(Color.Red).SetFilled(true).SetBorderColor(Color.White).SetStrokeWidth(2f).SetStrokeAlign(alignment);

        if (dashed)
            fixture.Drawing.SetDashPattern(4f, 4f);

        // The first draw initializes the existing stroke join/cap state.
        using var warmup = fixture.Render();
        using var expected = fixture.Render();
        fixture.Drawing.SetFillImage(bitmap, filterQuality: SKFilterQuality.None);
        using var actual = fixture.Render();
        Assert.Equal(expected.Pixels, actual.Pixels);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ImagePaintKeepsBlendAndSamplingSettingsAcrossReplacement(bool imageSource)
    {
        using var fixture = new Fixture();
        using var bitmap = CheckerBitmap();
        using var image = SKImage.FromBitmap(bitmap);
        fixture.Drawing.SetBlendMode(SKBlendMode.Src);

        foreach (var quality in new[] { SKFilterQuality.None, SKFilterQuality.High })
        {
            if (imageSource)
                fixture.Drawing.SetFillImage(image, filterQuality: quality);
            else
                fixture.Drawing.SetFillImage(bitmap, filterQuality: quality);

            using var actual = fixture.Render(background: SKColors.Blue);
            using var expected = new SKBitmap(24, 20);
            using var canvas = new SKCanvas(expected);
            using var paint = new SKPaint { IsAntialias = true, BlendMode = SKBlendMode.Src, FilterQuality = quality };
            canvas.Clear(SKColors.Blue);
            var destination = new SKRect(4, 4, 16, 12);

            if (imageSource)
                canvas.DrawImage(image, destination, paint);
            else
                canvas.DrawBitmap(bitmap, destination, paint);

            Assert.Equal(expected.Pixels, actual.Pixels);
        }
    }

    [Fact]
    public void ImageFillRemainsIndependentOfFillColorAlphaAndPulse()
    {
        using var fixture = new Fixture();
        using var bitmap = SolidBitmap(2, 2, new SKColor(0, 255, 0, 128));
        fixture.Drawing.SetColor(Color.Blue).SetAlpha(20).SetBlendMode(SKBlendMode.Src)
            .SetFillImage(bitmap).PulseFill(Color.Red, Color.Red, 1f);
        fixture.Drawing.Update(HighResTimer.TicksPerSecond);
        using var pixels = fixture.Render(background: SKColors.Blue);
        Assert.Equal(new SKColor(0, 255, 0, 128), pixels.GetPixel(10, 8));
    }

    [Theory]
    [InlineData(false, 0f)]
    [InlineData(true, -1f)]
    [InlineData(false, float.NaN)]
    [InlineData(true, float.PositiveInfinity)]
    public void InvalidScalePreservesTheExistingPatternAndDoesNotInvalidate(bool imageSource, float scale)
    {
        using var fixture = new Fixture();
        using var bitmap = CheckerBitmap();
        using var image = SKImage.FromBitmap(bitmap);
        fixture.Drawing.SetFillPattern(bitmap);
        using var expected = fixture.Render();
        fixture.ClearDirtyRegions();
        var error = Assert.Throws<ArgumentOutOfRangeException>(() =>
            SetImage(fixture.Drawing, bitmap, image, imageSource, DirectRectangle.ImageFillMode.Repeat, scale));
        Assert.Equal("scale", error.ParamName);
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
        using var actual = fixture.Render();
        Assert.Equal(expected.Pixels, actual.Pixels);
    }

    [Fact]
    public void InvalidModeAndNullSourcesPreserveTheCurrentImage()
    {
        using var fixture = new Fixture();
        using var bitmap = CheckerBitmap();
        fixture.Drawing.SetFillImage(bitmap);
        using var expected = fixture.Render();
        fixture.ClearDirtyRegions();
        Assert.Equal("mode", Assert.Throws<ArgumentOutOfRangeException>(() => fixture.Drawing.SetFillImage(bitmap, (DirectRectangle.ImageFillMode)100)).ParamName);
        Assert.Equal("bitmap", Assert.Throws<ArgumentNullException>(() => fixture.Drawing.SetFillImage((SKBitmap)null!)).ParamName);
        Assert.Equal("image", Assert.Throws<ArgumentNullException>(() => fixture.Drawing.SetFillImage((SKImage)null!)).ParamName);
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
        using var actual = fixture.Render();
        Assert.Equal(expected.Pixels, actual.Pixels);
    }

    [Fact]
    public void EmptyBitmapSkipsTheFillButStillDrawsTheBorder()
    {
        using var fixture = new Fixture();
        using var bitmap = new SKBitmap();
        fixture.Drawing.SetFillImage(bitmap).SetBorderColor(Color.White).SetStrokeWidth(2f);
        using var pixels = fixture.Render();
        Assert.Equal((byte)0, pixels.GetPixel(10, 8).Alpha);
        Assert.Equal(SKColors.White, pixels.GetPixel(4, 8));
    }

    [Fact]
    public void SwitchingClearingAndDisposalKeepCallerOwnedSourcesAlive()
    {
        using var fixture = new Fixture();
        using var bitmap = SolidBitmap(2, 2, SKColors.Red);
        using var image = SKImage.FromBitmap(bitmap);
        Assert.Same(fixture.Drawing, fixture.Drawing.SetFillPattern(bitmap));
        Assert.Equal(SKColors.Red, CenterPixel(fixture));
        Assert.Same(fixture.Drawing, fixture.Drawing.SetFillImage(image));
        Assert.Equal(SKColors.Red, CenterPixel(fixture));
        Assert.Same(fixture.Drawing, fixture.Drawing.ClearFillPattern());
        Assert.Equal(SKColors.Red, CenterPixel(fixture));
        fixture.ClearDirtyRegions();
        Assert.Same(fixture.Drawing, fixture.Drawing.ClearFillImage());
        Assert.True(fixture.Layer.RefreshQueue.IsDirty);
        Assert.Equal(SKColors.Blue, CenterPixel(fixture));
        Assert.Same(fixture.Drawing, fixture.Drawing.SetFillImage(bitmap));
        fixture.Drawing.SetFillPattern(bitmap);
        fixture.Drawing.ClearFillImage();
        Assert.Equal(SKColors.Red, CenterPixel(fixture));
        fixture.Drawing.ClearFillPattern();
        Assert.Equal(SKColors.Blue, CenterPixel(fixture));
        fixture.Drawing.SetFillImage(image);
        fixture.Drawing.Dispose();
        fixture.Drawing.Dispose();
        Assert.NotEqual(IntPtr.Zero, bitmap.Handle);
        Assert.NotEqual(IntPtr.Zero, image.Handle);
        Assert.Equal(SKColors.Red, bitmap.GetPixel(0, 0));
        using var imagePixels = SKBitmap.FromImage(image);
        Assert.Equal(SKColors.Red, imagePixels.GetPixel(0, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecordedImageFillSurvivesDrawingAndSourceDisposal(bool imageSource)
    {
        using var fixture = new Fixture();
        using var bitmap = CheckerBitmap();
        using var image = SKImage.FromBitmap(bitmap);
        SetImage(fixture.Drawing, bitmap, image, imageSource, DirectRectangle.ImageFillMode.Repeat, 2f, new SKPoint(-2, 2));
        fixture.Drawing.SetCornerRadius(3f);
        using var expected = fixture.Render();
        using var buffer = new BitmapBackbuffer(24, 20);
        using var recording = new RecordingBackbuffer();
        recording.Start(buffer);
        fixture.Drawing.Draw(recording, Fixture.Bounds);
        using var picture = recording.Complete();
        fixture.Drawing.Dispose();
        image.Dispose();
        bitmap.Dispose();
        buffer.Canvas.Clear(SKColors.Transparent);
        buffer.Canvas.DrawPicture(picture);
        using var snapshot = buffer.Snapshot();
        using var actual = SKBitmap.FromImage(snapshot);
        Assert.Equal(expected.Pixels, actual.Pixels);
    }

    private static SKColor CenterPixel(Fixture fixture)
    {
        using var pixels = fixture.Render();
        return pixels.GetPixel(10, 8);
    }

    private static void SetImage(
        DirectRectangle drawing,
        SKBitmap bitmap,
        SKImage image,
        bool imageSource,
        DirectRectangle.ImageFillMode mode,
        float scale = 1f,
        SKPoint? offset = null)
    {
        if (imageSource)
            drawing.SetFillImage(image, mode, scale, offset, SKFilterQuality.None);
        else
            drawing.SetFillImage(bitmap, mode, scale, offset, SKFilterQuality.None);
    }

    private static SKBitmap SolidBitmap(int width, int height, SKColor color)
    {
        var bitmap = new SKBitmap(width, height);
        bitmap.Erase(color);
        return bitmap;
    }

    private static SKBitmap CheckerBitmap()
    {
        var bitmap = new SKBitmap(2, 2);
        bitmap.SetPixel(0, 0, SKColors.Red);
        bitmap.SetPixel(1, 0, SKColors.Blue);
        bitmap.SetPixel(0, 1, SKColors.Green);
        bitmap.SetPixel(1, 1, SKColors.Yellow);
        return bitmap;
    }

    private sealed class Fixture : IDisposable
    {
        internal static readonly Rectangle Bounds = new(4, 4, 12, 8);
        private readonly TestRenderSurfaceHost _host = new();
        internal SceneLayer Layer { get; }
        internal RectangleProbe Drawing { get; }

        internal Fixture()
        {
            Engine.Instance.EngineDispatcher.BindToCurrentThread();
            Engine.Instance.EngineDispatcher.Drain();
            Layer = _host.Scene.AddLayer(1, 1, 32, 32);
            Drawing = new RectangleProbe(_host, Layer);
            Drawing.SetStrokeWidth(0f);
            ClearDirtyRegions();
        }

        internal void ClearDirtyRegions() => Layer.RefreshQueue.ClearRefreshQueue();

        internal SKBitmap Render(string path = "bitmap", SKColor? background = null)
        {
            using BackbufferBase buffer = path == "gpu" ? new GpuBackbuffer(24, 20) : new BitmapBackbuffer(24, 20);
            buffer.Canvas.Clear(background ?? SKColors.Transparent);

            if (path == "recording")
            {
                using var recording = new RecordingBackbuffer();
                recording.Start(buffer);
                Drawing.Draw(recording, Drawing.WorldBounds);
                using var picture = recording.Complete();
                buffer.Canvas.DrawPicture(picture);
            }
            else
            {
                Drawing.Draw(buffer, Drawing.WorldBounds);
            }

            using var snapshot = buffer.Snapshot();
            return SKBitmap.FromImage(snapshot);
        }

        public void Dispose()
        {
            Drawing.Dispose();
            Layer.Dispose();
            _host.Scene.Dispose();
            _host.Dispose();
        }
    }

    private sealed class RectangleProbe : DirectRectangle
    {
        internal RectangleProbe(TestRenderSurfaceHost host, SceneLayer layer)
            : base(Color.Blue, host, layer, Fixture.Bounds)
        {
            _lastTick = 0;
        }
    }
}
