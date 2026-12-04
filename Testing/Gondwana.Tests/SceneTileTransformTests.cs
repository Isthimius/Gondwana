using System.Drawing;
using Gondwana.Drawing;
using Gondwana.Drawing.Coordinates;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Physics.Collisions;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using SkiaSharp;

namespace Gondwana.Tests;

/// <summary>
/// Contains regression tests for scene tile transform.
/// </summary>
[Collection("Global engine state")]
public sealed class SceneTileTransformTests
{
    /// <summary>
    /// Verifies placement metadata persists without changing source.
    /// </summary>
    /// <param name="transform">The transform value for this test case.</param>
    /// <param name="left">The left value for this test case.</param>
    /// <param name="top">The top value for this test case.</param>
    /// <param name="right">The right value for this test case.</param>
    /// <param name="bottom">The bottom value for this test case.</param>
    /// <param name="swap">The swap value for this test case.</param>
    [Theory]
    [MemberData(nameof(TileTransformGeometryTests.Orientations), MemberType = typeof(TileTransformGeometryTests))]
    public void PlacementMetadataPersistsWithoutChangingSource(
        TileTransform transform,
        int left,
        int top,
        int right,
        int bottom,
        bool swap)
    {
        using var sheet = TilesheetRegistry.Instance.LoadFromBitmap(
            $"transform-{Guid.NewGuid():N}",
            new SKBitmap(100, 80));

        var region = sheet.DefaultRegion;
        region.TileSize = new Size(40, 20);

        region.TilePadding = new(
            1,
            2,
            3,
            4);

        region.Overhang = new(
            1,
            2,
            3,
            4);

        region.CollisionAdjust = new(
            2,
            4,
            1,
            3);

        region.SetFrameCollisionAdjust(
            1,
            0,
            new(
                4,
                8,
                2,
                6));

        using var scene = new Scene();

        var layer = scene.AddLayer(
            2,
            2,
            36,
            14,
            coordinateSystem: CoordinateSystemTypes.Orthogonal);

        var tile = layer[0, 0]!;
        tile.CurrentFrame = sheet.GetFrame(0, 0);
        tile.Transform = transform;

        Assert.Equal(
            new Spacing(
                left,
                top,
                right,
                bottom),
            tile.Overhang);

        Assert.Equal(
            new Spacing(
                left,
                top,
                right,
                bottom),
            tile.EffectiveTilePadding);

        Assert.Equal(swap ? new Size(20, 40) : new Size(40, 20), tile.EffectiveTileSize);

        Assert.Equal(
            new CollisionAdjust(
                top,
                bottom,
                left,
                right),
            tile.EffectiveCollisionAdjust);

        Assert.Equal(tile.EffectiveCollisionAdjust.ApplyTo(tile.DrawLocationWorld), tile.CollisionArea);

        Assert.Equal(
            new Rectangle(
                0,
                0,
                36,
                14),
            layer.CoordinateSystem.GetPixelRangeForTile(tile, false));

        tile.AdjustCollisionAreaByFrame = true;
        tile.CurrentFrame = sheet.GetFrame(1, 0); // same setter used by Animator
        Assert.Equal(transform, tile.Transform);

        Assert.Equal(
            new CollisionAdjust(
                top * 2,
                bottom * 2,
                left * 2,
                right * 2),
            tile.EffectiveCollisionAdjust);

        Assert.Equal(
            new CollisionAdjust(
                4,
                8,
                2,
                6),
            tile.CurrentFrame.CollisionAdjust);

        Assert.Equal(
            new Spacing(
                1,
                2,
                3,
                4),
            region.TilePadding);

        Assert.Equal(
            new Spacing(
                1,
                2,
                3,
                4),
            region.Overhang);

        Assert.Equal(
            new CollisionAdjust(
                2,
                4,
                1,
                3),
            region.CollisionAdjust);

        var definition = SceneDefinitionSerializer.Instance.FromJson(
            SceneDefinitionSerializer.Instance.ToJson(SceneDefinitionSerializer.Instance.FromScene(scene)));

        Assert.Empty(SceneDefinitionValidator.Validate(definition));
        using var restored = SceneDefinitionSerializer.Instance.ToScene(definition);
        var loaded = restored.SceneLayers.Single()[0, 0]!;
        Assert.Equal(transform, loaded.Transform);
        Assert.Equal(tile.DrawLocationWorld, loaded.DrawLocationWorld);
        Assert.Equal(tile.CollisionArea, loaded.CollisionArea);

        Assert.Equal(
            transform,
            SceneDefinitionSerializer.Instance.FromScene(restored).Layers[0].Tiles.Single(t => t.X == 0 && t.Y == 0).Transform);
    }

