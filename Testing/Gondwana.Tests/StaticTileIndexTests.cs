using System.Drawing;
using Gondwana.Drawing;
using Gondwana.Drawing.Coordinates;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Physics.Collisions;
using Gondwana.Scenes;
using SkiaSharp;

namespace Gondwana.Tests;

public sealed class StaticTileIndexTests
{
    [Fact]
    public void EntirelyCustomStaticSetRetainsLiveBoundsAndOrder()
    {
        using var scene = new Scene();
        var layer = scene.AddLayer(1, 1);
        var area = new Aabb(0, 0, 64, 64);
        var custom = new Box(new Rectangle(90, 0, 8, 8), true);
        layer.ColliderRegistry.Register(custom);

        for (int i = 0; i < 40; i++)
            layer.ColliderRegistry.Register(new Box(new Rectangle(i, 0, 8, 8), true));

        Check(layer, area);
        custom.TranslateWorldPx(-90, 0);
        Check(layer, area);
        Check(layer, area, custom);
    }

    [Fact]
    public void LocalQueriesPreserveRegistryOrderMasksAndExactBoundsAfterEdits()
    {
        using var scene = new Scene();
        var layer = CreateLayer(scene);
        var registry = layer.ColliderRegistry;
        var custom = new Box(new Rectangle(-32, -32, 36, 50), true);
        registry.Register(custom);
        var moving = new Box(new Rectangle(12, 12, 64, 64), false);
        registry.Register(moving);
        var large = layer[0, 0]!;
        var removed = layer[4, 2]!;
        Check(layer, new Aabb(-64, -64, 64, 64));
        large.AdjustCollisionArea = new CollisionAdjust(-120, -100, -125, -160);
        Check(layer, new Aabb(-91, -91, -80, -80));
        Check(layer, new Aabb(-64, -64, 128, 128));
        removed.CollisionsEnabled = false;
        Check(layer, new Aabb(0, 0, 192, 128));
        removed.CollisionsEnabled = true;
        Check(layer, new Aabb(0, 0, 192, 128));
        removed.Collider!.CollidesWith = 2;
        large.Collider!.CollisionGroup = 2;
        Check(layer, new Aabb(0, 0, 192, 128), moving);
        custom.TranslateWorldPx(290, 30);
        moving.TranslateWorldPx(246, 0);
        Check(layer, new Aabb(255, 0, 345, 65));
        registry.Unregister(custom);
        Check(layer, new Aabb(255, 0, 345, 65));
        Check(layer, new Aabb(-100000, -100000, 100000, 100000));
    }

    [Fact]
    public void IndexTracksLiveTileGeometryAndProjectionChanges()
    {
        using var bitmap = new SKBitmap(64, 32);
        using var sheet = new Tilesheet($"collisions-{Guid.NewGuid():N}", bitmap);
        sheet.DefaultRegion.TileSize = new Size(32, 32);
        using var scene = new Scene();
        var layer = CreateLayer(scene);
        var tile = layer[0, 0]!;
        var left = new Aabb(-95, 0, -90, 5);
        Check(layer, left);
        tile.CurrentFrame = sheet.GetFrame(0, 0);
        Check(layer, left);
        sheet.DefaultRegion.Overhang = new Spacing(110, 0, 0, 0);
        Check(layer, left);
        tile.Transform = TileTransform.Rotate90;
        Check(layer, left);
        Check(layer, new Aabb(0, -95, 5, -90));
        tile.Transform = TileTransform.Identity;
        tile.CurrentFrame = default;
        Check(layer, left);
        layer.OriginPx = new Point(160, 96);
        Check(layer, new Aabb(-160, -96, -128, -64));
        layer.SetTileSize(48, 24);
        Check(layer, new Aabb(60, 25, 149, 102));

        var random = new Random(731);

        foreach (var projection in Enum.GetValues<CoordinateSystemTypes>())
        {
            layer.CoordinateSystemType = projection;

            for (int i = 0; i < 25; i++)
            {
                float x = random.Next(-300, 200) + 0.5f;
                float y = random.Next(-150, 100) - 0.25f;
                Check(layer, new Aabb(x, y, x + 85, y + 34));
            }
        }
    }

