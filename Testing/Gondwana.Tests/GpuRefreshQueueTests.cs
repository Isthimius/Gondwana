using System.Drawing;
using Gondwana.Drawing;
using Gondwana.Drawing.Sprites;
using Gondwana.Rendering;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Scenes;
using SkiaSharp;

namespace Gondwana.Tests;

/// <summary>
/// Represents gpu refresh queue collection.
/// </summary>
[CollectionDefinition("GPU refresh queue", DisableParallelization = true)]
public sealed class GpuRefreshQueueCollection
{
    /// <summary>
    /// The name.
    /// </summary>
    public const string Name = "GPU refresh queue";
}

/// <summary>
/// Verifies that full-frame GL rendering neither retains nor accepts dirty regions,
/// while bitmap rendering continues to use RefreshQueue normally.
/// </summary>
[Collection(GpuRefreshQueueCollection.Name)]
public sealed class GpuRefreshQueueTests
{
    /// <summary>
    /// Initializes a new instance of the <c>GpuRefreshQueueTests</c> class.
    /// </summary>
    public GpuRefreshQueueTests()
    {
        Engine.Instance.EngineDispatcher.BindToCurrentThread();
        Engine.Instance.EngineDispatcher.Drain();
    }

    /// <summary>
    /// Verifies bind gpu host clears pre bind queue and rejects future world rects.
    /// </summary>
    [Fact]
    public void BindGpuHost_ClearsPreBindQueueAndRejectsFutureWorldRects()
    {
        using var scene = new Scene();
        var layer = scene.AddLayer(4, 4);

        var initialRect = new Rectangle(
            0,
            0,
            16,
            16);

        layer.RefreshQueue.AddWorldRect(initialRect);
        Assert.True(layer.RefreshQueue.IsDirty);

        using var host = CreateGpuHost();
        host.Bind(scene);

        Assert.False(scene.UsesDirtyRegionRendering);
        Assert.False(layer.RefreshQueue.IsDirty);

        layer.RefreshQueue.AddWorldRect(
            new Rectangle(
                16,
                0,
                16,
                16));

        Assert.False(layer.RefreshQueue.IsDirty);
    }

    /// <summary>
    /// Verifies disabled queue rejects view rect before doing view conversion.
    /// </summary>
    [Fact]
    public void DisabledQueue_RejectsViewRectBeforeDoingViewConversion()
    {
        using var scene = new Scene();
        var layer = scene.AddLayer(4, 4);
        using var host = CreateGpuHost();
        host.Bind(scene);

        var exception = Record.Exception(() => layer.RefreshQueue.AddViewScreenRect(
            null!,
            null!,
            new Rectangle(
                0,
                0,
                16,
                16)));

        Assert.Null(exception);
        Assert.False(layer.RefreshQueue.IsDirty);
    }

    /// <summary>
    /// Verifies bind bitmap host continues accepting dirty regions.
    /// </summary>
    [Fact]
    public void BindBitmapHost_ContinuesAcceptingDirtyRegions()
    {
        using var scene = new Scene();
        var layer = scene.AddLayer(4, 4);
        using var host = CreateBitmapHost();
        host.Bind(scene);

        layer.RefreshQueue.AddWorldRect(
            new Rectangle(
                0,
                0,
                16,
                16));

        Assert.True(scene.UsesDirtyRegionRendering);
        Assert.True(layer.RefreshQueue.IsDirty);
    }

    /// <summary>
    /// Verifies rebind from gpu to bitmap reenables dirty region tracking.
    /// </summary>
    [Fact]
    public void RebindFromGpuToBitmap_ReenablesDirtyRegionTracking()
    {
        using var scene = new Scene();
        var layer = scene.AddLayer(4, 4);

        using (var gpuHost = CreateGpuHost())
        {
            gpuHost.Bind(scene);

            layer.RefreshQueue.AddWorldRect(
                new Rectangle(
                    0,
                    0,
                    16,
                    16));

            Assert.False(layer.RefreshQueue.IsDirty);
        }

        using var bitmapHost = CreateBitmapHost();
        bitmapHost.Bind(scene);

        layer.RefreshQueue.AddWorldRect(
            new Rectangle(
                16,
                0,
                16,
                16));

        Assert.True(layer.RefreshQueue.IsDirty);
    }

    /// <summary>
    /// Verifies current frame on gpu host skips dirty bounds calculation.
    /// </summary>
    [Fact]
    public void CurrentFrame_OnGpuHost_SkipsDirtyBoundsCalculation()
    {
        using var scene = new Scene();
        var layer = scene.AddLayer(4, 4);
        using var host = CreateGpuHost();
        host.Bind(scene);
        using var tile = new CountingTile(layer);

        tile.CurrentFrame = default;

        Assert.Equal(0, tile.DrawLocationWorldReadCount);
    }

    /// <summary>
    /// Verifies current frame on bitmap host preserves dirty bounds calculation.
    /// </summary>
    [Fact]
    public void CurrentFrame_OnBitmapHost_PreservesDirtyBoundsCalculation()
    {
        using var scene = new Scene();
        var layer = scene.AddLayer(4, 4);
        using var host = CreateBitmapHost();
        host.Bind(scene);
        using var tile = new CountingTile(layer);

        tile.CurrentFrame = default;

        Assert.Equal(2, tile.DrawLocationWorldReadCount);
    }

