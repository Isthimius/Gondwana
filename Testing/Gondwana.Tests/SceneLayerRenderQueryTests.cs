using System.Drawing;
using System.Reflection;
using Gondwana.Drawing;
using Gondwana.Drawing.Coordinates;
using Gondwana.Drawing.Direct;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Rendering;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Scenes;
using SkiaSharp;

namespace Gondwana.Tests;

/// <summary>
/// Characterizes layer query selection, ordering, diagnostics, and renderer dispatch.
/// </summary>
[Collection("Effects rendering")]
public sealed class SceneLayerRenderQueryTests
{
    /// <summary>Exercises ordered traversal and both reasons for grid-order fallback.</summary>
    public static IEnumerable<object[]> GridCases()
    {
        foreach (var projection in Enum.GetValues<CoordinateSystemTypes>())
        {
            yield return [projection, false, false];
            yield return [projection, true, false];
            yield return [projection, false, true];
            yield return [projection, true, true];
        }
    }

    /// <summary>Preserves grid depth order across projections, transforms, and tile z-orders.</summary>
    [Theory]
    [MemberData(nameof(GridCases))]
    public void GridQueriesPreserveDepthOrder(
        CoordinateSystemTypes projection,
        bool transformed,
        bool variedZOrder)
    {
        using var scene = new Scene();

        using var layer = scene.AddLayer(
            4,
            4,
            40,
            20,
            coordinateSystem: projection);

        layer.ShowGridLines = true;

        if (transformed)
            layer[1, 1]!.Transform = TileTransform.Rotate90;

        if (variedZOrder)
        {
            layer[0, 0]!.ZOrder = 5;
            layer[3, 3]!.ZOrder = -5;
        }

        var expected = layer.OrderBy(tile => tile.ZOrder).ThenBy(tile => tile).ToArray();
        var actual = QueryBoth(layer, new Rectangle(-512, -512, 1024, 1024));
        Assert.Equal(expected, actual.Cast<SceneLayerTile>());
    }

