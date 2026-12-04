using System.Drawing;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace Gondwana.Tests;

public sealed partial class RuntimeAuthoringSeparationTests
{
    public static IEnumerable<object[]> SourceCases()
    {
        foreach (string format in new[] { "gani", "gscn", "gspr" })
        {
            foreach (string metadata in new[] { "omitted", "empty", "null-collection", "stale", "packed", "blank", "duplicate", "incomplete", "kind", "null" })
            {
                yield return [format, metadata, false];
                yield return [format, metadata, true];
            }
        }
    }

    private sealed class RuntimeDependencies : IDisposable
    {
        internal Tilesheet Sheet { get; } = TilesheetRegistry.Instance.LoadFromBitmap("separation-terrain", new SKBitmap(32, 16));
        internal Scene Scene { get; } = new();
        internal Cycle Cycle { get; }

        internal RuntimeDependencies()
        {
            Sheet.DefaultRegion.TileSize = new Size(16, 16);
            Scene.ID = "separation-world";
            Scene.AddLayer(1, 1, 16, 16).ID = "ground";
            Cycle = new Cycle(new FrameSequence([Sheet.GetFrame(0, 0)]), .1, "separation-idle");
        }

        internal JObject Member(string format, string name = "active") => JObject.Parse(format switch
        {
            "gani" => $$"""{"Key":"{{name}}","NextCycleKey":"separation-idle","Frames":[{"Tilesheet":"separation-terrain","RegionName":"default","XTile":1}]}""",
            "gscn" => $$"""{"ID":"{{name}}","Layers":[{"ID":"layer","Columns":1,"Rows":1,"Tiles":[{"Frame":{"Tilesheet":"separation-terrain","RegionName":"default","XTile":1},"AnimationKey":"separation-idle"}]}]}""",
            "gspr" => $$"""{"Key":"{{name}}","Sprites":[{"Id":"{{Guid.NewGuid()}}","Nickname":"{{name}}","SceneId":"separation-world","SceneLayerId":"ground","Frame":{"Tilesheet":"separation-terrain","RegionName":"default","XTile":1},"AnimationKey":"separation-idle"}]}""",
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        });

        public void Dispose()
        {
            Cycle.Dispose();
            Scene.Dispose();
            Sheet.Dispose();
        }
    }

    private static void AddSources(JObject member, string format, string metadata)
    {
        foreach (var (collection, identity, path) in new[]
                 {
                     ("TilesheetSources", "Tilesheet", "GtsPath"),
                     ("AnimationSources", "AnimationKey", "GaniPath"),
                     ("SceneSources", "SceneId", "GscnPath")
                 })
        {
            if (metadata == "omitted" || (format == "gani" && collection != "TilesheetSources") ||
                (format == "gscn" && collection == "SceneSources"))
                continue;

            var source = new JObject { [identity] = "unused", [path] = "does-not-exist.definition" };
            member[collection] = metadata switch
            {
                "empty" => new JArray(),
                "null-collection" => JValue.CreateNull(),
                "blank" => new JArray(new JObject { [identity] = "unused", [path] = "" }),
                "null" => new JArray(JValue.CreateNull()),
                "duplicate" => new JArray(source, source.DeepClone()),
                "incomplete" => new JArray(new JObject { [identity] = "unused", ["Kind"] = 1 }),
                "kind" => new JArray(new JObject { [identity] = "unused", ["Kind"] = 97 }),
                "packed" => new JArray(new JObject { [identity] = "unused", ["Kind"] = 1, ["AssetsFilePath"] = "missing.gaf", ["AssetEntryName"] = "missing" }),
                _ => new JArray(source)
            };
        }
    }

    private static object DeserializeMember(string format, JObject json) => format switch
    {
        "gani" => json.ToObject<AnimationDefinition>()!,
        "gscn" => json.ToObject<SceneDefinition>()!,
        "gspr" => json.ToObject<SpriteDefinition>()!,
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    };

    private static IReadOnlyList<string> RuntimeErrors(object definition) => definition switch
    {
        AnimationDefinition animation => AnimationDefinitionValidator.ValidateRuntime(animation),
        SceneDefinition scene => SceneDefinitionValidator.ValidateRuntime(scene),
        SpriteDefinition sprites => SpriteDefinitionValidator.ValidateRuntime(sprites),
        _ => throw new ArgumentOutOfRangeException(nameof(definition))
    };

