using System.Collections;
using System.Drawing;
using System.Reflection;
using Gondwana.Drawing.Direct;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using Gondwana.Timers;
using SkiaSharp;

namespace Gondwana.Tests.Drawing.Direct;

[Collection("Global engine state")]
public sealed class DarknessOverlayCharacterizationTests
{
    [Fact]
    public void CollectionsRetainConcreteNestedTypesAndLiveReadOnlyIdentity()
    {
        using var fixture = new Fixture();
        IReadOnlyList<DirectDarknessOverlay.RevealSource> viewSources = fixture.ViewOverlay.RevealSources;
        IReadOnlyList<DirectSceneLayerDarknessOverlay.RevealSource> worldSources = fixture.WorldOverlay.RevealSources;
        DirectDarknessOverlay.RevealSource viewSource = fixture.ViewOverlay.AddRevealSource(PointF.Empty, 8f, "manual");
        DirectSceneLayerDarknessOverlay.RevealSource worldSource = fixture.WorldOverlay.AddRevealSource(PointF.Empty, 8f, "manual");
        Assert.Same(viewSources, fixture.ViewOverlay.RevealSources);
        Assert.Same(worldSources, fixture.WorldOverlay.RevealSources);
        Assert.Same(viewSource, Assert.Single(viewSources));
        Assert.Same(worldSource, Assert.Single(worldSources));
        Assert.Equal(typeof(DirectDarknessOverlay), viewSource.GetType().DeclaringType);
        Assert.Equal(typeof(DirectSceneLayerDarknessOverlay), worldSource.GetType().DeclaringType);
        Assert.True(viewSource.GetType().IsSealed);
        Assert.True(worldSource.GetType().IsSealed);
        Assert.Throws<NotSupportedException>(() => ((IList)viewSources).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList)worldSources).Clear());
        Assert.True(fixture.ViewOverlay.RemoveRevealSource(viewSource));
        Assert.True(fixture.WorldOverlay.RemoveRevealSource(worldSource));
        Assert.Empty(viewSources);
        Assert.Empty(worldSources);
        Assert.False(fixture.ViewOverlay.RemoveRevealSource(viewSource));
        Assert.False(fixture.WorldOverlay.RemoveRevealSource(worldSource));
        Assert.False(fixture.ViewOverlay.RemoveRevealSource(null!));
        Assert.False(fixture.WorldOverlay.RemoveRevealSource(null!));
    }

    [Fact]
    public void FluentConfigurationKeepsConcreteReturnTypesAndClampsGradientStops()
    {
        using var fixture = new Fixture();
        DirectDarknessOverlay view = fixture.ViewOverlay.SetDarknessColor(Color.Blue)
            .SetDarknessOpacity(220).SetInnerClearRadiusRatio(0.8f)
            .SetMidpointRadiusRatio(0.2f).SetMidpointStrength(2f);
        DirectSceneLayerDarknessOverlay world = fixture.WorldOverlay.SetDarknessColor(Color.Blue)
            .SetDarknessOpacity(220).SetInnerClearRadiusRatio(0.8f)
            .SetMidpointRadiusRatio(0.2f).SetMidpointStrength(2f)
            .SetDarknessWorldBounds(new Rectangle(20, 24, 48, 40));
        Assert.Same(fixture.ViewOverlay, view);
        Assert.Same(fixture.WorldOverlay, world);
        Assert.Equal(0.8f, view.MidpointRadiusRatio);
        Assert.Equal(0.8f, world.MidpointRadiusRatio);
        Assert.Equal(1f, view.MidpointStrength);
        Assert.Equal(1f, world.MidpointStrength);
        Assert.Equal(20_000, view.ZOrder);
        Assert.Equal(20_000, world.ZOrder);
    }

    [Fact]
    public void TrackingIsIdempotentAndKeepsTheFirstOptionsAndNickname()
    {
        using var fixture = new Fixture();
        using var lights = new DirectLightLayer(fixture.Host, fixture.Layer);
        var light = lights.AddTorchLight(new PointF(44f, 44f), 8f, nickname: "torch");
        var viewSource = fixture.ViewOverlay.TrackLight(light, 2f, 0.5f, nickname: "first");
        var worldSource = fixture.WorldOverlay.TrackLight(light, 2f, 0.5f, nickname: "first");
        Assert.Same(viewSource, fixture.ViewOverlay.TrackLight(light, 3f, 1f, false, "second"));
        Assert.Same(worldSource, fixture.WorldOverlay.TrackLight(light, 3f, 1f, false, "second"));
        light.Intensity = 0.5f;
        light.SetRadius(10f);
        light.MoveTo(new PointF(48f, 50f));
        Assert.Equal("first", viewSource.Nickname);
        Assert.Equal("first", worldSource.Nickname);
        Assert.Equal(20f, viewSource.RadiusWorldPx);
        Assert.Equal(20f, worldSource.RadiusWorldPx);
        Assert.Equal(0.25f, viewSource.Intensity);
        Assert.Equal(0.25f, worldSource.Intensity);
        Assert.Equal(light.CenterWorldPx, viewSource.CenterWorldPx);
        Assert.Equal(light.CenterWorldPx, worldSource.CenterWorldPx);
        Assert.True(fixture.ViewOverlay.UntrackLight(light));
        Assert.True(fixture.WorldOverlay.UntrackLight(light));
        light.MoveTo(PointF.Empty);
        Assert.Equal(new PointF(48f, 50f), viewSource.CenterWorldPx);
        Assert.Equal(new PointF(48f, 50f), worldSource.CenterWorldPx);
        Assert.False(fixture.ViewOverlay.UntrackLight(light));
        Assert.False(fixture.WorldOverlay.UntrackLight(light));
        Assert.Equal("torch", fixture.ViewOverlay.TrackLight(light).Nickname);
        Assert.Equal("torch", fixture.WorldOverlay.TrackLight(light).Nickname);
    }

    [Theory]
    [InlineData(-2f, -1f, 0f, 0f)]
    [InlineData(2f, 2f, 16f, 1f)]
    [InlineData(1f, 0.4f, 8f, 0.4f)]
    public void ConstantIntensityAndTrackingScalesAreClamped(float radiusScale, float intensityScale,
        float expectedRadius, float expectedIntensity)
    {
        using var fixture = new Fixture();
        using var lights = new DirectLightLayer(fixture.Host, fixture.Layer);
        var light = lights.AddTorchLight(PointF.Empty, 8f);
        var viewSource = fixture.ViewOverlay.TrackLight(light, radiusScale, intensityScale, false);
        var worldSource = fixture.WorldOverlay.TrackLight(light, radiusScale, intensityScale, false);
        light.Intensity = 0f;
        Assert.Equal(expectedRadius, viewSource.RadiusWorldPx);
        Assert.Equal(expectedRadius, worldSource.RadiusWorldPx);
        Assert.Equal(expectedIntensity, viewSource.Intensity);
        Assert.Equal(expectedIntensity, worldSource.Intensity);
    }

    [Fact]
    public void TrackingAnOwnerIncludesExistingAndFutureLightsAndPreservesInsertionOrder()
    {
        using var fixture = new Fixture();
        using var lights = new DirectLightLayer(fixture.Host, fixture.Layer);
        var first = lights.AddTorchLight(PointF.Empty, 8f, nickname: "first");
        fixture.ViewOverlay.AddRevealSource(PointF.Empty, 1f, "manual");
        fixture.WorldOverlay.AddRevealSource(PointF.Empty, 1f, "manual");
        fixture.ViewOverlay.TrackLightLayer(lights, 2f, 0.5f, false);
        fixture.WorldOverlay.TrackLightLayer(lights, 2f, 0.5f, false);
        fixture.ViewOverlay.TrackLightLayer(lights, 9f, 1f);
        fixture.WorldOverlay.TrackLightLayer(lights, 9f, 1f);
        var second = lights.AddTorchLight(PointF.Empty, 10f, nickname: "second");
        Assert.Equal(new[] { "manual", "first", "second" }, fixture.ViewOverlay.RevealSources.Select(s => s.Nickname));
        Assert.Equal(new[] { "manual", "first", "second" }, fixture.WorldOverlay.RevealSources.Select(s => s.Nickname));
        Assert.Equal(20f, fixture.ViewOverlay.RevealSources[2].RadiusWorldPx);
        Assert.Equal(20f, fixture.WorldOverlay.RevealSources[2].RadiusWorldPx);
        Assert.Equal(0.5f, fixture.ViewOverlay.RevealSources[2].Intensity);
        Assert.Equal(0.5f, fixture.WorldOverlay.RevealSources[2].Intensity);
        first.Dispose();
        lights.Remove(second);
        Assert.Equal("manual", Assert.Single(fixture.ViewOverlay.RevealSources).Nickname);
        Assert.Equal("manual", Assert.Single(fixture.WorldOverlay.RevealSources).Nickname);
    }

    [Fact]
    public void RemovingATrackedSourceUnsubscribesWithoutDisposingItsLight()
    {
        using var fixture = new Fixture();
        using var lights = new DirectLightLayer(fixture.Host, fixture.Layer);
        var light = lights.AddTorchLight(PointF.Empty, 8f);
        int disposed = 0;
        light.Disposing += (_, _) => disposed++;
        var viewSource = fixture.ViewOverlay.TrackLight(light);
        var worldSource = fixture.WorldOverlay.TrackLight(light);
        fixture.ViewOverlay.RemoveRevealSource(viewSource);
        fixture.WorldOverlay.RemoveRevealSource(worldSource);
        light.MoveTo(new PointF(30f, 40f));
        Assert.Equal(PointF.Empty, viewSource.CenterWorldPx);
        Assert.Equal(PointF.Empty, worldSource.CenterWorldPx);
        Assert.Equal(0, disposed);
        Assert.Single(lights.Lights);
    }

    [Fact]
    public void ClearAndDisposeReleaseTrackingBeforeDisposingCallbacksWithoutOwningLights()
    {
        using var fixture = new Fixture();
        using var lights = new DirectLightLayer(fixture.Host, fixture.Layer);
        var light = lights.AddTorchLight(PointF.Empty, 8f);
        int lightDisposals = 0;
        light.Disposing += (_, _) => lightDisposals++;
        int changedHandlers = HandlerCount(light, "Changed", typeof(DirectRadialLight));
        int disposingHandlers = HandlerCount(light, "Disposing", typeof(DirectDrawingBase));
        fixture.ViewOverlay.TrackLightLayer(lights);
        fixture.WorldOverlay.TrackLightLayer(lights);
        Assert.Equal(changedHandlers + 2, HandlerCount(light, "Changed", typeof(DirectRadialLight)));
        Assert.Equal(disposingHandlers + 2, HandlerCount(light, "Disposing", typeof(DirectDrawingBase)));
        var viewSource = fixture.ViewOverlay.RevealSources[0];
        var worldSource = fixture.WorldOverlay.RevealSources[0];
        fixture.ViewOverlay.ClearRevealSources();
        fixture.WorldOverlay.ClearRevealSources();
        Assert.Equal(changedHandlers, HandlerCount(light, "Changed", typeof(DirectRadialLight)));
        Assert.Equal(disposingHandlers, HandlerCount(light, "Disposing", typeof(DirectDrawingBase)));
        Assert.Equal(0, HandlerCount(lights, "LightAdded", typeof(DirectLightLayer)));
        Assert.Equal(0, HandlerCount(lights, "LightRemoving", typeof(DirectLightLayer)));
        light.MoveTo(new PointF(10f, 10f));
        lights.AddTorchLight(PointF.Empty, 8f);
        Assert.Empty(fixture.ViewOverlay.RevealSources);
        Assert.Empty(fixture.WorldOverlay.RevealSources);
        Assert.Equal(PointF.Empty, viewSource.CenterWorldPx);
        Assert.Equal(PointF.Empty, worldSource.CenterWorldPx);
        fixture.ViewOverlay.TrackLightLayer(lights);
        fixture.WorldOverlay.TrackLightLayer(lights);
        fixture.ViewOverlay.Disposing += (_, _) => Assert.Empty(fixture.ViewOverlay.RevealSources);
        fixture.WorldOverlay.Disposing += (_, _) => Assert.Empty(fixture.WorldOverlay.RevealSources);
        fixture.ViewOverlay.Dispose();
        fixture.WorldOverlay.Dispose();
        fixture.ViewOverlay.Dispose();
        fixture.WorldOverlay.Dispose();
        light.MoveTo(new PointF(20f, 20f));
        Assert.Equal(changedHandlers, HandlerCount(light, "Changed", typeof(DirectRadialLight)));
        Assert.Equal(disposingHandlers, HandlerCount(light, "Disposing", typeof(DirectDrawingBase)));
        Assert.Equal(0, HandlerCount(lights, "LightAdded", typeof(DirectLightLayer)));
        Assert.Equal(0, HandlerCount(lights, "LightRemoving", typeof(DirectLightLayer)));
        lights.AddTorchLight(PointF.Empty, 8f);
        Assert.Empty(fixture.ViewOverlay.RevealSources);
        Assert.Empty(fixture.WorldOverlay.RevealSources);
        Assert.Equal(0, lightDisposals);
        Assert.Equal(3, lights.Lights.Count);
    }

    [Fact]
    public void ClearingTrackingDuringALightCallbackIsSafe()
    {
        using var fixture = new Fixture();
        using var lights = new DirectLightLayer(fixture.Host, fixture.Layer);
        var light = lights.AddTorchLight(PointF.Empty, 8f);
        light.Changed += _ =>
        {
            fixture.ViewOverlay.ClearRevealSources();
            fixture.WorldOverlay.ClearRevealSources();
        };
        fixture.ViewOverlay.TrackLight(light);
        fixture.WorldOverlay.TrackLight(light);
        light.MoveTo(new PointF(20f, 20f));
        Assert.Empty(fixture.ViewOverlay.RevealSources);
        Assert.Empty(fixture.WorldOverlay.RevealSources);
    }

    [Fact]
    public void AttachmentSpecificValidationAndNullParameterNamesArePreserved()
    {
        using var fixture = new Fixture();
        using var lights = new DirectLightLayer(fixture.Host, fixture.OtherLayer);
        var light = lights.AddTorchLight(PointF.Empty, 8f);
        Assert.Equal("light", Assert.Throws<ArgumentNullException>(() => fixture.ViewOverlay.TrackLight(null!)).ParamName);
        Assert.Equal("light", Assert.Throws<ArgumentNullException>(() => fixture.WorldOverlay.TrackLight(null!)).ParamName);
        Assert.Equal("lightLayer", Assert.Throws<ArgumentNullException>(() => fixture.ViewOverlay.TrackLightLayer(null!)).ParamName);
        Assert.Equal("lightLayer", Assert.Throws<ArgumentNullException>(() => fixture.WorldOverlay.TrackLightLayer(null!)).ParamName);
        Assert.Equal("light", Assert.Throws<ArgumentException>(() => fixture.WorldOverlay.TrackLight(light)).ParamName);
        Assert.Equal("lightLayer", Assert.Throws<ArgumentException>(() => fixture.WorldOverlay.TrackLightLayer(lights)).ParamName);
        fixture.ViewOverlay.TrackLightLayer(lights);
        Assert.Same(fixture.ViewOverlay.RevealSources[0], fixture.ViewOverlay.TrackLight(light));
        Assert.Empty(fixture.WorldOverlay.RevealSources);
    }

    [Fact]
    public void SourceChangesInvalidateOnlyTheAttachmentOwnedRegions()
    {
        using var fixture = new Fixture();
        var viewSource = fixture.ViewOverlay.AddRevealSource(PointF.Empty, -2f);
        var worldSource = fixture.WorldOverlay.AddRevealSource(PointF.Empty, -2f);
        Assert.Equal(0f, viewSource.RadiusWorldPx);
        Assert.Equal(0f, worldSource.RadiusWorldPx);
        fixture.ClearDirty();
        worldSource.RadiusWorldPx = 10f;
        Assert.True(fixture.Layer.RefreshQueue.IsDirty);
        Assert.False(fixture.OtherLayer.RefreshQueue.IsDirty);
        fixture.ClearDirty();
        viewSource.RadiusWorldPx = 10f;
        Assert.True(fixture.Layer.RefreshQueue.IsDirty);
        Assert.True(fixture.OtherLayer.RefreshQueue.IsDirty);
        fixture.ClearDirty();
        viewSource.SetRadius(10f);
        worldSource.SetRadius(10f);
        viewSource.Intensity = 2f;
        worldSource.Intensity = 2f;
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
        Assert.False(fixture.OtherLayer.RefreshQueue.IsDirty);
    }

    [Fact]
    public void ViewUpdatePinsBoundsEvenForRepeatedTicksWhileWorldBoundsStayIndependent()
    {
        using var fixture = new Fixture();
        long tick = HighResTimer.GetCurrentTick() + HighResTimer.TicksPerSecond;
        fixture.ViewOverlay.Update(tick);
        fixture.View.Viewport.TargetRectPx = new Rectangle(12, 16, 72, 60);
        fixture.ViewOverlay.Update(tick);
        fixture.WorldOverlay.Update(tick);
        Assert.Equal(fixture.View.Viewport.TargetRectPx, fixture.ViewOverlay.ScreenBounds);
        Assert.Equal(new Rectangle(20, 24, 48, 40), fixture.WorldOverlay.DarknessWorldBounds);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void DrawingPreservesProjectionGradientCanvasStateAndRecordingParity(bool world, bool translucent)
    {
        using var fixture = new Fixture();
        fixture.ViewOverlay.AddRevealSource(new PointF(44f, 44f), 12f);
        fixture.WorldOverlay.AddRevealSource(new PointF(44f, 44f), 12f);
        DirectDrawingBase overlay = world ? fixture.WorldOverlay : fixture.ViewOverlay;
        overlay.Opacity = translucent ? 0.5f : 1f;
        var destination = new RectangleF(8f, 12f, 96f, 80f);
        var pixels = Render(overlay, destination);
        Assert.Equal(SKColors.White, pixels[52 * 128 + 56]);
        Assert.Equal(SKColors.White, pixels[0]);
        Assert.True(pixels[52 * 128 + 72].Red > pixels[20 * 128 + 12].Red);
        Assert.True(pixels[52 * 128 + 72].Red < 255);
        Assert.Equal(pixels, Render(overlay, destination, recorded: true));
    }

    [Fact]
    public void SceneLayerProjectionUsesTheDestinationForWrappedCopiesAndNonuniformScale()
    {
        using var fixture = new Fixture();
        fixture.Layer.WrapHorizontally = true;
        fixture.Layer.WrapVertically = true;
        fixture.WorldOverlay.AddRevealSource(new PointF(44f, 44f), 8f);
        var first = Render(fixture.WorldOverlay, new RectangleF(8f, 12f, 96f, 40f));
        var shifted = Render(fixture.WorldOverlay, new RectangleF(12f, 20f, 96f, 40f));
        Assert.Equal(SKColors.White, first[32 * 128 + 56]);
        Assert.Equal(SKColors.White, shifted[40 * 128 + 60]);
        Assert.Equal(first[42 * 128 + 56], shifted[50 * 128 + 60]);
        Assert.True(first[42 * 128 + 56].Red > first[20 * 128 + 12].Red);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DisabledAndZeroStrengthSourcesLeaveTheDarknessUnchanged(bool world)
    {
        using var fixture = new Fixture();
        var viewSource = fixture.ViewOverlay.AddRevealSource(new PointF(44f, 44f), 12f);
        var worldSource = fixture.WorldOverlay.AddRevealSource(new PointF(44f, 44f), 12f);
        DirectDrawingBase overlay = world ? fixture.WorldOverlay : fixture.ViewOverlay;
        var destination = new RectangleF(8f, 12f, 96f, 80f);
        viewSource.Enabled = false;
        worldSource.Enabled = false;
        var disabled = Render(overlay, destination);
        viewSource.Enabled = true;
        worldSource.Enabled = true;
        viewSource.Intensity = 0f;
        worldSource.Intensity = 0f;
        Assert.Equal(disabled, Render(overlay, destination));
        viewSource.Intensity = 1f;
        worldSource.Intensity = 1f;
        viewSource.RadiusWorldPx = 0f;
        worldSource.RadiusWorldPx = 0f;
        Assert.Equal(disabled, Render(overlay, destination));
    }

    [Fact]
    public void EmptySceneLayerBoundsDoNotDrawOrChangeCanvasState()
    {
        using var fixture = new Fixture();
        fixture.WorldOverlay.DarknessWorldBounds = Rectangle.Empty;
        Assert.All(Render(fixture.WorldOverlay, new RectangleF(8f, 12f, 96f, 80f)), pixel => Assert.Equal(SKColors.White, pixel));
    }

    private static int HandlerCount(object owner, string eventName, Type declaringType)
    {
        var field = declaringType.GetField(eventName, BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (field.GetValue(owner) as Delegate)?.GetInvocationList().Length ?? 0;
    }

    private static SKColor[] Render(DirectDrawingBase overlay, RectangleF destination, bool recorded = false)
    {
        using var buffer = new BitmapBackbuffer(128, 128);
        buffer.Canvas.Clear(SKColors.White);
        int saveCount = buffer.Canvas.SaveCount;
        var matrix = buffer.Canvas.TotalMatrix;

        if (recorded)
        {
            using var recording = new RecordingBackbuffer();
            recording.Start(buffer);
            overlay.Draw(recording, destination);
            using var picture = recording.Complete();
            buffer.Canvas.DrawPicture(picture);
        }
        else
        {
            overlay.Draw(buffer, destination);
        }

        Assert.Equal(saveCount, buffer.Canvas.SaveCount);
        Assert.Equal(matrix, buffer.Canvas.TotalMatrix);
        using var snapshot = buffer.Snapshot();
        using var bitmap = SKBitmap.FromImage(snapshot);
        return bitmap.Pixels;
    }

    private sealed class Fixture : IDisposable
    {
        internal TestRenderSurfaceHost Host { get; } = new();
        internal SceneLayer Layer { get; }
        internal SceneLayer OtherLayer { get; }
        internal View View { get; }
        internal DirectDarknessOverlay ViewOverlay { get; }
        internal DirectSceneLayerDarknessOverlay WorldOverlay { get; }

        internal Fixture()
        {
            Engine.Instance.EngineDispatcher.BindToCurrentThread();
            Engine.Instance.EngineDispatcher.Drain();
            Layer = Host.Scene.AddLayer(4, 4, 32, 32);
            OtherLayer = Host.Scene.AddLayer(4, 4, 32, 32);
            Host.ViewManager.AddView(new Rectangle(8, 12, 96, 80), zOrder: 0);
            View = Host.ViewManager.Views.Single();
            View.Camera.SnapTo(new PointF(20f, 24f));
            View.Viewport.Zoom = 2f;
            ViewOverlay = new DirectDarknessOverlay(Host, View, Layer);
            WorldOverlay = new DirectSceneLayerDarknessOverlay(Host, Layer, new Rectangle(20, 24, 48, 40));
        }

        internal void ClearDirty()
        {
            Layer.RefreshQueue.ClearRefreshQueue();
            OtherLayer.RefreshQueue.ClearRefreshQueue();
        }

        public void Dispose()
        {
            ViewOverlay.Dispose();
            WorldOverlay.Dispose();
            Layer.Dispose();
            OtherLayer.Dispose();
            Host.Scene.Dispose();
            Host.Dispose();
        }
    }
}
