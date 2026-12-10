using System.Drawing;
using Gondwana.Drawing;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Direct;
using Gondwana.Drawing.Direct.Particles;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Extensibility;
using Gondwana.Physics.Collisions;
using Gondwana.Rendering;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using Gondwana.Timers;
using SkiaSharp;

namespace Gondwana.Tests;

[Collection("Global engine state")]
public sealed class RuntimeCollectionEncapsulationTests : IDisposable
{
    private readonly Scene _scene = new();
    private readonly Tilesheet _sheet = TilesheetRegistry.Instance.LoadFromBitmap(
        "collection-" + Guid.NewGuid(), new SKBitmap(48, 16));
    private readonly List<Sprite> _sprites = [];
    private readonly List<Cycle> _cycles = [];
    private readonly SceneLayer _layer;

    public RuntimeCollectionEncapsulationTests()
    {
        _sheet.DefaultRegion.TileSize = new Size(16, 16);
        _layer = _scene.AddLayer(3, 1, 16, 16);
    }

    [Fact]
    public void SpriteSnapshotsCannotMutateMembershipAndRemainDetached()
    {
        var sprite = CreateSprite();
        var snapshot = SpriteManager.Instance.AllSprites;
        Assert.Throws<NotSupportedException>(() => ((IList<Sprite>)snapshot).Remove(sprite));
        var added = CreateSprite();
        Assert.DoesNotContain(snapshot, item => ReferenceEquals(item, added));
        var copy = snapshot.ToList();
        copy.Clear();
        Assert.True(SpriteManager.Instance.Contains(sprite));
        Assert.True(SpriteManager.Instance.Contains(added));
        sprite.Rotation = 45;
        sprite.Visible = false;
        Assert.Equal(45, sprite.Rotation);
        Assert.False(sprite.Visible);
    }

    [Fact]
    public void ImmediateRemovalCleansAnimationCollisionAndCompositeExactlyOnce()
    {
        var sprite = CreateSprite();
        var cycle = CreateCycle("immediate");
        sprite.TileAnimator.StartAnimation(cycle.CycleKey);
        sprite.CollisionsEnabled = true;
        var collider = sprite.Collider!;
        var composite = new CompositeSprite(sprite);
        int disposing = 0;
        sprite.Disposing += disposed =>
        {
            disposing++;
            Assert.False(SpriteManager.Instance.Contains(sprite));
            Assert.False(SpriteManager.Instance.RemoveImmediately(sprite));
        };

        Assert.True(SpriteManager.Instance.RemoveImmediately(sprite));
        Assert.False(SpriteManager.Instance.RemoveImmediately(sprite));
        sprite.Dispose();

        Assert.Equal(1, disposing);
        Assert.Empty(composite.Children);
        Assert.DoesNotContain(AnimationManager.Instance.AnimatingTiles, item => ReferenceEquals(item, sprite));
        Assert.DoesNotContain(collider, _layer.ColliderRegistry.DynamicColliders);
        sprite.TileAnimator.StartAnimation();
        Assert.False(sprite.TileAnimator.IsCycling);
    }

    [Fact]
    public void DeferredRemovalWaitsForMovementAndDisposesOutsideTheMembershipLock()
    {
        var sprite = CreateSprite();
        using var inspected = new ManualResetEventSlim();
        Thread? reader = null;
        sprite.Disposing += disposed =>
        {
            reader = new Thread(() =>
            {
                _ = SpriteManager.Instance.Count;
                inspected.Set();
            });

            reader.Start();
            Assert.True(inspected.Wait(TimeSpan.FromSeconds(5)));
        };

        SpriteManager.Instance.Remove(sprite);
        Assert.True(SpriteManager.Instance.Contains(sprite));
        Assert.False(sprite.IsDisposed);
        SpriteManager.Instance.MoveSprites(HighResTimer.GetCurrentTick());
        reader?.Join();

        Assert.False(SpriteManager.Instance.Contains(sprite));
        Assert.True(sprite.IsDisposed);
    }

    [Fact]
    public void ThrowingDisposalStillCleansOwnedResourcesAndOtherPendingSprites()
    {
        var first = CreateSprite();
        var second = CreateSprite();
        first.CollisionsEnabled = true;
        var collider = first.Collider!;
        first.Disposing += _ => throw new InvalidOperationException("callback");
        first.Dispose();
        second.Dispose();

        Assert.Throws<AggregateException>(() => SpriteManager.Instance.MoveSprites(HighResTimer.GetCurrentTick()));

        Assert.True(first.IsDisposed);
        Assert.True(second.IsDisposed);
        Assert.False(SpriteManager.Instance.Contains(first));
        Assert.False(SpriteManager.Instance.Contains(second));
        Assert.DoesNotContain(collider, _layer.ColliderRegistry.DynamicColliders);
    }