    /// <summary>Verifies scaled artwork bounds and overhang-only queries across grid sizes.</summary>
    /// <param name="cellSize">The square destination cell size.</param>
    /// <param name="top">The expected rounded world overhang.</param>
    [Theory]
    [InlineData(16, 5)]
    [InlineData(24, 8)]
    [InlineData(32, 10)]
    [InlineData(48, 15)]
    [InlineData(64, 20)]
    public void OverhangScalesWithLogicalSourceFootprint(int cellSize, int top)
    {
        using var sheet = TilesheetRegistry.Instance.LoadFromBitmap(
            $"scaled-overhang-{Guid.NewGuid():N}",
            new SKBitmap(32, 42));

        sheet.DefaultRegion.TileSize = new Size(32, 42);
        sheet.DefaultRegion.Overhang = new Spacing(0, 10, 0, 0);

        using var scene = new Scene();
        var layer = scene.AddLayer(4, 4, cellSize, cellSize);
        var tile = layer[2, 2]!;
        tile.CurrentFrame = sheet.GetFrame(0, 0);

        var cell = layer.CoordinateSystem.GetPixelRangeForTile(tile, false);
        var expected = new Rectangle(cell.X, cell.Y - top, cellSize, cellSize + top);

        Assert.Equal(new Spacing(0, top, 0, 0), tile.Overhang);
        Assert.Equal(expected, tile.DrawLocationWorld);
        Assert.Equal(new Size(32, 42), tile.CurrentFrame.TileSize);
        Assert.Equal(new Spacing(0, 10, 0, 0), tile.CurrentFrame.Overhang);

        var query = new Rectangle(cell.X, cell.Y - top, 1, 1);
        Assert.Contains(tile, layer.CoordinateSystem.GetSceneLayerTilesInPixelRange(layer, query, true));
        Assert.DoesNotContain(tile, layer.CoordinateSystem.GetSceneLayerTilesInPixelRange(layer, query, false));
        Assert.Contains(tile, RenderTileQuery.GetCandidates(layer.CoordinateSystem, layer, query, true).Tiles);

        tile.Transform = TileTransform.Rotate90;
        Assert.Equal(new Spacing(0, 0, top, 0), tile.Overhang);
        Assert.Equal(new Rectangle(cell.X, cell.Y, cellSize + top, cellSize), tile.DrawLocationWorld);
    }

    /// <summary>
    /// Verifies omitted transform defaults to identity and invalid values fail validation.
    /// </summary>
    [Fact]
    public void OmittedTransformDefaultsToIdentityAndInvalidValuesFailValidation()
    {
        var definition = SceneDefinitionSerializer.Instance.FromJson(
            "{\"Layers\":[{\"Columns\":1,\"Rows\":1,\"TileWidth\":16,\"TileHeight\":16,\"Tiles\":[{\"X\":0,\"Y\":0}]}]}");

        Assert.Equal(TileTransform.Identity, definition.Layers[0].Tiles[0].Transform);
        definition.Layers[0].Tiles[0].Transform = (TileTransform)99;
        Assert.Contains(SceneDefinitionValidator.Validate(definition), error => error.Contains("transform"));
    }