    [Fact]
    public void LayerChangesInvalidateOnlyWhenValuesChangeAndKeepVisibleLayersSorted()
    {
        using var scene = new Scene();
        var first = scene.AddLayer(4, 4);
        var second = scene.AddLayer(4, 4);
        first.ZOrder = 0;
        second.ZOrder = 1;
        var original = scene.VisibleSceneLayers;
        int changes = 0;
        first.VisibleChanged += _ => changes++;
        first.ZOrderChanged += _ => changes++;
        first.SceneLayerTileSizeChanged += _ => changes++;
        first.WrappingChanged += _ => changes++;
        first.ParallaxChanged += _ => changes++;
        first.ShowGridLinesChanged += _ => changes++;
        first.ShowCollisionBoxesChanged += _ => changes++;
        scene.FullRefreshNeeded = false;
        first.Visible = true;
        first.ZOrder = 0;
        first.SetTileSize(first.TileWidth, first.TileHeight);
        first.WrapHorizontally = false;
        first.WrapVertically = false;
        first.Parallax = 1;
        first.ShowGridLines = false;
        first.ShowCollisionBoxes = false;
        Assert.Equal(0, changes);
        Assert.False(scene.FullRefreshNeeded);
        Assert.Same(original, scene.VisibleSceneLayers);

        first.ZOrder = 2;
        Assert.Equal(new[] { second, first }, scene.VisibleSceneLayers);
        Assert.True(scene.FullRefreshNeeded);
        first.Visible = false;
        first.Visible = false;
        Assert.Same(second, Assert.Single(scene.VisibleSceneLayers));
        Assert.Equal(2, changes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TileChangesSkipRedundantAndGpuOnlyDirtyBounds(bool gpu)
    {
        using var scene = new Scene();
        var layer = scene.AddLayer(4, 4);
        using var host = BindHost(scene, gpu);

        using var tile = new CountingTile(layer);
        tile.Visible = true;
        tile.ZOrder = 2;
        tile.EnableFog = true;
        Assert.Equal(gpu ? 0 : 3, tile.DrawLocationWorldReadCount);
        layer.RefreshQueue.ClearRefreshQueue();
        tile.Visible = true;
        tile.ZOrder = 2;
        tile.EnableFog = true;
        Assert.Equal(gpu ? 0 : 3, tile.DrawLocationWorldReadCount);
        Assert.False(layer.RefreshQueue.IsDirty);
        tile.Visible = false;
        Assert.Equal(!gpu, layer.RefreshQueue.IsDirty);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SpriteChangesKeepNotificationsIndependentOfDirtyRegions(bool gpu)
    {
        using var scene = new Scene();
        var layer = scene.AddLayer(4, 4);
        using var host = BindHost(scene, gpu);
        var sprite = SpriteManager.Instance.CreateSprite(layer, default);

        try
        {
            sprite.RenderSize = new Size(12, 12);
            sprite.ZOrder = 1;
            sprite.Visible = true;
            layer.RefreshQueue.ClearRefreshQueue();
            int changes = 0;
            sprite.VisualBoundsChanged += _ => changes++;
            sprite.RenderSize = new Size(12, 12);
            sprite.Visible = true;
            sprite.ZOrder = 0;
            sprite.NudgeX = 0;
            Assert.Equal(0, changes);
            Assert.False(layer.RefreshQueue.IsDirty);
            sprite.NudgeX = 2;
            sprite.NudgeX = 2;
            Assert.Equal(1, changes);
            Assert.Equal(!gpu, layer.RefreshQueue.IsDirty);
            sprite.CurrentFrame = default;
            Assert.Equal(2, changes);
        }
        finally
        {
            SpriteManager.Instance.RemoveImmediately(sprite);
        }
    }

    private static RenderSurfaceHostBase BindHost(Scene scene, bool gpu)
    {
        if (gpu)
        {
            var host = CreateGpuHost();
            host.Bind(scene);
            return host;
        }

        var bitmapHost = CreateBitmapHost();
        bitmapHost.Bind(scene);
        return bitmapHost;
    }

    private static RenderSurfaceHost<GpuBackbuffer> CreateGpuHost() =>
        new(new TestAdapter(320, 200));

    private static RenderSurfaceHost<BitmapBackbuffer> CreateBitmapHost() =>
        new(new TestAdapter(320, 200));

    private sealed class CountingTile(SceneLayer sceneLayer) : Tile
    {
        /// <summary>
        /// Gets the draw location world read count.
        /// </summary>
        public int DrawLocationWorldReadCount { get; private set; }

        /// <inheritdoc/>
        public override bool IsPositionFixed => true;

        /// <inheritdoc/>
        public override Rectangle DrawLocationWorld
        {
            get
            {
                DrawLocationWorldReadCount++;

                return new Rectangle(
                    0,
                    0,
                    16,
                    16);
            }
        }

        /// <inheritdoc/>
        public override PointF SceneLayerCoordinates => PointF.Empty;

        /// <inheritdoc/>
        public override SceneLayer SceneLayer { get; } = sceneLayer;
    }

    private sealed class TestAdapter(int width, int height)
        : RenderSurfaceAdapterBase(width, height)
    {
        /// <inheritdoc/>
        public override void Present(
            SKImage bufferImage,
            SKRectI bufferRect,
            SKRect destRect)
        {
        }
    }
}
