using System.Drawing;
using System.Numerics;
using Gondwana.Drawing.Direct;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Scenes;
using Gondwana.Timers;
using SkiaSharp;

namespace Gondwana.Tests.Drawing.Direct;

[Collection("Global engine state")]
public sealed class ColorPulseCharacterizationTests
{
    private static long Second => HighResTimer.TicksPerSecond;

    [Theory]
    [InlineData(false, 0, 127)]
    [InlineData(false, 1, 255)]
    [InlineData(false, 2, 127)]
    [InlineData(false, 3, 0)]
    [InlineData(false, 4, 127)]
    [InlineData(true, 0, 0)]
    [InlineData(true, 1, 127)]
    [InlineData(true, 2, 255)]
    [InlineData(true, 3, 127)]
    [InlineData(true, 4, 0)]
    public void WaveformsMatchAcrossFillBorderAndText(bool triangle, int quarters, byte expected)
    {
        using var fixture = new Fixture();
        fixture.Rectangle.PulseFill(Color.Black, Color.White, 1f, triangle: triangle)
            .PulseBorder(Color.Black, Color.White, 1f, triangle: triangle);
        fixture.Text.PulseColor(Color.Black, Color.White, 1f, triangle: triangle);

        for (int quarter = 0; quarter <= quarters; quarter++)
            fixture.Update(Second + quarter * Second / 4);

        var color = new SKColor(expected, expected, expected);
        Assert.Equal(color, fixture.Text.ResolvedForeColor);
        var (fill, border) = fixture.RenderRectangle();
        Assert.Equal(color, fill);
        Assert.Equal(color, border);
    }

    [Theory]
    [InlineData(3, 95, 95)]
    [InlineData(4, 127, 0)]
    [InlineData(5, 159, 0)]
    [InlineData(12, 127, 0)]
    public void RectangleAccumulatesLargeDeltasWhileTextDiscardsThem(int quarters, byte rectangleValue, byte textValue)
    {
        using var fixture = new Fixture();
        fixture.Rectangle.PulseFill(Color.Black, Color.White, 4f, triangle: true);
        fixture.Text.PulseColor(Color.Black, Color.White, 4f, triangle: true);
        fixture.Update(Second);
        fixture.Update(Second + quarters * Second / 4);
        Assert.Equal(new SKColor(rectangleValue, rectangleValue, rectangleValue), fixture.RenderRectangle().Fill);
        Assert.Equal(new SKColor(textValue, textValue, textValue), fixture.Text.ResolvedForeColor);
    }

    [Fact]
    public void RepeatedAndBackwardTicksRetainEachCallersClockPolicy()
    {
        using var fixture = new Fixture();
        fixture.Rectangle.PulseFill(Color.Black, Color.White, 2f, triangle: true);
        fixture.Text.PulseColor(Color.Black, Color.White, 2f, triangle: true);
        fixture.Update(Second);
        fixture.Update(3 * Second / 2);
        fixture.ClearDirtyRegions();
        fixture.Update(3 * Second / 2);
        fixture.Update(5 * Second / 4);
        fixture.Update(3 * Second / 2);
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
        Assert.Equal(new SKColor(127, 127, 127), fixture.Text.ResolvedForeColor);
        Assert.Equal(new SKColor(127, 127, 127), fixture.RenderRectangle().Fill);
        fixture.Update(7 * Second / 4);
        Assert.Equal(SKColors.White, fixture.Text.ResolvedForeColor);
        Assert.Equal(new SKColor(191, 191, 191), fixture.RenderRectangle().Fill);
    }

    [Fact]
    public void StartingAndRestartingPulsesKeepTimeAccumulatedWhileDisabled()
    {
        using var fixture = new Fixture();
        fixture.Update(Second);
        fixture.Update(3 * Second / 2);
        fixture.Rectangle.PulseFill(Color.Black, Color.White, 2f, triangle: true);
        fixture.Text.PulseColor(Color.Black, Color.White, 2f, triangle: true);
        fixture.Update(7 * Second / 4);
        Assert.Equal(new SKColor(191, 191, 191), fixture.RenderRectangle().Fill);
        Assert.Equal(new SKColor(191, 191, 191), fixture.Text.ResolvedForeColor);
        fixture.Rectangle.StopPulses();
        fixture.Text.StopColorPulse();
        fixture.Update(9 * Second / 4);
        fixture.Rectangle.PulseFill(Color.Black, Color.White, 2f, triangle: true);
        fixture.Text.PulseColor(Color.Black, Color.White, 2f, triangle: true);
        fixture.Update(5 * Second / 2);
        Assert.Equal(new SKColor(127, 127, 127), fixture.RenderRectangle().Fill);
        Assert.Equal(new SKColor(127, 127, 127), fixture.Text.ResolvedForeColor);
    }

