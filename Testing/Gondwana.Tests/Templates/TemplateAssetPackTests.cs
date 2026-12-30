using System.IO.Compression;
using Gondwana.Assets;
using Gondwana.Drawing.Sprites;
using Gondwana.Hosting;
using Gondwana.Scenes;
using Gondwana.Serialization;
using MyGame.Shared;

namespace Gondwana.Tests.Templates;

[Collection("Global engine state")]
public sealed class TemplateAssetPackTests : IDisposable
{
    private const string GameArchive = "__GameName__.gaf";
    private const string Support = "packs/Keep2.gaf";
    private const string Towers = "packs/Bear.gaf";
    private readonly GameContent _content = new();

    [Fact]
    public async Task StarterInventoryLoadsItsOnlyArchiveOnce()
    {
        using var host = new StartupHost();
        await host.ReadAssetsAsync(starter: true);
        Assert.False(host.IsContentLoaded);
        Assert.Null(host.Scene);

        host.StartContent();

        Assert.True(host.IsContentLoaded);
        Assert.Equal("Main", host.Scene!.ID);
        Assert.Equal(GameArchive, Path.GetFileName(Assert.Single(host.Archives).SourcePath));
        Assert.Null(SpriteManager.Instance.GetTemplate("support"));
    }

    [Fact]
    public async Task MissingInventoryStopsBeforeReadingAnyArchives()
    {
        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            _content.ReadAssetsAsync((path, _) => throw new FileNotFoundException(path), CancellationToken.None));