    /// <summary>Retains artwork, fog, custom tiles, and requested debug geometry only.</summary>
    [Fact]
    public void EmptyTilesRequireContentOrDebugGeometry()
    {
        using var bitmap = new SKBitmap(16, 16);
        using var sheet = new Tilesheet($"query-content-{Guid.NewGuid():N}", bitmap);
        sheet.DefaultRegion.TileSize = new Size(16, 16);
        using var scene = new Scene();
        using var layer = scene.AddLayer(6, 1, 16, 16);
        var artwork = layer[0, 0]!;
        var fog = layer[1, 0]!;
        var collision = layer[2, 0]!;
        var empty = layer[3, 0]!;
        var hidden = layer[4, 0]!;
        artwork.CurrentFrame = sheet.GetFrame(0, 0);
        fog.EnableFog = true;
        collision.CollisionsEnabled = true;
        hidden.CurrentFrame = sheet.GetFrame(0, 0);
        hidden.Visible = false;

        // A custom grid tile has no public insertion API. Inject one only to
        // characterize the existing custom-Draw exemption without exposing storage.
        var cells = (SceneLayerTile[,])typeof(SceneLayer)
            .GetField("_sceneLayerTileArray", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(layer)!;

        cells[5, 0].Dispose();
        var custom = new CustomTile(layer) { sceneLayerCoordinates = new Point(5, 0) };
        cells[5, 0] = custom;
        var query = new Rectangle(0, 0, 96, 16);

        Assert.Equal(new IDrawable[] { artwork, fog, custom }, QueryBoth(layer, query));
        layer.ShowCollisionBoxes = true;
        Assert.Equal(new IDrawable[] { artwork, fog, collision, custom }, QueryBoth(layer, query));
        layer.ShowGridLines = true;
        Assert.Equal(new IDrawable[] { artwork, fog, collision, empty, custom }, QueryBoth(layer, query));
    }

    /// <summary>Preserves padded sprite selection and exact direct-drawing selection.</summary>
    [Fact]
    public void OrdinaryQueryUsesPaddedSpriteBoundsAndExactDrawingBounds()
    {
        using var host = new TestRenderSurfaceHost();
        using var scene = host.Scene;
        using var layer = scene.AddLayer(8, 2, 16, 16);
        var sprite = CreateSprite(layer, 1.5f, 0f);

        try
        {
            using var drawing = new DirectRectangle(Color.Red, host, layer, sprite.VisualBoundsWorld);
            var query = new Rectangle(0, 0, 16, 16);
            Assert.False(sprite.VisualBoundsWorld.IntersectsWith(query));
            Assert.Same(sprite, Assert.Single(QueryBoth(layer, query)));

            // Ordinary queries leave sprite visibility filtering to drawing;
            // wrapped queries filter visibility while creating instances.
            sprite.Visible = false;
            Assert.Same(sprite, Assert.Single(QueryBoth(layer, query)));

            sprite.SetPosition(new(4f, 0f));
            Assert.Empty(QueryBoth(layer, query));
        }
        finally
        {
            SpriteManager.Instance.RemoveImmediately(sprite);
        }
    }

    /// <summary>Uses rotated visual bounds, rather than the unrotated sprite rectangle.</summary>
    [Fact]
    public void OrdinaryQueryIncludesRotatedSpriteReachingIntoPaddedRange()
    {
        using var scene = new Scene();
        using var layer = scene.AddLayer(8, 4, 16, 16);
        var sprite = CreateSprite(layer, 2.5f, 0f);

        try
        {
            sprite.RenderSize = new Size(4, 40);
            sprite.Rotation = 90f;
            var query = new Rectangle(0, 0, 16, 16);
            var padded = new Rectangle(-17, -17, 50, 50);
            Assert.False(sprite.DrawLocationWorld.IntersectsWith(padded));
            Assert.True(sprite.VisualBoundsWorld.IntersectsWith(padded));
            Assert.Same(sprite, Assert.Single(QueryBoth(layer, query)));
        }
        finally
        {
            SpriteManager.Instance.RemoveImmediately(sprite);
        }
    }

    /// <summary>Preserves mixed ownership, visibility, z-order, and identity tie-breaking.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MixedQueriesPreserveMembershipAndOrdering(bool wrapped)
    {
        using var host = new TestRenderSurfaceHost();
        using var scene = host.Scene;
        using var layer = scene.AddLayer(2, 2, 16, 16);
        using var otherLayer = scene.AddLayer(2, 2, 16, 16);
        layer.WrapHorizontally = wrapped;
        layer.WrapVertically = wrapped;
        var tile = layer[0, 0]!;
        tile.EnableFog = true;

        foreach (var otherTile in layer.Where(candidate => !ReferenceEquals(candidate, tile)))
            otherTile.Visible = false;

        host.ViewManager.AddView(new Rectangle(0, 0, 32, 32));
        var view = host.ViewManager.Views[0];
        var sprite = CreateSprite(layer, 0f, 0f);
        var hiddenSprite = CreateSprite(layer, 0f, 0f);
        var foreignSprite = CreateSprite(otherLayer, 0f, 0f);

        try
        {
            sprite.ZOrder = 5;
            hiddenSprite.ZOrder = 6;
            hiddenSprite.Visible = false;
            var bounds = new Rectangle(2, 2, 4, 4);
            using var behind = new DirectRectangle(Color.Red, host, layer, bounds) { ZOrder = -5 };
            using var first = new DirectRectangle(Color.Red, host, layer, bounds) { ZOrder = 10 };
            using var second = new DirectRectangle(Color.Red, host, layer, bounds) { ZOrder = 10 };
            using var hidden = new DirectRectangle(Color.Red, host, layer, bounds) { Visible = false };
            using var foreign = new DirectRectangle(Color.Red, host, otherLayer, bounds);
            using var overlay = new DirectRectangle(Color.Red, host, view, bounds);
            var expected = new List<IDrawable> { behind, tile, sprite };

            if (!wrapped)
                expected.Add(hiddenSprite);

            expected.AddRange(new[] { first, second }.OrderBy(drawing => drawing.Id));
            var actual = QueryBoth(layer, new Rectangle(0, 0, 16, 16));
            Assert.Equal(expected, actual.Select(drawable => drawable is WrappedDrawable copy ? copy.Owner : drawable));
        }
        finally
        {
            SpriteManager.Instance.RemoveImmediately(sprite);
            SpriteManager.Instance.RemoveImmediately(hiddenSprite);
            SpriteManager.Instance.RemoveImmediately(foreignSprite);
        }
    }

    /// <summary>Retains transformed overhang selection and forwards the overhang flag.</summary>
    [Fact]
    public void OrdinaryQueryHonorsTransformedOverhangFlag()
    {
        using var scene = new Scene();
        using var layer = scene.AddLayer(1, 1, 96, 8);
        var tile = layer[0, 0]!;
        tile.EnableFog = true;
        tile.Transform = TileTransform.Rotate90;
        var query = new Rectangle(45, -40, 2, 2);
        Assert.True(tile.DrawLocationWorld.IntersectsWith(query));
        Assert.Same(tile, Assert.Single(QueryBoth(layer, query, includeOverhang: true)));
        Assert.Empty(QueryBoth(layer, query, includeOverhang: false));
    }

    /// <summary>Wrapped queries use artwork bounds even when overhang is disabled by the caller.</summary>
    [Fact]
    public void WrappedQueryKeepsArtworkOverhangRegardlessOfFlag()
    {
        using var bitmap = new SKBitmap(16, 32);
        using var sheet = new Tilesheet($"query-overhang-{Guid.NewGuid():N}", bitmap);
        sheet.DefaultRegion.TileSize = new Size(16, 32);
        sheet.DefaultRegion.Overhang = new Spacing(0, 16, 0, 0);
        using var scene = new Scene();
        using var layer = scene.AddLayer(1, 1, 16, 16);
        layer.WrapHorizontally = true;
        var tile = layer[0, 0]!;
        tile.CurrentFrame = sheet.GetFrame(0, 0);
        var query = new Rectangle(16, -12, 8, 8);

        foreach (bool includeOverhang in new[] { false, true })
        {
            var copy = Assert.IsType<WrappedDrawable>(Assert.Single(QueryBoth(layer, query, includeOverhang)));
            Assert.Same(tile, copy.Owner);
            Assert.Same(layer, copy.Layer);
            Assert.Equal(new PointF(16, 0), copy.Offset);
        }
    }

    /// <summary>Orders fixed tiles before sprites, then direct drawings by identity and offset.</summary>
    [Fact]
    public void WrappedQueryPreservesCanonicalOwnersAndTranslatedOrder()
    {
        using var host = new TestRenderSurfaceHost();
        using var scene = host.Scene;
        using var layer = scene.AddLayer(1, 1, 16, 16);
        layer.WrapHorizontally = true;
        layer.WrapVertically = true;
        var tile = layer[0, 0]!;
        tile.ZOrder = 5;
        var sprite = CreateSprite(layer, 0f, 0f);

        try
        {
            sprite.ZOrder = 5;
            using var first = new DirectRectangle(Color.Red, host, layer, new Rectangle(2, 2, 4, 4)) { ZOrder = 10 };
            using var second = new DirectRectangle(Color.Red, host, layer, new Rectangle(2, 2, 4, 4)) { ZOrder = 10 };
            var owners = new List<IDrawable> { tile, sprite };
            owners.AddRange(new[] { first, second }.OrderBy(drawing => drawing.Id));
            var expected = new List<(IDrawable Owner, PointF Offset)>();

            foreach (var owner in owners)
            {
                for (int y = -16; y <= 16; y += 16)
                {
                    for (int x = -16; x <= 16; x += 16)
                        expected.Add((owner, new PointF(x, y)));
                }
            }

            var actual = QueryBoth(layer, new Rectangle(-16, -16, 48, 48)).Cast<WrappedDrawable>().ToArray();
            Assert.Equal(expected, actual.Select(copy => (copy.Owner, copy.Offset)));
            Assert.All(actual, copy => Assert.Same(layer, copy.Layer));
            Assert.Null(tile.CurrentFrame.Tilesheet);
        }
        finally
        {
            SpriteManager.Instance.RemoveImmediately(sprite);
        }
    }

    /// <summary>Bitmap rendering continues to use the layer's ordinary virtual entry point.</summary>
    [Fact]
    public void BitmapRendererDispatchesThroughLayerOverride()
    {
        Engine.Instance.EngineDispatcher.BindToCurrentThread();
        Engine.Instance.EngineDispatcher.Drain();
        using var scene = new Scene();
        using var layer = new QueryTrackingLayer { ShowGridLines = true };
        scene.AddLayer(layer);
        using var host = new RenderSurfaceHost<BitmapBackbuffer>(new Adapter());
        using var backbuffer = host.Backbuffer;
        host.Bind(scene, false);
        host.RenderToBackbuffer(1);
        Assert.True(layer.OrdinaryCalls > 0);
        Assert.Equal(0, layer.DiagnosticCalls);
    }

    /// <summary>Recording selects the appropriate independent virtual query entry point.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecordingDispatchesThroughLayerOverride(bool diagnostics)
    {
        using var scene = new Scene();
        using var layer = new QueryTrackingLayer { ShowGridLines = true };
        scene.AddLayer(layer);
        using var host = new RenderSurfaceHost<GpuBackbuffer>(new Adapter());
        using var backbuffer = host.Backbuffer;
        host.Bind(scene, false);

        if (diagnostics)
            host.GpuRenderFrameDiagnosticsCalculated += _ => { };

        host.ProduceRenderFrameSnapshot(1);
        Assert.Equal(diagnostics ? 0 : 1, layer.OrdinaryCalls);
        Assert.Equal(diagnostics ? 1 : 0, layer.DiagnosticCalls);
    }

    /// <summary>Queries leave eligibility on the layer and recording still bypasses them for fixed grids.</summary>
    [Fact]
    public void RecordingRetainsFixedGridEligibilityAndStreaming()
    {
        using var scene = new Scene();
        using var layer = new QueryTrackingLayer();
        scene.AddLayer(layer);
        using var host = new RenderSurfaceHost<GpuBackbuffer>(new Adapter());
        using var backbuffer = host.Backbuffer;
        host.Bind(scene, false);
        Assert.True(layer.IsFixedGridSnapshotFastPathEligible);
        Assert.Empty(QueryBoth(layer, new Rectangle(0, 0, 32, 16)));
        Assert.True(layer.IsFixedGridSnapshotFastPathEligible);
        layer.ResetQueryCounts();

        host.ProduceRenderFrameSnapshot(1);
        Assert.Equal(0, layer.OrdinaryCalls);
        Assert.Equal(0, layer.DiagnosticCalls);

        layer[0, 0]!.EnableFog = true;
        Assert.False(layer.IsFixedGridSnapshotFastPathEligible);
        host.ProduceRenderFrameSnapshot(2);
        Assert.Equal(1, layer.OrdinaryCalls);

        layer[0, 0]!.EnableFog = false;
        Assert.True(layer.IsFixedGridSnapshotFastPathEligible);
        layer.ResetQueryCounts();
        host.ProduceRenderFrameSnapshot(3);
        Assert.Equal(0, layer.OrdinaryCalls);
        Assert.Equal(0, layer.DiagnosticCalls);
    }

    private static List<IDrawable> QueryBoth(SceneLayer layer, Rectangle query, bool includeOverhang = true)
    {
        var ordinary = layer.GetDrawablesInWorldRect(query, includeOverhang);
        var diagnostic = layer.GetDrawablesInWorldRectWithDiagnostics(query, out long sortTicks, includeOverhang);
        Assert.InRange(sortTicks, 0, long.MaxValue);
        Assert.Equal(ordinary.Count, diagnostic.Count);

        for (int i = 0; i < ordinary.Count; i++)
        {
            if (ordinary[i] is WrappedDrawable expected)
            {
                var actual = Assert.IsType<WrappedDrawable>(diagnostic[i]);
                Assert.Same(expected.Owner, actual.Owner);
                Assert.Same(expected.Layer, actual.Layer);
                Assert.Equal(expected.Offset, actual.Offset);
            }
            else
            {
                Assert.Same(ordinary[i], diagnostic[i]);
            }
        }

        return ordinary;
    }

    private static Sprite CreateSprite(SceneLayer layer, float x, float y)
    {
        var sprite = SpriteManager.Instance.CreateSprite(layer, default);
        sprite.RenderSize = new Size(4, 4);
        sprite.HorizAlign = HorizontalAlignment.Left;
        sprite.VertAlign = VerticalAlignment.Top;
        sprite.Visible = true;
        sprite.SetPosition(new(x, y));
        return sprite;
    }

    private sealed class CustomTile(SceneLayer layer) : SceneLayerTile(layer);

    private sealed class QueryTrackingLayer() : SceneLayer(2, 1, 16, 16)
    {
        internal int OrdinaryCalls { get; private set; }
        internal int DiagnosticCalls { get; private set; }

        internal void ResetQueryCounts()
        {
            OrdinaryCalls = 0;
            DiagnosticCalls = 0;
        }

        internal override List<IDrawable> GetDrawablesInWorldRect(Rectangle worldRect, bool includeOverhang = true)
        {
            OrdinaryCalls++;
            return base.GetDrawablesInWorldRect(worldRect, includeOverhang);
        }

        internal override List<IDrawable> GetDrawablesInWorldRectWithDiagnostics(
            Rectangle worldRect,
            out long sortTicks,
            bool includeOverhang = true)
        {
            DiagnosticCalls++;
            return base.GetDrawablesInWorldRectWithDiagnostics(worldRect, out sortTicks, includeOverhang);
        }
    }

    private sealed class Adapter() : RenderSurfaceAdapterBase(64, 64)
    {
        /// <inheritdoc />
        public override void Present(SKImage image, SKRectI source, SKRect destination)
        {
        }
    }
}