    /// <summary>
    /// Verifies rendering orients four distinct corners and restores canvas.
    /// </summary>
    /// <param name="transform">The transform value for this test case.</param>
    /// <param name="tl">The tl value for this test case.</param>
    /// <param name="tr">The tr value for this test case.</param>
    /// <param name="bl">The bl value for this test case.</param>
    /// <param name="br">The br value for this test case.</param>
    [Theory]
    [InlineData(
        TileTransform.Identity,
        0,
        1,
        2,
        3)]
    [InlineData(
        TileTransform.Rotate90,
        2,
        0,
        3,
        1)]
    [InlineData(
        TileTransform.Rotate180,
        3,
        2,
        1,
        0)]
    [InlineData(
        TileTransform.Rotate270,
        1,
        3,
        0,
        2)]
    [InlineData(
        TileTransform.FlipHorizontal,
        1,
        0,
        3,
        2)]
    [InlineData(
        TileTransform.FlipVertical,
        2,
        3,
        0,
        1)]
    [InlineData(
        TileTransform.FlipDiagonal,
        0,
        2,
        1,
        3)]
    [InlineData(
        TileTransform.FlipAntiDiagonal,
        3,
        1,
        2,
        0)]
    public void RenderingOrientsFourDistinctCornersAndRestoresCanvas(
        TileTransform transform,
        int tl,
        int tr,
        int bl,
        int br)
    {
        SKColor[] colors = [SKColors.Red, SKColors.Green, SKColors.Blue, SKColors.Yellow];
        var bitmap = new SKBitmap(40, 20);

        for (int y = 0; y < 20; y++)
            for (int x = 0; x < 40; x++)
                bitmap.SetPixel(x, y, colors[(x >= 20 ? 1 : 0) + (y >= 10 ? 2 : 0)]);

        using var sheet = TilesheetRegistry.Instance.LoadFromBitmap($"pixels-{Guid.NewGuid():N}", bitmap);
        sheet.DefaultRegion.TileSize = new(40, 20);
        using var scene = new Scene();

        var tile = scene.AddLayer(
            1,
            1,
            40,
            20)[0, 0]!;

        tile.CurrentFrame = sheet.GetFrame(0, 0);
        tile.Transform = transform;
        using var backbuffer = new BitmapBackbuffer(100, 100);
        var dest = tile.DrawLocationWorld;
        dest.Offset(20, 30);
        var matrix = backbuffer.Canvas.TotalMatrix;
        tile.Draw(backbuffer, dest);
        Assert.Equal(matrix, backbuffer.Canvas.TotalMatrix);
        using var image = backbuffer.Snapshot();
        using var pixels = SKBitmap.FromImage(image);
        Assert.Equal(colors[tl], pixels.GetPixel(dest.Left + dest.Width / 4, dest.Top + dest.Height / 4));
        Assert.Equal(colors[tr], pixels.GetPixel(dest.Left + 3 * dest.Width / 4, dest.Top + dest.Height / 4));
        Assert.Equal(colors[bl], pixels.GetPixel(dest.Left + dest.Width / 4, dest.Top + 3 * dest.Height / 4));
        Assert.Equal(colors[br], pixels.GetPixel(dest.Left + 3 * dest.Width / 4, dest.Top + 3 * dest.Height / 4));
    }

    /// <summary>
    /// Verifies culling finds rotated visual far outside its cell and serialization rebuilds index.
    /// </summary>
    [Fact]
    public void CullingFindsRotatedVisualFarOutsideItsCellAndGscnMaterializationRebuildsIndex()
    {
        using var scene = new Scene();

        var layer = scene.AddLayer(
            1,
            1,
            100,
            10,
            coordinateSystem: CoordinateSystemTypes.Orthogonal);

        layer[0, 0]!.Transform = TileTransform.Rotate90;

        var query = new Rectangle(
            48,
            -40,
            2,
            2);

        Assert.Contains(layer[0, 0], layer.CoordinateSystem.GetSceneLayerTilesInPixelRange(layer, query, true));
        Assert.Empty(layer.CoordinateSystem.GetSceneLayerTilesInPixelRange(layer, query, false));

        using var restored = SceneDefinitionSerializer.Instance.ToScene(
            SceneDefinitionSerializer.Instance.FromJson(SceneDefinitionSerializer.Instance.ToJson(scene)));

        var restoredLayer = restored.SceneLayers.Single();

        Assert.Contains(
            restoredLayer[0, 0],
            restoredLayer.CoordinateSystem.GetSceneLayerTilesInPixelRange(restoredLayer, query, true));

        layer[0, 0]!.Transform = TileTransform.Identity;
        Assert.Equal(0, layer.TransformedTileCount);
    }

