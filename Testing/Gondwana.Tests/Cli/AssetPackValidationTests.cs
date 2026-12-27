using System.Text;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using SkiaSharp;

namespace Gondwana.Tests.Cli;

public sealed class AssetPackValidationTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("asset-pack-").FullName;

    private const string Movement = """
        { "Definitions": [], "StateMachines": [
          { "Key":"movement", "DefaultState":"Idle", "States":[{"Name":"Idle"}] }
        ] }
        """;

    [Fact]
    public void MissingInitialStateBlocksTheDraftSavedGameAndInstallation()
    {
        var path = Save("art", "movement.gani", Movement);

        using (var draft = AssetsFile.LoadOrCreate(path, null, false, register: false))
        {
            Add(draft, "actors.gspr", """
                { "Definitions":[
                  {"Key":"guard","AnimationStateMachineKey":"movement","CurrentState":"iDLe"},
                  {"Key":"archer","AnimationStateMachineKey":"MOVEMENT","CurrentState":"Missing"},
                  {"Key":"rider","AnimationStateMachineKey":"movement"}
                ] }
                """);
            AssertMissingState(AssetPackValidator.Validate(draft));
            draft.Save();
        }

        AssertMissingState(AssetPackValidator.Validate(path));
        var game = Save("game", "tower.gspr", """{"Key":"tower"}""");
        var error = Assert.Throws<InvalidDataException>(() => new AssetPackProject(game).Install(path));
        Assert.Contains("Missing", error.Message);
        Assert.False(File.Exists(Path.Combine(_root, "packs", "art.gaf")));

        static void AssertMissingState(AssetPackReport report)
        {
            var problem = Assert.Single(report.Diagnostics);
            Assert.False(report.IsValid);
            Assert.Equal("pack.state", problem.Code);
            Assert.Contains("actors.gspr", problem.Source);
            Assert.Contains("archer", problem.Message);
            Assert.Contains("Missing", problem.Message);
            Assert.Contains("movement", problem.Message, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData("iDLe", true)]
    [InlineData("Moving", false)]
    public void SpriteStateUsesTheRuntimeProviderOrTheExactAuthoredMachine(string state, bool validAtRuntime)
    {
        var provider = Save("art", "machine.gani", Movement);
        File.WriteAllText(Path.Combine(_root, "authored.gani"), Movement.Replace("Idle", "Moving", StringComparison.Ordinal));
        var game = Save("game", "actor.gspr", $$"""
            { "Key":"guard","AnimationStateMachineKey":"movement","CurrentState":"{{state}}",
              "AnimationSources":[{"AnimationKey":"MOVEMENT","IsStateMachine":true,
                "Kind":"LooseDefinitionFile","GaniPath":"authored.gani"}] }
            """);

        var runtime = AssetPackValidator.ValidateGame(game, [provider]);
        var editor = AssetPackValidator.ValidateAuthoring(game);

        Assert.Equal(validAtRuntime, runtime.IsValid);
        Assert.Equal(!validAtRuntime, editor.IsValid);
        var rejected = validAtRuntime ? editor : runtime;
        Assert.Contains(rejected.Diagnostics, issue => issue.Code == "pack.state" && !issue.IsWarning);
    }

    [Fact]
    public void PlainGafWithOptionalReadmeWorksInMemoryAndOnDisk()
    {
        var path = Save("Keep2", "actors.gspr", """{"Key":"tower"}""");
        using var draft = AssetsFile.LoadOrCreate(path, null, false, register: false);
        Assert.Empty(AssetPackValidator.Validate(path).Diagnostics);
        using var readme = new MemoryStream("Tower sprite"u8.ToArray());
        draft.Add(AssetTypes.Misc, "README.txt", readme);
        Assert.Empty(AssetPackValidator.Validate(draft).Diagnostics);
        draft.Save();

        var report = AssetPackValidator.Validate(path);
        Assert.Equal([path], report.LoadOrder);
        Assert.Empty(report.Diagnostics);
    }

    [Fact]
    public void OnlySelectedArchivesInLoadOrderCanSupplyMissingKeys()
    {
        var art = Save("Art", "actors.gspr", """{"Key":"tower"}""");
        var scene = """
            { "ID":"Main", "Layers":[{"ID":"actors", "Columns":1, "Rows":1,
              "Sprites":[{"TemplateKey":"tower"}]}] }
            """;
        var maps = Save("maps", "castle.gscn", scene);
        var game = Save("game", "game.gscn", scene.Replace("Main", "Game", StringComparison.Ordinal));
        var bytes = File.ReadAllBytes(maps);
        using var draft = AssetsFile.LoadOrCreate(maps, null, false, register: false);

        foreach (var report in new[] { AssetPackValidator.Validate(maps), AssetPackValidator.Validate(draft),
            AssetPackValidator.ValidateGame(game, [maps, art]) })
        {
            Assert.False(report.IsValid);
            Assert.Contains(report.Diagnostics, issue => issue.Code == "pack.reference" &&
                !issue.IsWarning && issue.Message.Contains("tower", StringComparison.Ordinal));
        }

        var ordered = AssetPackValidator.ValidateGame(game, [art, maps]);
        Assert.True(ordered.IsValid, string.Join(Environment.NewLine, ordered.Diagnostics));
        Assert.Equal([art, maps, game], ordered.LoadOrder);
        Assert.Equal(bytes, File.ReadAllBytes(maps));
    }

    [Fact]
    public void DuplicatesAcrossGameAndSelectedFilesAreErrors()
    {
        var art = Save("art", "actors.gspr", """{"Key":"tower"}""");
        var game = Save("game", "other.gspr", """{"Key":"TOWER"}""");
        var report = AssetPackValidator.ValidateGame(game, [art]);
        Assert.False(report.IsValid);
        Assert.Contains(report.Diagnostics, issue => issue.Code == "pack.duplicate" && !issue.IsWarning);
        Assert.False(AssetPackValidator.ValidateGame(game, [game]).IsValid);
    }

    [Fact]
    public void MissingArchiveIsReportedWithoutCreatingIt()
    {
        var path = Path.Combine(_root, "absent.gaf");
        var result = AssetPackValidator.Validate(path);
        Assert.False(result.IsValid);
        Assert.Equal(path, Assert.Single(result.Diagnostics).Source);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void DraftDetectsCaseInsensitiveTemplateCollisions()
    {
        var path = Save("art", "actors.gspr", """{"Key":"art.tower"}""");
        using var draft = AssetsFile.LoadOrCreate(path, null, false, register: false);
        Add(draft, "other.gspr", """{"Key":"ART.TOWER"}""");
        var report = AssetPackValidator.Validate(draft);
        Assert.False(report.IsValid);
        var duplicate = Assert.Single(report.Diagnostics, issue => issue.Code == "pack.duplicate");
        Assert.False(duplicate.IsWarning);
        Assert.Contains("actors.gspr", duplicate.Source + duplicate.Message);
        Assert.Contains("other.gspr", duplicate.Source + duplicate.Message);
        Assert.True(AssetPackValidator.Validate(path).IsValid);
    }

    [Fact]
    public void StaleAuthoringHintWarnsWhenASelectedFileHasTheKey()
    {
        var provider = Save("art", "actors.gspr", """{"Key":"art.tower"}""");
        var path = Save("maps", "castle.gscn", """
            { "ID":"maps.main", "Layers":[{"ID":"actors", "Columns":1, "Rows":1,
              "Sprites":[{"TemplateKey":"art.tower"}]}],
              "SpriteSources":[{"TemplateKey":"art.tower","Kind":"LooseDefinitionFile","GsprPath":"old.gspr"}] }
            """);
        var report = AssetPackValidator.ValidateGame(path, [provider]);
        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Diagnostics));
        Assert.Equal("pack.hint", Assert.Single(report.Diagnostics).Code);
    }

    [Fact]
    public void ExplicitLooseMediaCannotBeSatisfiedByTheAuthorsFiles()
    {
        File.WriteAllBytes(Path.Combine(_root, "sound.wav"), [1, 2, 3]);
        var pack = Save("sounds", "sounds.gsnd", """
            {"Key":"set","Resources":[{"Key":"sounds.crash","SourceKind":"LooseFile","FilePath":"sound.wav"}]}
            """);
        var report = AssetPackValidator.Validate(pack);
        Assert.Contains(report.Diagnostics, issue => issue.Message.Contains("sound.wav", StringComparison.Ordinal));
        Assert.False(report.IsValid);

        var authoring = AssetPackValidator.ValidateAuthoring(pack);
        var warning = Assert.Single(authoring.Diagnostics);
        Assert.True(authoring.IsValid);
        Assert.Empty(authoring.LoadOrder);
        Assert.Equal("pack.external", warning.Code);
        Assert.Equal(Path.Combine(_root, "sound.wav"), warning.ExternalLocation?.Path);
        Assert.Null(warning.ExternalLocation?.AssetEntryName);
        File.Delete(Path.Combine(_root, "sound.wav"));
        Assert.False(AssetPackValidator.ValidateAuthoring(pack).IsValid);
    }

    [Fact]
    public void AuthoringFollowsOnlyReferencedEntriesAndChecksTheirDependenciesOnce()
    {
        var art = Save("art", "bee.gts", """
            {"Name":"bee","Image":{"AssetsFilePath":"art.gaf","AssetEntryName":"bee.png"},
             "Regions":[{"Name":"default","Area":"0, 0, 16, 16","TileSize":"16, 16"}]}
            """);

        using (var provider = AssetsFile.LoadOrCreate(art, null, false, register: false))
        {
            Add(provider, "unrelated.gspr", """{"Key":"tower"}""");
            using var bitmap = new SKBitmap(16, 16);
            using var image = SKImage.FromBitmap(bitmap);
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = new MemoryStream(png.ToArray());
            provider.Add(AssetTypes.Image, "bee.png", stream);
            provider.Save();
        }

        var path = Save("game", "actor.gspr", """{"Key":"tower"}""");
        using var game = AssetsFile.LoadOrCreate(path, null, false, register: false);
        Add(game, "bee.gani", """
            {"Definitions":[
              {"Key":"bee.idle","ThrottleTime":0.1,"Frames":[{"Tilesheet":"bee","RegionName":"default","XTile":0,"YTile":0}],
               "TilesheetSources":[{"Tilesheet":"bee","Kind":"PackedDefinitionFile","AssetsFilePath":"art.gaf","AssetEntryName":"bee.gts"}]},
              {"Key":"bee.move","ThrottleTime":0.1,"Frames":[{"Tilesheet":"bee","RegionName":"default","XTile":0,"YTile":0}],
               "TilesheetSources":[{"Tilesheet":"bee","Kind":"PackedDefinitionFile","AssetsFilePath":"art.gaf","AssetEntryName":"bee.gts"}]}
            ]}
            """);
        Assert.Empty(AssetPackValidator.ValidateAuthoring(path).Diagnostics);
        Assert.False(AssetPackValidator.Validate(game).IsValid);
        var draft = AssetPackValidator.ValidateAuthoring(game, _ => throw new InvalidOperationException("Unexpected prompt"));
        Assert.True(draft.IsValid, string.Join(Environment.NewLine, draft.Diagnostics));
        var warning = Assert.Single(draft.Diagnostics);
        Assert.Equal("pack.external", warning.Code);
        Assert.Equal(art, warning.ExternalLocation?.Path);
        Assert.Equal("bee.gts", warning.ExternalLocation?.AssetEntryName);
        game.Save();
        Assert.True(AssetPackValidator.ValidateAuthoring(path).IsValid);

        using (var provider = AssetsFile.LoadOrCreate(art, null, false, register: false))
        {
            provider.Remove(AssetTypes.Image, "bee.png");
            provider.Save();
        }

        var broken = AssetPackValidator.ValidateAuthoring(path);
        Assert.Contains(broken.Diagnostics, issue => !issue.IsWarning && issue.Message.Contains("bee.png", StringComparison.Ordinal));
    }

    [Fact]
    public void ExplicitLooseDefinitionMustContainTheSelectedMember()
    {
        var actor = Path.Combine(_root, "tower.gspr");
        var path = Save("maps", "main.gscn", """
            {"ID":"main","Layers":[{"ID":"actors","Columns":1,"Rows":1,"Sprites":[{"TemplateKey":"tower"}]}],
             "SpriteSources":[{"TemplateKey":"tower","Kind":"LooseDefinitionFile","GsprPath":"tower.gspr"}]}
            """);
        File.WriteAllText(actor, """{"Key":"tower"}""");
        var report = AssetPackValidator.ValidateAuthoring(path);
        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Diagnostics));
        Assert.Equal(actor, Assert.Single(report.Diagnostics).ExternalLocation?.Path);
        File.WriteAllText(actor, """{"Key":"other"}""");
        Assert.False(AssetPackValidator.ValidateAuthoring(path).IsValid);
    }

    [Fact]
    public void DraftCannotUseItsOwnDeletedEntryFromDiskOrAnUnrelatedArchive()
    {
        Save("other", "tower.gspr", """{"Key":"tower"}""");
        var path = Save("maps", "main.gscn", """
            {"ID":"main","Layers":[{"ID":"actors","Columns":1,"Rows":1,"Sprites":[{"TemplateKey":"tower"}]}],
             "SpriteSources":[{"TemplateKey":"tower","Kind":"PackedDefinitionFile","AssetsFilePath":"maps.gaf","AssetEntryName":"tower.gspr"}]}
            """);
        using var draft = AssetsFile.LoadOrCreate(path, null, false, register: false);
        Add(draft, "tower.gspr", """{"Key":"tower"}""");
        draft.Save();
        draft.Remove(AssetTypes.SpriteDefinition, "tower.gspr");
        Assert.Empty(AssetPackValidator.ValidateAuthoring(path).Diagnostics);
        Assert.False(AssetPackValidator.ValidateAuthoring(draft).IsValid);
    }

    [Fact]
    public void ExternalUrisAreReportedWithoutDownloadingOrBlockingValidation()
    {
        var pack = Save("intro", "intro.gvid", """
            {"Key":"intro","Resources":[{"Key":"episode","SourceKind":"Uri","SourceUri":"https://example.invalid/intro.mp4"}]}
            """);
        var report = AssetPackValidator.Validate(pack);
        Assert.True(report.IsValid);
        Assert.Equal("pack.uri", Assert.Single(report.Diagnostics).Code);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IndependentMembersCanMoveFromTheSameMissingOrStaleHint(bool existing)
    {
        var provider = Save("art", "tower.gspr", """{"Key":"art.tower"}""");

        using (var archive = AssetsFile.LoadOrCreate(provider, null, false, register: false))
        {
            Add(archive, "wall.gspr", """{"Key":"art.wall"}""");

            if (existing)
                Add(archive, "old.gspr", """{"Key":"art.unrelated"}""");

            archive.Save();
        }

        var consumer = Save("maps", "main.gscn", """
            { "ID":"maps.main", "Layers":[{"ID":"actors", "Columns":1, "Rows":1,
              "Sprites":[{"TemplateKey":"art.tower"},{"TemplateKey":"art.wall"}]}],
              "SpriteSources":[
                 {"TemplateKey":"art.tower","Kind":"PackedDefinitionFile","AssetsFilePath":"art.gaf","AssetEntryName":"old.gspr"},
                 {"TemplateKey":"art.wall","Kind":"PackedDefinitionFile","AssetsFilePath":"art.gaf","AssetEntryName":"old.gspr"}] }
            """);
        var report = AssetPackValidator.ValidateGame(consumer, [provider]);
        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Diagnostics));
        Assert.Equal(2, report.Diagnostics.Count(problem => problem.Code == "pack.hint"));
    }

    [Theory]
    [InlineData("gsnd")]
    [InlineData("gvid")]
    public void GroupNamesAreUniqueAcrossDocumentsInOneArchive(string extension)
    {
        var path = Save("media", "first." + extension, """{"Key":"group","Resources":[]}""");
        using var draft = AssetsFile.LoadOrCreate(path, null, false, register: false);
        Add(draft, "second." + extension, """{"Key":"group","Resources":[]}""");
        var report = AssetPackValidator.Validate(draft);
        Assert.Contains(report.Diagnostics, issue => issue.Code == "pack.duplicate" &&
            issue.Message.Contains("first.") && issue.Source.Contains("second."));
    }

    [Theory]
    [InlineData("Repeating", 0.25, false, "Simple")]
    [InlineData("Repeating", 0.25, true, "Simple")]
    [InlineData("Simple", 0, false, "duration")]
    [InlineData("Simple", 0, true, "duration")]
    public void TransitionsCheckCyclesInAnotherArchive(string type, double throttle, bool onEnd, string expected)
    {
        var provider = Save("art", "walk.gani", System.Text.Json.JsonSerializer.Serialize(new
        {
            Key = "art.walk",
            ThrottleTime = throttle,
            CycleType = type,
            Frames = new[] { new { Tilesheet = "art.sheet" } }
        }));
        var consumer = Save("maps", "state.gani", System.Text.Json.JsonSerializer.Serialize(new
        {
            Definitions = Array.Empty<object>(),
            StateMachines = new[]
            {
                new
                {
                    Key = "maps.state", DefaultState = "Idle",
                    States = new[] { new { Name = "Idle", AnimationKey = "art.walk" }, new { Name = "Done", AnimationKey = "art.walk" } },
                    Transitions = new[]
                    {
                        new
                        {
                            From = "Idle", To = "Done", Timing = onEnd ? "OnCycleEnd" : "Conditional",
                            AnimationKeys = onEnd ? Array.Empty<string>() : new[] { "art.walk" }
                        }
                    }
                }
            }
        }));
        var report = AssetPackValidator.ValidateGame(consumer, [provider]);
        Assert.Contains(report.Diagnostics, issue => issue.Code == "pack.transition" && issue.Message.Contains(expected));
    }

    private string Save(string name, string entry, string json)
    {
        var path = Path.Combine(_root, name + ".gaf");
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        Add(archive, entry, json);
        archive.Save();
        return path;
    }

    private static void Add(AssetsFile archive, string name, string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        archive.Add(AssetImportPlan.InferType(name), name, stream);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
