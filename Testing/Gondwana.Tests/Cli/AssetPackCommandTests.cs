using System.Text.Json;
using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tests.Cli;

public sealed partial class SemanticAssetPackTests
{
    private static string WritePackManifest(string path, string id, params string[] requires)
    {
        var manifest = new AssetPackManifest
        {
            Id = id,
            Version = "1.0.0",
            DisplayName = "Tower pack",
            Dependencies = requires.Select(key => new AssetPackDependency { Id = key, Version = "1.0.0" }).ToList()
        };
        File.WriteAllText(path, manifest.ToJson());
        return path;
    }

    [Fact]
    public void InstallingARenamedDownloadRebasesSelfReferencesAndHashesTheInstalledBytes()
    {
        Image("tower.png");
        var sheets = TilesheetDefinitionSerializer.Instance;
        sheets.Save(Path.Combine(Source, "stone.gts"), Sheet("siege.stone", "tower.png"));
        var manifest = WritePackManifest(Path.Combine(_root, "manifest.json"), "siege");
        var download = Path.Combine(_root, "bundle.gaf");
        Assert.Equal(0, Run("assets", "pack", Source, download, "--manifest", manifest));
        var original = File.ReadAllBytes(download);
        Directory.CreateDirectory(Path.GetDirectoryName(Output)!);

        using (var game = AssetsFile.LoadOrCreate(Output, null, false, register: false))
            game.Save();

        var plan = new AssetPackProject(Output).Install(download);
        plan.Commit();
        var installed = Path.Combine(Path.GetDirectoryName(Output)!, "packs", "siege.gaf");
        Assert.Equal(original, File.ReadAllBytes(download));
        Assert.False(File.Exists(Path.Combine(_root, "siege.gaf")));
        Assert.Equal(0, new AssetPackProject(Output).Install(download).ChangedFiles);
        File.Delete(download);
        Directory.Delete(Source, recursive: true);
        Assert.DoesNotContain("modified", Assert.Single(new AssetPackProject(Output).List()));
        Assert.True(AssetPackValidator.Validate(installed).IsValid);
        using var copy = AssetsFile.LoadOrCreate(installed, null, false, register: false);
        var source = sheets.Load(copy, "stone.gts").Image;
        Assert.Equal("tower.png", source.AssetEntryName);
        Assert.Equal("siege.gaf", Path.GetFileName(source.AssetsFilePath));
    }