    /// <summary>
    /// Verifies transform invalidates old and new bounds.
    /// </summary>
    [Fact]
    public void TransformInvalidatesOldAndNewBounds()
    {
        Engine.Instance.EngineDispatcher.BindToCurrentThread();
        Engine.Instance.EngineDispatcher.Drain();
        using var scene = new Scene();

        var layer = scene.AddLayer(
            1,
            1,
            40,
            20);

        var tile = layer[0, 0]!;
        layer.RefreshQueue.ClearRefreshQueue();
        var before = tile.DrawLocationWorld;
        tile.Transform = TileTransform.Rotate90;
        Assert.Contains(before, layer.RefreshQueue.WorldRects);
        Assert.Contains(tile.DrawLocationWorld, layer.RefreshQueue.WorldRects);

        tile.AdjustCollisionArea = new(
            1,
            2,
            3,
            4);

        Assert.Equal(
            new CollisionAdjust(
                3,
                4,
                2,
                1),
            tile.EffectiveCollisionAdjust);
    }

    /// <summary>
    /// Verifies every projection keeps cell outline and wraps transformed bounds.
    /// </summary>
    /// <param name="projection">The projection value for this test case.</param>
    [Theory]
    [MemberData(nameof(SceneLayerWrappingTests.Projections), MemberType = typeof(SceneLayerWrappingTests))]
    public void EveryProjectionKeepsCellOutlineAndWrapsTransformedBounds(CoordinateSystemTypes projection)
    {
        using var scene = new Scene();

        var layer = scene.AddLayer(
            4,
            6,
            100,
            10,
            coordinateSystem: projection);

        var tile = layer[1, 2]!;
        var cell = layer.CoordinateSystem.GetPixelRangeForTile(tile, false);
        var outline = tile.OutlinePointsWorld;
        tile.Transform = TileTransform.Rotate90;
        Assert.Equal(outline, tile.OutlinePointsWorld);
        Assert.Equal(TileTransformGeometry.GetVisualBounds(cell, Spacing.None, tile.Transform), tile.DrawLocationWorld);
        Assert.True(layer.GetLayerBoundsPx().Contains(tile.DrawLocationWorld));

        var query = new Rectangle(
            tile.DrawLocationWorld.Left + 1,
            tile.DrawLocationWorld.Top + 1,
            2,
            2);

        Assert.Contains(tile, layer.CoordinateSystem.GetSceneLayerTilesInPixelRange(layer, query, true));
        layer.WrapHorizontally = layer.WrapVertically = true;
        var offset = layer.GetPeriod().Offset(-2, 3);
        var wrappedBounds = tile.DrawLocationWorld;
        wrappedBounds.Offset(Point.Round(offset));

        Assert.Contains(
            layer.GetDrawablesInWorldRect(wrappedBounds).Cast<WrappedDrawable>(),
            draw => ReferenceEquals(draw.Owner, tile) && draw.Offset == offset);
    }

    /// <summary>
    /// Verifies render query contains exact results and matches fixed tile depth order.
    /// </summary>
    /// <param name="projection">The projection value for this test case.</param>
    [Theory]
    [MemberData(nameof(SceneLayerWrappingTests.Projections), MemberType = typeof(SceneLayerWrappingTests))]
    public void RenderQueryContainsExactResultsAndMatchesFixedTileDepthOrder(
        CoordinateSystemTypes projection)
    {
        using var scene = new Scene();

        var layer = scene.AddLayer(
            12,
            10,
            40,
            40,
            coordinateSystem: projection);

        var query = new Rectangle(
            -80,
            -40,
            320,
            240);

        var exact = layer.CoordinateSystem.GetSceneLayerTilesInPixelRange(
            layer,
            query,
            includeOverhang: true);

        var render = layer.CoordinateSystem.GetSceneLayerTilesForRendering(
            layer,
            query,
            includeOverhang: true);

        Assert.All(exact, tile => Assert.Contains(tile, render.Tiles));
        Assert.True(render.IsRenderOrdered);

        var expectedOrder = render.Tiles.ToList();
        expectedOrder.Sort((left, right) => left.CompareTo(right));
        Assert.Equal(expectedOrder, render.Tiles);
    }

