using System.Drawing;
using System.Runtime.InteropServices;
using Gondwana.Drawing.Direct;
using Gondwana.Tests.Drawing.Direct;
using Gondwana.Video;
using SkiaSharp;

namespace Gondwana.Tests.Video;

public sealed class VideoFramePresenterTests
{
    [Fact]
    public void DirectVideoForwardsVolumeAndMuteIndependently()
    {
        using var host = new TestRenderSurfaceHost();
        host.ViewManager.AddView(new Rectangle(0, 0, 8, 8), zOrder: 0);
        var player = new FakeVideoPlayer();
        using var drawing = new DirectVideo(
            player,
            new Uri("file:///clip.mp4"),
            host,
            host.ViewManager.Views.Single(),
            new Rectangle(0, 0, 8, 8));
        Assert.True(drawing.CanControlAudio);
        drawing.Volume = .4f;
        drawing.IsMuted = true;
        Assert.Equal(.4f, player.Volume);
        Assert.True(player.IsMuted);
        drawing.IsMuted = false;
        Assert.Equal(.4f, drawing.Volume);
    }

    [Fact]
    public void PresenterCopiesCallbackPixelsFitsAndClearsOnSourceChange()
    {
        using var presenter = new VideoFramePresenter();
        byte[] pixels = [0, 0, 255, 0, 255, 0, 0, 0];
        var pinned = GCHandle.Alloc(pixels, GCHandleType.Pinned);

        try
        {
            presenter.Publish(new(
                pinned.AddrOfPinnedObject(),
                2,
                1,
                8,
                0));
        }
        finally
        {
            pinned.Free();
        }

        Array.Clear(pixels);
        Assert.True(presenter.Update());
        Assert.False(presenter.Update());
        using var bitmap = new SKBitmap(20, 20);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Green);
        presenter.Draw(canvas, new RectangleF(0, 0, 20, 20), StretchMode.Uniform);
        Assert.Equal(SKColors.Green, bitmap.GetPixel(0, 0));
        Assert.Equal(SKColors.Red, bitmap.GetPixel(2, 10));
        Assert.Equal(SKColors.Blue, bitmap.GetPixel(17, 10));
        presenter.Reset();
        Assert.True(presenter.Update());
        canvas.Clear(SKColors.Green);
        presenter.Draw(canvas, new RectangleF(0, 0, 20, 20));
        Assert.Equal(SKColors.Green, bitmap.GetPixel(2, 10));
    }

    [Fact]
    public void PresenterRejectsOversizedFramesBeforeReadingTheirPointer()
    {
        using var presenter = new VideoFramePresenter(4);
        Assert.Throws<InvalidDataException>(() => presenter.Publish(new(
            new IntPtr(1),
            1000,
            1000,
            4000,
            0)));
    }

    [Theory]
    [InlineData(5000, 4000, 16_000_000)]
    [InlineData(1, 1000, 1000)]
    public void NativeFrameLimitIncludesPaddedStorage(int width, int height, int limit)
    {
        Assert.Throws<InvalidDataException>(() => new VideoDecodeBuffer(width, height, limit));
    }
}