        Assert.Contains("assets/packs.json", error.Message);
        Assert.Empty(_content.Archives);
        Assert.Throws<InvalidOperationException>(() => _content.LoadAll(Load));
    }

    [Fact]
    public async Task MainCanComeFromTheFirstArchiveWithoutAnImplicitGameLoad()
    {
        var reads = new List<string>();
        await _content.ReadAssetsAsync((path, token) =>
        {
            reads.Add(path);

            return path switch
            {
                AssetPackInventory.FileName => Task.FromResult("""
                    { "packs": [{ "fileName": "Board.gaf" }, { "fileName": "packs/Keep2.gaf" }] }
                    """u8.ToArray()),
                "Board.gaf" => Task.FromResult(Board()),
                _ => ReadAssetAsync(path, token)
            };
        }, CancellationToken.None);

        _content.LoadAll(Load);

        Assert.Equal([AssetPackInventory.FileName, "Board.gaf", Support], reads);
        Assert.Equal(["Board.gaf", "Keep2.gaf"], _content.Archives.Select(file => Path.GetFileName(file.SourcePath)));
        Assert.Equal("Main", new GameScene(_content).CreateInitialScene().ID);
        Assert.NotNull(SpriteManager.Instance.GetTemplate("support"));
        Assert.Throws<InvalidOperationException>(() => _content.LoadAll(Load));
    }

    [Fact]
    public async Task LooseInventorySuppliesTemplatesBeforeTheGameSelectsMain()
    {
        var before = AssetManager.Instance.Count;
        await _content.ReadAssetsAsync(ReadAssetAsync, CancellationToken.None);
        Assert.Equal(before, AssetManager.Instance.Count);
        Assert.Null(SpriteManager.Instance.GetTemplate("tower"));
        Assert.Throws<InvalidOperationException>(() => new GameScene(_content).CreateInitialScene());

        var loaded = new List<string?>();
        _content.LoadAll(archive =>
        {
            loaded.Add(Path.GetFileName(archive.SourcePath));
            return Load(archive);
        });

        Assert.NotNull(SpriteManager.Instance.GetTemplate("tower"));
        var scene = new GameScene(_content).CreateInitialScene();

        Assert.Equal(["Keep2.gaf", "Bear.gaf", GameArchive], loaded);
        Assert.Equal("Main", scene.ID);
        var sprite = Assert.Single(SpriteManager.Instance.AllSprites, item => item.SceneLayer.Scene == scene);
        Assert.Same(SpriteManager.Instance.GetTemplate("tower"), sprite.Template);
        Assert.NotNull(SpriteManager.Instance.GetTemplate("support"));
        Assert.Equal(before + 3, AssetManager.Instance.Count);
        Assert.Contains(AssetManager.Instance.GetAll(), archive =>
            archive.SourcePath == Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "assets", Towers)));
        scene.Dispose();
        _content.Dispose();
        Assert.Equal(before, AssetManager.Instance.Count);
    }

    [Fact]
    public async Task MissingSecondFileCanBeRetriedWithoutStalePacks()
    {
        var before = AssetManager.Instance.Count;
        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            _content.ReadAssetsAsync((path, token) =>
                path == Towers ? throw new FileNotFoundException() : ReadAssetAsync(path, token),
                CancellationToken.None));

        Assert.Contains(Towers, error.Message);
        Assert.Equal(before, AssetManager.Instance.Count);
        Assert.Throws<InvalidOperationException>(() => _content.LoadAll(Load));

        await _content.ReadAssetsAsync(ReadAssetAsync, CancellationToken.None);
        _content.LoadAll(Load);
        Assert.Equal(before + 3, AssetManager.Instance.Count);
    }

    [Theory]
    [InlineData(GameArchive)]
    [InlineData(Towers)]
    public async Task CorruptArchiveClosesAlreadyOpenedFilesBeforeLoadingDefinitions(string corrupt)
    {
        var before = AssetManager.Instance.Count;
        await _content.ReadAssetsAsync((path, token) =>
            path == corrupt ? Task.FromResult<byte[]>([1, 2, 3]) : ReadAssetAsync(path, token),
            CancellationToken.None);

        var error = Assert.Throws<InvalidDataException>(() => _content.LoadAll(Load));

        Assert.Contains(corrupt, error.Message);
        Assert.Equal(before, AssetManager.Instance.Count);
        Assert.Null(SpriteManager.Instance.GetTemplate("support"));
        Assert.Null(SceneManager.Instance.Get("Main"));
    }

    [Theory]
    [InlineData(GameArchive)]
    [InlineData(Towers)]
    public async Task AFailedLoadNamesTheArchiveAndKeepsEarlierPacksAliveUntilShutdown(string broken)
    {
        await _content.ReadAssetsAsync((path, token) => ReadAssetAsync(path, token, broken),
            CancellationToken.None);
        var gameScene = new GameScene(_content);
        var error = Assert.Throws<InvalidDataException>(() => _content.LoadAll(Load));

        Assert.Contains(Path.GetFileName(broken), error.Message);
        Assert.Same(Scene.Empty, gameScene.Current);
        Assert.NotNull(SpriteManager.Instance.GetTemplate("support"));
        Assert.Contains(AssetManager.Instance.GetAll(), archive => Path.GetFileName(archive.SourcePath) == Path.GetFileName(Support));
        Assert.Throws<InvalidOperationException>(() => gameScene.CreateInitialScene());
    }

    [Theory]
    [InlineData(GameArchive)]
    [InlineData(Towers)]
    public async Task DisposingFailedHostAllowsFreshHostToLoadSamePacks(string broken)
    {
        var archives = AssetManager.Instance.Count;
        using var failed = new StartupHost();
        await failed.ReadAssetsAsync(broken: broken);
        Assert.Throws<InvalidDataException>(() => failed.Initialize());
        Assert.False(failed.IsContentLoaded);
        Assert.Null(failed.Scene);
        Assert.NotNull(SpriteManager.Instance.GetTemplate("support"));

        failed.Dispose();

        Assert.True(failed.ReleasedBeforeClosingArchives);
        Assert.Equal(archives, AssetManager.Instance.Count);
        Assert.Null(SpriteManager.Instance.GetTemplate("tower"));

        using var next = new StartupHost();
        await next.ReadAssetsAsync();
        Assert.False(next.IsContentLoaded);
        next.StartContent();
        Assert.True(next.IsContentLoaded);
        Assert.Equal("Main", next.Scene!.ID);
        Assert.NotNull(SpriteManager.Instance.GetTemplate("tower"));
    }

    [Fact]
    public async Task FailedHostLeavesUnrelatedAndReplacementRegistrationsAlone()
    {
        var sprites = SpriteManager.Instance;
        var unrelated = sprites.CreateTemplate("other.tower");

        try
        {
            using var failed = new StartupHost();
            await failed.ReadAssetsAsync(broken: GameArchive);
            Assert.Throws<InvalidDataException>(() => failed.Initialize());
            Assert.True(sprites.RemoveTemplate("support"));
            var replacement = sprites.CreateTemplate("support");

            failed.Dispose();

            Assert.Same(unrelated, sprites.GetTemplate(unrelated.Key));
            Assert.Same(replacement, sprites.GetTemplate(replacement.Key));
        }
        finally
        {
            sprites.RemoveTemplate(unrelated);
        }
    }

    private sealed class StartupHost : GameHostBase
    {
        private readonly GameContent _content = new();
        internal bool IsContentLoaded { get; private set; }
        internal bool ReleasedBeforeClosingArchives { get; private set; }

        internal IReadOnlyList<AssetsFile> Archives => _content.Archives;

        internal Task ReadAssetsAsync(bool starter = false, string? broken = null) =>
            _content.ReadAssetsAsync((path, token) => starter
                ? ReadStarterAsync(path)
                : ReadAssetAsync(path, token, broken), CancellationToken.None);

        // Exercise a fresh host through scene binding without starting the process-wide engine loop.
        internal void StartContent() => InitializeGameContent();

        protected override void ConfigurePlatform() { }

        protected override void LoadAssets()
        {
            _content.LoadAll(LoadStartupArchive);
            IsContentLoaded = true;
        }

        protected override Scene CreateInitialScene()
        {
            Assert.True(IsContentLoaded);
            return new GameScene(_content).CreateInitialScene();
        }

        protected override void OnDisposed()
        {
            ReleasedBeforeClosingArchives = SpriteManager.Instance.GetTemplate("support") is null &&
                AssetManager.Instance.GetAll().Any(archive => Path.GetFileName(archive.SourcePath) == Path.GetFileName(Support));
            _content.Dispose();
        }
    }

    private static LoadedContent Load(AssetsFile archive) => Engine.Instance.Serializers.LoadAll(archive);

    private static Task<byte[]> ReadStarterAsync(string path)
    {
        if (path == AssetPackInventory.FileName)
            return Task.FromResult("""{ "packs": [{ "fileName": "__GameName__.gaf" }] }"""u8.ToArray());

        Assert.Equal(GameArchive, path);
        return Task.FromResult(Board());
    }

    private static byte[] Board() =>
        Archive(("SceneDefinition_Main.gscn", """
            { "ID": "Main", "Layers": [{ "ID": "actors", "Columns": 1, "Rows": 1 }] }
            """));

    private static Task<byte[]> ReadAssetAsync(string path, CancellationToken token) =>
        ReadAssetAsync(path, token, broken: null);

    private static Task<byte[]> ReadAssetAsync(string path, CancellationToken token, string? broken)
    {
        if (path == AssetPackInventory.FileName)
            return File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "assets", path), token);

        if (path == GameArchive)
        {
            return Task.FromResult(Archive(("SceneDefinition_Main.gscn", path == broken ? "malformed" : """
                { "ID": "Main", "Layers": [{ "ID": "actors", "Columns": 1, "Rows": 1,
                  "Sprites": [{ "TemplateKey": "tower" }] }] }
                """)));
        }

        Assert.True(path is Support or Towers);
        var key = path == Support ? "support" : "tower";
        var json = path == broken ? "malformed" : $$"""{"Key":"{{key}}"}""";
        return Task.FromResult(Archive(("SpriteDefinition_units.gspr", json)));
    }

    private static byte[] Archive(params (string Entry, string Json)[] files)
    {
        using var stream = new MemoryStream();

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var file in files)
            {
                using var writer = new StreamWriter(archive.CreateEntry(file.Entry).Open());
                writer.Write(file.Json);
            }
        }

        return stream.ToArray();
    }

    public void Dispose()
    {
        SceneManager.Instance.Get("Main")?.Dispose();
        SpriteManager.Instance.RemoveTemplate("tower");
        SpriteManager.Instance.RemoveTemplate("support");
        _content.Dispose();
    }
}