    [Fact]
    public void RectangleChannelsHaveIndependentSettingsAndShareElapsedTime()
    {
        using var fixture = new Fixture();
        fixture.Rectangle.PulseFill(Color.Black, Color.White, 4f, triangle: true);
        fixture.Update(Second);
        fixture.Update(3 * Second / 2);
        fixture.Rectangle.PulseBorder(Color.Black, Color.Red, 2f, triangle: true);
        fixture.Update(7 * Second / 4);
        var (fill, border) = fixture.RenderRectangle();
        Assert.Equal(new SKColor(95, 95, 95), fill);
        Assert.Equal(new SKColor(191, 0, 0), border);
        fixture.Rectangle.PulseFill(Color.Blue, Color.Blue, 1f);
        fixture.Update(2 * Second);
        (fill, border) = fixture.RenderRectangle();
        Assert.Equal(SKColors.Blue, fill);
        Assert.Equal(SKColors.Red, border);
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(0f)]
    [InlineData(0.00001f)]
    public void SmallPeriodsUseTheExistingMinimum(float period)
    {
        using var fixture = new Fixture();
        fixture.Rectangle.PulseFill(Color.Black, Color.White, period, triangle: true);
        fixture.Text.PulseColor(Color.Black, Color.White, period, triangle: true);
        Assert.Equal(0.0001f, fixture.Text.PulsePeriodSec);
        fixture.Update(Second);
        fixture.Update(Second + Second / 40000);
        Assert.Equal(new SKColor(127, 127, 127), fixture.Text.ResolvedForeColor);
        Assert.Equal(new SKColor(127, 127, 127), fixture.RenderRectangle().Fill);
    }

    [Fact]
    public void TextPulsePropertiesAndFluentApisRetainTheirPublicContract()
    {
        using var fixture = new Fixture();
        var text = fixture.Text;
        Assert.False(text.PulseTextEnabled);
        Assert.Equal(default, text.PulseFrom);
        Assert.Equal(default, text.PulseTo);
        Assert.Equal(1f, text.PulsePeriodSec);
        Assert.Equal(TextBlock.PulseWave.Sine, text.PulseWaveValue);
        Assert.Equal(typeof(TextBlock), typeof(TextBlock.PulseWave).DeclaringType);
        Assert.Equal(0, (int)TextBlock.PulseWave.Sine);
        Assert.Equal(1, (int)TextBlock.PulseWave.Triangle);
        Assert.Same(text, text.PulseColor(Color.Red, Color.White, 2f, triangle: true));
        Assert.True(text.PulseTextEnabled);
        Assert.Equal(SKColors.Red, text.PulseFrom);
        Assert.Equal(SKColors.White, text.PulseTo);
        Assert.Equal(2f, text.PulsePeriodSec);
        Assert.Equal(TextBlock.PulseWave.Triangle, text.PulseWaveValue);
        Assert.Same(text, text.StopColorPulse());
        Assert.False(text.PulseTextEnabled);
        Assert.Equal(SKColors.Red, text.PulseFrom);
        Assert.Equal(SKColors.White, text.PulseTo);
        Assert.Equal(2f, text.PulsePeriodSec);
        Assert.Equal(TextBlock.PulseWave.Triangle, text.PulseWaveValue);
        Assert.Same(fixture.Rectangle, fixture.Rectangle.PulseFill(Color.Black, Color.White, 1f));
        Assert.Same(fixture.Rectangle, fixture.Rectangle.PulseBorder(Color.Black, Color.White, 1f));
        Assert.Same(fixture.Rectangle, fixture.Rectangle.StopPulses());
    }

