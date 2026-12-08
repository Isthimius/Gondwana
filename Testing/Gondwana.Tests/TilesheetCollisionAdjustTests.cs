using System.Drawing;
using Gondwana.Drawing;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Physics.Collisions;
using Gondwana.Scenes;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace Gondwana.Tests;

/// <summary>
/// Verifies region, frame, tile, cache-facing, and GTS collision-adjust behavior.
/// </summary>
[Collection("SpriteManager")]
public sealed class TilesheetCollisionAdjustTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(
        Path.GetTempPath(),
        $"GondwanaCollisionAdjustTests_{Guid.NewGuid():N}");

    /// <summary>
    /// Initializes a new test fixture.
    /// </summary>
    public TilesheetCollisionAdjustTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    /// <summary>
    /// Verifies that positive collision adjustments inset all four edges.
    /// </summary>
    [Fact]
    public void ApplyTo_PositiveValuesInsetAllEdges()
    {
        var adjust = new CollisionAdjust(
            top: 3,
            bottom: 2,
            left: 4,
            right: 1);

        var result = adjust.ApplyTo(
            new Rectangle(
                10,
                20,
                30,
                40));

        Assert.Equal(
            new Rectangle(
                14,
                23,
                25,
                35),
            result);
    }

    /// <summary>
    /// Verifies that negative collision adjustments expand all four edges.
    /// </summary>
    [Fact]
    public void ApplyTo_NegativeValuesExpandAllEdges()
    {
        var adjust = new CollisionAdjust(
            top: -3,
            bottom: -2,
            left: -4,
            right: -1);

        var result = adjust.ApplyTo(
            new Rectangle(
                10,
                20,
                30,
                40));

        Assert.Equal(
            new Rectangle(
                6,
                17,
                35,
                45),
            result);
    }

    [Theory]
    [InlineData(8, 8, 0, 0, 16, 0)]
    [InlineData(10, 10, 0, 0, 16, 0)]
    [InlineData(0, 0, 8, 8, 0, 16)]
    [InlineData(0, 0, 10, 10, 0, 16)]
    [InlineData(10, 10, 10, 10, 0, 0)]
    public void ApplyTo_InsetsThatConsumeTheBoundsProduceAnEmptyArea(
        int top,
        int bottom,
        int left,
        int right,
        int width,
        int height)
    {
        var adjust = new CollisionAdjust(top, bottom, left, right);
        var result = adjust.ApplyTo(new Rectangle(100, 200, 16, 16));

        Assert.Equal(new Rectangle(100 + left, 200 + top, width, height), result);
        _ = Aabb.FromRectangle(result);
    }

    [Theory]
    [InlineData(16, 16, 10, 3, 3)]
    [InlineData(50, 50, 10, 10, 10)]
    [InlineData(100, 25, 10, 20, 5)]
    [InlineData(16, 16, -10, -3, -3)]
    [InlineData(25, 25, 1, 1, 1)]
    [InlineData(25, 25, -1, -1, -1)]
    [InlineData(29, 29, 25, 15, 15)]
    [InlineData(29, 29, -25, -15, -15)]
    public void SpriteCollisionInsetsScaleFromSourceFramePixels(
        int width, int height, int inset, int insetX, int insetY)
    {
        using var sheet = TilesheetRegistry.Instance.LoadFromBitmap(
            "scaled-insets-" + Guid.NewGuid(), new SKBitmap(50, 50));
        sheet.DefaultRegion.TileSize = new Size(50, 50);
        var frame = sheet.GetFrame(0, 0);
        var adjustment = new CollisionAdjust(inset, inset, inset, inset);
        frame.CollisionAdjust = adjustment;
        using var scene = new Scene();
        var layer = scene.AddLayer(8, 8, 16, 16);
        var sprite = SpriteManager.Instance.CreateSprite(layer, frame);

        try
        {
            sprite.RenderSize = new Size(width, height);
            var visual = sprite.DrawLocationWorld;
            Assert.Equal(new Rectangle(
                visual.X + insetX, visual.Y + insetY,
                Math.Max(0, width - 2 * insetX), Math.Max(0, height - 2 * insetY)), sprite.CollisionArea);
            Assert.Equal(adjustment, sprite.AdjustCollisionArea);
            Assert.Equal(adjustment, frame.CollisionAdjust);
        }
        finally
        {
            SpriteManager.Instance.Remove(sprite);
        }
    }

    [Fact]
    public void ResizeAndPulseScaleCollisionOnceWithoutRewritingSourceInsets()
    {
        using var sheet = TilesheetRegistry.Instance.LoadFromBitmap(
            "resize-insets-" + Guid.NewGuid(), new SKBitmap(50, 50));
        sheet.DefaultRegion.TileSize = new Size(50, 50);
        using var scene = new Scene();
        var sprite = SpriteManager.Instance.CreateSprite(scene.AddLayer(8, 8, 50, 50), sheet.GetFrame(0, 0));
        var adjustment = new CollisionAdjust(10, 10, 0, 0);
        sprite.AdjustCollisionArea = adjustment;

        try
        {
            sprite.ResizeTo(new Size(16, 16), 1);
            sprite.AdvanceResize(.5f);
            Assert.Equal(new Size(33, 19), sprite.CollisionArea.Size);
            sprite.AdvanceResize(.5f);
            Assert.Equal(new Size(16, 10), sprite.CollisionArea.Size);
            Assert.Equal(adjustment, sprite.AdjustCollisionArea);
            sprite.PulseTo(new Size(100, 100), 1, 1);
            sprite.AdvanceResize(1);
            Assert.Equal(new Size(100, 60), sprite.CollisionArea.Size);
            sprite.AdvanceResize(.5f);
            Assert.Equal(new Size(58, 34), sprite.CollisionArea.Size);
            sprite.StopPulse();
            Assert.Equal(new Size(16, 10), sprite.CollisionArea.Size);
            Assert.Equal(adjustment, sprite.AdjustCollisionArea);
        }
        finally
        {
            SpriteManager.Instance.Remove(sprite);
        }
    }

    [Theory]
    [InlineData(TileTransform.Identity, 4, 8, 2, 5)]
    [InlineData(TileTransform.Rotate90, 2, 5, 8, 4)]
    [InlineData(TileTransform.FlipHorizontal, 4, 8, 5, 2)]
    public void FixedTileCollisionInsetsScaleAndFollowOrientation(
        TileTransform transform, int top, int bottom, int left, int right)
    {
        using var sheet = TilesheetRegistry.Instance.LoadFromBitmap(
            "fixed-insets-" + Guid.NewGuid(), new SKBitmap(50, 100));
        sheet.DefaultRegion.TileSize = new Size(50, 100);
        var frame = sheet.GetFrame(0, 0);
        var adjustment = new CollisionAdjust(10, 20, 5, 15);
        frame.CollisionAdjust = adjustment;
        using var scene = new Scene();
        var tile = scene.AddLayer(1, 1, 16, 40)[0, 0]!;
        tile.CurrentFrame = frame;
        tile.Transform = transform;
        Assert.Equal(new CollisionAdjust(top, bottom, left, right), tile.EffectiveCollisionAdjust);
        Assert.Equal(adjustment, tile.AdjustCollisionArea);
        Assert.Equal(adjustment, frame.CollisionAdjust);
    }

    [Theory]
    [InlineData(false, 16, 30)]
    [InlineData(true, 16, 30)]
    [InlineData(false, 29, 25)]
    [InlineData(true, 29, 25)]
    public void SpriteWithExhaustedFrameInsetsSkipsCollisionsUntilTheInsetsChange(bool wrapped, int renderSize, int inset)
    {
        using var sheet = TilesheetRegistry.Instance.LoadFromBitmap(
            "oversized-insets-" + Guid.NewGuid(),
            new SKBitmap(50, 50));
        sheet.DefaultRegion.TileSize = new Size(50, 50);
        var frame = sheet.GetFrame(0, 0);
        frame.CollisionAdjust = new CollisionAdjust(inset, inset, 0, 0);
        frame.CollisionType = TileCollisionType.Blocking;
        using var scene = new Scene();
        var layer = scene.AddLayer(8, 8, 16, 16);
        layer.WrapHorizontally = wrapped;
        layer.WrapVertically = wrapped;
        var sprite = SpriteManager.Instance.CreateSprite(layer, frame);

        try
        {
            sprite.RenderSize = new Size(renderSize, renderSize);
            sprite.SetPosition(new System.Numerics.Vector2(2, 2));
            sprite.Collider!.CollisionGroup = sprite.Collider.CollidesWith = 1;
            var tile = layer[2, 2]!;
            tile.CurrentFrame = frame;
            tile.AdjustCollisionArea = CollisionAdjust.None;
            tile.Collider!.CollisionGroup = tile.Collider.CollidesWith = 1;
            var instances = new List<ColliderInstance>();
            var position = sprite.SceneLayerCoordinates;
            Assert.Equal(0, sprite.CollisionArea.Height);

            // Empty dynamic bounds must neither fault resolution nor appear in queries,
            // including translated instances on wrapped layers.
            layer.CollisionResolver.Resolve();
            Assert.Equal(position, sprite.SceneLayerCoordinates);
            layer.ColliderRegistry.QueryInstances(tile.Collider.BoundsWorldPx, 1, 1, instances, tile.Collider);
            Assert.Empty(instances);
            layer.ColliderRegistry.QueryInstances(sprite.Collider.BoundsWorldPx, 1, 1, instances);
            Assert.Empty(instances);

            sprite.AdjustCollisionArea = new CollisionAdjust(10, 10, 0, 0);
            layer.ColliderRegistry.QueryInstances(tile.Collider.BoundsWorldPx, 1, 1, instances, tile.Collider);
            Assert.Contains(instances, instance => ReferenceEquals(instance.Collider, sprite.Collider));
            layer.CollisionResolver.Resolve();
            Assert.NotEqual(position, sprite.SceneLayerCoordinates);
        }
        finally
        {
            SpriteManager.Instance.Remove(sprite);
        }
    }

    /// <summary>
    /// Verifies that changing the region default updates inheriting frames while preserving
    /// explicit frame overrides and their cached metadata.
    /// </summary>
    [Fact]
    public void RegionCollisionAdjust_UpdatesInheritedFramesAndPreservesOverrides()
    {
        using var tilesheet = CreateRuntimeTilesheet();
        var region = tilesheet.DefaultRegion;

        var initial = new CollisionAdjust(
            1,
            1,
            2,
            2);

        region.CollisionAdjust = initial;

        Assert.Equal(initial, tilesheet.GetFrame(0, 0).CollisionAdjust);
        Assert.Equal(initial, tilesheet.GetFrame(1, 0).CollisionAdjust);

        var frameOverride = new CollisionAdjust(
            3,
            3,
            4,
            4);

        var secondFrame = tilesheet.GetFrame(1, 0);
        secondFrame.CollisionAdjust = frameOverride;

        Assert.Equal(frameOverride, tilesheet.GetFrame(1, 0).CollisionAdjust);

        Assert.Equal(
            frameOverride.ApplyTo(
                new Rectangle(
                    0,
                    0,
                    16,
                    16)),
            tilesheet.GetFrame(1, 0).CollisionArea);

        var replacementDefault = new CollisionAdjust(
            5,
            5,
            6,
            6);

        region.CollisionAdjust = replacementDefault;

        Assert.Equal(replacementDefault, tilesheet.GetFrame(0, 0).CollisionAdjust);
        Assert.Equal(frameOverride, tilesheet.GetFrame(1, 0).CollisionAdjust);

        Assert.Equal(
            frameOverride.ApplyTo(
                new Rectangle(
                    0,
                    0,
                    16,
                    16)),
            tilesheet.GetFrame(1, 0).CollisionArea);
    }

    /// <summary>
    /// Verifies that assigning a frame value creates an explicit override even when the
    /// value currently equals the region default, and that the override can be cleared.
    /// </summary>
    [Fact]
    public void FrameCollisionAdjust_EqualToRegionDefault_RemainsIndependentUntilCleared()
    {
        using var tilesheet = CreateRuntimeTilesheet();
        var region = tilesheet.DefaultRegion;

        var initialDefault = new CollisionAdjust(
            1,
            1,
            2,
            2);

        region.CollisionAdjust = initialDefault;

        var frame = tilesheet.GetFrame(1, 0);
        frame.CollisionAdjust = initialDefault;

        Assert.True(frame.HasCollisionAdjustOverride);

        var replacementDefault = new CollisionAdjust(
            3,
            3,
            4,
            4);

        region.CollisionAdjust = replacementDefault;

        Assert.Equal(initialDefault, frame.CollisionAdjust);
        Assert.True(frame.ClearCollisionAdjustOverride());
        Assert.False(frame.HasCollisionAdjustOverride);
        Assert.Equal(replacementDefault, frame.CollisionAdjust);
    }

    /// <summary>
    /// Verifies that a tile initially inherits its frame adjustment, remains static by default,
    /// and follows subsequent frame adjustments when explicitly enabled.
    /// </summary>
    [Fact]
    public void Tile_FrameCollisionMode_CanRemainStaticOrFollowFrames()
    {
        using var tilesheet = CreateRuntimeTilesheet();
        var region = tilesheet.DefaultRegion;

        var firstAdjust = new CollisionAdjust(
            1,
            1,
            2,
            2);

        var secondAdjust = new CollisionAdjust(
            3,
            3,
            4,
            4);

        region.SetFrameCollisionAdjust(0, 0, firstAdjust);
        region.SetFrameCollisionAdjust(1, 0, secondAdjust);

        using var layer = new SceneLayer(
            1,
            1,
            16,
            16);

        var sprite = new Sprite(layer, tilesheet.GetFrame(0, 0));

        try
        {
            Assert.Equal(firstAdjust, sprite.AdjustCollisionArea);
            Assert.False(sprite.AdjustCollisionAreaByFrame);

            sprite.CurrentFrame = tilesheet.GetFrame(1, 0);
            Assert.Equal(firstAdjust, sprite.AdjustCollisionArea);

            sprite.AdjustCollisionAreaByFrame = true;
            Assert.Equal(secondAdjust, sprite.AdjustCollisionArea);

            sprite.CurrentFrame = tilesheet.GetFrame(0, 0);
            Assert.Equal(firstAdjust, sprite.AdjustCollisionArea);
        }
        finally
        {
            SpriteManager.Instance.RemoveImmediately(sprite);
        }
    }

    /// <summary>
    /// Verifies GTS region and per-frame values round-trip through JSON.
    /// </summary>
    [Fact]
    public void GtsJson_RoundTripsRegionAndFrameCollisionAdjustments()
    {
        var regionAdjust = new CollisionAdjust(
            1,
            1,
            2,
            2);

        var frameAdjust = new CollisionAdjust(
            3,
            3,
            4,
            4);

        var definition = new TilesheetDefinition
        {
            Name = "Sheet",
            Image = new TilesheetImageDefinition { FilePath = "sheet.png" },
            Regions =
            [
                new TilesheetRegionDefinition
                {
                    Name = TilesheetRegion.DefaultRegionName,
                    Area = new Rectangle(
                        0,
                        0,
                        32,
                        16),
                    TileSize = new Size(16, 16),
                    CollisionAdjust = regionAdjust,
                    Frames =
                    [
                        new TilesheetFrameDefinition
                        {
                            XTile = 0,
                            YTile = 0,
                            CollisionAdjust = regionAdjust
                        },
                        new TilesheetFrameDefinition
                        {
                            XTile = 1,
                            YTile = 0,
                            CollisionAdjust = frameAdjust
                        }
                    ]
                }
            ]
        };

        var json = TilesheetDefinitionSerializer.Instance.ToJson(definition);
        var loaded = TilesheetDefinitionSerializer.Instance.FromJson(json);
        var loadedRegion = Assert.Single(loaded.Regions);

        Assert.Equal(regionAdjust, loadedRegion.CollisionAdjust);
        Assert.Equal(2, loadedRegion.Frames.Count);

        Assert.Equal(
            frameAdjust,
            loadedRegion.Frames[1].CollisionAdjust.GetValueOrDefault());
    }

    /// <summary>
    /// Verifies older GTS JSON without collision properties receives zero-value defaults.
    /// </summary>
    [Fact]
    public void GtsJson_WithoutCollisionMetadata_UsesCompatibleDefaults()
    {
        var definition = new TilesheetDefinition
        {
            Name = "Legacy",
            Image = new TilesheetImageDefinition
            {
                FilePath = "legacy.png"
            },
            Regions =
            [
                new TilesheetRegionDefinition
                {
                    Name = TilesheetRegion.DefaultRegionName,
                    Area = new Rectangle(
                        0,
                        0,
                        16,
                        16),
                    TileSize = new Size(16, 16)
                }
            ]
        };

        // Generate structurally valid GTS JSON using the real serializer, then
        // remove metadata that would not exist in an older definition file.
        var jsonObject = JObject.Parse(
            TilesheetDefinitionSerializer.Instance.ToJson(definition));

        var regionObject = Assert.IsType<JObject>(
            jsonObject[nameof(TilesheetDefinition.Regions)]![0]);

        regionObject.Remove(
            nameof(TilesheetRegionDefinition.CollisionAdjust));

        regionObject.Remove(
            nameof(TilesheetRegionDefinition.CollisionType));

        regionObject.Remove(
            nameof(TilesheetRegionDefinition.Frames));

        var loaded = TilesheetDefinitionSerializer.Instance.FromJson(
            jsonObject.ToString());

        var region = Assert.Single(loaded.Regions);

        Assert.Equal(
            CollisionAdjust.None,
            region.CollisionAdjust);

        Assert.Equal(
            TileCollisionType.None,
            region.CollisionType);

        Assert.Empty(region.Frames);
    }

    /// <summary>
    /// Verifies that GTS loading distinguishes inheritance from an explicit override
    /// whose value happens to equal the current region default.
    /// </summary>
    [Fact]
    public void FromDefinition_PreservesExplicitOverrideEqualToRegionDefault()
    {
        var imagePath = Path.Combine(_tempDir, "equal-override.png");

        using (var bitmap = new SKBitmap(32, 16))
        using (var image = SKImage.FromBitmap(bitmap))
        using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
        {
            File.WriteAllBytes(imagePath, data.ToArray());
        }

        var regionAdjust = new CollisionAdjust(
            1,
            1,
            2,
            2);

        var definition = new TilesheetDefinition
        {
            Name = "Sheet",
            Image = new TilesheetImageDefinition { FilePath = imagePath },
            Regions =
            [
                new TilesheetRegionDefinition
                {
                    Name = TilesheetRegion.DefaultRegionName,
                    Area = new Rectangle(
                        0,
                        0,
                        32,
                        16),
                    TileSize = new Size(16, 16),
                    CollisionAdjust = regionAdjust,
                    Frames =
                    [
                        new TilesheetFrameDefinition
                        {
                            XTile = 0,
                            YTile = 0
                        },
                        new TilesheetFrameDefinition
                        {
                            XTile = 1,
                            YTile = 0,
                            CollisionAdjust = regionAdjust
                        }
                    ]
                }
            ]
        };

        using var tilesheet = TilesheetFactory.FromDefinition(definition);
        var region = tilesheet.DefaultRegion;

        Assert.False(region.TryGetFrameCollisionAdjustOverride(0, 0, out _));
        Assert.True(region.TryGetFrameCollisionAdjustOverride(1, 0, out _));

        var replacementDefault = new CollisionAdjust(
            3,
            3,
            4,
            4);

        region.CollisionAdjust = replacementDefault;

        Assert.Equal(replacementDefault, tilesheet.GetFrame(0, 0).CollisionAdjust);
        Assert.Equal(regionAdjust, tilesheet.GetFrame(1, 0).CollisionAdjust);
    }

    /// <summary>
    /// Verifies runtime-to-GTS conversion preserves inherited values and explicit
    /// frame-level overrides as distinct states.
    /// </summary>
    [Fact]
    public void FromTilesheet_PreservesInheritedAndExplicitFrameAdjustments()
    {
        var imagePath = Path.Combine(_tempDir, "sheet.png");

        using (var bitmap = new SKBitmap(32, 16))
        using (var image = SKImage.FromBitmap(bitmap))
        using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
        {
            File.WriteAllBytes(imagePath, data.ToArray());
        }

        using var tilesheet = TilesheetFactory.FromImageFile("Sheet", imagePath);
        var region = tilesheet.DefaultRegion;
        region.TileSize = new Size(16, 16);

        region.CollisionAdjust = new CollisionAdjust(
            1,
            1,
            2,
            2);

        region.SetFrameCollisionAdjust(
            1,
            0,
            new CollisionAdjust(
                3,
                3,
                4,
                4));

        var definition = TilesheetDefinitionSerializer.Instance.FromTilesheet(tilesheet);
        var serializedRegion = Assert.Single(definition.Regions);

        Assert.Equal(2, serializedRegion.Frames.Count);
        Assert.Null(serializedRegion.Frames[0].CollisionAdjust);

        Assert.Equal(
            region.GetFrameCollisionAdjust(1, 0),
            serializedRegion.Frames[1].CollisionAdjust.GetValueOrDefault());
    }

    private static Tilesheet CreateRuntimeTilesheet()
    {
        var bitmap = new SKBitmap(32, 16);
        var tilesheet = TilesheetFactory.FromBitmap("CollisionSheet", bitmap);
        tilesheet.DefaultRegion.TileSize = new Size(16, 16);
        return tilesheet;
    }
}
