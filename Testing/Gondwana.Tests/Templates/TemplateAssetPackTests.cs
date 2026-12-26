using System.IO.Compression;
using Gondwana.Assets;
using Gondwana.Drawing.Sprites;
using Gondwana.Hosting;
using Gondwana.Scenes;
using MyGame.Shared;

namespace Gondwana.Tests.Templates;

[Collection("Global engine state")]
public sealed class TemplateAssetPackTests : IDisposable
{
    private const string Support = "packs/Keep2.gaf";
    private const string Towers = "packs/Bear.gaf";
    private readonly GameContent _content = new();

    [Fact]
    public void CorruptGameArchiveReportsTheGameName()
    {
        using var input = new MemoryStream([1, 2, 3]);
        var error = Assert.Throws<InvalidDataException>(() => _content.LoadAssets(input));
        Assert.Contains(GameContent.ArchiveName, error.Message);
    }

    [Fact]
    public void DownloadedPacksSupplyTemplatesBeforeTheGameSelectsMain()
    {
        Assert.Equal([Support, Towers], GameContent.PackPaths);
        var before = AssetManager.Instance.Count;
        OpenGame();
        var loaded = new List<string?>();
        _content.OpenPacks(path => Pack(path), archive =>
        {
            loaded.Add(Path.GetFileName(archive.SourcePath));
            return Engine.Instance.Serializers.LoadAll(archive);
        });
        Assert.Null(SpriteManager.Instance.GetTemplate("tower"));

        var scene = new GameScene(_content).CreateInitialScene();

        Assert.Equal(["Keep2.gaf", "Bear.gaf", GameContent.ArchiveName], loaded);
        Assert.Equal("Main", scene.ID);
        var sprite = Assert.Single(SpriteManager.Instance.AllSprites, item => item.SceneLayer.Scene == scene);
        Assert.Same(SpriteManager.Instance.GetTemplate("tower"), sprite.Template);
        Assert.NotNull(SpriteManager.Instance.GetTemplate("support"));
        Assert.Equal(before + 3, AssetManager.Instance.Count);
        Assert.Contains(AssetManager.Instance.GetAll(), archive =>
            archive.SourcePath == Path.GetFullPath(Path.Combine("assets", Towers)));
        scene.Dispose();
        _content.Dispose();
        Assert.Equal(before, AssetManager.Instance.Count);
    }

    [Fact]
    public void MissingSecondFileClosesTheFirstBeforeLoadingDefinitions()
    {
        OpenGame();
        var before = AssetManager.Instance.Count;
        var error = Assert.Throws<InvalidDataException>(() =>
            _content.OpenPacks(path => path == Towers ? throw new FileNotFoundException() : Pack(path)));

        Assert.Contains(Towers, error.Message);
        Assert.Equal(before, AssetManager.Instance.Count);
        Assert.Throws<InvalidOperationException>(() => _content.LoadAll());
        Assert.Null(SpriteManager.Instance.GetTemplate("support"));
        Assert.Null(SceneManager.Instance.Get("Main"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFailedLoadNamesTheArchiveAndKeepsEarlierPacksAliveUntilShutdown(bool breakGame)
    {
        OpenGame(breakGame);
        _content.OpenPacks(path => Pack(path, broken: !breakGame && path == Towers));
        var gameScene = new GameScene(_content);
        var error = Assert.Throws<InvalidDataException>(() => gameScene.CreateInitialScene());

        Assert.Contains(breakGame ? GameContent.ArchiveName : Path.GetFileName(Towers), error.Message);
        Assert.Same(Scene.Empty, gameScene.Current);
        Assert.NotNull(SpriteManager.Instance.GetTemplate("support"));
        Assert.Contains(AssetManager.Instance.GetAll(), archive => Path.GetFileName(archive.SourcePath) == Path.GetFileName(Support));
        Assert.Throws<InvalidOperationException>(() => gameScene.CreateInitialScene());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DisposingFailedHostAllowsFreshHostToLoadSamePacks(bool breakGame)
    {
        var archives = AssetManager.Instance.Count;
        using var failed = new StartupHost(breakGame, !breakGame);
        Assert.Throws<InvalidDataException>(() => failed.Initialize());
        Assert.Null(failed.Scene);
        Assert.NotNull(SpriteManager.Instance.GetTemplate("support"));

        failed.Dispose();

        Assert.True(failed.ReleasedBeforeClosingArchives);
        Assert.Equal(archives, AssetManager.Instance.Count);
        Assert.Null(SpriteManager.Instance.GetTemplate("tower"));

        using var next = new StartupHost();
        next.StartContent();
        Assert.Equal("Main", next.Scene!.ID);
        Assert.NotNull(SpriteManager.Instance.GetTemplate("tower"));
    }

    [Fact]
    public void FailedHostLeavesUnrelatedAndReplacementRegistrationsAlone()
    {
        var sprites = SpriteManager.Instance;
        var unrelated = sprites.CreateTemplate("other.tower");

        try
        {
            using var failed = new StartupHost(breakGame: true);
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

    private sealed class StartupHost(bool breakGame = false, bool breakPack = false) : GameHostBase
    {
        private readonly GameContent _content = new();
        internal bool ReleasedBeforeClosingArchives { get; private set; }

        // Exercise a fresh host through scene binding without starting the process-wide engine loop.
        internal void StartContent() => InitializeGameContent();

        protected override void ConfigurePlatform() { }

        protected override void LoadAssets()
        {
            OpenGame(_content, breakGame);
            _content.OpenPacks(path => Pack(path, broken: breakPack && path == Towers), LoadStartupArchive);
        }

        protected override Scene CreateInitialScene() => new GameScene(_content).CreateInitialScene();

        protected override void OnDisposed()
        {
            ReleasedBeforeClosingArchives = SpriteManager.Instance.GetTemplate("support") is null &&
                AssetManager.Instance.GetAll().Any(archive => Path.GetFileName(archive.SourcePath) == Path.GetFileName(Support));
            _content.Dispose();
        }
    }

    private void OpenGame(bool broken = false) => OpenGame(_content, broken);

    private static void OpenGame(GameContent content, bool broken)
    {
        using var game = Archive(("SceneDefinition_Main.gscn", broken ? "malformed" : """
            { "ID": "Main", "Layers": [{ "ID": "actors", "Columns": 1, "Rows": 1,
              "Sprites": [{ "TemplateKey": "tower" }] }] }
            """));
        content.LoadAssets(game);
    }

    private static MemoryStream Pack(string path, bool broken = false)
    {
        var key = path == Support ? "support" : "tower";
        return Archive(("SpriteDefinition_units.gspr", broken ? "malformed" : $$"""{"Key":"{{key}}"}"""));
    }

    private static MemoryStream Archive(params (string Entry, string Json)[] files)
    {
        var stream = new MemoryStream();

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var file in files)
            {
                using var writer = new StreamWriter(archive.CreateEntry(file.Entry).Open());
                writer.Write(file.Json);
            }
        }

        stream.Position = 0;
        return stream;
    }

    public void Dispose()
    {
        SceneManager.Instance.Get("Main")?.Dispose();
        SpriteManager.Instance.RemoveTemplate("tower");
        SpriteManager.Instance.RemoveTemplate("support");
        _content.Dispose();
    }
}