    [Fact]
    public void MovementCallbacksCanRemoveAndCreateWithoutSkippingOrAdvancingNewSprites()
    {
        var first = CreateSprite();
        var last = CreateSprite();
        Sprite? added = null;
        first.Movement.SetVelocity(new System.Numerics.Vector2(1000, 0));
        last.Movement.SetVelocity(new System.Numerics.Vector2(1000, 0));
        first.SpriteMoved += _ =>
        {
            SpriteManager.Instance.RemoveImmediately(first);
            added = CreateSprite();
            added.Movement.SetVelocity(new System.Numerics.Vector2(1000, 0));
        };

        SpriteManager.Instance.MoveSprites(HighResTimer.GetCurrentTick());

        Assert.False(SpriteManager.Instance.Contains(first));
        Assert.NotNull(added);
        Assert.Equal(PointF.Empty, added.SceneLayerCoordinates);
        Assert.True(last.SceneLayerCoordinates.X > 0);
        SpriteManager.Instance.MoveSprites(HighResTimer.GetCurrentTick());
        Assert.True(added.SceneLayerCoordinates.X > 0);
    }

    [Fact]
    public void RollbackContinuesCleaningWhenADisposalCallbackThrows()
    {
        var first = CreateSprite();
        var second = CreateSprite();
        var retained = CreateSprite();
        first.Disposing += _ => throw new InvalidOperationException("callback");

        Assert.Throws<AggregateException>(() => SpriteManager.Instance.RollbackSprites([first, second]));

        Assert.True(first.IsDisposed);
        Assert.True(second.IsDisposed);
        Assert.False(SpriteManager.Instance.Contains(first));
        Assert.False(SpriteManager.Instance.Contains(second));
        Assert.True(SpriteManager.Instance.Contains(retained));
    }

