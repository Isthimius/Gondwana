using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using Gondwana.Serialization;
using Newtonsoft.Json.Linq;

namespace Gondwana.Tests;

public sealed partial class RuntimeAuthoringSeparationTests
{
    [Theory]
    [InlineData("gani")]
    [InlineData("gscn")]
    [InlineData("gspr")]
    public void RuntimeOnlyCaptureRoundTripsLogicalDependencies(string format)
    {
        using var dependencies = new RuntimeDependencies();
        var definition = DeserializeMember(format, dependencies.Member(format));
        var original = Materialize([definition], document: false);
        object captured;

        try
        {
            captured = original[0] switch
            {
                Cycle cycle => AnimationDefinitionSerializer.FromCycle(cycle, includeAuthoringReferences: false),
                Scene scene => SceneDefinitionSerializer.FromScene(scene, includeAuthoringReferences: false),
                Sprite sprite => SpriteDefinitionSerializer.FromSprites([sprite], includeAuthoringReferences: false),
                _ => throw new InvalidOperationException()
            };
        }
        finally
        {
            DisposeRuntime(original);
        }

        var parsed = GetFormat(format).Parse(JObject.FromObject(captured).ToString());
        var restored = Materialize([parsed], document: false);

        try
        {
            Assert.Single(restored);
            AssertRuntimeDependencies(restored[0]);
        }
        finally
        {
            DisposeRuntime(restored);
        }
    }

    [Fact]
    public void RuntimeOnlyCaptureSkipsUnrepresentableDependencyProvenance()
    {
        using var dependencies = new RuntimeDependencies();
        // This registered bitmap works at runtime but cannot be represented by a physical GTS image source.
        dependencies.Sheet.DefinitionProvenance = DefinitionProvenance.Capture(
            Path.Combine(Path.GetTempPath(), "source.gts"), null, null, () => new TilesheetDefinition());

        var layer = dependencies.Scene.SceneLayers.Single();
        layer[0, 0]!.CurrentFrame = dependencies.Sheet.GetFrame(1, 0);
        var sprite = SpriteManager.Instance.CreateSprite(layer, dependencies.Sheet.GetFrame(1, 0), "capture-sprite");

        try
        {
            Assert.Throws<InvalidOperationException>(() => AnimationDefinitionSerializer.FromCycle(dependencies.Cycle));
            Assert.Throws<InvalidOperationException>(() => SceneDefinitionSerializer.FromScene(dependencies.Scene));
            Assert.Throws<InvalidOperationException>(() => SpriteDefinitionSerializer.FromSprites([sprite]));
            var animation = AnimationDefinitionSerializer.FromCycle(dependencies.Cycle, includeAuthoringReferences: false);
            var scene = SceneDefinitionSerializer.FromScene(dependencies.Scene, includeAuthoringReferences: false);
            var sprites = SpriteDefinitionSerializer.FromSprites([sprite], includeAuthoringReferences: false);
            Assert.Empty(animation.TilesheetSources);
            Assert.Empty(scene.TilesheetSources);
            Assert.Empty(sprites.TilesheetSources);
            Assert.Equal(dependencies.Sheet.Name, animation.Frames[0].Tilesheet);
            Assert.Equal(dependencies.Sheet.Name, scene.Layers[0].Tiles[0].Frame!.Tilesheet);
            Assert.Equal(dependencies.Scene.ID, sprites.Sprites[0].SceneId);
            Assert.NotNull(dependencies.Sheet.DefinitionProvenance);
            Assert.True(string.IsNullOrEmpty(dependencies.Sheet.ImageFilePath));
        }
        finally
        {
            DisposeRuntime([sprite]);
        }
    }