    [Fact]
    public async Task PackCommandBuildsAndInspectsAStandaloneTowerInACleanDirectory()
    {
        Image("tower.png");
        TilesheetDefinitionSerializer.Instance.Save(Path.Combine(Source, "stone.gts"), Sheet("siege.stone", "tower.png"));
        AnimationDefinitionSerializer.Instance.Save(Path.Combine(Source, "damage.gani"), new AnimationDefinition
        {
            Key = "siege.damage",
            ThrottleTime = .2,
            Frames = [new() { Tilesheet = "siege.stone" }]
        });

        SpriteDefinitionSerializer.Instance.Save(Path.Combine(Source, "tower.gspr"), new SpriteDefinition
        {
            Key = "siege.tower",
            Frame = new() { Tilesheet = "siege.stone" },
            AnimationKey = "siege.damage"
        });

        var manifest = Path.Combine(Source, "metadata.json");
        File.WriteAllText(manifest, """
            {"schemaVersion":1,"id":"siege","version":"1.0.0","displayName":"Fortifications",
             "licenseEntry":"LICENSE.txt","thumbnailEntry":"tower.png","author":"Example Studio"}
            """);
        File.WriteAllText(Path.Combine(Source, "LICENSE.txt"), "Fixture");
        var output = Path.Combine(_root, "clean", "siege.gaf");
        Assert.Equal(0, Run("assets", "pack", Source, output, "--manifest", manifest));
        Assert.True(File.Exists(manifest));
        Directory.Delete(Source, recursive: true);
        using var archive = AssetsFile.LoadOrCreate(output, null, false, register: false);
        Assert.Equal("siege", AssetPackManifest.Read(archive)?.Id);
        Assert.DoesNotContain(archive.GetAllEntries(), entry => entry.AssetName == "metadata.json");
        Assert.Single(archive.GetAllEntries(), entry => entry.AssetName == AssetPackManifest.EntryName);
        var inspect = await RunAssetsCli("inspect", output);
        Assert.Equal(0, inspect.ExitCode);
        Assert.Contains("siege 1.0.0", inspect.Output);
        Assert.Contains("Fortifications", inspect.Output);
        Assert.Contains("Example Studio", inspect.Output);
        var report = await RunAssetsCli("validate", output, "--pack", "--json");
        Assert.Equal(0, report.ExitCode);
        using var json = JsonDocument.Parse(report.Output);
        Assert.True(json.RootElement.GetProperty("isValid").GetBoolean());
        Assert.Equal("siege", Assert.Single(json.RootElement.GetProperty("loadOrder").EnumerateArray()).GetProperty("id").GetString());
        Assert.Empty(json.RootElement.GetProperty("diagnostics").EnumerateArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PackCommandValidatesOnlyDeclaredProvidersAndReportsMissingDependencies(bool explicitSource)
    {
        var art = Directory.CreateDirectory(Path.Combine(_root, "art")).FullName;
        var provider = Path.Combine(_root, "packs", "art.gaf");
        var providerJson = WritePackManifest(Path.Combine(_root, "art.json"), "art");
        File.WriteAllText(Path.Combine(art, "actor.gspr"), """{"Key":"art.tower"}""");
        Assert.Equal(0, Run("pack", art, provider, "--manifest", providerJson));
        var consumer = Path.Combine(_root, "packs", "maps.gaf");
        var scene = new SceneDefinition
        {
            ID = "maps.main",
            Layers = [new() { ID = "ground", Columns = 1, Rows = 1, Sprites = [new() { TemplateKey = "art.tower" }] }]
        };

        if (explicitSource)
            scene.SpriteSources.Add(SceneSpriteSourceDefinition.Packed("art.tower", provider, "actor.gspr"));

        SceneDefinitionSerializer.Instance.Save(Path.Combine(Source, "board.gscn"), scene);
        var metadata = WritePackManifest(Path.Combine(_root, "maps.json"), "maps");
        Assert.Equal(1, Run("assets", "pack", Source, consumer, "--manifest", metadata));
        Assert.False(File.Exists(consumer));
        WritePackManifest(metadata, "maps", "art");
        var originalProvider = File.ReadAllBytes(provider);
        Assert.Equal(1, Run("assets", "pack", Source, provider, "--manifest", metadata));
        Assert.Equal(originalProvider, File.ReadAllBytes(provider));
        Assert.Equal(0, Run("assets", "pack", Source, consumer, "--manifest", metadata));
        var inspect = await RunAssetsCli("inspect", consumer);
        Assert.Contains("Requires: art 1.0.0", inspect.Output);
        var validation = await RunAssetsCli("validate", consumer, "--pack", "--scope", Path.GetDirectoryName(provider)!, "--json");
        Assert.Equal(0, validation.ExitCode);
        using var json = JsonDocument.Parse(validation.Output);
        Assert.Equal(["art", "maps"], json.RootElement.GetProperty("loadOrder")
            .EnumerateArray().Select(pack => pack.GetProperty("id").GetString()));

        var before = File.ReadAllBytes(consumer);
        File.Delete(provider);
        Assert.Equal(1, Run("assets", "pack", Source, consumer, "--manifest", metadata));
        Assert.Equal(before, File.ReadAllBytes(consumer));
        var missing = await RunAssetsCli("validate", consumer, "--pack", "--json");
        Assert.Equal(1, missing.ExitCode);
        using var failure = JsonDocument.Parse(missing.Output);
        Assert.False(failure.RootElement.GetProperty("isValid").GetBoolean());
        Assert.Contains("art", failure.RootElement.GetProperty("diagnostics").ToString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PackCommandAllowsAStaleHintWhenThePackSuppliesTheTemplate(bool packed)
    {
        var manifest = WritePackManifest(Path.Combine(_root, "manifest.json"), "siege");
        File.WriteAllText(Path.Combine(Source, "tower.gspr"), """{"Key":"siege.tower"}""");
        SceneDefinitionSerializer.Instance.Save(Path.Combine(Source, "board.gscn"), new SceneDefinition
        {
            ID = "siege.main",
            Layers = [new() { ID = "ground", Columns = 1, Rows = 1, Sprites = [new() { TemplateKey = "siege.tower" }] }],
            SpriteSources = [packed
                ? SceneSpriteSourceDefinition.Packed("siege.tower", Output, "old.gspr")
                : SceneSpriteSourceDefinition.Loose("siege.tower", "old.gspr")]
        });

        Assert.Equal(0, Run("assets", "pack", Source, Output, "--manifest", manifest));
        var report = await RunAssetsCli("validate", Output, "--pack", "--json");
        Assert.Equal(0, report.ExitCode);
        using var json = JsonDocument.Parse(report.Output);
        var diagnostic = Assert.Single(json.RootElement.GetProperty("diagnostics").EnumerateArray());
        Assert.Equal("pack.hint", diagnostic.GetProperty("code").GetString());
        Assert.True(diagnostic.GetProperty("isWarning").GetBoolean());
    }

    [Fact]
    public async Task PackAndAppendAllowExistingKeysAndReportPrefixWarnings()
    {
        var manifest = WritePackManifest(Path.Combine(_root, "manifest.json"), "siege");
        File.WriteAllText(Path.Combine(Source, "tower.gspr"), """{"Key":"tower"}""");
        var packed = await RunAssetsCli("pack", Source, Output, "--manifest", manifest);
        Assert.Equal(0, packed.ExitCode);
        Assert.Contains("Warning [pack.prefix]", packed.Output);
        Assert.Equal(0, Run("pack", Source, Output, "--manifest", manifest, "--append"));

        var validation = await RunAssetsCli("validate", Output, "--pack", "--json");
        Assert.Equal(0, validation.ExitCode);
        using var report = JsonDocument.Parse(validation.Output);
        Assert.True(report.RootElement.GetProperty("isValid").GetBoolean());
        var issue = Assert.Single(report.RootElement.GetProperty("diagnostics").EnumerateArray());
        Assert.Equal("pack.prefix", issue.GetProperty("code").GetString());
        Assert.True(issue.GetProperty("isWarning").GetBoolean());
    }

    [Fact]
    public void PackCommandProtectsExistingOutputOnManifestConflictsAndStagedValidationFailures()
    {
        var manifest = WritePackManifest(Path.Combine(_root, "manifest.json"), "siege");
        var entry = Path.Combine(Source, "tower.gspr");
        File.WriteAllText(entry, """{"Key":"siege.tower"}""");
        Assert.Equal(0, Run("pack", Source, Output, "--manifest", manifest));
        var saved = File.ReadAllBytes(Output);
        WritePackManifest(manifest, "siege", "missing");
        Assert.Equal(1, Run("pack", Source, Output, "--manifest", manifest, "--append"));
        Assert.Equal(saved, File.ReadAllBytes(Output));

        WritePackManifest(manifest, "siege");
        var other = Path.Combine(Source, AssetPackManifest.EntryName);
        File.Copy(manifest, other);
        Assert.Equal(1, Run("pack", Source, Output, "--manifest", manifest));
        Assert.Equal(saved, File.ReadAllBytes(Output));
        File.Delete(other);
        File.WriteAllText(manifest, """{"schemaVersion":999}""");
        Assert.Equal(1, Run("pack", Source, Output, "--manifest", manifest));
        Assert.Equal(saved, File.ReadAllBytes(Output));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(Output)!));
    }

    [Fact]
    public async Task PackValidationUsesCredentialMapsWithoutExposingSecretsAndRemainsOptIn()
    {
        File.WriteAllText(Path.Combine(Source, "notes.txt"), "Ordinary archive");
        Assert.Equal(0, Run("pack", Source, Output));
        Assert.Equal(0, (await RunAssetsCli("validate", Output)).ExitCode);
        Assert.Equal(1, (await RunAssetsCli("validate", Output, "--pack")).ExitCode);
        var metadata = WritePackManifest(Path.Combine(Source, AssetPackManifest.EntryName), "art");
        const string password = "temporary-test-only";
        Assert.Equal(0, Run("pack", Source, Output, "--manifest", metadata, "--password", password, "--encrypt"));
        Assert.Equal(1, (await RunAssetsCli("validate", Output, "--pack")).ExitCode);
        var map = Path.Combine(_root, "credentials.json");
        File.WriteAllText(map, JsonSerializer.Serialize(new Dictionary<string, string> { [Output] = password }));
        var result = await RunAssetsCli("validate", Output, "--pack", "--credentials", map, "--json");
        Assert.Equal(0, result.ExitCode);
        Assert.DoesNotContain(password, result.Output + result.Error);
        using var report = JsonDocument.Parse(result.Output);
        Assert.True(report.RootElement.GetProperty("isValid").GetBoolean());
    }
}