    [Fact]
    public void SceneRollbackContinuesAfterPlacementDisposalThrows()
    {
        var manager = SpriteManager.Instance;
        var existing = CreateSprite();
        var template = manager.CreateTemplate("rollback-origin-" + Guid.NewGuid());
        template.CollisionsEnabled = true;
        var disposalError = new InvalidOperationException("disposal callback");
        var created = new List<Sprite>();

        void Track(Sprite sprite)
        {
            created.Add(sprite);
            sprite.Disposing += _ => throw disposalError;
        }

        var failed = new SceneDefinition { ID = "failed", Layers = [new() { ID = "actors", Columns = 1, Rows = 1 }] };
        failed.Layers[0].Sprites.Add(new() { TemplateKey = template.Key });
        failed.Layers[0].Sprites.Add(new() { TemplateKey = "missing-rollback-template" });
        manager.SpriteCreated += Track;

        try
        {
            var error = Assert.Throws<AggregateException>(() => SceneDefinitionSerializer.Instance.ToScene(failed));
            Assert.Contains(disposalError, error.Flatten().InnerExceptions);
            Assert.True(manager.Contains(existing));
            var disposed = Assert.Single(created);
            Assert.False(manager.Contains(disposed));
            Assert.True(disposed.IsDisposed);
            Assert.Null(disposed.Collider);
        }
        finally
        {
            manager.SpriteCreated -= Track;
            manager.RemoveTemplate(template);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThrowingDisposalSubscribersCannotPreventCompositeCleanup(bool deferred)
    {
        var sprite = CreateSprite();
        var retained = CreateSprite();
        sprite.CollisionsEnabled = true;
        var cycle = CreateCycle("disposal-subscribers");
        sprite.TileAnimator.StartAnimation(cycle.CycleKey);
        var callbacks = new List<string>();
        var firstError = new InvalidOperationException("first");
        var secondError = new InvalidOperationException("second");
        sprite.Disposing += _ =>
        {
            callbacks.Add("first");
            throw firstError;
        };

        var composite = new CompositeSprite(sprite, retained);
        sprite.Disposing += _ =>
        {
            callbacks.Add("second");
            throw secondError;
        };

        sprite.Disposing += _ => callbacks.Add("last");
        Exception? error;

        if (deferred)
        {
            sprite.Dispose();
            error = Record.Exception(() => SpriteManager.Instance.MoveSprites(HighResTimer.GetCurrentTick()));
        }
        else
        {
            error = Record.Exception(() => SpriteManager.Instance.RemoveImmediately(sprite));
        }

        Assert.Same(retained, Assert.Single(composite.Children));
        Assert.Equal(new[] { "first", "second", "last" }, callbacks);
        var errors = Assert.IsType<AggregateException>(error).Flatten().InnerExceptions;
        Assert.Equal(new[] { firstError, secondError }, errors);
        Assert.True(sprite.IsDisposed);
        Assert.Null(sprite.Collider);
        Assert.False(SpriteManager.Instance.Contains(sprite));
        Assert.DoesNotContain(AnimationManager.Instance.AnimatingTiles, tile => ReferenceEquals(tile, sprite));
        Assert.False(SpriteManager.Instance.RemoveImmediately(sprite));
        Assert.Equal(3, callbacks.Count);
    }

    [Fact]
    public void ImmediateCleanupCanFinishAnotherSpriteAlreadyDetachedByTheSweep()
    {
        var first = CreateSprite();
        var second = CreateSprite();
        first.Disposing += _ =>
        {
            SpriteManager.Instance.RemoveImmediately(second);
            Assert.True(second.IsDisposed);
        };

        first.Dispose();
        second.Dispose();
        SpriteManager.Instance.MoveSprites(HighResTimer.GetCurrentTick());
        Assert.True(first.IsDisposed);
        Assert.True(second.IsDisposed);
    }

    [Fact]
    public void DisposedTransformedTilesCannotReenterLayerTracking()
    {
        var tile = _layer[1, 0]!;
        tile.Transform = TileTransform.Rotate90;
        Assert.Equal(1, _layer.TransformedTileCount);
        tile.Transform = TileTransform.Identity;
        Assert.Equal(0, _layer.TransformedTileCount);
        tile.Transform = TileTransform.Rotate90;
        tile.Dispose();
        Assert.Equal(0, _layer.TransformedTileCount);
        tile.Transform = TileTransform.Rotate180;
        Assert.Equal(0, _layer.TransformedTileCount);
    }

    [Fact]
    public void CanonicalLookupPlaybackClonesAndReplacementKeepTheirIdentities()
    {
        var original = CreateCycle("canonical");
        var clone = AnimationManager.Instance.GetCycle(original.CycleKey.ToUpperInvariant());
        Assert.NotSame(original, clone);
        clone.Sequence.AdvanceFrame();
        Assert.Equal(0, original.Sequence.CurrentFrameIdx);
        var replacement = CreateCycle(original.CycleKey);
        original.Dispose();
        clone.Dispose();

        Assert.True(AnimationManager.Instance.TryGetRegisteredCycle(original.CycleKey.ToUpperInvariant(), out var canonical));
        Assert.Same(replacement, canonical);
        var snapshot = AnimationManager.Instance.GetRegisteredCyclesSnapshot();
        snapshot.Clear();
        Assert.True(AnimationManager.Instance.TryGetRegisteredCycle(original.CycleKey, out canonical));
        Assert.Same(replacement, canonical);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedMaterializationRestoresOriginalCanonicalInstances(bool multiple)
    {
        var previous = CreateCycle("rollback");
        var unrelated = CreateCycle("unrelated");
        var definition = Define(previous.CycleKey.ToUpperInvariant(), "missing-collection-cycle");

        if (multiple)
        {
            var document = new AnimationDefinitionDocument
            {
                Definitions = [Define("new-collection-cycle", previous.CycleKey), definition]
            };

            Assert.Throws<InvalidDataException>(() => AnimationDefinitionSerializer.Instance.ToAllCycles(document));
            Assert.False(AnimationManager.Instance.TryGetRegisteredCycle("new-collection-cycle", out _));
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => AnimationDefinitionSerializer.Instance.ToCycle(definition));
        }

        Assert.True(AnimationManager.Instance.TryGetRegisteredCycle(previous.CycleKey, out var restored));
        Assert.Same(previous, restored);
        Assert.True(AnimationManager.Instance.TryGetRegisteredCycle(unrelated.CycleKey, out var retained));
        Assert.Same(unrelated, retained);
    }

    [Fact]
    public void DocumentChainsResolveCanonicalAndSelfReferences()
    {
        var document = new AnimationDefinitionDocument
        {
            Definitions = [Define("chain-a", "CHAIN-B"), Define("chain-b", "chain-c"), Define("chain-c", "CHAIN-C")]
        };

        var cycles = AnimationDefinitionSerializer.Instance.ToAllCycles(document);
        _cycles.AddRange(cycles);
        Assert.Same(cycles[1], cycles[0].NextCycle);
        Assert.Same(cycles[2], cycles[1].NextCycle);
        Assert.Same(cycles[2], cycles[2].NextCycle);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SpriteRollbackPreservesExistingSpritesAndCleansNewRelationships(bool document)
    {
        var existing = CreateSprite();
        var cycle = CreateCycle("sprite-rollback");
        existing.TileAnimator.StartAnimation(cycle.CycleKey);
        existing.CollisionsEnabled = true;
        var template = SpriteManager.Instance.CreateTemplate("rollback-origin-" + Guid.NewGuid());
        template.AnimationKey = cycle.CycleKey;
        template.StartAnimation = true;
        template.CollisionsEnabled = true;
        var original = new SpritePlacementDefinition
        {
            Id = Guid.NewGuid(),
            Nickname = "created-before-rollback",
            TemplateKey = template.Key
        };
        var failing = new SpritePlacementDefinition { Id = Guid.NewGuid(), TemplateKey = "missing-rollback-template" };
        var created = new List<Sprite>();
        CompositeSprite? composite = null;
        void Track(Sprite sprite)
        {
            created.Add(sprite);
            composite = new CompositeSprite(sprite);
        }

        SpriteManager.Instance.SpriteCreated += Track;

        try
        {
            var first = new SceneDefinition { ID = "first", Layers = [new() { ID = "a", Columns = 1, Rows = 1, Sprites = [original] }] };

            if (document)
            {
                var second = new SceneDefinition { ID = "second", Layers = [new() { ID = "b", Sprites = [failing] }] };
                Assert.Throws<InvalidDataException>(() => SceneDefinitionSerializer.Instance.ToAllScenes(new() { Definitions = [first, second] }));
            }
            else
            {
                first.Layers[0].Sprites.Add(failing);
                Assert.Throws<InvalidDataException>(() => SceneDefinitionSerializer.Instance.ToScene(first));
            }

            Assert.True(SpriteManager.Instance.Contains(existing));
            Assert.True(existing.TileAnimator.IsCycling);
            Assert.Empty(composite!.Children);
            Assert.Single(created);

            foreach (var sprite in created)
            {
                Assert.False(SpriteManager.Instance.Contains(sprite));
                Assert.True(sprite.IsDisposed);
                Assert.Null(sprite.Collider);
                Assert.DoesNotContain(AnimationManager.Instance.AnimatingTiles, tile => ReferenceEquals(tile, sprite));
            }

            Assert.Same(existing.Collider, Assert.Single(_layer.ColliderRegistry.DynamicColliders));
        }
        finally
        {
            SpriteManager.Instance.SpriteCreated -= Track;

            foreach (var sprite in created)
                SpriteManager.Instance.RemoveImmediately(sprite);

            SpriteManager.Instance.RemoveTemplate(template);
        }
    }

    [Fact]
    public void LightRevealAndPluginInspectionCannotBypassOwners()
    {
        using var host = new TestRenderSurfaceHost();
        using var scene = host.Scene;
        host.ViewManager.AddView(new Rectangle(0, 0, 32, 32), 0);
        var layer = scene.AddLayer(1, 1);
        using var lights = new DirectLightLayer(host, layer);
        using var overlay = new DirectDarknessOverlay(host, host.ViewManager.Views[0], layer);
        var light = lights.AddTorchLight(PointF.Empty, 10);
        var reveal = overlay.AddRevealSource(PointF.Empty, 10);
        Assert.Throws<NotSupportedException>(() => ((IList<DirectRadialLight>)lights.Lights).Clear());
        Assert.Throws<NotSupportedException>(() => ((System.Collections.IList)overlay.RevealSources).Clear());
        Assert.True(lights.Remove(light));
        Assert.True(overlay.RemoveRevealSource(reveal));
        using var worldOverlay = new DirectSceneLayerDarknessOverlay(host, layer, new Rectangle(0, 0, 32, 32));
        Assert.Throws<NotSupportedException>(() => ((System.Collections.IList)worldOverlay.RevealSources).Clear());
        using var text = new TextBlock(host, host.ViewManager.Views[0], new Rectangle(0, 0, 200, 100));
        text.SetText("first");
        var lines = text.Lines;
        Assert.Throws<NotSupportedException>(() => ((IList<string>)lines).Clear());
        text.SetText("second");
        text.MeasureMaximumVerticalScrollOffsetPx();
        Assert.Equal("second", Assert.Single(lines));

        var plugin = new InspectionPlugin();
        EnginePluginRegistry.Register(plugin);

        try
        {
            var snapshot = EnginePluginRegistry.All;
            Assert.Throws<NotSupportedException>(() => ((IList<IEnginePlugin>)snapshot).Clear());
            EnginePluginRegistry.Unregister(plugin);
            Assert.Contains(plugin, snapshot);
            Assert.DoesNotContain(plugin, EnginePluginRegistry.All);
        }
        finally
        {
            EnginePluginRegistry.Unregister(plugin);
        }
    }

    [Fact]
    public void ParticleEmitterMembershipUsesTheOwnerAndPreservesOrderAndObjectEditing()
    {
        using var host = new TestRenderSurfaceHost();
        using var scene = host.Scene;
        var layer = scene.AddLayer(1, 1);
        using var particles = new ParticleSurface(host, layer, new Rectangle(0, 0, 32, 32));
        var first = new ParticleEmitter { EmitRate = 0 };
        var second = new ParticleEmitter { EmitRate = 0 };
        var order = new List<ParticleEmitter>();
        first.OnUpdate = (emitter, _) => order.Add(emitter);
        second.OnUpdate = (emitter, _) => order.Add(emitter);
        var emitters = particles.Emitters;
        particles.AddEmitter(first);
        particles.AddEmitter(second);
        Assert.Throws<NotSupportedException>(() => ((IList<ParticleEmitter>)emitters).Clear());
        particles.Update(HighResTimer.GetCurrentTick());
        Assert.Equal(new[] { first, second }, order);
        first.EmitRate = 10;
        Assert.Equal(10, emitters[0].EmitRate);
        Assert.True(particles.RemoveEmitter(first));
        Assert.Same(second, Assert.Single(emitters));
        particles.ClearEmitters();
        Assert.Empty(emitters);
    }

    [Fact]
    public void HostSnapshotsPreserveOrderAndEnumerationAcrossDisposal()
    {
        using var first = new TestRenderSurfaceHost();
        using var firstScene = first.Scene;
        using var second = new TestRenderSurfaceHost();
        using var secondScene = second.Scene;
        var snapshot = RenderSurfaceHostRegistry.Instance.All;
        Assert.Same(snapshot, RenderSurfaceHostRegistry.Instance.All);
        Assert.Throws<NotSupportedException>(() => ((IList<RenderSurfaceHostBase>)snapshot).Clear());
        var detached = RenderSurfaceHostRegistry.Instance.Snapshot();
        Array.Clear(detached);
        var visited = new List<RenderSurfaceHostBase>();

        foreach (var host in snapshot)
        {
            if (ReferenceEquals(host, first))
                second.Dispose();

            if (ReferenceEquals(host, first) || ReferenceEquals(host, second))
                visited.Add(host);
        }

        Assert.Equal(new RenderSurfaceHostBase[] { first, second }, visited);
        Assert.Contains(first, RenderSurfaceHostRegistry.Instance.All);
        Assert.DoesNotContain(second, RenderSurfaceHostRegistry.Instance.All);
        long before = GC.GetAllocatedBytesForCurrentThread();
        int count = 0;

        for (int i = 0; i < 10_000; i++)
            count += RenderSurfaceHostRegistry.Instance.All.Count;

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(count > 0);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void RegionViewIsLiveOrderedAndLeavesRegionObjectsEditable()
    {
        var regions = _sheet.Regions;
        var defaultRegion = _sheet.DefaultRegion;
        var added = _sheet.AddRegion("extra", new Rectangle(16, 0, 16, 16), new Size(16, 16));
        Assert.Same(regions, _sheet.Regions);
        Assert.Equal(new[] { defaultRegion, added }, regions);
        Assert.Same(added, _sheet.GetRegion("EXTRA"));
        Assert.Throws<NotSupportedException>(() => ((IList<TilesheetRegion>)regions).Clear());
        added.TileSize = new Size(8, 8);
        Assert.Equal(new Size(8, 8), regions[1].TileSize);
        Assert.True(_sheet.RemoveRegion("extra"));
        Assert.Single(regions);
        _sheet.Dispose();
        Assert.Empty(regions);
    }

    [Fact]
    public void ColliderViewsCannotBypassRegistrationAndRemainLive()
    {
        var registry = _layer.ColliderRegistry;
        var staticView = registry.StaticColliders;
        var dynamicView = registry.DynamicColliders;
        var tile = _layer[0, 0]!;
        var sprite = CreateSprite();
        tile.CollisionsEnabled = true;
        sprite.CollisionsEnabled = true;
        Assert.Contains(tile.Collider!, staticView);
        Assert.Contains(sprite.Collider!, dynamicView);
        Assert.Throws<NotSupportedException>(() => ((ISet<ICollider>)staticView).Clear());
        Assert.Throws<NotSupportedException>(() => ((ISet<ICollider>)dynamicView).Clear());
        tile.CollisionsEnabled = false;
        sprite.CollisionsEnabled = false;
        Assert.DoesNotContain(tile.Collider!, staticView);
        Assert.DoesNotContain(sprite.Collider!, dynamicView);
    }

    [Fact]
    public void FrameEditsKeepSnapshotsDurationsAndPlaybackCopiesConsistent()
    {
        var frames = new List<Frame> { _sheet.GetFrame(0, 0), _sheet.GetFrame(1, 0), _sheet.GetFrame(2, 0) };
        var sequence = new FrameSequence(frames) { SequenceCycleType = CycleType.Repeating };
        sequence.SetDurationSeconds(0, 0.1);
        sequence.SetDurationSeconds(1, 0.2);
        sequence.SetDurationSeconds(2, 0.3);
        var copy = sequence;
        var snapshot = sequence.FrameList;
        frames.Clear();
        Assert.Equal(3, sequence.FrameCount);
        Assert.Same(snapshot, sequence.FrameList);
        Assert.Throws<NotSupportedException>(() => snapshot.RemoveAt(0));
        sequence.AdvanceFrame();
        sequence.AdvanceFrame();
        sequence.RemoveFrame(0);
        Assert.Equal(1, sequence.CurrentFrameIdx);
        Assert.Equal(2, sequence.CurrentFrame.XTile);
        Assert.Equal(0.2, sequence.GetDurationSeconds(0));
        Assert.Equal(0.3, sequence.GetDurationSeconds(1));
        Assert.Equal(3, copy.FrameCount);
        Assert.Equal(0.1, copy.GetDurationSeconds(0));
        Assert.Equal(3, snapshot.Count);
        sequence.RemoveFrame(1);
        sequence.RemoveFrame(0);
        Assert.Equal(0, sequence.FrameCount);
        Assert.Equal(default, sequence.AdvanceFrame());
        Assert.True(sequence.CycleFinished);
        sequence.AddFrame(_sheet.GetFrame(0, 0));
        Assert.Null(sequence.GetDurationSeconds(0));
        Assert.Equal(0, sequence.AdvanceFrame().XTile);
    }

    private Sprite CreateSprite()
    {
        var sprite = SpriteManager.Instance.CreateSprite(_layer, _sheet.GetFrame(0, 0));
        _sprites.Add(sprite);
        return sprite;
    }

    private Cycle CreateCycle(string key)
    {
        var sequence = new FrameSequence([_sheet.GetFrame(0, 0), _sheet.GetFrame(1, 0)])
        {
            SequenceCycleType = CycleType.Repeating
        };

        var cycle = new Cycle(sequence, 0.1, key);
        _cycles.Add(cycle);
        return cycle;
    }

    private AnimationDefinition Define(string key, string next) => new()
    {
        Key = key,
        NextCycleKey = next,
        Frames = [new AnimationFrameDefinition { Tilesheet = _sheet.Name }]
    };

    public void Dispose()
    {
        foreach (var sprite in _sprites)
            SpriteManager.Instance.RemoveImmediately(sprite);

        foreach (var cycle in _cycles)
            cycle.Dispose();

        _scene.Dispose();
        _sheet.Dispose();
    }

    private sealed class InspectionPlugin : IEnginePlugin
    {
        public string Name => "inspection";
        public string Version => "1";
        public void OnInitialize(Engine engine) { }
        public void OnPreCycle(Engine engine, double deltaSeconds) { }
        public void OnPreFrameRender(Engine engine, double deltaSeconds) { }
        public void OnPostFrameRender(Engine engine, double deltaSeconds) { }
        public void OnPostCycle(Engine engine, double deltaSeconds) { }
        public void OnShutdown(Engine engine) { }
    }
}
