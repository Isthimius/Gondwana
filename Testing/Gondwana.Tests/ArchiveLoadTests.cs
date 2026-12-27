using System.Drawing;
using System.Text;
using Gondwana.Assets;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes;
using SkiaSharp;

namespace Gondwana.Tests;

/// <summary>Exercises the archive loader through the public facade and the real runtime registries.</summary>
[Collection("Global engine state")]
public sealed class ArchiveLoadTests : IDisposable
{
    private readonly EngineSerializers _serializers = Engine.Instance.Serializers;

    // A named, unsaved GAF keeps its entries in memory and supplies an origin for provenance.
    private readonly AssetsFile _archive = NewArchive();

    private static AssetsFile NewArchive() => AssetsFile.LoadOrCreate(
        Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.gaf"), null, false, register: false);

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void ResolvesPackedDependenciesAcrossDocumentsAndReturnsLogicalScenes(bool trackProvenance, bool explicitImagePath)
    {
        using var other = AssetsFile.LoadOrCreate(_archive.FilePath);
        AddGame(explicitImagePath);
        var content = _serializers.LoadAll(_archive, trackProvenance);
        var sheet = Assert.Single(content.Tilesheets);
        Assert.Same(_archive, sheet.AssetIdentifier!.AssetsFile);
        Assert.DoesNotContain(_archive, AssetManager.Instance.GetAll());
        var cycle = Assert.Single(content.Cycles);
        var template = Assert.Single(content.SpriteTemplates);
        var machine = AnimationManager.Instance.GetStateMachine("archive.movement");
        Assert.Same(sheet, TilesheetRegistry.Instance.GetOrNull("archive.sheet"));
        Assert.True(AnimationManager.Instance.TryGetRegisteredCycle("archive.walk", out var registered));
        Assert.Same(cycle, registered);
        Assert.Same(template, SpriteManager.Instance.GetTemplate("archive.actor"));
        Assert.Same(machine, Assert.Single(content.StateMachines));
        Assert.Equal("archive.intro", Assert.Single(content.Videos).Key);
        Assert.Equal(Path.GetDirectoryName(_archive.FilePath), content.BaseDirectory);

        var scene = content.Scenes["archive.board"];
        Assert.Same(scene, SceneManager.Instance.Get("archive.board"));
        Assert.Equal("archive.menu", content.Scenes["archive.menu"].ID);
        var actor = Assert.Single(SpriteManager.Instance.AllSprites, sprite => sprite.SceneLayer.Scene == scene);
        Assert.Same(template, actor.Template);
        Assert.Same(machine, actor.StateMachine!.Definition);
        Assert.Equal("Walking", actor.CurrentState);
        Assert.Equal(sheet.GetFrame(1, 0), actor.CurrentFrame);

        Assert.Equal(trackProvenance ? "art.gts" : null, sheet.DefinitionProvenance?.AssetEntryName);
        Assert.Equal(trackProvenance ? "walk.gani" : null, cycle.DefinitionProvenance?.AssetEntryName);
        Assert.Equal(trackProvenance ? "movement.gani" : null, machine.DefinitionProvenance?.AssetEntryName);
        Assert.Equal(trackProvenance ? "actors.gspr" : null, template.DefinitionProvenance?.AssetEntryName);
        Assert.Equal(trackProvenance ? "levels.gscn" : null, scene.DefinitionProvenance?.AssetEntryName);
    }

    [Fact]
    public void SceneFreeArchiveSuppliesAnUnplacedTemplateAndIndependentPlacementsInTwoScenes()
    {
        AddActors(explicitImagePath: true);
        Add(AssetTypes.SpriteDefinition, "reserve.gspr", """
            { "Key": "archive.reserve", "Frame": { "Tilesheet": "archive.sheet" } }
            """);
        var pack = _serializers.LoadAll(_archive);
        Assert.Empty(pack.Scenes);
        var actor = Assert.Single(pack.SpriteTemplates, template => template.Key == "archive.actor");
        var reserve = Assert.Single(pack.SpriteTemplates, template => template.Key == "archive.reserve");
        Assert.Same(reserve, SpriteManager.Instance.GetTemplate("archive.reserve"));
        Assert.DoesNotContain(SpriteManager.Instance.AllSprites, sprite => sprite.Template == reserve);

        using var game = NewArchive();
        Add(game, AssetTypes.SceneDefinition, "levels.gscn", """
            { "Definitions": [
              { "ID": "archive.board", "Layers": [{ "ID": "actors", "Columns": 2, "Rows": 1,
                "Tiles": [{ "Frame": { "Tilesheet": "archive.sheet" } }],
                "Sprites": [{ "TemplateKey": "archive.actor", "Position": { "X": 1, "Y": 0 },
                              "Overrides": { "CurrentState": "Walking" } }] }] },
              { "ID": "archive.menu", "Layers": [{ "ID": "actors", "Columns": 1, "Rows": 1,
                "Sprites": [{ "TemplateKey": "archive.actor", "Overrides": { "Visible": false } }] }] }
            ] }
            """);
        var levels = _serializers.LoadAll(game);
        Assert.Empty(levels.SpriteTemplates);
        Assert.Empty(levels.Tilesheets);
        var sprites = SpriteManager.Instance.AllSprites;
        var board = Assert.Single(sprites, sprite => sprite.SceneLayer.Scene == levels.Scenes["archive.board"]);
        var menu = Assert.Single(sprites, sprite => sprite.SceneLayer.Scene == levels.Scenes["archive.menu"]);
        Assert.Same(actor, board.Template);
        Assert.Same(actor, menu.Template);
        Assert.NotSame(board, menu);
        Assert.Equal(1f, board.GetPosition().X);
        Assert.Equal(0f, menu.GetPosition().X);
        Assert.True(board.Visible);
        Assert.False(menu.Visible);
        Assert.Equal("Walking", board.CurrentState);
        Assert.Equal("Idle", menu.CurrentState);
        Assert.Equal(Assert.Single(pack.Tilesheets).GetFrame(1, 0), board.CurrentFrame);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FailedConsumerPreservesTheProviderAndCanRetry(bool duplicate)
    {
        AddActors(explicitImagePath: false);
        var pack = _serializers.LoadAll(_archive);
        using var game = NewArchive();
        Add(game, AssetTypes.SceneDefinition, "levels.gscn", """
            { "ID": "archive.board", "Layers": [{ "ID": "actors", "Columns": 1, "Rows": 1,
              "Sprites": [{ "TemplateKey": "archive.actor" }] }] }
            """);

        if (duplicate)
            Add(game, AssetTypes.SpriteDefinition, "conflict.gspr", """{ "Key": "ARCHIVE.ACTOR" }""");
        else
            Add(game, AssetTypes.SceneDefinition, "z-broken.gscn", """
                { "ID": "archive.broken", "Layers": [{ "ID": "actors", "Columns": 1, "Rows": 1,
                  "Sprites": [{ "TemplateKey": "archive.missing" }] }] }
                """);

        var before = SpriteManager.Instance.AllSprites.ToArray();
        var failure = Assert.Throws<InvalidDataException>(() => _serializers.LoadAll(game));
        Assert.Contains(duplicate ? "ARCHIVE.ACTOR" : "archive.missing", failure.Message);
        Assert.Null(SceneManager.Instance.Get("archive.board"));
        Assert.Equal(before, SpriteManager.Instance.AllSprites);
        Assert.Same(Assert.Single(pack.SpriteTemplates), SpriteManager.Instance.GetTemplate("archive.actor"));
        Assert.Same(Assert.Single(pack.Tilesheets), TilesheetRegistry.Instance.GetOrNull("archive.sheet"));
        Assert.Same(Assert.Single(pack.StateMachines), AnimationManager.Instance.GetStateMachine("archive.movement"));

        if (duplicate)
            game.Remove(AssetTypes.SpriteDefinition, "conflict.gspr");
        else
            game.Remove(AssetTypes.SceneDefinition, "z-broken.gscn");

        Assert.Single(_serializers.LoadAll(game).Scenes);
    }

    [Fact]
    public void MissingTemplateInLaterSceneRollsBackOnlyNewRegistrations()
    {
        using var retained = new Scene();
        using var sheet = TilesheetRegistry.Instance.LoadFromBitmap("archive.retained", new SKBitmap(16, 16));
        using var cycle = new Cycle(new FrameSequence(sheet.GetFrame(0, 0)), .1, "archive.retained");
        var machine = new AnimationStateMachine(new AnimationStateMachineDefinition
        {
            Key = "archive.retained",
            DefaultState = "Ready",
            States = [new() { Name = "Ready", AnimationKey = cycle.CycleKey }]
        });
        AnimationManager.Instance.RegisterStateMachine(machine);
        var template = SpriteManager.Instance.CreateTemplate("archive.retained");
        var sprites = SpriteManager.Instance.AllSprites.ToArray();
        var active = AnimationManager.Instance.AnimatingTiles.ToArray();
        AddGame();
        Add(AssetTypes.SceneDefinition, "z-broken.gscn", """
            { "ID": "archive.broken", "Layers": [{ "ID": "objects", "Columns": 1, "Rows": 1,
              "Sprites": [{ "TemplateKey": "archive.missing" }] }] }
            """);

        Assert.Throws<InvalidDataException>(() => _serializers.LoadAll(_archive));
        Assert.Null(SceneManager.Instance.Get("archive.broken"));
        Assert.Null(SceneManager.Instance.Get("archive.board"));
        Assert.Null(SceneManager.Instance.Get("archive.menu"));
        Assert.Equal(sprites, SpriteManager.Instance.AllSprites);
        Assert.Equal(active, AnimationManager.Instance.AnimatingTiles);
        Assert.Null(SpriteManager.Instance.GetTemplate("archive.actor"));
        Assert.Null(AnimationManager.Instance.FindStateMachine("archive.movement"));
        Assert.False(AnimationManager.Instance.TryGetRegisteredCycle("archive.walk", out _));
        Assert.Null(TilesheetRegistry.Instance.GetOrNull("archive.sheet"));
        Assert.Same(retained, SceneManager.Instance.Get(retained.ID));
        Assert.Same(template, SpriteManager.Instance.GetTemplate(template.Key));
        Assert.Same(machine, AnimationManager.Instance.GetStateMachine(machine.Key));
        Assert.True(AnimationManager.Instance.TryGetRegisteredCycle(cycle.CycleKey, out var registered));
        Assert.Same(cycle, registered);
        Assert.Same(sheet, TilesheetRegistry.Instance.GetOrNull(sheet.Name));

        _archive.Remove(AssetTypes.SceneDefinition, "z-broken.gscn");
        var retry = _serializers.LoadAll(_archive);
        Assert.Equal("archive.board", retry.Scenes["archive.board"].ID);
        Assert.Equal("archive.actor", Assert.Single(retry.SpriteTemplates).Key);
    }

    [Fact]
    public void DuplicateCycleKeysAcrossEntriesAreRejectedCaseInsensitively()
    {
        AddGame();
        Add(AssetTypes.AnimationDefinition, "other.gani", """
            { "Key": "ARCHIVE.WALK", "ThrottleTime": 0.1, "Frames": [{ "Tilesheet": "archive.sheet" }] }
            """);

        Assert.Throws<InvalidDataException>(() => _serializers.LoadAll(_archive));
        Assert.False(AnimationManager.Instance.TryGetRegisteredCycle("archive.walk", out _));
        Assert.Null(TilesheetRegistry.Instance.GetOrNull("archive.sheet"));
    }

    [Fact]
    public void ExistingSheetIsNeverReplacedByAnArchiveWithTheSameKey()
    {
        using var original = TilesheetRegistry.Instance.LoadFromBitmap("archive.sheet", new SKBitmap(16, 16));
        AddGame();

        Assert.Throws<InvalidDataException>(() => _serializers.LoadAll(_archive));
        Assert.Same(original, TilesheetRegistry.Instance.GetOrNull("archive.sheet"));
        Assert.Same(original, original.GetFrame(0, 0).Tilesheet);
    }

    [Fact]
    public void ReportsMissingLooseSheetWithoutFollowingAuthoringPaths()
    {
        Add(AssetTypes.SceneDefinition, "level.gscn", """
            { "ID": "archive.missing", "TilesheetSources": [
              { "Tilesheet": "archive.tower", "Kind": "LooseDefinitionFile", "GtsPath": "tower.gts" }
            ], "Layers": [{ "ID": "ground", "Columns": 1, "Rows": 1,
              "Tiles": [{ "X": 0, "Y": 0, "Frame": { "Tilesheet": "archive.tower" } }] }] }
            """);

        var error = Assert.Throws<InvalidDataException>(() => _serializers.LoadAll(_archive));
        Assert.Contains("level.gscn", error.Message);
        Assert.Contains("archive.tower", error.Message);
        Assert.Contains("tower.gts", error.Message);
        Assert.Null(SceneManager.Instance.Get("archive.missing"));
    }

    [Fact]
    public void EmptyAndMediaOnlyArchivesLeaveTheSceneChoiceToTheCaller()
    {
        Assert.Empty(_serializers.LoadAll(_archive).Scenes);
        Add(AssetTypes.Misc, "data.txt", "raw data");
        var result = _serializers.LoadAll(_archive);
        Assert.Empty(result.Scenes);
        Assert.Empty(result.Tilesheets);
        using var data = _archive.Get(AssetTypes.Misc, "data.txt");
        Assert.NotNull(data);
    }

    [Fact]
    public void FailedImageReadClosesOnlyTheArchiveOpenedByTheLoader()
    {
        using var retained = AssetsFile.LoadOrCreate(Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.gaf"));
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.gaf");

        try
        {
            using (var external = AssetsFile.LoadOrCreate(path, null, false, register: false))
            {
                external.Add(AssetTypes.Misc, "note.txt", () => new MemoryStream([1]));
                external.Save();
            }

            Add(AssetTypes.TilesheetDefinition, "outside.gts", _serializers.Tilesheets.ToJson(new TilesheetDefinition
            {
                Name = "archive.outside",
                Image = new() { AssetsFilePath = path, AssetEntryName = "missing.png" },
                Regions = [new() { Name = "default", Area = new Rectangle(0, 0, 16, 16), TileSize = new Size(16, 16) }]
            }));

            var failure = Assert.Throws<InvalidOperationException>(() => _serializers.LoadAll(_archive));
            Assert.Contains("missing.png", failure.Message);
            Assert.DoesNotContain(AssetManager.Instance.GetAll(), file => file.FilePath == path);
            Assert.Contains(retained, AssetManager.Instance.GetAll());
        }
        finally
        {
            File.Delete(path);
        }
    }

    private void AddGame(bool explicitImagePath = false)
    {
        // Dependents precede their inputs. The machine-only document also sorts before its cycle.
        Add(AssetTypes.SceneDefinition, "levels.gscn", """
            { "Definitions": [
              { "ID": "archive.board", "Layers": [{ "ID": "actors", "Columns": 1, "Rows": 1,
                "Sprites": [{ "TemplateKey": "archive.actor", "Overrides": { "CurrentState": "Walking" } }] }] },
              { "ID": "archive.menu", "Layers": [] }
            ] }
            """);
        AddActors(explicitImagePath);
    }

    private void AddActors(bool explicitImagePath)
    {
        Add(AssetTypes.SpriteDefinition, "actors.gspr", """
            { "Key": "archive.actor", "AnimationStateMachineKey": "archive.movement", "StartAnimation": true, "Visible": true }
            """);
        Add(AssetTypes.AnimationDefinition, "movement.gani", """
            { "Definitions": [], "StateMachines": [{ "Key": "archive.movement", "DefaultState": "Idle",
              "States": [{ "Name": "Idle" }, { "Name": "Walking", "AnimationKey": "archive.walk" }] }] }
            """);
        Add(AssetTypes.AnimationDefinition, "walk.gani", """
            { "Key": "archive.walk", "ThrottleTime": 0.1, "Frames": [{ "Tilesheet": "archive.sheet", "XTile": 1 }] }
            """);
        Add(AssetTypes.TilesheetDefinition, "art.gts", _serializers.Tilesheets.ToJson(new TilesheetDefinition
        {
            Name = "archive.sheet",
            Image = new()
            {
                AssetsFilePath = explicitImagePath ? Path.GetFileName(_archive.FilePath) : null,
                AssetEntryName = "actor.png"
            },
            Regions = [new() { Name = "default", Area = new Rectangle(0, 0, 32, 16), TileSize = new Size(16, 16) }]
        }));
        using var bitmap = new SKBitmap(32, 16);
        using var image = SKImage.FromBitmap(bitmap);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = new MemoryStream(png.ToArray());
        _archive.Add(AssetTypes.Image, "actor.png", stream);
        Add(AssetTypes.VideoDefinition, "media.gvid", """
            { "Key": "archive.intro", "Resources": [{ "Key": "intro", "SourceKind": "Uri",
              "SourceUri": "https://example.invalid/intro.mp4" }] }
            """);
    }

    private void Add(AssetTypes type, string name, string json) => Add(_archive, type, name, json);

    private static void Add(AssetsFile archive, AssetTypes type, string name, string json)
    {
        using var data = new MemoryStream(Encoding.UTF8.GetBytes(json));
        archive.Add(type, name, data);
    }

    public void Dispose()
    {
        SceneManager.Instance.Get("archive.board")?.Dispose();
        SceneManager.Instance.Get("archive.menu")?.Dispose();
        SceneManager.Instance.Get("archive.broken")?.Dispose();
        SpriteManager.Instance.RemoveTemplate("archive.actor");
        SpriteManager.Instance.RemoveTemplate("archive.retained");
        SpriteManager.Instance.RemoveTemplate("archive.reserve");

        foreach (var key in new[] { "archive.movement", "archive.retained" })
        {
            if (AnimationManager.Instance.FindStateMachine(key) is { } machine)
                AnimationManager.Instance.UnregisterStateMachine(machine);
        }

        AnimationManager.Instance.RemoveCycle("archive.walk");
        TilesheetRegistry.Instance.Remove("archive.sheet", dispose: true);
        _archive.Dispose();
    }
}