    [Fact]
    public void ResolutionCanBeSuspendedWithoutHidingOrUnregisteringColliders()
    {
        using var scene = new Scene();
        var layer = CreateLayer(scene);
        var mover = new Box(new Rectangle(2, 2, 12, 12), false);
        layer.ColliderRegistry.Register(mover);
        int hits = 0;
        layer.CollisionResolver.SolidOverlap += (_, _, _) => hits++;
        layer.CollisionResolver.TriggerOverlap += (_, _, _) => hits++;
        Assert.True(layer.CollisionResolutionEnabled);
        layer.CollisionResolutionEnabled = false;
        var original = mover.CollisionArea;
        layer.CollisionResolver.Resolve();
        Assert.Equal(0, hits);
        Assert.Equal(original, mover.CollisionArea);
        var results = new List<ICollider>();
        layer.ColliderRegistry.QueryAabb(mover.BoundsWorldPx, 1, 1, results, mover);
        Assert.Same(layer[0, 0]!.Collider, Assert.Single(results));

        mover.ResponseType = CollisionResponseType.Trigger;
        layer.CollisionResolver.Resolve();
        Assert.Equal(0, hits);
        layer.Visible = false;
        layer.CollisionResolutionEnabled = true;
        layer.CollisionResolver.Resolve();
        Assert.Equal(1, hits);
        Assert.Equal(original, mover.CollisionArea);
        mover.ResponseType = CollisionResponseType.Solid;
        layer.CollisionResolver.Resolve();
        Assert.Equal(2, hits);
        Assert.NotEqual(original, mover.CollisionArea);
    }

    private static SceneLayer CreateLayer(Scene scene)
    {
        var layer = scene.AddLayer(12, 8, 32, 32);

        foreach (SceneLayerTile tile in layer)
        {
            tile.CollisionsEnabled = true;
            tile.Collider!.CollisionGroup = 1;
            tile.Collider.CollidesWith = 1;
        }

        return layer;
    }

    private static void Check(SceneLayer layer, Aabb area, ICollider? ignore = null)
    {
        var registry = layer.ColliderRegistry;
        var expected = registry.StaticColliders.Concat(registry.DynamicColliders)
            .Where(c => !ReferenceEquals(c, ignore) && (c.CollisionGroup & 1) != 0 && (c.CollidesWith & 1) != 0)
            .Where(c => c.BoundsWorldPx.Width > 0 && c.BoundsWorldPx.Height > 0 && area.Intersects(c.BoundsWorldPx))
            .Select(c => new ColliderInstance(c, c.BoundsWorldPx))
            .ToArray();
        var actual = new List<ColliderInstance>();
        registry.QueryInstances(area, 1, 1, actual, ignore);
        Assert.Equal(expected, actual);
    }

    private sealed class Box(Rectangle bounds, bool isStatic) : ICollider, ICollisionMovableEntity
    {
        public Aabb BoundsWorldPx => Aabb.FromRectangle(CollisionArea);
        public ICollisionEntity Owner => this;
        public bool IsStatic { get; } = isStatic;
        public int CollisionGroup { get; set; } = 1;
        public int CollidesWith { get; set; } = 1;
        public CollisionResponseType ResponseType { get; set; } = CollisionResponseType.Solid;
        public Rectangle CollisionArea { get; private set; } = bounds;

        public void TranslateWorldPx(int dx, int dy)
        {
            var next = CollisionArea;
            next.Offset(dx, dy);
            CollisionArea = next;
        }

        public void CancelVelocityComponent(bool cancelX, bool cancelY)
        {
        }
    }
}
