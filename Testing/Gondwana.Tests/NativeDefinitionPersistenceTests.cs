using System.Drawing;
using System.Reflection;
using System.Text;
using Gondwana.Assets;
using Gondwana.Audio;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Physics.Collisions;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using Gondwana.Serialization;
using Gondwana.Timers;
using SkiaSharp;

namespace Gondwana.Tests;

/// <summary>
/// Contains regression tests for native definition persistence.
/// </summary>
[Collection("Global engine state")]
public sealed class NativeDefinitionPersistenceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "NativeDefinitions-" + Guid.NewGuid());
    private string ArchivePath => Path.Combine(_root, "assets", "game.gaf");

    /// <summary>
    /// Initializes a new instance of the <c>NativeDefinitionPersistenceTests</c> class.
    /// </summary>
    public NativeDefinitionPersistenceTests()
    {
        Clear();
        Directory.CreateDirectory(Path.Combine(_root, "assets"));
        Directory.CreateDirectory(Path.Combine(_root, "saves"));
        AudioResourceManager.Instance.ConfigureBackend(new Backend());
    }

    private static void Clear()
    {
        SpriteManager.Instance.ClearTemplates();

        foreach (var sprite in SpriteManager.Instance.AllSprites)
        {
            SpriteManager.Instance.RemoveImmediately(sprite);
        }

        SceneManager.Instance.Clear();
        AnimationManager.Instance.ClearCycles();
        TilesheetRegistry.Instance.Clear();
        AudioResourceManager.Instance.Clear();
        AssetManager.Instance.Clear();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Clear();
        Directory.Delete(_root, recursive: true);
    }

    private static void Add(
        AssetsFile archive,
        AssetTypes type,
        string entry,
        string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        archive.Add(type, entry, stream);
    }

    private void CreatePackage()
    {
        var archive = AssetsFile.LoadOrCreate(ArchivePath);

        using (var bitmap = new SKBitmap(16, 16))
        using (var image = SKImage.FromBitmap(bitmap))
        using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
        using (var stream = new MemoryStream(data.ToArray()))
            archive.Add(AssetTypes.Image, "terrain.png", stream);

        Add(
            archive,
            AssetTypes.TilesheetDefinition,
            "terrain.gts",
            TilesheetDefinitionSerializer.Instance.ToJson(
                new TilesheetDefinition
                {
                    Name = "terrain",
                    Image = new() { AssetEntryName = "terrain.png" },
                    Regions =
                    [
                        new()
                        {
                            Name = "default", Area = new Rectangle(
                                0,
                                0,
                                16,
                                16),
                            TileSize = new Size(16, 16)
                        }
                    ]
                }));

        var sheet = TilesheetRegistry.Instance.LoadFromDefinitionAsset(archive, "terrain.gts");
        var cycle = new Cycle(new FrameSequence([sheet.GetFrame("default", 0, 0)]), .2, "walk");
        var scene = new Scene { ID = "level" };

        var layer = scene.AddLayer(
            1,
            1,
            16,
            16);

        layer.ID = "ground";
        var actor = SpriteManager.Instance.CreateTemplate("actor");
        actor.Frame = sheet.GetFrame("default", 0, 0);
        SpriteManager.Instance.CreateSprite(actor, layer, System.Numerics.Vector2.Zero, "actor");

        Add(
            archive,
            AssetTypes.AnimationDefinition,
            "walk.gani",
            AnimationDefinitionSerializer.Instance.ToJson(AnimationDefinitionSerializer.Instance.FromCycle(cycle)));

        Add(
            archive,
            AssetTypes.SceneDefinition,
            "level.gscn",
            SceneDefinitionSerializer.Instance.ToJson(SceneDefinitionSerializer.Instance.FromScene(scene)));

        Add(
            archive,
            AssetTypes.SpriteDefinition,
            "actors.gspr",
            SpriteDefinitionSerializer.Instance.ToJson(
                SpriteDefinitionSerializer.Instance.FromTemplate(actor)));

        Add(
            archive,
            AssetTypes.AudioDefinition,
            "audio.gsnd",
            AudioDefinitionSerializer.Instance.ToJson(
                new AudioDefinition
                {
                    Resources =
                    [
                        new()
                        {
                            Key = "music", SourceKind = AudioResourceSourceKind.Uri, SourceUri = "music.ogg",
                            Volume = .4f
                        }
                    ]
                }));

        archive.Save();

        Clear();

        archive = AssetsFile.LoadOrCreate(ArchivePath);
        TilesheetRegistry.Instance.LoadFromDefinitionAsset(archive, "terrain.gts");
        AnimationDefinitionSerializer.Instance.LoadCycle(archive, "walk.gani");
        SpriteDefinitionSerializer.Instance.LoadTemplate(archive, "actors.gspr");
        SceneDefinitionSerializer.Instance.LoadScene(archive, "level.gscn");
        AudioDefinitionSerializer.Instance.LoadIntoManager(AudioDefinitionSerializer.Instance.Load(archive, "audio.gsnd"));
    }

    /// <summary>Relocated packed documents acquire member-specific loose provenance only after save and reload.</summary>
    [Fact]
    public void RelocatedDocumentReloadPreservesItsNewPhysicalSource()
    {
        CreatePackage();
        Clear();
        var archive = AssetsFile.LoadOrCreate(ArchivePath);
        var document = TilesheetDefinitionSerializer.Instance.LoadDocument(archive, "terrain.gts");
        var destination = Path.Combine(_root, "relocated", "terrain.gts");

        var relocated = DefinitionReferenceRelocator.Relocate(
            document,
            new AssetLocation(AssetTypes.TilesheetDefinition, ArchivePath, "terrain.gts"),
            new AssetLocation(AssetTypes.TilesheetDefinition, destination),
            []);

        Assert.Null(relocated.Definitions[0].LoadStamp);
        TilesheetDefinitionSerializer.Instance.SaveDocument(destination, relocated);
        var reloaded = TilesheetDefinitionSerializer.Instance.Load(destination);
        // No explicit base directory: use the loaded document, never the process working directory.
        var sheet = TilesheetRegistry.Instance.LoadFromDefinition(reloaded);
        Assert.Equal(destination, sheet.DefinitionProvenance!.FilePath);
        Assert.Equal("terrain", sheet.DefinitionProvenance.DefinitionIdentity);
        Assert.True(sheet.DefinitionProvenance.MatchesSource(TilesheetDefinitionSerializer.Instance.FromTilesheet(sheet)));
    }

    /// <summary>Save As makes an implicit packed image reference explicit before removing self-origin metadata.</summary>
    [Fact]
    public void PackedTilesheetSaveAsPreservesImplicitImage()
    {
        CreatePackage();
        Clear();
        var archive = AssetsFile.LoadOrCreate(ArchivePath);
        var definition = TilesheetDefinitionSerializer.Instance.Load(archive, "terrain.gts");
        // The direct materializer also resolves the implicit archive from the actual load stamp.
        var sheet = TilesheetRegistry.Instance.LoadFromDefinition(definition);
        Assert.NotNull(sheet);
        var destination = Path.Combine(_root, "loose", "terrain.gts");
        TilesheetDefinitionSerializer.Instance.Save(destination, definition);
        var loaded = TilesheetDefinitionSerializer.Instance.Load(destination);
        Assert.Equal(ArchivePath, Path.GetFullPath(loaded.Image.AssetsFilePath!, Path.GetDirectoryName(destination)!));
        Assert.Equal("terrain.png", loaded.Image.AssetEntryName);
        Assert.DoesNotContain("GtsFilePath", File.ReadAllText(destination));
        Assert.Null(definition.Image.AssetsFilePath);
    }

    /// <summary>
    /// Verifies editing definition before materialization does not preserve its old source.
    /// </summary>
    [Fact]
    public void EditingDefinitionBeforeMaterializationDoesNotPreserveItsOldSource()
    {
        CreatePackage();
        var definition = AnimationDefinitionSerializer.Instance.Load(AssetManager.Instance.GetAll()[0], "walk.gani");
        definition.ThrottleTime = .6;
        var cycle = AnimationDefinitionSerializer.Instance.ToCycle(definition);
        Assert.Null(cycle.DefinitionProvenance);
        Assert.Equal(.6, AnimationDefinitionSerializer.Instance.FromCycle(cycle).ThrottleTime);
    }

    /// <summary>
    /// Verifies anonymous stream audio exports reloadable loose media.
    /// </summary>
    [Fact]
    public void AnonymousStreamAudioExportsReloadableLooseMedia()
    {
        var archive = AssetsFile.LoadOrCreate(ArchivePath);

        using (var bytes = new MemoryStream([1, 2, 3, 4]))
            archive.Add(AssetTypes.Audio, "sound.wav", bytes);

        archive.Save();
        Clear();
        using var stream = File.OpenRead(ArchivePath);
        archive = AssetsFile.Load(stream);
        AudioResourceManager.Instance.LoadFromEngineAssetsFile(archive);
        var original = Assert.Single(AudioResourceManager.Instance.GetAll()).Value;
        var destination = Path.Combine(_root, "saves", "audio.gsnd");
        AudioDefinitionSerializer.Instance.Save(destination, AudioResourceManager.Instance);
        var exported = Assert.Single(AudioDefinitionSerializer.Instance.Load(destination).Resources);
        Assert.Equal(AudioResourceSourceKind.LooseFile, exported.SourceKind);
        Assert.False(Path.IsPathRooted(exported.FilePath));
        Assert.Same(archive, original.AssetIdentifier!.AssetsFile);
        Assert.Null(archive.SourcePath);
        Assert.Null(original.SourceFilePath);
        Clear();
        AudioDefinitionSerializer.Instance.LoadIntoManager(destination);
        var sound = Assert.Single(AudioResourceManager.Instance.GetAll()).Value;
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, sound.OriginalBytes);
        Assert.True(File.Exists(sound.SourceFilePath));
    }

    private AssetsFile LoadAnonymousSound(string name, byte[] bytes)
    {
        var path = Path.Combine(_root, "assets", name + ".gaf");

        using (var archive = AssetsFile.LoadOrCreate(path))
        {
            using var data = new MemoryStream(bytes);
            archive.Add(AssetTypes.Audio, name, data);
            archive.Save();
        }

        using var source = File.OpenRead(path);
        var anonymous = AssetsFile.Load(source);
        AudioResourceManager.Instance.LoadFromEngineAssetsFile(anonymous);
        return anonymous;
    }

    /// <summary>Missing audio data is reported before writing the loose media or a definition.</summary>
    [Fact]
    public void AnonymousStreamAudioExportReportsMissingAsset()
    {
        var archive = LoadAnonymousSound("gone.wav", [1, 2, 3, 4]);
        archive.Remove(AssetTypes.Audio, "gone.wav");
        var destination = Path.Combine(_root, "saves", "audio.gsnd");

        var error = Assert.Throws<InvalidDataException>(() =>
            AudioDefinitionSerializer.Instance.Save(destination, AudioResourceManager.Instance));

        Assert.Contains("gone.wav", error.Message);
        Assert.False(File.Exists(destination));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_root, "saves"), "*", SearchOption.AllDirectories));
    }

    /// <summary>Repeated exports preserve media still referenced by previously loaded loose resources.</summary>
    [Fact]
    public void AnonymousStreamAudioResavePreservesExistingLooseMedia()
    {
        byte[] originalBytes = [1, 2, 3, 4];
        byte[] addedBytes = [5, 6, 7, 8];
        var destination = Path.Combine(_root, "saves", "audio.gsnd");
        LoadAnonymousSound("z.wav", originalBytes);
        AudioDefinitionSerializer.Instance.Save(destination, AudioResourceManager.Instance);
        Clear();
        AudioDefinitionSerializer.Instance.LoadIntoManager(destination);
        var originalMediaPath = AudioResourceManager.Instance.Get("z.wav")!.SourceFilePath!;

        LoadAnonymousSound("a.wav", addedBytes);
        AudioDefinitionSerializer.Instance.Save(destination, AudioResourceManager.Instance);
        Assert.Equal(originalBytes, File.ReadAllBytes(originalMediaPath));
        Clear();
        AudioDefinitionSerializer.Instance.LoadIntoManager(destination);

        Assert.Equal(2, AudioResourceManager.Instance.GetAll().Count);
        Assert.Equal(originalBytes, AudioResourceManager.Instance.Get("z.wav")!.OriginalBytes);
        Assert.Equal(addedBytes, AudioResourceManager.Instance.Get("a.wav")!.OriginalBytes);
    }

    /// <summary>
    /// Verifies generated scene identities are captured and survive native export.
    /// </summary>
    [Fact]
    public void RuntimeGeneratedSceneIdentitiesSurviveNativeExport()
    {
        var archive = AssetsFile.LoadOrCreate(ArchivePath);

        Add(
            archive,
            AssetTypes.SceneDefinition,
            "generated.gscn",
            SceneDefinitionSerializer.Instance.ToJson(new SceneDefinition()));

        archive.Save();
        var scene = SceneDefinitionSerializer.Instance.LoadScene(archive, "generated.gscn");
        Assert.Null(scene.DefinitionProvenance);
        var path = Path.Combine(_root, "saves", "generated.gscn");
        SceneDefinitionSerializer.Instance.Save(path, scene);
        var id = scene.ID;
        SceneManager.Instance.Clear();
        using var restored = SceneDefinitionSerializer.Instance.LoadScene(path);
        Assert.Equal(id, restored.ID);
    }

    /// <summary>Audio groups keep independent physical/member provenance, and a failing batch restores prior resources.</summary>
    [Fact]
    public void AudioGroupsPreserveMembersAndRollback()
    {
        var path = Path.Combine(_root, "assets", "groups.gsnd");

        AudioDefinitionSerializer.Instance.SaveAll(
            path,
            [
                new AudioDefinition
                {
                    Key = "music",
                    Resources = [new() { Key = "a", SourceKind = AudioResourceSourceKind.Uri, SourceUri = "a.ogg" }]
                },
                new AudioDefinition
                {
                    Key = "effects",
                    Resources = [new() { Key = "b", SourceKind = AudioResourceSourceKind.Uri, SourceUri = "b.ogg" }]
                }
            ]);

        Assert.Equal(2, AudioDefinitionSerializer.Instance.LoadAllIntoManager(path).Count);
        var resources = AudioResourceManager.Instance.GetAll();
        Assert.Equal(path, resources["a"].DefinitionProvenance!.FilePath);
        Assert.Equal("music", resources["a"].DefinitionProvenance!.DefinitionIdentity);
        Assert.Equal("effects", resources["b"].DefinitionProvenance!.DefinitionIdentity);
        var original = AudioResourceManager.Instance.Get("a");
        var failing = AudioDefinitionSerializer.Instance.LoadDocument(path);
        failing.Definitions[1].Resources[0].SourceKind = AudioResourceSourceKind.LooseFile;
        failing.Definitions[1].Resources[0].FilePath = "missing.wav";
        Assert.Throws<FileNotFoundException>(() => AudioDefinitionSerializer.Instance.LoadDocumentIntoManager(failing));
        Assert.Same(original, AudioResourceManager.Instance.Get("a"));
        Assert.Equal(2, AudioResourceManager.Instance.GetAll().Count);
    }

    /// <summary>Sprites loaded from separate document members retain independent provenance.</summary>
    [Fact]
    public void SpriteGroupsPreserveMembers()
    {
        CreatePackage();
        var path = Path.Combine(_root, "assets", "groups.gspr");
        var first = SpriteDefinitionSerializer.Instance.FromTemplate(Assert.Single(SpriteManager.Instance.AllTemplates));
        first.Key = "player";
        var second = SpriteDefinitionSerializer.Instance.FromJson(SpriteDefinitionSerializer.Instance.ToJson(first));
        second.Key = "enemies";
        SpriteDefinitionSerializer.Instance.SaveAll(path, [first, second]);

        foreach (var sprite in SpriteManager.Instance.AllSprites)
        {
            SpriteManager.Instance.RemoveImmediately(sprite);
        }

        var sprites = SpriteDefinitionSerializer.Instance.LoadAllTemplates(path);
        Assert.Equal(2, sprites.Count);
        Assert.Equal("player", sprites[0].DefinitionProvenance!.DefinitionIdentity);
        Assert.Equal("enemies", sprites[1].DefinitionProvenance!.DefinitionIdentity);
        Assert.All(sprites, sprite => Assert.Equal(path, sprite.DefinitionProvenance!.FilePath));
        Assert.Empty(SpriteManager.Instance.AllSprites);
    }

    /// <summary>Loads shared runtime documents and restores existing cycles when linking fails.</summary>
    /// <param name="packed">Whether the documents are packed into a GAF.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RuntimeDocumentsLoadAllAndRollback(bool packed)
    {
        CreatePackage();
        var archive = Assert.Single(AssetManager.Instance.GetAll());
        var sheet = TilesheetDefinitionSerializer.Instance.Load(archive, "terrain.gts");
        sheet.Image.AssetsFilePath = ArchivePath;
        var otherSheet = TilesheetDefinitionSerializer.Instance.FromJson(TilesheetDefinitionSerializer.Instance.ToJson(sheet));
        otherSheet.Name = "other";
        var sheets = new TilesheetDefinitionDocument { Definitions = [sheet, otherSheet] };
        var animation = AnimationDefinitionSerializer.Instance.Load(archive, "walk.gani");
        var otherAnimation = AnimationDefinitionSerializer.Instance.FromJson(AnimationDefinitionSerializer.Instance.ToJson(animation));
        otherAnimation.Key = "run";
        var animations = new AnimationDefinitionDocument { Definitions = [animation, otherAnimation] };
        var scene = SceneDefinitionSerializer.Instance.Load(archive, "level.gscn");
        var otherScene = SceneDefinitionSerializer.Instance.FromJson(SceneDefinitionSerializer.Instance.ToJson(scene));
        otherScene.ID = "dungeon";

        foreach (var placement in otherScene.Layers.SelectMany(layer => layer.Sprites))
            placement.Id = Guid.NewGuid();
        var scenes = new SceneDefinitionDocument { Definitions = [scene, otherScene] };
        string PathFor(string extension) => Path.Combine(_root, "assets", "shared." + extension);
        TilesheetDefinitionSerializer.Instance.SaveDocument(PathFor("gts"), sheets);
        AnimationDefinitionSerializer.Instance.SaveDocument(PathFor("gani"), animations);
        SceneDefinitionSerializer.Instance.SaveDocument(PathFor("gscn"), scenes);

        Add(
            archive,
            AssetTypes.TilesheetDefinition,
            "shared.gts",
            TilesheetDefinitionSerializer.Instance.ToDocumentJson(sheets));

        Add(
            archive,
            AssetTypes.AnimationDefinition,
            "shared.gani",
            AnimationDefinitionSerializer.Instance.ToDocumentJson(animations));

        Add(
            archive,
            AssetTypes.SceneDefinition,
            "shared.gscn",
            SceneDefinitionSerializer.Instance.ToDocumentJson(scenes));

        archive.Save();
        Clear();
        archive = AssetsFile.LoadOrCreate(ArchivePath);

        Assert.Equal(
            2,
            packed
                ? TilesheetRegistry.Instance.LoadAllFromDefinitionAsset(archive, "shared.gts").Count
                : TilesheetRegistry.Instance.LoadAllFromDefinitionFile(PathFor("gts")).Count);

        var cycles = packed
            ? AnimationDefinitionSerializer.Instance.LoadAllCycles(archive, "shared.gani")
            : AnimationDefinitionSerializer.Instance.LoadAllCycles(PathFor("gani"));

        Assert.Equal(["walk", "run"], cycles.Select(cycle => cycle.CycleKey));

        SpriteDefinitionSerializer.Instance.LoadTemplate(archive, "actors.gspr");
        Assert.Equal(
            2,
            packed
                ? SceneDefinitionSerializer.Instance.LoadAllScenes(archive, "shared.gscn").Count
                : SceneDefinitionSerializer.Instance.LoadAllScenes(PathFor("gscn")).Count);

        animations.Definitions[1].Frames[0].Tilesheet = "missing";
        Assert.ThrowsAny<Exception>(() => AnimationDefinitionSerializer.Instance.ToAllCycles(animations));
        Assert.True(AnimationManager.Instance.TryGetRegisteredCycle("walk", out var restoredWalk));
        Assert.Same(cycles[0], restoredWalk);
        Assert.True(AnimationManager.Instance.TryGetRegisteredCycle("run", out var restoredRun));
        Assert.Same(cycles[1], restoredRun);
        otherSheet.Image.AssetEntryName = "missing.png";
        TilesheetDefinitionSerializer.Instance.SaveDocument(PathFor("gts"), sheets);
        var previous = TilesheetRegistry.Instance.GetAll().ToArray();
        Assert.ThrowsAny<Exception>(() => TilesheetRegistry.Instance.LoadAllFromDefinitionFile(PathFor("gts")));
        Assert.Equal(previous, TilesheetRegistry.Instance.GetAll().ToArray());
    }

    /// <summary>Runtime-generated media and modified content survive explicit native export and dependency loading.</summary>
    [Fact]
    public void GeneratedRuntimeContent_ReloadsThroughNativeDefinitions()
    {
        var sheet = TilesheetRegistry.Instance.LoadFromBitmap("generated", new SKBitmap(32, 16));
        sheet.SkBitmap.Erase(SKColors.CornflowerBlue);
        sheet.DefaultRegion.TileSize = new Size(16, 16);
        var cycle = new Cycle(new FrameSequence([sheet.GetFrame(0, 0), sheet.GetFrame(1, 0)]), .3, "walk");
        var scene = new Scene { ID = "generated-level" };
        var layer = scene.AddLayer(2, 2, 16, 16);
        layer.ID = "actors";
        layer[0, 0]!.CurrentFrame = sheet.GetFrame(1, 0);
        layer[0, 0]!.CollisionsEnabled = true;
        var template = SpriteManager.Instance.CreateTemplate("hero");
        template.Frame = sheet.GetFrame(0, 0);
        var sprite = SpriteManager.Instance.CreateSprite(template, layer, System.Numerics.Vector2.Zero, "hero");
        sprite.SetPosition(new(1.25f, 2.5f));
        sprite.Rotation = 35;
        sprite.RenderSize = new Size(24, 30);
        sprite.CollisionsEnabled = true;
        sprite.CollisionType = TileCollisionType.Blocking;
        sprite.TileAnimator.CurrentCycle = AnimationManager.Instance.GetCycle("walk")!;
        sprite.TileAnimator.StartAnimation();
        var id = sprite.Id;
        string PathFor(string extension) => Path.Combine(_root, "saves", "generated." + extension);

        TilesheetDefinitionSerializer.Instance.Save(PathFor("gts"), sheet);
        AnimationDefinitionSerializer.Instance.Save(PathFor("gani"), cycle);
        SceneDefinitionSerializer.Instance.Save(PathFor("gscn"), scene);
        Assert.False(File.Exists(PathFor("gspr")));
        SpriteDefinitionSerializer.Instance.Save(PathFor("gspr"), template);
        Assert.True(File.Exists(PathFor("png")));
        Clear();

        var restoredSheet = TilesheetRegistry.Instance.LoadFromDefinitionFile(PathFor("gts"));
        var restoredCycle = AnimationDefinitionSerializer.Instance.LoadCycle(PathFor("gani"));
        var restoredTemplate = SpriteDefinitionSerializer.Instance.LoadTemplate(PathFor("gspr"));
        var restoredScene = SceneDefinitionSerializer.Instance.LoadScene(PathFor("gscn"));
        var restored = Assert.Single(SpriteManager.Instance.AllSprites);
        var restoredLayer = Assert.Single(restoredScene.SceneLayers);

        Assert.Equal(SKColors.CornflowerBlue, restoredSheet.SkBitmap.GetPixel(0, 0));
        Assert.Equal(2, restoredCycle.Sequence.FrameCount);
        Assert.Equal(.3, restoredCycle.ThrottleTime);
        Assert.Same(restoredSheet, restoredCycle.Sequence.First().Tilesheet);
        Assert.Equal(id, restored.Id);
        Assert.Equal(new PointF(1.25f, 2.5f), restored.SceneLayerCoordinates);
        Assert.Equal(35, restored.Rotation);
        Assert.Equal(new Size(24, 30), restored.RenderSize);
        Assert.Equal(TileCollisionType.Blocking, restored.CollisionType);
        Assert.True(restored.CollisionsEnabled);
        Assert.Same(restoredLayer, restored.SceneLayer);
        Assert.Same(restoredSheet, restored.CurrentFrame.Tilesheet);
        Assert.NotNull(restored.Movement);
        Assert.Contains(restored.Collider, restoredLayer.ColliderRegistry.DynamicColliders);
        Assert.Single(restoredLayer.ColliderRegistry.DynamicColliders);
        Assert.Contains(restoredLayer[0, 0]!.Collider, restoredLayer.ColliderRegistry.StaticColliders);
        Assert.Equal("walk", restored.TileAnimator.CurrentCycle!.CycleKey);
        Assert.NotSame(restoredCycle, restored.TileAnimator.CurrentCycle);
        Assert.Contains(restored, Gondwana.Drawing.Animation.AnimationManager.Instance.AnimatingTiles);
        Assert.Same(restoredTemplate, restored.Template);
    }

    /// <summary>Engine disposal preserves cleanup order, metadata lifetime, and deferred sprite disposal.</summary>
    [Fact]
    public void EngineDisposal_ClearsRuntimeResourcesAndMetadataOnce()
    {
        CreatePackage();
        var engine = (Engine)Activator.CreateInstance(typeof(Engine), nonPublic: true)!;
        var audioDisposed = typeof(AudioResourceManager).GetField("_disposed", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var previousAudioDisposed = audioDisposed.GetValue(engine.Managers.AudioResources);
        var key = new ValueKey<int>("level");
        var events = new List<string>();
        var thread = Environment.CurrentManagedThreadId;
        var sheet = engine.Managers.Tilesheets.GetOrNull("terrain")!;
        var scene = Assert.Single(SceneManager.Instance.GetAll());
        var sprite = Assert.Single(engine.Managers.Sprites.AllSprites);
        var audio = engine.Managers.AudioResources.Get("music")!;

        try
        {
            // The production engine is one-shot. Isolate its manager disposal flag for this fresh test engine.
            audioDisposed.SetValue(engine.Managers.AudioResources, false);
            engine.ValueBag.Set(key, 7);
            TimerManager.Instance.Add("cleanup", TimerType.PreCycle, TimerCycles.Repeating, 1);
            engine.Disposing += () =>
            {
                Assert.Equal(thread, Environment.CurrentManagedThreadId);
                Assert.True(engine.ValueBag.TryGet(key, out var value));
                Assert.Equal(7, value);
                events.Add("disposing");
            };

            sheet.Disposed += _ =>
            {
                Assert.Empty(AssetManager.Instance.GetAll());
                events.Add("tilesheet");
            };

            scene.SceneDisposing += _ =>
            {
                Assert.Empty(engine.Managers.Tilesheets.GetAll());
                Assert.Equal(0, AnimationManager.Instance.CycleCount);
                events.Add("scene");
            };

            audio.Disposed += (_, _) =>
            {
                Assert.Empty(SceneManager.Instance.GetAll());
                Assert.True(sprite._pendingDispose);
                events.Add("audio");
            };

            engine.Disposed += () =>
            {
                Assert.True(engine.IsDisposed);
                Assert.False(engine.ValueBag.TryGet(key, out _));
                events.Add("disposed");
            };

            engine.Dispose();
            engine.Dispose();

            Assert.Equal(["disposing", "tilesheet", "scene", "audio", "disposed"], events);
            Assert.Equal(0, TimerManager.Instance.Count);
            Assert.Empty(AssetManager.Instance.GetAll());
            Assert.Empty(engine.Managers.Tilesheets.GetAll());
            Assert.Equal(0, AnimationManager.Instance.CycleCount);
            Assert.Empty(SceneManager.Instance.GetAll());
            Assert.All(engine.Managers.Sprites.AllSprites, item => Assert.True(item._pendingDispose));
            Assert.Empty(engine.Managers.AudioResources.GetAll());
            Assert.False(engine.ValueBag.TryGet(key, out _));
            Assert.Throws<ObjectDisposedException>(() => audio.Play());
        }
        finally
        {
            engine.Dispose();
            audioDisposed.SetValue(engine.Managers.AudioResources, previousAudioDisposed);
            GC.SuppressFinalize(engine);
        }
    }

    private sealed class Backend : IAudioBackend
    {
        /// <inheritdoc/>
        public string Name => "Packed definitions test";

        /// <inheritdoc/>
        public IAudioPlaybackHandle CreateFromUri(
            string key,
            string uri,
            float volume,
            float pan,
            float playbackSpeed) => new Handle();

        /// <inheritdoc/>
        public IAudioPlaybackHandle CreateFromBytes(
            string key,
            byte[] data,
            string fileNameOrExtension,
            float volume,
            float pan,
            float playbackSpeed) => new Handle();
    }

    private sealed class Handle : IAudioPlaybackHandle
    {
        /// <inheritdoc/>
        public event EventHandler? PlaybackCompleted { add { } remove { } }

        /// <inheritdoc/>
        public AudioPlaybackState State => AudioPlaybackState.Stopped;

        /// <inheritdoc/>
        public TimeSpan CurrentTime => TimeSpan.Zero;

        /// <inheritdoc/>
        public TimeSpan Duration => TimeSpan.Zero;

        /// <inheritdoc/>
        public bool IsLooping { get; set; }

        /// <inheritdoc/>
        public float Volume { get; set; }

        /// <inheritdoc/>
        public float Pan { get; set; }

        /// <inheritdoc/>
        public float PlaybackSpeed { get; set; }

        /// <inheritdoc/>
        public string? TemporaryFilePath => null;

        /// <inheritdoc/>
        public void Play(bool fromStart = true) { }

        /// <inheritdoc/>
        public void Pause() { }

        /// <inheritdoc/>
        public void Resume() { }

        /// <inheritdoc/>
        public void Stop() { }

        /// <inheritdoc/>
        public void Seek(TimeSpan position) { }

        /// <summary>
        /// Releases the resources owned by this instance.
        /// </summary>
        public void Dispose() { }
    }
}
