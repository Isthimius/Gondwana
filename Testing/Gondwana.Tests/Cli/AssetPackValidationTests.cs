using System.Text;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tests.Cli;

public sealed class AssetPackValidationTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("asset-pack-").FullName;

    [Fact]
    public void OrdersSharedDependenciesOnceAndBreaksTiesById()
    {
        var root = Pack("root", "z", "a");
        var a = Pack("a", "common");
        var z = Pack("z", "common");
        var common = Pack("common");
        Assert.Equal(["common", "a", "z", "root"], AssetPackLoadOrder.Resolve([root, z, a, common]).Select(x => x.Id));
        Assert.Throws<InvalidDataException>(() => AssetPackLoadOrder.Resolve([a, common, common]));
        Assert.Throws<InvalidDataException>(() => AssetPackLoadOrder.Resolve([root, z, a]));
    }

    [Fact]
    public void ReportsCyclesIncompatibleEngineAndVersionConflicts()
    {
        var a = Pack("a", "b");
        var b = Pack("b", "a");
        var cycle = Assert.Throws<InvalidDataException>(() => AssetPackLoadOrder.Resolve([a, b]));
        Assert.Contains("a -> b -> a", cycle.Message);
        b.Dependencies.Clear();
        b.Version = "2.0.0";
        var conflict = Assert.Throws<InvalidDataException>(() => AssetPackLoadOrder.Resolve([a, b]));
        Assert.Contains("2.0.0", conflict.Message);
        b.MinimumEngineVersion = "999.0.0";
        Assert.Throws<InvalidDataException>(() => AssetPackLoadOrder.Resolve([b]));
    }

    [Fact]
    public void GameCanResolveATemplateThatItsNeighborCannotBorrow()
    {
        var art = Save("art", Pack("art"), "actors.gspr", """{"Key":"art.tower"}""");
        var scene = """
            { "ID":"maps.main", "Layers":[{"ID":"actors", "Columns":1, "Rows":1,
              "Sprites":[{"TemplateKey":"art.tower"}]}] }
            """;
        var maps = Save("maps", Pack("maps"), "castle.gscn", scene);
        var game = Save("castle", null, "game.gscn", scene.Replace("maps.main", "Main", StringComparison.Ordinal));
        var bytes = File.ReadAllBytes(maps);

        Assert.False(AssetPackValidator.Validate(maps).IsValid);
        var undeclared = AssetPackValidator.ValidateGame(game, [art, maps]);
        Assert.Contains(undeclared.Diagnostics, issue => issue.Message.Contains("art.tower", StringComparison.Ordinal));
        Assert.Equal(bytes, File.ReadAllBytes(maps));
        Assert.True(AssetPackValidator.ValidateGame(game, [art]).IsValid);

        using var draft = AssetsFile.LoadOrCreate(maps, null, false, register: false);
        AssetPackManifestEditor.Write(draft, Pack("maps", "art"));
        var resolved = AssetPackValidator.Validate(draft);
        Assert.True(resolved.IsValid, string.Join(Environment.NewLine, resolved.Diagnostics));
        Assert.Equal(["art", "maps"], resolved.LoadOrder.Select(pack => pack.Id));
        Assert.False(AssetPackValidator.Validate(maps).IsValid);
        draft.Save();
        Assert.True(AssetPackValidator.ValidateGame(game, [maps, art]).IsValid);
        File.Delete(art);
        var missing = AssetPackValidator.Validate(maps);
        Assert.False(missing.IsValid);
        Assert.Contains("art", Assert.Single(missing.Diagnostics).Source);
    }

    [Fact]
    public void UnprefixedKeysWarnWithoutChangingResolutionOrBlockingDistribution()
    {
        var art = Save("art", Pack("art"), "actors.gspr", """{"Key":"tower"}""");
        var path = Save("maps", Pack("maps", "art"), "castle.gscn", """
            { "ID":"maps.main", "Layers":[{"ID":"actors", "Columns":1, "Rows":1,
              "Sprites":[{"TemplateKey":"tower"}]}] }
            """);
        using var draft = AssetsFile.LoadOrCreate(path, null, false, register: false);

        foreach (var report in new[] { AssetPackValidator.Validate(draft), AssetPackValidator.Validate(path) })
        {
            Assert.True(report.IsValid);
            Assert.Equal(["art", "maps"], report.LoadOrder.Select(pack => pack.Id));
            var warning = Assert.Single(report.Diagnostics);
            Assert.Equal("pack.prefix", warning.Code);
            Assert.True(warning.IsWarning);
            Assert.Contains("tower", warning.Message);
            Assert.Contains("art.", warning.Message);
        }

        var game = Save("game", null, "other.gspr", """{"Key":"TOWER"}""");
        var conflict = AssetPackValidator.ValidateGame(game, [art, path]);
        Assert.False(conflict.IsValid);
        Assert.Contains(conflict.Diagnostics, issue => issue.Code == "pack.duplicate" && !issue.IsWarning);
    }

    [Fact]
    public void UnresolvedReferencesStillFailAlongsidePrefixWarnings()
    {
        var path = Save("maps", Pack("maps"), "castle.gscn", """
            { "ID":"Main", "Layers":[{"ID":"actors", "Columns":1, "Rows":1,
              "Sprites":[{"TemplateKey":"missing"}]}] }
            """);
        var report = AssetPackValidator.Validate(path);
        Assert.False(report.IsValid);
        Assert.Contains(report.Diagnostics, issue => issue.Code == "pack.prefix" && issue.IsWarning);
        Assert.Contains(report.Diagnostics, issue => issue.Code == "pack.reference" && !issue.IsWarning);
    }

    [Fact]
    public void MissingRootManifestIsDistinctFromAnUnusableDependency()
    {
        var art = Save("art", null, "actors.gspr", """{"Key":"art.tower"}""");
        var ordinary = AssetPackValidator.Validate(art);
        Assert.False(ordinary.IsValid);
        Assert.Equal("pack.manifest.missing", Assert.Single(ordinary.Diagnostics).Code);
        Assert.True(AssetPackValidator.ValidateGame(art, []).IsValid);

        var maps = Save("maps", Pack("maps", "art"), "walls.gspr", """{"Key":"maps.wall"}""");
        var dependent = AssetPackValidator.Validate(maps);
        Assert.False(dependent.IsValid);
        Assert.Equal("pack.dependency", Assert.Single(dependent.Diagnostics).Code);
    }

    [Fact]
    public void PrefixWarningDoesNotHideCaseInsensitiveTemplateCollisions()
    {
        var path = Save("art", Pack("art"), "actors.gspr", """{"Key":"art.tower"}""");
        using var draft = AssetsFile.LoadOrCreate(path, null, false, register: false);
        Add(draft, "other.gspr", """{"Key":"ART.TOWER"}""");
        var report = AssetPackValidator.Validate(draft);
        Assert.False(report.IsValid);
        Assert.Contains(report.Diagnostics, issue => issue.Code == "pack.prefix" && issue.IsWarning);
        var duplicate = Assert.Single(report.Diagnostics, issue => issue.Code == "pack.duplicate");
        Assert.False(duplicate.IsWarning);
        Assert.Contains("actors.gspr", duplicate.Source + duplicate.Message);
        Assert.Contains("other.gspr", duplicate.Source + duplicate.Message);
        Assert.True(AssetPackValidator.Validate(path).IsValid);
    }

    [Fact]
    public void StaleAuthoringHintWarnsOnlyWhenTheDeclaredProviderHasTheKey()
    {
        Save("art", Pack("art"), "actors.gspr", """{"Key":"art.tower"}""");
        var path = Save("maps", Pack("maps", "art"), "castle.gscn", """
            { "ID":"maps.main", "Layers":[{"ID":"actors", "Columns":1, "Rows":1,
              "Sprites":[{"TemplateKey":"art.tower"}]}],
              "SpriteSources":[{"TemplateKey":"art.tower","Kind":"LooseDefinitionFile","GsprPath":"old.gspr"}] }
            """);
        using var stream = File.OpenRead(path);
        using var draft = AssetsFile.Load(stream, password: null, register: false, sourcePath: path);
        var report = AssetPackValidator.Validate(draft);
        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Diagnostics));
        Assert.Equal("pack.hint", Assert.Single(report.Diagnostics).Code);
    }

    [Fact]
    public void ExplicitLooseMediaCannotBeSatisfiedByTheAuthorsFiles()
    {
        File.WriteAllBytes(Path.Combine(_root, "sound.wav"), [1, 2, 3]);
        var pack = Save("sounds", Pack("sounds"), "sounds.gsnd", """
            {"Key":"set","Resources":[{"Key":"sounds.crash","SourceKind":"LooseFile","FilePath":"sound.wav"}]}
            """);
        var report = AssetPackValidator.Validate(pack);
        Assert.Contains(report.Diagnostics, issue => issue.Message.Contains("sound.wav", StringComparison.Ordinal));
    }

    [Fact]
    public void ExternalUrisAreReportedWithoutDownloadingOrBlockingValidation()
    {
        var pack = Save("intro", Pack("intro"), "intro.gvid", """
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
        var provider = Save("art", Pack("art"), "tower.gspr", """{"Key":"art.tower"}""");

        using (var archive = AssetsFile.LoadOrCreate(provider, null, false, register: false))
        {
            Add(archive, "wall.gspr", """{"Key":"art.wall"}""");

            if (existing)
                Add(archive, "old.gspr", """{"Key":"art.unrelated"}""");

            archive.Save();
        }

        var consumer = Save("maps", Pack("maps", "art"), "main.gscn", """
            { "ID":"maps.main", "Layers":[{"ID":"actors", "Columns":1, "Rows":1,
              "Sprites":[{"TemplateKey":"art.tower"},{"TemplateKey":"art.wall"}]}],
              "SpriteSources":[
                 {"TemplateKey":"art.tower","Kind":"PackedDefinitionFile","AssetsFilePath":"art.gaf","AssetEntryName":"old.gspr"},
                 {"TemplateKey":"art.wall","Kind":"PackedDefinitionFile","AssetsFilePath":"art.gaf","AssetEntryName":"old.gspr"}] }
            """);
        var report = AssetPackValidator.Validate(consumer);
        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Diagnostics));
        Assert.Equal(2, report.Diagnostics.Count(problem => problem.Code == "pack.hint"));
    }

    [Theory]
    [InlineData("gsnd")]
    [InlineData("gvid")]
    public void GroupNamesAreUniqueAcrossDocumentsInOneArchive(string extension)
    {
        var path = Save("media", Pack("media"), "first." + extension, """{"Key":"group","Resources":[]}""");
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
        Save("art", Pack("art"), "walk.gani", System.Text.Json.JsonSerializer.Serialize(new
        {
            Key = "art.walk",
            ThrottleTime = throttle,
            CycleType = type,
            Frames = new[] { new { Tilesheet = "art.sheet" } }
        }));
        var consumer = Save("maps", Pack("maps", "art"), "state.gani", System.Text.Json.JsonSerializer.Serialize(new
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
        var report = AssetPackValidator.Validate(consumer);
        Assert.Contains(report.Diagnostics, issue => issue.Code == "pack.transition" && issue.Message.Contains(expected));
    }

    private static AssetPackManifest Pack(string id, params string[] requires) => new()
    {
        Id = id,
        DisplayName = id,
        Version = "1.0.0",
        Dependencies = requires.Select(key => new AssetPackDependency { Id = key, Version = "1.0.0" }).ToList()
    };

    private string Save(string name, AssetPackManifest? manifest, string entry, string json)
    {
        var path = Path.Combine(_root, name + ".gaf");
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);

        if (manifest is not null)
            AssetPackManifestEditor.Write(archive, manifest);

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
