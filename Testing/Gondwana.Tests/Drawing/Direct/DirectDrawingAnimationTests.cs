using System.Drawing;
using System.Numerics;
using Gondwana.Drawing.Direct;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using Gondwana.Timers;
using SkiaSharp;

namespace Gondwana.Tests.Drawing.Direct;

[Collection("Global engine state")]
public sealed class DirectDrawingAnimationTests
{
    private static long Second => HighResTimer.TicksPerSecond;

    [Fact]
    public void DefaultsAndFluentMethodsRetainTheDrawingInstance()
    {
        using var fixture = new Fixture();
        var drawing = fixture.Drawing;
        Assert.Equal(1f, drawing.Opacity);
        Assert.True(drawing.Visible);
        Assert.True(drawing.HideWhenFullyTransparent);
        Assert.Equal(typeof(DirectDrawingBase), typeof(DirectDrawingBase.RevealDirection).DeclaringType);
        Assert.Equal(new[] { 0, 1, 2, 3 }, Enum.GetValues<DirectDrawingBase.RevealDirection>().Select(value => (int)value));
        Assert.Same(drawing, drawing.SetOpacity(0.5f));
        Assert.Same(drawing, drawing.FadeTo(1f, 1f));
        Assert.Same(drawing, drawing.FadeIn(1f));
        Assert.Same(drawing, drawing.FadeOut(1f));
        Assert.Same(drawing, drawing.CancelFade());
        Assert.Same(drawing, drawing.SetReveal(0.5f));
        Assert.Same(drawing, drawing.SetRevealDirection(DirectDrawingBase.RevealDirection.LeftToRight));
        Assert.Same(drawing, drawing.RevealTo(1f, 1f));
        Assert.Same(drawing, drawing.CancelReveal());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OpacityClampsAndRestoresVisibilityWhenPositive(bool hide)
    {
        using var fixture = new Fixture();
        var drawing = fixture.Drawing;
        drawing.HideWhenFullyTransparent = hide;
        drawing.Opacity = -1f;
        Assert.Equal(0f, drawing.Opacity);
        Assert.Equal(!hide, drawing.Visible);
        drawing.Visible = false;
        drawing.Opacity = 2f;
        Assert.Equal(1f, drawing.Opacity);
        Assert.True(drawing.Visible);
        fixture.ClearDirtyRegions();
        drawing.Opacity = 0.99995f;
        Assert.Equal(1f, drawing.Opacity);
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FadeUsesElapsedTimeIgnoresOldTicksAndCompletesOnce(bool hide)
    {
        using var fixture = new Fixture();
        var drawing = fixture.Drawing;
        drawing.HideWhenFullyTransparent = hide;
        int completions = 0;
        drawing.FadeToCompleted += (_, _) => completions++;
        drawing.FadeOut(2f);
        drawing.Update(Second);
        Assert.Equal(0.5f, drawing.Opacity);
        fixture.ClearDirtyRegions();
        drawing.Update(Second);
        drawing.Update(Second / 2);
        Assert.Equal(0.5f, drawing.Opacity);
        Assert.Equal(Second, drawing.LastTick);
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
        drawing.Update(4 * Second);
        Assert.Equal(0f, drawing.Opacity);
        Assert.Equal(!hide, drawing.Visible);
        Assert.Equal(1, completions);
        fixture.ClearDirtyRegions();
        drawing.Update(5 * Second);
        Assert.Equal(1, completions);
        Assert.Equal(5 * Second, drawing.LastTick);
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(0f)]
    public void NonpositiveDurationsCompleteOnTheNextSufficientTick(float duration)
    {
        using var fixture = new Fixture();
        var drawing = fixture.Drawing;
        drawing.SetOpacity(0f).SetReveal(0f).FadeTo(2f, duration).RevealTo(2f, duration);
        Assert.True(drawing.Visible);
        Assert.Equal(0f, drawing.Opacity);
        AssertRevealWidth(drawing, 0);
        drawing.Update(Second);
        Assert.Equal(1f, drawing.Opacity);
        AssertRevealWidth(drawing, 16);
    }

    [Fact]
    public void CancelAndRestartFadeUseCurrentOpacityWithoutCompletingCancelledFade()
    {
        using var fixture = new Fixture();
        var drawing = fixture.Drawing;
        int completions = 0;
        drawing.FadeToCompleted += (_, _) => completions++;
        drawing.FadeOut(2f);
        drawing.Update(Second);
        fixture.ClearDirtyRegions();
        drawing.CancelFade();
        drawing.Update(2 * Second);
        Assert.Equal(0.5f, drawing.Opacity);
        Assert.Equal(0, completions);
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
        drawing.FadeTo(-1f, 2f);
        drawing.Update(3 * Second);
        Assert.Equal(0.25f, drawing.Opacity);
        drawing.FadeIn(2f);
        drawing.Update(4 * Second);
        Assert.Equal(0.625f, drawing.Opacity);
        drawing.Update(5 * Second);
        Assert.Equal(1f, drawing.Opacity);
        Assert.Equal(1, completions);
    }

    [Fact]
    public void CompletionCallbackRunsBeforeRevealAndTickCommitAndCanStartAnimations()
    {
        using var fixture = new Fixture();
        var drawing = fixture.Drawing;
        drawing.SetReveal(0f).FadeOut(1f);
        int completions = 0;
        drawing.FadeToCompleted += (sender, completed) =>
        {
            completions++;
            Assert.Same(drawing, sender);
            Assert.Same(drawing, completed);
            Assert.Equal(0f, drawing.Opacity);
            Assert.False(drawing.Visible);
            Assert.Equal(0, drawing.LastTick);
            Assert.True(fixture.Layer.RefreshQueue.IsDirty);
            drawing.FadeIn(2f).RevealTo(1f, 2f);
        };

        fixture.ClearDirtyRegions();
        drawing.Update(Second);
        Assert.Equal(1, completions);
        Assert.Equal(0f, drawing.Opacity);
        Assert.True(drawing.Visible);
        Assert.Equal(Second, drawing.LastTick);
        drawing.Update(2 * Second);
        Assert.Equal(0.5f, drawing.Opacity);
        AssertRevealWidth(drawing, 16);
        Assert.Equal(1, completions);
    }

    [Fact]
    public void ThrowingCompletionCallbackLeavesTickAndRevealUnadvanced()
    {
        using var fixture = new Fixture();
        var drawing = fixture.Drawing;
        drawing.SetReveal(0f).RevealTo(1f, 2f).FadeTo(0.5f, 1f);
        int completions = 0;
        drawing.FadeToCompleted += (_, _) =>
        {
            completions++;
            throw new InvalidOperationException("callback");
        };

        Assert.Throws<InvalidOperationException>(() => drawing.Update(Second));
        Assert.Equal(0, drawing.LastTick);
        Assert.Equal(0.5f, drawing.Opacity);
        AssertRevealWidth(drawing, 0);
        drawing.Update(Second);
        Assert.Equal(1, completions);
        Assert.Equal(Second, drawing.LastTick);
        AssertRevealWidth(drawing, 8);
    }

    [Fact]
    public void ReentrantUpdateInCompletionCallbackChangesTheRevealDelta()
    {
        using var fixture = new Fixture();
        var drawing = fixture.Drawing;
        var easingInputs = new List<float>();
        drawing.SetReveal(0f).RevealTo(1f, 4f, progress =>
        {
            easingInputs.Add(progress);
            return progress;
        }).FadeTo(0.5f, 1f);
        drawing.FadeToCompleted += (_, _) => drawing.Update(Second / 2);
        drawing.Update(Second);
        Assert.Equal(new[] { 0.125f, 0.25f }, easingInputs);
        Assert.Equal(Second, drawing.LastTick);
        AssertRevealWidth(drawing, 4);
    }

    [Fact]
    public void DisposingFromCompletionCallbackRetainsExistingUpdateOrder()
    {
        using var fixture = new Fixture();
        var drawing = fixture.Drawing;
        var events = new List<string>();
        drawing.Disposing += (_, _) => events.Add("dispose");
        drawing.FadeToCompleted += (_, _) =>
        {
            events.Add("fade");
            drawing.Dispose();
        };
        drawing.SetReveal(0f).RevealTo(1f, 1f, progress =>
        {
            events.Add("reveal");
            return progress;
        }).FadeTo(0.5f, 1f);
        drawing.Update(Second);
        Assert.Equal(new[] { "fade", "dispose", "reveal" }, events);
        Assert.Equal(Second, drawing.LastTick);
        Assert.DoesNotContain(drawing, DirectDrawingManager.Instance.GetDrawingsForLayer(fixture.Layer));
    }

    [Fact]
    public void RevealEasingInterpolatesBetweenCurrentValueAndTargetAndStopsAtCompletion()
    {
        using var fixture = new Fixture();
        var drawing = fixture.Drawing;
        var easingInputs = new List<float>();
        drawing.SetReveal(0.25f).RevealTo(0.75f, 2f, progress =>
        {
            easingInputs.Add(progress);
            return progress * progress;
        });
        drawing.Update(Second);
        AssertRevealWidth(drawing, 6);
        drawing.Update(4 * Second);
        AssertRevealWidth(drawing, 12);
        fixture.ClearDirtyRegions();
        drawing.Update(5 * Second);
        Assert.Equal(new[] { 0.5f, 1f }, easingInputs);
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
    }

    [Fact]
    public void SetRevealDoesNotCancelTweenButCancelRevealKeepsCurrentProgress()
    {
        using var fixture = new Fixture();
        var drawing = fixture.Drawing;
        drawing.SetReveal(0f).RevealTo(1f, 4f);
        drawing.Update(Second);
        drawing.SetReveal(1f);
        drawing.Update(2 * Second);
        AssertRevealWidth(drawing, 8);
        fixture.ClearDirtyRegions();
        drawing.CancelReveal();
        drawing.Update(3 * Second);
        AssertRevealWidth(drawing, 8);
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
        drawing.RevealTo(-1f, 2f);
        drawing.Update(4 * Second);
        AssertRevealWidth(drawing, 4);
        drawing.Update(5 * Second);
        AssertRevealWidth(drawing, 0);
    }

    [Theory]
    [InlineData(DirectDrawingMode.SceneLayer)]
    [InlineData(DirectDrawingMode.View)]
    public void AnimationChangesInvalidateTheAttachedRegions(DirectDrawingMode mode)
    {
        using var fixture = new Fixture(mode);
        var drawing = fixture.Drawing;
        drawing.Opacity = 0.5f;
        AssertDirtyRegions(fixture, mode);
        fixture.ClearDirtyRegions();
        drawing.FadeTo(1f, 2f);
        AssertDirtyRegions(fixture, mode);
        fixture.ClearDirtyRegions();
        drawing.SetReveal(0f);
        AssertDirtyRegions(fixture, mode);
        fixture.ClearDirtyRegions();
        drawing.SetRevealDirection(DirectDrawingBase.RevealDirection.RightToLeft);
        AssertDirtyRegions(fixture, mode);
        fixture.ClearDirtyRegions();
        drawing.RevealTo(1f, 2f);
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
        Assert.False(fixture.OtherLayer.RefreshQueue.IsDirty);
        drawing.Update(Second);
        AssertDirtyRegions(fixture, mode);
    }

    [Theory]
    [InlineData(DirectDrawingBase.RevealDirection.LeftToRight, false)]
    [InlineData(DirectDrawingBase.RevealDirection.RightToLeft, false)]
    [InlineData(DirectDrawingBase.RevealDirection.TopToBottom, false)]
    [InlineData(DirectDrawingBase.RevealDirection.BottomToTop, false)]
    [InlineData(DirectDrawingBase.RevealDirection.LeftToRight, true)]
    [InlineData(DirectDrawingBase.RevealDirection.RightToLeft, true)]
    [InlineData(DirectDrawingBase.RevealDirection.TopToBottom, true)]
    [InlineData(DirectDrawingBase.RevealDirection.BottomToTop, true)]
    public void RevealClipsInScreenSpaceAndRestoresCanvas(DirectDrawingBase.RevealDirection direction, bool transformed)
    {
        using var fixture = new Fixture();
        var drawing = fixture.Drawing;
        drawing.SetReveal(0.5f).SetRevealDirection(direction).SetOpacity(transformed ? 1f : 0.5f);
        using var buffer = new BitmapBackbuffer(32, 32);
        var canvas = buffer.Canvas;
        canvas.Clear(SKColors.Transparent);

        if (transformed)
            canvas.Translate(2f, 3f);

        var matrix = canvas.TotalMatrix;
        int saveCount = canvas.SaveCount;
        drawing.Draw(buffer, Fixture.Bounds);
        Assert.Equal(matrix, drawing.DrawMatrix);
        Assert.Equal(matrix, canvas.TotalMatrix);
        Assert.Equal(saveCount, canvas.SaveCount);

        using (var image = buffer.Snapshot())
        using (var pixels = SKBitmap.FromImage(image))
        {
            for (int y = 4; y < 20; y++)
            {
                for (int x = 4; x < 20; x++)
                {
                    bool revealed = direction switch
                    {
                        DirectDrawingBase.RevealDirection.LeftToRight => x < 12,
                        DirectDrawingBase.RevealDirection.RightToLeft => x >= 12,
                        DirectDrawingBase.RevealDirection.TopToBottom => y < 12,
                        _ => y >= 12
                    };
                    byte alpha = transformed ? (byte)255 : (byte)127;
                    Assert.Equal(revealed ? alpha : (byte)0, pixels.GetPixel(x, y).Alpha);
                }
            }
        }

        canvas.ResetMatrix();
        using var paint = new SKPaint { Color = SKColors.Red };
        canvas.DrawRect(0, 0, 2, 2, paint);
        using var restoredImage = buffer.Snapshot();
        using var restoredPixels = SKBitmap.FromImage(restoredImage);
        Assert.Equal(SKColors.Red, restoredPixels.GetPixel(0, 0));
    }

    [Fact]
    public void HiddenAndZeroRevealSkipDrawingAndFullRevealDoesNotClip()
    {
        using var fixture = new Fixture();
        var drawing = fixture.Drawing;
        using var buffer = new BitmapBackbuffer(32, 32);
        drawing.Visible = false;
        drawing.Draw(buffer, Fixture.Bounds);
        drawing.Visible = true;
        drawing.SetReveal(-1f);
        drawing.Draw(buffer, Fixture.Bounds);
        Assert.Equal(0, drawing.DrawCalls);
        drawing.SetReveal(2f);
        drawing.Draw(buffer, Fixture.Bounds);
        Assert.Equal(1, drawing.DrawCalls);
        using var image = buffer.Snapshot();
        using var pixels = SKBitmap.FromImage(image);
        Assert.Equal(SKColors.White, pixels.GetPixel(0, 0));
    }

    [Fact]
    public void MovementPrecedesAnimationAndSharesTheSamePreviousTick()
    {
        using var fixture = new Fixture();
        using var drawing = new MovableProbe(fixture.Host, fixture.View);
        drawing.Movement.SetVelocity(new Vector2(10f, 0f));
        drawing.FadeTo(0.5f, 1f);
        bool completed = false;
        drawing.FadeToCompleted += (_, _) =>
        {
            completed = true;
            Assert.Equal(14, drawing.ScreenBounds.X);
            Assert.Equal(0, drawing.LastTick);
        };

        drawing.Update(Second);
        Assert.True(completed);
        Assert.Equal(0.5f, drawing.Opacity);
        Assert.Equal(Second, drawing.LastTick);
        drawing.Update(Second);
        drawing.Update(Second / 2);
        Assert.Equal(14, drawing.ScreenBounds.X);
        drawing.Update(2 * Second);
        Assert.Equal(24, drawing.ScreenBounds.X);
    }

    private static void AssertRevealWidth(Probe drawing, int width)
    {
        using var buffer = new BitmapBackbuffer(32, 32);
        buffer.Canvas.Clear(SKColors.Transparent);
        drawing.Draw(buffer, Fixture.Bounds);
        using var image = buffer.Snapshot();
        using var pixels = SKBitmap.FromImage(image);

        for (int x = 4; x < 20; x++)
            Assert.Equal(x < 4 + width, pixels.GetPixel(x, 10).Alpha > 0);
    }

    private static void AssertDirtyRegions(Fixture fixture, DirectDrawingMode mode)
    {
        var regions = fixture.Layer.RefreshQueue.SnapshotWorldRects();
        Assert.NotEmpty(regions);

        if (mode == DirectDrawingMode.SceneLayer)
        {
            Assert.Equal(Fixture.Bounds, Assert.Single(regions));
            Assert.False(fixture.OtherLayer.RefreshQueue.IsDirty);
        }
        else
        {
            Assert.Equal(regions, fixture.OtherLayer.RefreshQueue.SnapshotWorldRects());
            Assert.Contains(regions, region => region.Contains(Fixture.Bounds));
        }
    }

    private sealed class Fixture : IDisposable
    {
        internal static readonly Rectangle Bounds = new(4, 4, 16, 16);
        internal TestRenderSurfaceHost Host { get; } = new();
        internal SceneLayer Layer { get; }
        internal SceneLayer OtherLayer { get; }
        internal View View { get; }
        internal Probe Drawing { get; }

        internal Fixture(DirectDrawingMode mode = DirectDrawingMode.SceneLayer)
        {
            Engine.Instance.EngineDispatcher.BindToCurrentThread();
            Engine.Instance.EngineDispatcher.Drain();
            Layer = Host.Scene.AddLayer(1, 1, 32, 32);
            OtherLayer = Host.Scene.AddLayer(1, 1, 32, 32);
            Host.ViewManager.AddView(new Rectangle(0, 0, 32, 32), zOrder: 0);
            View = Host.ViewManager.Views.Single();
            Drawing = new Probe(Host, mode, Layer, View);
            ClearDirtyRegions();
        }

        internal void ClearDirtyRegions()
        {
            Layer.RefreshQueue.ClearRefreshQueue();
            OtherLayer.RefreshQueue.ClearRefreshQueue();
        }

        public void Dispose()
        {
            Drawing.Dispose();
            Layer.Dispose();
            OtherLayer.Dispose();
            Host.Scene.Dispose();
            Host.Dispose();
        }
    }

    private sealed class Probe : DirectDrawingBase
    {
        internal Probe(TestRenderSurfaceHost host, DirectDrawingMode mode, SceneLayer layer, View view)
            : base(host, mode, layer, view, Fixture.Bounds, Fixture.Bounds)
        {
            _lastTick = 0;
        }

        internal long LastTick => _lastTick;
        internal int DrawCalls { get; private set; }
        internal SKMatrix DrawMatrix { get; private set; }

        protected override void OnDraw(BackbufferBase backbuffer, RectangleF destRectScreen)
        {
            DrawCalls++;
            DrawMatrix = backbuffer.Canvas.TotalMatrix;
            using var paint = new SKPaint { Color = SKColors.White };
            backbuffer.Canvas.DrawPaint(paint);
        }
    }

    private sealed class MovableProbe : DirectDrawingMovableBase
    {
        internal MovableProbe(TestRenderSurfaceHost host, View view)
            : base(host, DirectDrawingMode.View, null, view, Fixture.Bounds, null)
        {
            _lastTick = 0;
        }

        internal long LastTick => _lastTick;

        protected override void OnDraw(BackbufferBase backbuffer, RectangleF destRectScreen)
        {
        }
    }
}