    [Fact]
    public void CaptureDefaultsAndOptOutShareSaveAndJsonPathsWithoutChangingRuntimeObjects()
    {
        using var dependencies = new RuntimeDependencies();
        string directory = Path.Combine(Path.GetTempPath(), "RuntimeCapture-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        var layer = dependencies.Scene.SceneLayers.Single();
        layer[0, 0]!.CurrentFrame = dependencies.Sheet.GetFrame(1, 0);
        layer[0, 0]!.EnableAnimator = true;
        layer[0, 0]!.TileAnimator.SetCurrentCycle(dependencies.Cycle.CycleKey);
        var sprite = SpriteManager.Instance.CreateSprite(layer, dependencies.Sheet.GetFrame(1, 0), "capture-sprite");
        sprite.TileAnimator.SetCurrentCycle(dependencies.Cycle.CycleKey);

        try
        {
            dependencies.Sheet.PersistImageToFile(Path.Combine(directory, "image.png"));
            dependencies.Sheet.DefinitionProvenance = DefinitionProvenance.Capture(
                Path.Combine(directory, "source.gts"), null, null,
                () => TilesheetDefinitionSerializer.FromTilesheet(dependencies.Sheet));

            dependencies.Cycle.DefinitionProvenance = DefinitionProvenance.Capture(
                Path.Combine(directory, "source.gani"), null, null,
                () => AnimationDefinitionSerializer.FromCycle(dependencies.Cycle));

            dependencies.Scene.DefinitionProvenance = DefinitionProvenance.Capture(
                Path.Combine(directory, "source.gscn"), null, null,
                () => SceneDefinitionSerializer.FromScene(dependencies.Scene));

            var animation = AnimationDefinitionSerializer.FromCycle(dependencies.Cycle);
            var scene = SceneDefinitionSerializer.FromScene(dependencies.Scene);
            var sprites = SpriteDefinitionSerializer.FromSprites([sprite]);
            Assert.Single(animation.TilesheetSources);
            Assert.Single(scene.TilesheetSources);
            Assert.Single(scene.AnimationSources);
            Assert.Single(sprites.TilesheetSources);
            Assert.Single(sprites.AnimationSources);
            Assert.Single(sprites.SceneSources);

            var runtimeAnimation = AnimationDefinitionSerializer.FromCycle(dependencies.Cycle, false);
            var runtimeScene = SceneDefinitionSerializer.FromScene(dependencies.Scene, false);
            var runtimeSprites = SpriteDefinitionSerializer.FromSprites([sprite], false);

            foreach (var (full, runtime) in new (object, object)[]
                     { (animation, runtimeAnimation), (scene, runtimeScene), (sprites, runtimeSprites) })
            {
                var expected = JObject.FromObject(full);
                var actual = JObject.FromObject(runtime);

                foreach (string collection in new[] { "TilesheetSources", "AnimationSources", "SceneSources" })
                {
                    if (expected.ContainsKey(collection))
                        expected[collection] = new JArray();
                }

                Assert.True(JToken.DeepEquals(expected, actual));
            }

            Assert.Equal(AnimationDefinitionSerializer.ToJson(runtimeAnimation), AnimationDefinitionSerializer.ToJson(dependencies.Cycle, false));
            Assert.Equal(SceneDefinitionSerializer.ToJson(runtimeScene), SceneDefinitionSerializer.ToJson(dependencies.Scene, false));
            Assert.Equal(SpriteDefinitionSerializer.ToJson(runtimeSprites), SpriteDefinitionSerializer.ToJson([sprite], false));
            string gani = Path.Combine(directory, "out.gani");
            string gscn = Path.Combine(directory, "out.gscn");
            string gspr = Path.Combine(directory, "out.gspr");
            AnimationDefinitionSerializer.Save(gani, dependencies.Cycle, false);
            SceneDefinitionSerializer.Save(gscn, dependencies.Scene, false);
            SpriteDefinitionSerializer.Save(gspr, sprite, false);
            Assert.Empty(AnimationDefinitionSerializer.Load(gani).TilesheetSources);
            Assert.Empty(SceneDefinitionSerializer.Load(gscn).AnimationSources);
            Assert.Empty(SpriteDefinitionSerializer.Load(gspr).SceneSources);
            Assert.True(JToken.DeepEquals(JObject.FromObject(animation), JObject.FromObject(AnimationDefinitionSerializer.FromCycle(dependencies.Cycle))));
            Assert.True(JToken.DeepEquals(JObject.FromObject(scene), JObject.FromObject(SceneDefinitionSerializer.FromScene(dependencies.Scene))));
            Assert.True(JToken.DeepEquals(JObject.FromObject(sprites), JObject.FromObject(SpriteDefinitionSerializer.FromSprites([sprite]))));
            Assert.Equal(Path.Combine(directory, "image.png"), Path.GetFullPath(TilesheetDefinitionSerializer.FromTilesheet(dependencies.Sheet).Image.FilePath!));
        }
        finally
        {
            DisposeRuntime([sprite]);
            Directory.Delete(directory, recursive: true);
        }
    }
}
