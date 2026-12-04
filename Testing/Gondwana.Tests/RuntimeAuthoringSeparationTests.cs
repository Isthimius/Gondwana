using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Gondwana.Tests;

/// <summary>Separates complete authoring documents from their runtime representation.</summary>
[Collection("Global engine state")]
public sealed partial class RuntimeAuthoringSeparationTests
{
    private sealed record Format(
        Func<string, object> Parse,
        Func<object, IReadOnlyList<string>> Validate,
        Action<string, object> Save,
        Func<string, object> Load,
        Func<object, DefinitionLoadStamp?> Stamp);

    private static Format GetFormat(string format) => format switch
    {
        "gani" => new(
            json => AnimationDefinitionSerializer.Instance.FromJson(json),
            value => AnimationDefinitionValidator.Validate((AnimationDefinition)value),
            (path, value) => AnimationDefinitionSerializer.Instance.Save(path, (AnimationDefinition)value),
            path => AnimationDefinitionSerializer.Instance.Load(path),
            value => ((AnimationDefinition)value).LoadStamp),
        "gscn" => new(
            json => SceneDefinitionSerializer.Instance.FromJson(json),
            value => SceneDefinitionValidator.Validate((SceneDefinition)value),
            (path, value) => SceneDefinitionSerializer.Instance.Save(path, (SceneDefinition)value),
            path => SceneDefinitionSerializer.Instance.Load(path),
            value => ((SceneDefinition)value).LoadStamp),
        "gspr" => new(
            json => SpriteDefinitionSerializer.Instance.FromJson(json),
            value => SpriteDefinitionValidator.Validate((SpriteDefinition)value),
            (path, value) => SpriteDefinitionSerializer.Instance.Save(path, (SpriteDefinition)value),
            path => SpriteDefinitionSerializer.Instance.Load(path),
            value => ((SpriteDefinition)value).LoadStamp),
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    };

    private static JObject Member(string format) => JObject.Parse(format switch
    {
        "gani" => """{"Key":"animation","Frames":[{"Tilesheet":"terrain","RegionName":"default"}]}""",
        "gscn" => """{"ID":"scene","Layers":[]}""",
        "gspr" => """{"Key":"sprites","Sprites":[]}""",
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    });

    [Theory]
    [InlineData("gani")]
    [InlineData("gscn")]
    [InlineData("gspr")]
    public void AuthoringParsingRetainsSemanticErrorsButRejectsNullSourceEntries(string format)
    {
        var api = GetFormat(format);
        var json = Member(format);
        json["TilesheetSources"] = new JArray(new JObject { ["Tilesheet"] = "unused", ["GtsPath"] = "" });
        var definition = api.Parse(json.ToString());
        Assert.NotEmpty(api.Validate(definition));
        Assert.Single((JArray)JObject.FromObject(definition)["TilesheetSources"]!);
        json["TilesheetSources"] = new JArray(JValue.CreateNull());
        Assert.Throws<InvalidDataException>(() => api.Parse(json.ToString()));
    }

    [Theory]
    [InlineData("gani")]
    [InlineData("gscn")]
    [InlineData("gspr")]
    public void DefinitionRoundTripRetainsUnusedSourcesAndEditedSourcesInvalidateLoadStamp(string format)
    {
        string directory = Path.Combine(Path.GetTempPath(), "AuthoringSeparation-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);

        try
        {
            var api = GetFormat(format);
            var json = Member(format);
            json["TilesheetSources"] = new JArray(new JObject { ["Tilesheet"] = "unused", ["GtsPath"] = "unused.gts" });
            string path = Path.Combine(directory, "document." + format);
            api.Save(path, api.Parse(json.ToString()));
            var loaded = api.Load(path);
            string before = JsonConvert.SerializeObject(loaded);
            api.Save(path, loaded);
            Assert.Equal(before, JsonConvert.SerializeObject(loaded));
            Assert.Equal("unused.gts", (string?)JObject.FromObject(api.Load(path))["TilesheetSources"]![0]!["GtsPath"]);
            var stamp = Assert.IsType<DefinitionLoadStamp>(api.Stamp(loaded));
            Assert.NotNull(stamp.Materialized(loaded, () => loaded));

            switch (loaded)
            {
                case AnimationDefinition animation:
                    animation.TilesheetSources[0].GtsPath = "edited.gts";
                    break;
                case SceneDefinition scene:
                    scene.TilesheetSources[0].GtsPath = "edited.gts";
                    break;
                case SpriteDefinition sprites:
                    sprites.TilesheetSources[0].GtsPath = "edited.gts";
                    break;
            }

            Assert.Null(stamp.Materialized(loaded, () => loaded));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