    private static IReadOnlyList<string> AuthoringErrors(object definition) => definition switch
    {
        AnimationDefinition animation => AnimationDefinitionValidator.ValidateAuthoring(animation),
        SceneDefinition scene => SceneDefinitionValidator.ValidateAuthoring(scene),
        SpriteDefinition sprites => SpriteDefinitionValidator.ValidateAuthoring(sprites),
        _ => throw new ArgumentOutOfRangeException(nameof(definition))
    };

    private static object[] Materialize(object[] definitions, bool document) => definitions[0] switch
    {
        AnimationDefinition animation => document
            ? AnimationDefinitionSerializer.Instance.ToAllCycles(new() { Definitions = definitions.Cast<AnimationDefinition>().ToList() }).Cast<object>().ToArray()
            : [AnimationDefinitionSerializer.Instance.ToCycle(animation)],
        SceneDefinition scene => document
            ? SceneDefinitionSerializer.Instance.ToAllScenes(new() { Definitions = definitions.Cast<SceneDefinition>().ToList() }).Cast<object>().ToArray()
            : [SceneDefinitionSerializer.Instance.ToScene(scene)],
        SpriteDefinition sprites => document
            ? SpriteDefinitionSerializer.Instance.ToAllSprites(new() { Definitions = definitions.Cast<SpriteDefinition>().ToList() }).SelectMany(group => group).Cast<object>().ToArray()
            : SpriteDefinitionSerializer.Instance.ToSprites(sprites).Cast<object>().ToArray(),
        _ => throw new ArgumentOutOfRangeException(nameof(definitions))
    };

    private static void AssertRuntimeDependencies(object instance)
    {
        switch (instance)
        {
            case Cycle cycle:
                Assert.Equal("separation-terrain", cycle.Sequence[0].Tilesheet.Name);
                Assert.Equal(1, cycle.Sequence[0].XTile);
                Assert.Equal("separation-idle", cycle.NextCycle.CycleKey);
                break;
            case Scene scene:
                var tile = scene.SceneLayers.Single()[0, 0]!;
                Assert.Equal("separation-terrain", tile.CurrentFrame.Tilesheet.Name);
                Assert.Equal(1, tile.CurrentFrame.XTile);
                Assert.Equal("separation-idle", tile.TileAnimator.CurrentCycle.CycleKey);
                break;
            case Sprite sprite:
                Assert.Equal("separation-terrain", sprite.CurrentFrame.Tilesheet.Name);
                Assert.Equal(1, sprite.CurrentFrame.XTile);
                Assert.Equal("separation-world", sprite.SceneLayer.Scene.ID);
                Assert.Equal("separation-idle", sprite.TileAnimator.CurrentCycle.CycleKey);
                break;
        }
    }

    private static void DisposeRuntime(IEnumerable<object> instances)
    {
        foreach (var instance in instances)
        {
            if (instance is Sprite sprite)
            {
                SpriteManager.Instance._spriteList.Remove(sprite);
                sprite.DisposeImmediate();
            }
            else
                ((IDisposable)instance).Dispose();
        }
    }

    [Theory]
    [MemberData(nameof(SourceCases))]
    public void MaterializationIgnoresOptionalSourcesButCombinedValidationRetainsDiagnostics(string format, string metadata, bool document)
    {
        using var dependencies = new RuntimeDependencies();
        var members = new List<object>();

        foreach (string name in document ? new[] { "active", "second" } : new[] { "active" })
        {
            var json = dependencies.Member(format, name);
            AddSources(json, format, metadata);
            var definition = DeserializeMember(format, json);
            string before = JsonConvert.SerializeObject(definition);
            Assert.Empty(RuntimeErrors(definition));
            Assert.Equal(before, JsonConvert.SerializeObject(definition));
            var authoring = AuthoringErrors(definition);
            Assert.Equal(metadata is "blank" or "duplicate" or "incomplete" or "kind" or "null", authoring.Count > 0);
            Assert.Equal(authoring, GetFormat(format).Validate(definition));
            members.Add(definition);
        }

        var runtime = Materialize(members.ToArray(), document);

        try
        {
            Assert.Equal(members.Count, runtime.Length);
            Assert.All(runtime, AssertRuntimeDependencies);
        }
        finally
        {
            DisposeRuntime(runtime);
        }
    }
}
