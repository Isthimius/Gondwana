using Gondwana.Assets;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Physics.Collisions;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Scenes.Editing;
using Newtonsoft.Json.Linq;

namespace Gondwana.Tests;

public sealed class SceneCollisionAuthoringTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "SceneCollision_" + Guid.NewGuid().ToString("N"));

    public SceneCollisionAuthoringTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void DefaultsAreReadWithoutMaterializingAndCanBeOverriddenAndRestored()
    {
        using var document = SceneDocument.Create(_root);
        var rules = new SceneCollisionRules(document);
        document.History.ResetSaved();
        Assert.Equal(["WorldStatic", "Actors", "Projectiles", "Triggers"], rules.Groups);
        Assert.Equal(["World", "Actor", "Projectile", "Sensor"], SceneCollisionRules.Profiles(document.Definition));
        Assert.False(document.IsDirty);
        Assert.Empty(document.Definition.CollisionProfiles);
        Assert.Empty(document.Definition.CollisionGroups);
        Assert.Throws<ArgumentException>(() => rules.SaveGroup(null, " actors "));
        Assert.Throws<ArgumentException>(() => rules.SaveGroup(null, " "));
        Assert.Throws<ArgumentException>(() => rules.SaveProfile(null, new() { Name = " actor " }));
        Assert.Throws<InvalidOperationException>(() => rules.RemoveProfile("World"));
        Assert.Throws<InvalidOperationException>(() => rules.SaveGroup("Actors", "Enemies"));
        rules.SaveProfile("Actor", new() { Name = "Actor", CollisionGroup = "Triggers" });
        Assert.True(rules.Overridden("Actor"));
        Assert.Empty(rules.Profile("Actor").CollidesWith);
        Assert.Single(SceneCollisionRules.Profiles(document.Definition), name => name == "Actor");
        rules.RestoreProfile("Actor");
        Assert.Equal("Actors", rules.Profile("Actor").CollisionGroup);
        Assert.Empty(document.Definition.CollisionProfiles);
        document.History.Undo();
        Assert.True(rules.Overridden("Actor"));
        document.History.Undo();
        Assert.False(document.IsDirty);
    }

    [Fact]
    public void RenamesTrackExplicitUsesInOneStepAndProtectInheritedProfiles()
    {
        using var document = SceneDocument.Create(_root);
        var layer = document.AddLayer();
        var rules = new SceneCollisionRules(document, _ => "Sensor2");
        rules.SaveGroup(null, " Enemies ");
        rules.SaveProfile(null, new() { Name = "Sensor2", CollisionGroup = "Enemies", CollidesWith = ["Enemies"], CollidesWithAll = true });
        layer.DefaultTileCollisionProfile = "Sensor2";
        layer.Tiles.Add(new() { CollisionProfileName = "sensor2" });
        layer.Sprites.Add(new() { TemplateKey = "scout", Overrides = new() { CollisionProfileName = "Sensor2" } });
        layer.Sprites.Add(new() { TemplateKey = "scout", Overrides = new() { CollisionProfileName = null } });
        document.History.ResetSaved();
        Assert.Contains("Sensor2", Assert.Throws<InvalidOperationException>(() => rules.RemoveGroup("Enemies")).Message);
        Assert.Contains(layer.ID, Assert.Throws<InvalidOperationException>(() => rules.RemoveProfile("Sensor2")).Message);
        rules.SaveGroup("Enemies", "Rivals");
        Assert.Equal("Rivals", rules.Profile("Sensor2").CollisionGroup);
        Assert.Equal("Rivals", Assert.Single(rules.Profile("Sensor2").CollidesWith));
        document.History.Undo();
        Assert.Equal("Enemies", Assert.Single(rules.Profile("Sensor2").CollidesWith));

        var next = new SceneCollisionProfileDefinition { Name = " Watcher ", CollisionGroup = "Enemies" };
        rules.SaveProfile("Sensor2", next);
        Assert.Equal("Watcher", layer.DefaultTileCollisionProfile);
        Assert.Equal("Watcher", layer.Tiles[0].CollisionProfileName);
        Assert.Equal("Watcher", layer.Sprites[0].Overrides!.CollisionProfileName);
        Assert.True(layer.Sprites[1].Overrides!.CollisionProfileNameSpecified);
        Assert.Null(layer.Sprites[1].Overrides!.CollisionProfileName);
        document.History.Undo();
        Assert.Equal("sensor2", layer.Tiles[0].CollisionProfileName);
        Assert.Equal("Sensor2", layer.Sprites[0].Overrides!.CollisionProfileName);

        layer.Sprites.Add(new() { TemplateKey = "scout" });
        Assert.Contains("scout", Assert.Throws<InvalidOperationException>(() => rules.SaveProfile("Sensor2", next)).Message);
        Assert.Equal("Sensor2", layer.DefaultTileCollisionProfile);
        Assert.Equal("sensor2", layer.Tiles[0].CollisionProfileName);
        Assert.False(document.IsDirty);
        layer.Visible = false;
        var unresolved = new SceneCollisionRules(document, _ => "Missing");
        Assert.Contains("inherits unknown collision profile 'Missing'", Assert.Single(unresolved.PlacementErrors()));
        var second = document.AddDefinition();
        Assert.DoesNotContain("Sensor2", SceneCollisionRules.Profiles(second));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RulesAndOverridesSurviveSaveReopenAndReset(bool packed)
    {
        const string entry = "scene.gscn";
        string path = Path.Combine(_root, packed ? "scenes.gaf" : entry);
        string source = Path.Combine(_root, "scout.gspr");
        SpriteDefinitionSerializer.Instance.SaveAll(source, [new() { Key = "scout", CollisionProfileName = "Actor" }]);
        using (var document = SceneDocument.Create(_root))
        {
            var layer = document.AddLayer();
            var first = document.PlaceTemplate(layer, new(new AssetLocation(AssetTypes.SpriteDefinition, source), "scout"), new(0, 0));
            document.PlaceTemplate(layer, new(new AssetLocation(AssetTypes.SpriteDefinition, source), "scout"), new(1, 0));
            var rules = new SceneCollisionRules(document);
            rules.SaveGroup(null, "Enemies");
            rules.SaveProfile(null, new() { Name = "EnemySensor", CollisionGroup = "Enemies", CollidesWith = ["Actors"] });
            document.UpdatePlacement(layer, layer, first, new() { Overrides = new() { CollisionProfileName = "EnemySensor" } });
            Save(document);
        }

        var json = ReadScene();
        Assert.Equal("Enemies", (string?)Assert.Single(json["CollisionGroups"]!));
        var saved = Assert.Single(json["CollisionProfiles"]!);
        Assert.Equal("EnemySensor", (string?)saved["Name"]);
        Assert.Equal("Enemies", (string?)saved["CollisionGroup"]);
        Assert.Equal("Actors", (string?)Assert.Single(saved["CollidesWith"]!));
        Assert.Equal("EnemySensor", (string?)json.SelectToken("Layers[0].Sprites[0].Overrides.CollisionProfileName"));
        Assert.Null(json.SelectToken("Layers[0].Sprites[1].Overrides.CollisionProfileName"));

        using (var reopened = Open())
        {
            var rules = new SceneCollisionRules(reopened);
            var layer = reopened.Definition.Layers[0];
            Assert.False(rules.Profile("EnemySensor").CollidesWithAll);
            Assert.Equal("EnemySensor", layer.Sprites[0].Overrides!.CollisionProfileName);
            Assert.Null(layer.Sprites[1].Overrides);
            reopened.UpdatePlacement(layer, layer, layer.Sprites[0], new());
            rules.SaveProfile("EnemySensor", new() { Name = "EnemySensor", CollisionGroup = "Enemies", CollidesWith = ["Actors"], CollidesWithAll = true });
            Save(reopened);
        }

        Assert.Null(ReadScene().SelectToken("Layers[0].Sprites[0].Overrides.CollisionProfileName"));
        using var reset = Open();
        Assert.All(reset.Definition.Layers[0].Sprites, sprite => Assert.Null(sprite.Overrides));
        var after = new SceneCollisionRules(reset);
        after.SaveGroup(null, "Newcomers");
        var profile = after.Profile("EnemySensor");
        Assert.True(profile.CollidesWithAll);
        Assert.Equal("Actors", Assert.Single(profile.CollidesWith));
        var registry = new CollisionGroupRegistry();
        foreach (string group in after.Groups)
            registry.Define(group);
        var runtime = new CollisionProfile(profile.Name, profile.CollisionGroup, profile.CollidesWith, profile.CollidesWithAll);
        Assert.NotEqual(0, runtime.ResolveCollidesWith(registry) & registry.Get("Newcomers"));

        var resetLayer = reset.Definition.Layers[0];
        reset.UpdatePlacement(resetLayer, resetLayer, resetLayer.Sprites[0], new() { Overrides = new() { CollisionProfileName = null } });
        Save(reset);
        Assert.Equal(JTokenType.Null, ReadScene().SelectToken("Layers[0].Sprites[0].Overrides.CollisionProfileName")!.Type);
        using var explicitDefault = Open();
        var placements = explicitDefault.Definition.Layers[0].Sprites;
        Assert.True(placements[0].Overrides!.CollisionProfileNameSpecified);
        Assert.Null(placements[0].Overrides!.CollisionProfileName);
        Assert.Null(placements[1].Overrides);

        void Save(SceneDocument document)
        {
            if (!packed)
                document.Save(path);
            else
            {
                using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
                using var data = new MemoryStream(document.SerializePacked());
                archive.Add(AssetTypes.SceneDefinition, entry, data);
                archive.Save();
                if (document.PackedLocation is not null)
                    document.AcceptPackedSave();
            }
        }

        SceneDocument Open()
        {
            if (!packed)
                return SceneDocument.Open(path);
            using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
            return SceneDocument.Open(archive, entry);
        }

        JToken ReadScene()
        {
            using var archive = packed ? AssetsFile.LoadOrCreate(path, null, false, register: false) : null;
            using var reader = new StreamReader(packed ? archive![AssetTypes.SceneDefinition, entry]! : File.OpenRead(path));
            return JObject.Parse(reader.ReadToEnd())["Definitions"]![0]!;
        }
    }
}
