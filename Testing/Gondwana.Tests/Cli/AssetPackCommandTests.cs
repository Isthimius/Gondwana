using System.Text;
using System.Text.Json;
using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;

namespace Gondwana.Tests.Cli;

public sealed partial class SemanticAssetPackTests
{
    [Fact]
    public async Task PackCommandBuildsAndInspectsAStandaloneTowerInACleanDirectory()
    {
        Image("tower.png");
        TilesheetDefinitionSerializer.Instance.Save(Path.Combine(Source, "stone.gts"), Sheet("stone", "tower.png"));
        AnimationDefinitionSerializer.Instance.Save(Path.Combine(Source, "damage.gani"), new AnimationDefinition
        {
            Key = "damage",
            ThrottleTime = .2,
            Frames = [new() { Tilesheet = "stone" }]
        });

        SpriteDefinitionSerializer.Instance.Save(Path.Combine(Source, "tower.gspr"), new SpriteDefinition
        {
            Key = "tower",
            Frame = new() { Tilesheet = "stone" },
            AnimationKey = "damage"
        });

        var output = Path.Combine(_root, "clean", "siege.gaf");
        Assert.Equal(0, Run("assets", "pack", Source, output));
        Directory.Delete(Source, recursive: true);
        var inspect = await RunAssetsCli("inspect", output);
        Assert.Equal(0, inspect.ExitCode);
        Assert.Contains("Entries: 4", inspect.Output);
        Assert.Contains("tower.gspr", inspect.Output);
        Assert.Contains("tower.png", inspect.Output);

        Directory.CreateDirectory(Source);
        File.WriteAllText(Path.Combine(Source, "README.txt"), "Load the tower before the scene.");
        Assert.Equal(0, Run("pack", Source, output, "--append"));
        Directory.Delete(Source, recursive: true);

        using (var archive = AssetsFile.LoadOrCreate(output, null, false, register: false))
        {
            var notes = Assert.Single(archive.GetAllEntries(), entry => entry.AssetType == AssetTypes.Misc);
            Assert.Equal("readme.txt", notes.AssetName);
            Assert.Equal("tower", SpriteDefinitionSerializer.Instance.Load(archive, "tower.gspr").Key);
        }

        var report = await RunAssetsCli("validate", output, "--pack", "--json");
        Assert.Equal(0, report.ExitCode);
        using var json = JsonDocument.Parse(report.Output);
        Assert.True(json.RootElement.GetProperty("isValid").GetBoolean());
        Assert.Equal(output, Assert.Single(json.RootElement.GetProperty("loadOrder").EnumerateArray()).GetString());
        Assert.Empty(json.RootElement.GetProperty("diagnostics").EnumerateArray());
    }

    [Fact]
    public async Task PackValidationRejectsAnImageFromANeighboringGaf()
    {
        Image("art.png");
        var provider = Path.Combine(Path.GetDirectoryName(Output)!, "art.gaf");
        Assert.Equal(0, Run("pack", Source, provider));
        File.Delete(Path.Combine(Source, "art.png"));

        var sheet = Sheet("stone", "unused");
        sheet.Image.FilePath = null;
        sheet.Image.AssetsFilePath = provider;
        sheet.Image.AssetEntryName = "art.png";
        TilesheetDefinitionSerializer.Instance.Save(Path.Combine(Source, "stone.gts"), sheet);
        Assert.Equal(1, Run("pack", Source, Output));
        Assert.Equal(0, Run("pack", Source, Output, "--allow-external"));

        var report = await RunAssetsCli("validate", Output, "--pack", "--json");
        Assert.Equal(1, report.ExitCode);
        using var json = JsonDocument.Parse(report.Output);
        Assert.False(json.RootElement.GetProperty("isValid").GetBoolean());
        Assert.Contains("art.png", json.RootElement.GetProperty("diagnostics").ToString());
    }

    [Fact]
    public async Task PackValidationRejectsDuplicateTemplateKeysAcrossEntries()
    {
        File.WriteAllText(Path.Combine(Source, "tower.gspr"), """{"Key":"tower"}""");
        Assert.Equal(0, Run("pack", Source, Output));

        using (var archive = AssetsFile.LoadOrCreate(Output, null, false, register: false))
        {
            using var data = new MemoryStream("""{"Key":"Tower"}"""u8.ToArray());
            archive.Add(AssetTypes.SpriteDefinition, "other.gspr", data);
            archive.Save();
        }

        var report = await RunAssetsCli("validate", Output, "--pack", "--json");
        Assert.Equal(1, report.ExitCode);
        using var json = JsonDocument.Parse(report.Output);
        Assert.False(json.RootElement.GetProperty("isValid").GetBoolean());
        Assert.Contains(json.RootElement.GetProperty("diagnostics").EnumerateArray(),
            item => item.GetProperty("code").GetString() == "pack.duplicate" && !item.GetProperty("isWarning").GetBoolean());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PackValidationAllowsAStaleHintWhenThePackSuppliesTheTemplate(bool packed)
    {
        File.WriteAllText(Path.Combine(Source, "tower.gspr"), """{"Key":"tower"}""");
        Assert.Equal(0, Run("pack", Source, Output));
        var scene = new SceneDefinition
        {
            ID = "main",
            Layers = [new() { ID = "ground", Columns = 1, Rows = 1, Sprites = [new() { TemplateKey = "tower" }] }],
            SpriteSources = [packed
                ? SceneSpriteSourceDefinition.Packed("tower", Output, "old.gspr")
                : SceneSpriteSourceDefinition.Loose("tower", "old.gspr")]
        };

        using (var archive = AssetsFile.LoadOrCreate(Output, null, false, register: false))
        {
            using var data = new MemoryStream(Encoding.UTF8.GetBytes(SceneDefinitionSerializer.Instance.ToJson(scene)));
            archive.Add(AssetTypes.SceneDefinition, "board.gscn", data);
            archive.Save();
        }

        var report = await RunAssetsCli("validate", Output, "--pack", "--json");
        Assert.Equal(0, report.ExitCode);
        using var json = JsonDocument.Parse(report.Output);
        var diagnostic = Assert.Single(json.RootElement.GetProperty("diagnostics").EnumerateArray());
        Assert.Equal("pack.hint", diagnostic.GetProperty("code").GetString());
        Assert.True(diagnostic.GetProperty("isWarning").GetBoolean());
    }

    [Fact]
    public async Task PackValidationUsesCredentialMapsWithoutExposingSecrets()
    {
        File.WriteAllText(Path.Combine(Source, "notes.txt"), "Ordinary archive");
        Assert.Equal(0, Run("pack", Source, Output));
        Assert.Equal(0, (await RunAssetsCli("validate", Output)).ExitCode);
        Assert.Equal(0, (await RunAssetsCli("validate", Output, "--pack")).ExitCode);
        const string password = "temporary-test-only";
        Assert.Equal(0, Run("pack", Source, Output, "--password", password, "--encrypt"));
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
