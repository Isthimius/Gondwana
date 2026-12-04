using System.Reflection;
using System.Runtime.Loader;
using Gondwana.Assets;
using Gondwana.Audio;
using Gondwana.Drawing;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Direct;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Rendering;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Rendering.Text;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using Gondwana.Timers;
using SkiaSharp;

namespace Gondwana.Tests;

[Collection("Global engine state")]
public sealed class RuntimeManagerOwnershipTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ColdManagerAccessAndMaterializationDoNotCreateEngine(bool sceneFirst)
    {
        // A fresh assembly context gives each theory genuinely cold static state, even when
        // another test has already used Engine.Instance. No test ordering assumptions are needed.
        var context = new AssemblyLoadContext("cold-managers", isCollectible: true);

        try
        {
            var assembly = context.LoadFromAssemblyPath(typeof(Engine).Assembly.Location);
            Type Type(string name) => assembly.GetType("Gondwana." + name, throwOnError: true)!;
            object Singleton(string name) => Type(name).GetProperty("Instance")!.GetValue(null)!;
            bool Created(string name)
            {
                var lazy = Type(name).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
                return (bool)lazy.GetType().GetProperty("IsValueCreated")!.GetValue(lazy)!;
            }

            Assert.False(Created("Engine"));
            Assert.False(Created("Assets.AssetManager"));
            var archiveType = Type("Assets.AssetsFile");
            var factory = archiveType.GetMethod("LoadOrCreate", [typeof(string), typeof(string), typeof(bool), typeof(bool)])!;
            using (var detached = (IDisposable)factory.Invoke(null, [Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".gaf"), null, false, false])!)
                Assert.False(Created("Assets.AssetManager"));

            Assert.False(Created("Assets.AssetManager"));

            if (sceneFirst)
                _ = Type("Scenes.Scene").GetProperty("Empty")!.GetValue(null);

            string[] names =
            [
                "Scenes.SceneManager", "Drawing.Animation.AnimationManager", "Assets.AssetManager",
                "Timers.TimerManager", "Rendering.RenderSurfaceHostRegistry"
            ];

            foreach (var name in names)
                Assert.Same(Singleton(name), Singleton(name));

            var scenes = Singleton("Scenes.SceneManager");
            var empty = Type("Scenes.Scene").GetProperty("Empty")!.GetValue(null)!;
            ((IDisposable)empty).Dispose();
            Assert.Equal(0, Type("Scenes.SceneManager").GetProperty("Count")!.GetValue(scenes));
            using var scene = (IDisposable)Activator.CreateInstance(Type("Scenes.Scene"))!;
            Assert.Equal(1, Type("Scenes.SceneManager").GetProperty("Count")!.GetValue(scenes));

            var serializer = Singleton("Scenes.GSCN.SceneDefinitionSerializer");
            var definition = serializer.GetType().GetMethod("FromJson")!.Invoke(serializer, ["{\"ID\":\"headless\"}"])!;
            using var materialized = (IDisposable)serializer.GetType().GetMethod("ToScene", [definition.GetType()])!.Invoke(serializer, [definition])!;
            Assert.Equal(2, Type("Scenes.SceneManager").GetProperty("Count")!.GetValue(scenes));
            var sequence = Activator.CreateInstance(Type("Drawing.Animation.FrameSequence"));
            using var cycle = (IDisposable)Activator.CreateInstance(Type("Drawing.Animation.Cycle"), [sequence, 0.1, "cold", false])!;
            var timers = Singleton("Timers.TimerManager");
            var add = timers.GetType().GetMethods().Single(method => method.Name == "Add" && method.GetParameters().Length == 4);
            using var timer = (IDisposable)add.Invoke(timers, ["cold", Enum.ToObject(Type("Timers.TimerType"), 0), Enum.ToObject(Type("Timers.TimerCycles"), 0), 1d])!;
            Assert.False(Created("Engine"));
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void FacadeReturnsIndependentSingletonsIncludingExistingManagers()
    {
        var managers = Engine.Instance.Managers;
        Assert.Same(managers, Engine.Instance.Managers);
        Assert.Same(SceneManager.Instance, managers.Scenes);
        Assert.Same(AnimationManager.Instance, managers.Animations);
        Assert.Same(AssetManager.Instance, managers.Assets);
        Assert.Same(TimerManager.Instance, managers.Timers);
        Assert.Same(RenderSurfaceHostRegistry.Instance, managers.RenderSurfaces);
        Assert.Same(AudioResourceManager.Instance, managers.AudioResources);
        Assert.Same(DirectDrawingManager.Instance, managers.DirectDrawings);
        Assert.Same(FontManager.Instance, managers.Fonts);
        Assert.Same(SpriteManager.Instance, managers.Sprites);
        Assert.Same(TilesheetRegistry.Instance, managers.Tilesheets);
        Assert.Same(SvgResourceManager.Instance, managers.SvgResources);
    }

    [Fact]
    public void ScenesRetainOrderedLiveViewMutableIdsAndFirstDuplicateLookup()
    {
        var manager = SceneManager.Instance;
        var view = manager.GetAll();
        var count = manager.Count;
        var id = "scene-" + Guid.NewGuid();
        using var first = new Scene();
        using var second = SceneDefinitionSerializer.Instance.ToScene(new SceneDefinition { ID = id });
        first.ID = id;
        Assert.Equal(count + 2, manager.Count);
        Assert.Equal(new[] { first, second }, view.Skip(count));
        Assert.Same(view, manager.GetAll());
        Assert.Throws<NotSupportedException>(() => ((IList<Scene>)view).Clear());
        Assert.Same(first, manager.Get(id));
        Assert.Null(manager.Get(id.ToUpperInvariant()));
        var ids = manager.GetIDs();
        Assert.Equal(2, ids.Count(value => value == id));
        ids.Clear();
        Assert.Equal(count + 2, manager.Count);
        first.ID = "changed-" + id;
        Assert.Same(second, manager.Get(id));
        second.Dispose();
        Assert.Null(manager.Get(id));
        Assert.DoesNotContain(Scene.Empty, view);
        Scene.Empty.Dispose();
        Assert.Same(SceneLayer.Empty, Assert.Single(Scene.Empty.SceneLayers));
    }

    [Fact]
    public void ArchivesKeepRegistrationOrderWithoutPathDeduplication()
    {
        var manager = AssetManager.Instance;
        var view = manager.GetAll();
        var count = manager.Count;
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".gaf");
        using var first = manager.LoadOrCreate(path);
        using var second = AssetsFile.LoadOrCreate(path);
        Assert.NotSame(first, second);
        Assert.Equal(new[] { first, second }, view.Skip(count));
        Assert.Same(view, manager.GetAll());
        Assert.Equal(count + 2, manager.Count);
        Assert.Throws<NotSupportedException>(() => ((IList<AssetsFile>)view).Clear());
        first.Dispose();
        Assert.Same(second, view.Last());
        Assert.Equal(count + 1, manager.Count);
    }

    [Fact]
    public void EngineCleanupPreservesDetachedOwnershipAndClearsAnimationsThroughObjectLifecycle()
    {
        var engine = (Engine)Activator.CreateInstance(typeof(Engine), nonPublic: true)!;
        using var host = new RenderSurfaceHost<BitmapBackbuffer>(new TestAdapter());
        using var scene = new Scene();
        host.Bind(scene);
        using var sheet = new Tilesheet("registry-cleanup", new SKBitmap(16, 16));
        using var layer = scene.AddLayer(1, 1, 16, 16);
        var frame = sheet.GetFrame(0, 0);
        using var cycle = new Cycle(new FrameSequence([frame]), 0.1, "registry-cleanup");
        var tile = layer[0, 0]!;
        tile.EnableAnimator = true;
        tile.TileAnimator.StartAnimation(cycle.CycleKey);
        var sprite = SpriteManager.Instance.CreateSprite(layer, frame);
        sprite.TileAnimator.StartAnimation(cycle.CycleKey);
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".gaf");
        using var registered = AssetManager.Instance.LoadOrCreate(path);
        using var detached = AssetsFile.LoadOrCreate(path, null, false, register: false);
        using var payload = new MemoryStream([1, 2, 3]);
        detached.Add(AssetTypes.Misc, "payload", payload);
        TimerManager.Instance.Add("cleanup", TimerType.PreCycle, TimerCycles.Repeating, 1);
        engine.ValueBag.Set(new ValueKey<int>("cleanup"), 1);
        var sceneDisposing = false;
        scene.SceneDisposing += _ =>
        {
            sceneDisposing = true;
            Assert.Equal(0, TimerManager.Instance.Count);
            Assert.Equal(0, AssetManager.Instance.Count);
            Assert.Equal(0, AnimationManager.Instance.CycleCount);
            Assert.Empty(TilesheetRegistry.Instance.GetAll());
            Assert.Contains(AnimationManager.Instance.AnimatingTiles, candidate => ReferenceEquals(candidate, tile));
        };

        try
        {
            engine.Dispose();
            Assert.True(sceneDisposing);
            Assert.Equal(0, SceneManager.Instance.Count);
            // Scene disposal detaches layers; it does not dispose caller-held layers or tiles.
            Assert.Null(layer.Scene);
            Assert.Contains(AnimationManager.Instance.AnimatingTiles, candidate => ReferenceEquals(candidate, tile));
            layer.Dispose();
            Assert.DoesNotContain(AnimationManager.Instance.AnimatingTiles, candidate => ReferenceEquals(candidate, tile));
            SpriteManager.Instance.MoveSprites(HighResTimer.GetCurrentTick());
            Assert.DoesNotContain(AnimationManager.Instance.AnimatingTiles, candidate => ReferenceEquals(candidate, sprite));
            Assert.Contains(host, RenderSurfaceHostRegistry.Instance.All);
            Assert.Same(Scene.Empty, host.Scene);
            Assert.Null(scene.BoundRenderSurfaceHost);
            Assert.False(engine.ValueBag.TryGet(new ValueKey<int>("cleanup"), out _));
            using var entry = Assert.IsType<MemoryStream>(detached.Get(AssetTypes.Misc, "payload"));
            Assert.Equal(new byte[] { 1, 2, 3 }, entry.ToArray());
        }
        finally
        {
            SpriteManager.Instance.RemoveImmediately(sprite);
            engine.Dispose();
        }
    }

    private sealed class TestAdapter() : RenderSurfaceAdapterBase(32, 32)
    {
        public override void Present(SKImage bufferImage, SKRectI bufferRect, SKRect destRect)
        {
        }
    }
}
