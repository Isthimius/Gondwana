using System.Text;
using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Newtonsoft.Json.Linq;

namespace Gondwana.Tests;

public sealed partial class RuntimeAuthoringSeparationTests
{
    public static IEnumerable<object[]> LoadingCases()
    {
        foreach (var source in SourceCases())
        {
            foreach (string route in new[] { "loose", "stream", "packed" })
                yield return [.. source, route];
        }
    }

    private static object[] LoadRuntime(string format, string route, string path, Stream stream, AssetsFile archive, bool all, bool trackProvenance = true) => (format, route, all) switch
    {
        ("gani", "loose", false) => [AnimationDefinitionSerializer.LoadCycle(path, trackProvenance)],
        ("gani", "stream", false) => [AnimationDefinitionSerializer.LoadCycle(stream, identity: null, trackProvenance)],
        ("gani", "packed", false) => [AnimationDefinitionSerializer.LoadCycle(archive, "document", trackProvenance)],
        ("gani", "loose", true) => AnimationDefinitionSerializer.LoadAllCycles(path, trackProvenance).Cast<object>().ToArray(),
        ("gani", "stream", true) => AnimationDefinitionSerializer.LoadAllCycles(stream, trackProvenance).Cast<object>().ToArray(),
        ("gani", "packed", true) => AnimationDefinitionSerializer.LoadAllCycles(archive, "document", trackProvenance).Cast<object>().ToArray(),
        ("gscn", "loose", false) => [SceneDefinitionSerializer.LoadScene(path, trackProvenance)],
        ("gscn", "stream", false) => [SceneDefinitionSerializer.LoadScene(stream, identity: null, trackProvenance)],
        ("gscn", "packed", false) => [SceneDefinitionSerializer.LoadScene(archive, "document", trackProvenance)],
        ("gscn", "loose", true) => SceneDefinitionSerializer.LoadAllScenes(path, trackProvenance).Cast<object>().ToArray(),
        ("gscn", "stream", true) => SceneDefinitionSerializer.LoadAllScenes(stream, trackProvenance).Cast<object>().ToArray(),
        ("gscn", "packed", true) => SceneDefinitionSerializer.LoadAllScenes(archive, "document", trackProvenance).Cast<object>().ToArray(),
        ("gspr", "loose", false) => SpriteDefinitionSerializer.LoadSprites(path, trackProvenance).Cast<object>().ToArray(),
        ("gspr", "stream", false) => SpriteDefinitionSerializer.LoadSprites(stream, identity: null, trackProvenance).Cast<object>().ToArray(),
        ("gspr", "packed", false) => SpriteDefinitionSerializer.LoadSprites(archive, "document", trackProvenance).Cast<object>().ToArray(),
        ("gspr", "loose", true) => SpriteDefinitionSerializer.LoadAllSprites(path, trackProvenance).SelectMany(group => group).Cast<object>().ToArray(),
        ("gspr", "stream", true) => SpriteDefinitionSerializer.LoadAllSprites(stream, trackProvenance).SelectMany(group => group).Cast<object>().ToArray(),
        ("gspr", "packed", true) => SpriteDefinitionSerializer.LoadAllSprites(archive, "document", trackProvenance).SelectMany(group => group).Cast<object>().ToArray(),
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    };

    [Theory]
    [MemberData(nameof(LoadingCases))]
    public void RuntimeConvenienceLoadersIgnoreOptionalSourceSemantics(string format, string metadata, bool all, string route)
    {
        using var dependencies = new RuntimeDependencies();
        var members = new JArray();

        foreach (string name in all ? new[] { "active", "second" } : new[] { "active" })
        {
            var member = dependencies.Member(format, name);
            AddSources(member, format, metadata);
            members.Add(member);
        }

        string json = all ? new JObject { ["Definitions"] = members }.ToString() : members[0].ToString();
        string directory = Path.Combine(Path.GetTempPath(), "RuntimeLoad-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);

        try
        {
            string path = Path.Combine(directory, "document." + format);
            File.WriteAllText(path, json);
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
            using var archive = AssetsFile.LoadOrCreate(Path.Combine(directory, "content.gaf"));
            var type = format switch
            {
                "gani" => AssetTypes.AnimationDefinition,
                "gscn" => AssetTypes.SceneDefinition,
                _ => AssetTypes.SpriteDefinition
            };

            archive.Add(type, "document", stream);
            stream.Position = 0;
            var runtime = LoadRuntime(format, route, path, stream, archive, all);

            try
            {
                Assert.Equal(members.Count, runtime.Length);
                Assert.All(runtime, AssertRuntimeDependencies);
                Assert.True(stream.CanRead);
            }
            finally
            {
                DisposeRuntime(runtime);
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("gani")]
    [InlineData("gscn")]
    [InlineData("gspr")]
    public void RuntimeParsingStillRejectsMalformedJsonAndDocumentStructures(string format)
    {
        string[] invalidDocuments =
        [
            "{",
            "null",
            "[]",
            "{\"Definitions\":null}",
            "{\"Definitions\":[null]}",
            "{\"Definitions\":[{\"Definitions\":[]}]}",
            "{\"Definitions\":[],\"Key\":\"mixed\"}",
            "{\"Definitions\":[],\"Definitions\":[]}"
        ];

        foreach (string json in invalidDocuments)
        {
            foreach (bool all in new[] { false, true })
            {
                using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
                Assert.Throws<InvalidDataException>(() => LoadRuntime(
                    format,
                    "stream",
                    "unused",
                    stream,
                    null!,
                    all));
                Assert.True(stream.CanRead);
            }
        }
    }

    [Theory]
    [InlineData("gani")]
    [InlineData("gscn")]
    [InlineData("gspr")]
    public void InvalidRuntimeDependenciesStillFailAndRollbackEarlierMembers(string format)
    {
        using var dependencies = new RuntimeDependencies();
        var valid = dependencies.Member(format);
        var invalid = dependencies.Member(format, "broken");
        AddSources(valid, format, "null");
        AddSources(invalid, format, "null");

        if (format == "gani")
            invalid["Frames"]![0]!["Tilesheet"] = "missing";
        else if (format == "gscn")
            invalid["Layers"]![0]!["Tiles"]![0]!["AnimationKey"] = "missing";
        else
            invalid["Sprites"]![0]!["SceneLayerId"] = "missing";

        var definitions = new[] { DeserializeMember(format, valid), DeserializeMember(format, invalid) };
        int sceneCount = Gondwana.Scenes.Scene.GetAllScenes().Count;
        int spriteCount = Gondwana.Drawing.Sprites.SpriteManager.Instance._spriteList.Count;
        int cycleCount = Gondwana.Drawing.Animation.Cycle._cycles.Count;
        Assert.Throws<InvalidDataException>(() => Materialize(definitions, document: true));
        Assert.Equal(sceneCount, Gondwana.Scenes.Scene.GetAllScenes().Count);
        Assert.Equal(spriteCount, Gondwana.Drawing.Sprites.SpriteManager.Instance._spriteList.Count);
        Assert.Equal(cycleCount, Gondwana.Drawing.Animation.Cycle._cycles.Count);
    }
}