    [Fact]
    public void TextInterpolatesEveryChannelWithByteTruncation()
    {
        using var fixture = new Fixture();
        fixture.Text.PulseColor(Color.FromArgb(41, 11, 21, 31), Color.FromArgb(240, 210, 120, 70), 2f, triangle: true);
        fixture.Update(Second);
        fixture.Update(3 * Second / 2);
        Assert.Equal(new SKColor(110, 70, 50, 140), fixture.Text.ResolvedForeColor);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FillRendersInterpolatedAlphaWhileBorderRemainsOpaque(bool gpuBackbuffer)
    {
        using var fixture = new Fixture();
        var from = Color.FromArgb(40, 0, 0, 0);
        var to = Color.FromArgb(240, 0, 0, 0);
        fixture.Rectangle.PulseFill(from, to, 2f, triangle: true).PulseBorder(from, to, 2f, triangle: true);
        fixture.Update(Second);
        fixture.Update(3 * Second / 2);
        var (fill, border) = fixture.RenderRectangle(gpuBackbuffer);
        Assert.Equal(new SKColor(0, 0, 0, 140), fill);
        Assert.Equal(SKColors.Black, border);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StoppingRectangleKeepsCurrentFillAndRestoresBorderAccordingToExistingPaintRules(bool distinctBorder)
    {
        using var fixture = new Fixture(distinctBorder);
        fixture.Rectangle.PulseFill(Color.Red, Color.Red, 1f).PulseBorder(Color.White, Color.White, 1f);
        fixture.Update(Second);
        Assert.Equal((SKColors.Red, SKColors.White), fixture.RenderRectangle());
        fixture.ClearDirtyRegions();
        fixture.Rectangle.StopPulses();
        Assert.True(fixture.Layer.RefreshQueue.IsDirty);
        Assert.Equal((SKColors.Red, distinctBorder ? SKColors.Green : SKColors.Red), fixture.RenderRectangle());
        fixture.ClearDirtyRegions();
        fixture.Update(3 * Second / 2);
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
        Assert.Equal(SKColors.Red, fixture.RenderRectangle().Fill);
    }

    [Fact]
    public void DisablingPulsesRetainsRectangleFillButImmediatelyRestoresText()
    {
        using var fixture = new Fixture();
        fixture.Rectangle.PulseFill(Color.Red, Color.Red, 1f).PulseBorder(Color.White, Color.White, 1f);
        fixture.Text.PulseColor(Color.Red, Color.Red, 1f);
        fixture.Update(Second);
        fixture.ClearDirtyRegions();
        fixture.Rectangle.PulseFill(Color.Black, Color.White, 1f, enabled: false)
            .PulseBorder(Color.Black, Color.White, 1f, enabled: false);
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
        Assert.Equal((SKColors.Red, SKColors.Green), fixture.RenderRectangle());
        fixture.Text.PulseColor(Color.Black, Color.White, 1f, enabled: false);
        Assert.True(fixture.Layer.RefreshQueue.IsDirty);
        Assert.Equal(SKColors.Blue, fixture.Text.ResolvedForeColor);
        Assert.False(fixture.Text.PulseTextEnabled);
    }

    [Fact]
    public void TextStopRestoresTheLatestBaseColorWithoutDiscardingSettings()
    {
        using var fixture = new Fixture();
        fixture.Text.PulseColor(Color.Red, Color.White, 2f, triangle: true);
        fixture.Update(Second);
        fixture.Text.SetColors(SKColors.Green, SKColors.Transparent);
        Assert.Equal(SKColors.Green, fixture.Text.ResolvedForeColor);
        fixture.Update(3 * Second / 2);
        Assert.Equal(new SKColor(255, 127, 127), fixture.Text.ResolvedForeColor);
        fixture.Text.StopColorPulse();
        Assert.Equal(SKColors.Green, fixture.Text.ResolvedForeColor);
        Assert.Equal(SKColors.Red, fixture.Text.PulseFrom);
        Assert.Equal(SKColors.White, fixture.Text.PulseTo);
        fixture.Update(7 * Second / 4);
        Assert.Equal(SKColors.Green, fixture.Text.ResolvedForeColor);
    }

    [Fact]
    public void RectanglePaintRebuildKeepsBorderPulseAndBaseColorChangesTakeEffectUntilNextUpdate()
    {
        using var fixture = new Fixture();
        fixture.Rectangle.PulseFill(Color.Red, Color.Red, 1f).PulseBorder(Color.White, Color.White, 1f);
        fixture.Update(Second);
        fixture.Rectangle.SetStrokeWidth(6f).SetBorderColor(Color.Yellow);
        Assert.Equal((SKColors.Red, SKColors.White), fixture.RenderRectangle());
        fixture.Rectangle.SetColor(Color.Blue);
        Assert.Equal((SKColors.Blue, SKColors.Blue), fixture.RenderRectangle());
        fixture.Update(3 * Second / 2);
        Assert.Equal((SKColors.Red, SKColors.White), fixture.RenderRectangle());
        fixture.Rectangle.StopPulses();
        Assert.Equal((SKColors.Red, SKColors.Yellow), fixture.RenderRectangle());
    }

    [Fact]
    public void RefreshIsRequestedForChangedColorsButNotUnchangedPulseFrames()
    {
        using var fixture = new Fixture();
        fixture.Rectangle.PulseFill(Color.Red, Color.Red, 1f);
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
        fixture.Rectangle.Update(Second);
        Assert.True(fixture.Layer.RefreshQueue.IsDirty);
        fixture.ClearDirtyRegions();
        fixture.Rectangle.Update(3 * Second / 2);
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
        fixture.Rectangle.PulseBorder(Color.White, Color.White, 1f);
        fixture.Rectangle.Update(7 * Second / 4);
        Assert.True(fixture.Layer.RefreshQueue.IsDirty);
        fixture.ClearDirtyRegions();
        fixture.Rectangle.Update(2 * Second);
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
        fixture.Text.PulseColor(Color.Red, Color.Red, 1f);
        Assert.True(fixture.Layer.RefreshQueue.IsDirty);
        fixture.ClearDirtyRegions();
        fixture.Text.Update(Second);
        Assert.True(fixture.Layer.RefreshQueue.IsDirty);
        fixture.ClearDirtyRegions();
        fixture.Text.Update(3 * Second / 2);
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
    }

    [Fact]
    public void PulseColorsAndMovementAreAdvancedBeforeFadeCompletionCallbacks()
    {
        using var fixture = new Fixture();
        fixture.Rectangle.PulseFill(Color.Red, Color.Red, 1f);
        fixture.Text.PulseColor(Color.White, Color.White, 1f);
        fixture.Rectangle.Movement.SetVelocity(new Vector2(10f, 0f));
        fixture.Text.Movement.SetVelocity(new Vector2(10f, 0f));
        fixture.Rectangle.FadeTo(1f, 1f);
        fixture.Text.FadeTo(1f, 1f);
        int completions = 0;
        fixture.Rectangle.FadeToCompleted += (_, _) =>
        {
            completions++;
            Assert.Equal(SKColors.Red, fixture.RenderRectangle().Fill);
            Assert.Equal(14, fixture.Rectangle.WorldBounds.X);
            Assert.Equal(0, fixture.Rectangle.LastTick);
        };
        fixture.Text.FadeToCompleted += (_, _) =>
        {
            completions++;
            Assert.Equal(SKColors.White, fixture.Text.ResolvedForeColor);
            Assert.Equal(14, fixture.Text.WorldBounds.X);
            Assert.Equal(0, fixture.Text.LastTick);
        };
        fixture.Update(Second);
        Assert.Equal(2, completions);
        Assert.Equal(Second, fixture.Rectangle.LastTick);
        Assert.Equal(Second, fixture.Text.LastTick);
    }

    private sealed class Fixture : IDisposable
    {
        internal static readonly Rectangle Bounds = new(4, 4, 16, 16);
        private readonly TestRenderSurfaceHost _host = new();
        internal SceneLayer Layer { get; }
        internal RectangleProbe Rectangle { get; }
        internal TextProbe Text { get; }

        internal Fixture(bool distinctBorder = true)
        {
            Engine.Instance.EngineDispatcher.BindToCurrentThread();
            Engine.Instance.EngineDispatcher.Drain();
            Layer = _host.Scene.AddLayer(1, 1, 32, 32);
            Rectangle = new RectangleProbe(_host, Layer);
            Rectangle.SetFilled(true).SetStrokeWidth(4f).SetStrokeAlign(DirectRectangle.StrokeAlign.Inside);

            if (distinctBorder)
                Rectangle.SetBorderColor(Color.Green);

            Text = new TextProbe(_host, Layer);
            Text.SetColors(SKColors.Blue, SKColors.Transparent);
            ClearDirtyRegions();
        }

        internal void Update(long tick)
        {
            Rectangle.Update(tick);
            Text.Update(tick);
        }

        internal void ClearDirtyRegions() => Layer.RefreshQueue.ClearRefreshQueue();

        internal (SKColor Fill, SKColor Border) RenderRectangle(bool gpuBackbuffer = false)
        {
            using BackbufferBase buffer = gpuBackbuffer ? new GpuBackbuffer(24, 24) : new BitmapBackbuffer(24, 24);
            buffer.Canvas.Clear(SKColors.Transparent);
            Rectangle.Draw(buffer, Bounds);
            using var image = buffer.Snapshot();
            using var pixels = SKBitmap.FromImage(image);
            return (pixels.GetPixel(12, 12), pixels.GetPixel(5, 12));
        }

        public void Dispose()
        {
            Rectangle.Dispose();
            Text.Dispose();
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

        internal long LastTick => _lastTick;
    }

    private sealed class TextProbe : TextBlock
    {
        internal TextProbe(TestRenderSurfaceHost host, SceneLayer layer)
            : base(host, layer, null, Fixture.Bounds)
        {
            _lastTick = 0;
        }

        internal long LastTick => _lastTick;
    }
}
