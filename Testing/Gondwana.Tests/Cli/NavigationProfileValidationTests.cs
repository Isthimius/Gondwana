using System.Text;
using Gondwana.Assets;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tests.Cli;

public sealed partial class SemanticAssetPackTests
{
    [Theory]
    [InlineData("infantry", false, null, true)]
    [InlineData("Swimmer", false, null, false)]
    [InlineData("Swimmer", true, null, true)]
    [InlineData("Swimmer", true, "swimmer", true)]
    public void SceneAndPackValidationApplyOverridesBeforeCheckingInheritedProfiles(
        string sceneProfile,
        bool hasOverride,
        string? placementProfile,
        bool valid)
    {
        var scene = GuardScene("Castle", sceneProfile);

        if (hasOverride)
            scene.Layers[0].Sprites[0].Overrides = new() { NavigationProfileName = placementProfile };

        Directory.CreateDirectory(Path.GetDirectoryName(Output)!);

        using (var archive = AssetsFile.LoadOrCreate(Output, null, false, register: false))
        {
            using var templates = new MemoryStream(Encoding.UTF8.GetBytes("""
                {"Definitions":[{"Key":"Unused","NavigationProfileName":"Ghost"},{"Key":"Guard","NavigationProfileName":"Infantry"}]}
                """));
            using var scenes = new MemoryStream(Encoding.UTF8.GetBytes(SceneDefinitionSerializer.Instance.ToJson(scene)));
            archive.Add(AssetTypes.SpriteDefinition, "actors.gspr", templates);
            archive.Add(AssetTypes.SceneDefinition, "map.gscn", scenes);
            archive.Save();
        }

        Assert.Equal(0, RunDefinition("sprite-validate", Output, "--entry", "actors.gspr"));
        Assert.Equal(valid ? 0 : 1, RunDefinition("scene-validate", Output, "--entry", "map.gscn"));
        var report = AssetPackValidator.Validate(Output);
        Assert.Equal(valid, report.IsValid);

        if (!valid)
        {
            var error = Assert.Single(report.Diagnostics);
            Assert.Equal("pack.navigation", error.Code);
            Assert.Contains("map.gscn", error.Source);
            Assert.Contains("Castle", error.Message);
            Assert.Contains("Infantry", error.Message);
            Assert.Contains("guard", error.Message);
        }
    }

    [Fact]
    public void EachSceneMemberChecksItsOwnTemplateSourceForTheSameKey()
    {
        var castle = GuardScene("Castle", "Infantry");
        var island = GuardScene("Island", "Swimmer");
        castle.SpriteSources.Add(SceneSpriteSourceDefinition.Loose("Guard", "castle.gspr"));
        island.SpriteSources.Add(SceneSpriteSourceDefinition.Loose("Guard", "island.gspr"));
        File.WriteAllText(Path.Combine(Source, "castle.gspr"), """{"Key":"Guard","NavigationProfileName":"Infantry"}""");
        File.WriteAllText(Path.Combine(Source, "island.gspr"), """{"Key":"Guard","NavigationProfileName":"Swimmer"}""");

        var path = Path.Combine(Source, "maps.gscn");
        var scenes = new SceneDefinitionDocument { Definitions = [castle, island] };
        SceneDefinitionSerializer.Instance.SaveDocument(path, scenes);
        Assert.Equal(0, RunDefinition("scene-validate", path));

        island.NavigationProfiles.Clear();
        SceneDefinitionSerializer.Instance.SaveDocument(path, scenes);
        Assert.Equal(1, RunDefinition("scene-validate", path));
    }

    private static SceneDefinition GuardScene(string id, string profile) => new()
    {
        ID = id,
        NavigationProfiles = [new() { Name = profile }],
        Layers = [new() { ID = "actors", Columns = 1, Rows = 1, Sprites = [new() { TemplateKey = "guard" }] }]
    };
}