    /// <summary>
    /// Verifies streaming render query matches materialized candidate order.
    /// </summary>
    /// <param name="projection">The projection value for this test case.</param>
    [Theory]
    [MemberData(nameof(SceneLayerWrappingTests.Projections), MemberType = typeof(SceneLayerWrappingTests))]
    public void StreamingRenderQueryMatchesMaterializedCandidateOrder(
        CoordinateSystemTypes projection)
    {
        using var scene = new Scene();

        var layer = scene.AddLayer(
            12,
            10,
            40,
            40,
            coordinateSystem: projection);

        var query = new Rectangle(
            -80,
            -40,
            320,
            240);

        var materialized = layer.CoordinateSystem.GetSceneLayerTilesForRendering(
            layer,
            query,
            includeOverhang: true);

        var streamed = new List<SceneLayerTile>();

        bool completed = RenderTileQuery.VisitCandidates(
            layer.CoordinateSystem,
            layer,
            query,
            includeOverhang: true,
            tile =>
            {
                streamed.Add(tile);
                return true;
            });

        Assert.True(completed);
        Assert.Equal(materialized.Tiles, streamed);
    }

    /// <summary>
    /// Verifies non square transformed tiles disable render order guarantee.
    /// </summary>
    /// <param name="projection">The projection value for this test case.</param>
    [Theory]
    [MemberData(nameof(SceneLayerWrappingTests.Projections), MemberType = typeof(SceneLayerWrappingTests))]
    public void NonSquareTransformedTilesDisableRenderOrderGuarantee(
        CoordinateSystemTypes projection)
    {
        using var scene = new Scene();

        var layer = scene.AddLayer(
            4,
            4,
            40,
            20,
            coordinateSystem: projection);

        layer[1, 1]!.Transform = TileTransform.Rotate90;

        var render = layer.CoordinateSystem.GetSceneLayerTilesForRendering(
            layer,
            new Rectangle(
                -100,
                -100,
                400,
                400),
            includeOverhang: true);

        Assert.False(render.IsRenderOrdered);
    }

    /// <summary>
    /// Verifies animator retains orientation while following frame collision metadata.
    /// </summary>
    [Fact]
    public void AnimatorRetainsOrientationWhileFollowingFrameCollisionMetadata()
    {
        Gondwana.Timers.EngineSimulationClock.BeginTimerDriven(0);

        try
        {
            using var sheet = TilesheetRegistry.Instance.LoadFromBitmap(
                $"animated-transform-{Guid.NewGuid():N}",
                new SKBitmap(32, 16));

            sheet.DefaultRegion.TileSize = new(16, 16);

            sheet.DefaultRegion.SetFrameCollisionAdjust(
                1,
                0,
                new(
                    1,
                    2,
                    3,
                    4));

            sheet.DefaultRegion.SetFrameCollisionType(1, 0, TileCollisionType.Trigger);
            using var scene = new Scene();

            var tile = scene.AddLayer(
                1,
                1,
                16,
                16)[0, 0]!;

            tile.CurrentFrame = sheet.GetFrame(0, 0);
            tile.Transform = TileTransform.Rotate90;
            tile.AdjustCollisionAreaByFrame = tile.CollisionTypeByFrame = true;
            tile.EnableAnimator = true;

            using var cycle = new Gondwana.Drawing.Animation.Cycle(
                new Gondwana.Drawing.Animation.FrameSequence([sheet.GetFrame(0, 0), sheet.GetFrame(1, 0)]),
                .1,
                Guid.NewGuid().ToString());

            tile.TileAnimator.CurrentCycle = cycle;
            tile.TileAnimator.StartAnimation();
            tile.TileAnimator.CycleAnimation((long)(.11 * Gondwana.Timers.HighResTimer.TicksPerSecond));
            Assert.Equal(1, tile.CurrentFrame.XTile);
            Assert.Equal(TileTransform.Rotate90, tile.Transform);

            Assert.Equal(
                new CollisionAdjust(
                    3,
                    4,
                    2,
                    1),
                tile.EffectiveCollisionAdjust);

            Assert.Equal(TileCollisionType.Trigger, tile.CollisionType);
        }
        finally
        {
            Gondwana.Timers.EngineSimulationClock.UseWallClock();
        }
    }
}
