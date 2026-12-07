using System.Drawing;
using System.Numerics;
using Gondwana.Assets;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Physics.Collisions;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace Gondwana.Tests;

[Collection("Global engine state")]
public sealed class SpriteGsprPersistenceTests
{
    private readonly SpriteManager _manager = SpriteManager.Instance;
    private readonly SceneDefinitionSerializer _scenes = SceneDefinitionSerializer.Instance;

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void CapturePreservesActualRenderingAndCollision(bool followFrame, bool enabled)
    {
        using var sheet = TilesheetRegistry.Instance.LoadFromBitmap("capture-" + Guid.NewGuid(), new SKBitmap(16, 16));
        sheet.DefaultRegion.TileSize = new Size(16, 16);
        using var source = new Scene();
        var layer = source.AddLayer(2, 2, 32, 48);
        var template = _manager.CreateTemplate("capture-template");
        var frame = sheet.GetFrame(0, 0);
        frame.CollisionType = TileCollisionType.Trigger;
        frame.CollisionAdjust = new CollisionAdjust(1, 1, 1, 1);
        template.Frame = frame;
        template.CollisionTypeByFrame = followFrame;
        template.AdjustCollisionAreaByFrame = followFrame;
        template.Rotation = -10;
        template.ZOrder = 0;
        var live = _manager.CreateSprite(template, layer, new Vector2(1.25f, 0.5f), "actual");

        try
        {
            live.CollisionsEnabled = enabled;
            live.RenderSize = new Size(17, 19);
            template.RenderSize = new Size(45, 47);
            var definition = _scenes.FromScene(source);
            var placement = Assert.Single(Assert.Single(definition.Layers).Sprites);
            Assert.Equal(template.Key, placement.TemplateKey);
            Assert.Equal(live.RenderSize, placement.Overrides!.RenderSize);
            Assert.Null(placement.Overrides.Rotation);
            Assert.Null(placement.Overrides.ZOrder);
            definition.ID += "-copy";
            using var restored = _scenes.ToScene(definition);
            var copy = Assert.Single(_manager.AllSprites, sprite => sprite.SceneLayer.Scene == restored);
            Assert.Same(template, copy.Template);
            Assert.Equal(live.Id, copy.Id);
            Assert.Equal(live.Nickname, copy.Nickname);
            Assert.Equal(live.SceneLayerCoordinates, copy.SceneLayerCoordinates);
            Assert.Equal(live.RenderSize, copy.RenderSize);
            Assert.Equal(live.CollisionType, copy.CollisionType);
            Assert.Equal(live.AdjustCollisionArea, copy.AdjustCollisionArea);
            Assert.Equal(live.CollisionsEnabled, copy.CollisionsEnabled);
            Assert.NotSame(live.Collider, copy.Collider);
            Assert.NotSame(live.Movement, copy.Movement);

            _manager.RemoveTemplate(template);
            var replacement = _manager.CreateTemplate(template.Key);

            try
            {
                var stale = _scenes.FromScene(source).Layers[0].Sprites.Single();
                Assert.Null(stale.TemplateKey);
                Assert.Equal(live.RenderSize, stale.Configuration!.RenderSize);
                Assert.Same(template, live.Template);
            }
            finally
            {
                _manager.RemoveTemplate(replacement);
            }
        }
        finally
        {
            _manager.RemoveImmediately(live);
            _manager.RemoveTemplate(template);
        }
    }

    [Fact]
    public void RuntimeLoadingIgnoresUnreadableAuthoringFieldsAndRetainsStrictGameplayValidation()
    {
        const string templates = """{"Key":"malformed-source","TilesheetSources":"broken"}""";
        var serializer = SpriteDefinitionSerializer.Instance;
        Assert.Throws<InvalidDataException>(() => serializer.FromJson(templates));
        using var templateStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(templates));
        var template = serializer.LoadTemplate(templateStream);

        try
        {
            const string sceneJson = """{"ID":"malformed-sources","SpriteSources":{"invalid":true},"Layers":[{"ID":"actors","Columns":1,"Rows":1,"Sprites":[{"TemplateKey":"malformed-source"}]}]}""";
            var scenes = Gondwana.Scenes.GSCN.SceneDefinitionSerializer.Instance;
            Assert.Throws<InvalidDataException>(() => scenes.FromJson(sceneJson));
            using var sceneStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(sceneJson));
            using var scene = scenes.LoadScene(sceneStream);
            Assert.Contains(SpriteManager.Instance.AllSprites, sprite => ReferenceEquals(sprite.Template, template));
            using var invalid = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
                """{"Key":"bad","Rotation":{},"AnimationSources":"bad"}"""));
            Assert.Throws<InvalidDataException>(() => serializer.LoadTemplate(invalid));
        }
        finally
        {
            SpriteManager.Instance.RemoveTemplate(template);
        }
    }

    [Fact]
    public void AuthoredOverridesPreservePresenceAndApplyBeforeNotification()
    {
        var template = _manager.CreateTemplate("guards");
        template.Visible = true;
        template.Rotation = 75;
        template.AnimationKey = "unused-by-this-placement";
        template.CollisionType = TileCollisionType.Blocking;
        var id = Guid.NewGuid();
        var changes = new SpriteOverrideDefinition
        {
            Visible = true,
            Rotation = 0,
            RenderSize = Size.Empty,
            AnimationKey = null,
            CollisionType = null,
            CollisionsEnabled = false,
            HorizAlign = default(HorizontalAlignment)
        };
        var definition = new SceneDefinition { ID = "guards-room", Layers = [new() { ID = "actors", Columns = 1, Rows = 1 }] };
        definition.Layers[0].Sprites.Add(new() { TemplateKey = template.Key, Id = id, Nickname = "guard", Position = new(2.5f, 1), Overrides = changes });
        definition.Layers[0].Sprites.Add(new() { Configuration = new() { Visible = true } });
        var json = _scenes.ToJson(definition);
        var fields = (JObject)JObject.Parse(json)["Layers"]![0]!["Sprites"]![0]!["Overrides"]!;
        Assert.Equal(JTokenType.Null, fields["AnimationKey"]!.Type);
        Assert.Null(fields.Property("Frame"));
        var parsed = _scenes.FromJson(json);
        Assert.True(parsed.Layers[0].Sprites[0].Overrides!.AnimationKeySpecified);
        Assert.True(parsed.Layers[0].Sprites[0].Overrides!.Visible);
        var seen = new List<Sprite>();

        void Created(Sprite sprite)
        {
            seen.Add(sprite);

            if (seen.Count == 1)
            {
                Assert.Equal(id, sprite.Id);
                Assert.Equal("guard", sprite.Nickname);
                Assert.Equal(new PointF(2.5f, 1), sprite.SceneLayerCoordinates);
                Assert.Same(template, sprite.Template);
                Assert.True(sprite.Visible);
                Assert.Equal(0, sprite.Rotation);
                Assert.False(sprite.CollisionsEnabled);
                Assert.Null(sprite.TileAnimator.CurrentCycle);
            }
        }

        _manager.SpriteCreated += Created;

        try
        {
            template.Visible = false;
            using var scene = _scenes.ToScene(parsed);
            Assert.Equal(2, seen.Count);
            Assert.Null(seen[1].Template);
            Assert.NotEqual(id, seen[1].Id);
            scene.RemoveLayer(seen[0].SceneLayer);
            Assert.All(seen, sprite => Assert.False(_manager.Contains(sprite)));
            changes.AnimationKeySpecified = false;
            Assert.Equal(template.AnimationKey, changes.Apply(SpriteDefinitionSerializer.Instance.FromTemplate(template, false)).AnimationKey);
        }
        finally
        {
            _manager.SpriteCreated -= Created;
            _manager.RemoveTemplate(template);
        }
    }

    [Fact]
    public void PendingDisposalAndUnrelatedLayersAreExcludedFromCapture()
    {
        using var scene = new Scene();
        using var other = new Scene();
        var layer = scene.AddLayer(1, 1, 16, 16);
        var direct = _manager.CreateSprite(layer, default);
        var pending = _manager.CreateSprite(layer, default);
        var unrelated = _manager.CreateSprite(other.AddLayer(1, 1, 16, 16), default);

        try
        {
            pending.Dispose();
            var captured = Assert.Single(_scenes.FromScene(scene).Layers[0].Sprites);
            Assert.Equal(direct.Id, captured.Id);
            Assert.Null(captured.TemplateKey);
            Assert.NotNull(captured.Configuration);
        }
        finally
        {
            _manager.RollbackSprites([direct, pending, unrelated]);
        }
    }

    [Fact]
    public void ContradictoryModesDuplicateIdsAndInvalidEffectiveSettingsFail()
    {
        var scene = new SceneDefinition { ID = "invalid", Layers = [new() { ID = "layer" }] };
        var placement = new SpritePlacementDefinition { Id = Guid.NewGuid() };
        scene.Layers[0].Sprites.Add(placement);
        Assert.NotEmpty(SceneDefinitionValidator.ValidateRuntime(scene));
        placement.Configuration = new();
        placement.TemplateKey = "same";
        Assert.NotEmpty(SceneDefinitionValidator.ValidateRuntime(scene));
        placement.TemplateKey = null;
        placement.Overrides = new();
        Assert.NotEmpty(SceneDefinitionValidator.ValidateRuntime(scene));
        placement.Overrides = null;
        scene.Layers[0].Sprites.Add(new() { Id = placement.Id, Configuration = new() });
        Assert.Contains(SceneDefinitionValidator.ValidateRuntime(scene), error => error.Contains("duplicate sprite Id"));
        scene.Layers[0].Sprites.RemoveAt(1);
        scene.Layers[0].Sprites[0].Configuration = null;
        placement.TemplateKey = "missing";
        Assert.Throws<InvalidDataException>(() => _scenes.ToScene(scene));
        var template = _manager.CreateTemplate("missing");

        try
        {
            placement.Overrides = new() { StartAnimation = true };
            Assert.Throws<InvalidDataException>(() => _scenes.ToScene(scene));
        }
        finally
        {
            _manager.RemoveTemplate(template);
        }
    }

    [Fact]
    public void LoosePackedStreamAndSaveAsPreserveTemplateAndPortableMetadata()
    {
        var directory = Path.Combine(Path.GetTempPath(), "GsprPersistence-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);

        try
        {
            var definition = new SpriteDefinition { Key = "actors", RenderSize = new Size(32, 48) };
            definition.TilesheetSources.Add(SpriteTilesheetSourceDefinition.Loose("actors", "actors.gts"));

            definition.AnimationSources.Add(
                SpriteAnimationSourceDefinition.Loose("player.idle", "animations/idle.gani"));

            var path = Path.Combine(directory, "actors.gspr");
            SpriteDefinitionSerializer.Instance.Save(path, definition);
            var loaded = SpriteDefinitionSerializer.Instance.Load(path);
            Assert.Equal(SpriteDefinitionSourceKind.LooseDefinitionFile, loaded.Source.Kind);
            Assert.Equal(definition.RenderSize, loaded.RenderSize);
            var moved = Path.Combine(directory, "moved", "actors.gspr");
            SpriteDefinitionSerializer.Instance.Save(moved, loaded);
            var rebased = SpriteDefinitionSerializer.Instance.Load(moved);

            Assert.Equal(
                Path.Combine(directory, "actors.gts"),
                Path.GetFullPath(Assert.Single(rebased.TilesheetSources).GtsPath!, Path.GetDirectoryName(moved)!));

            Assert.Equal("actors.gts", loaded.TilesheetSources[0].GtsPath);

            Assert.Equal(
                Path.Combine(directory, "animations", "idle.gani"),
                Path.GetFullPath(Assert.Single(rebased.AnimationSources).GaniPath!, Path.GetDirectoryName(moved)!));

            Assert.Equal("animations/idle.gani", loaded.AnimationSources[0].GaniPath);

            using var archive = AssetsFile.LoadOrCreate(
                Path.Combine(directory, "packed.gaf"),
                null,
                false,
                register: false);

            using var input = File.OpenRead(path);
            archive.Add(AssetTypes.SpriteDefinition, "actors.gspr", input);
            var packed = SpriteDefinitionSerializer.Instance.Load(archive, "actors.gspr");
            Assert.Equal(SpriteDefinitionSourceKind.PackedDefinitionFile, packed.Source.Kind);
            Assert.Equal("actors.gspr", packed.Source.AssetEntryName);
            Assert.Equal("actors", packed.Key);
            input.Position = 0;
            Assert.Equal("actors", SpriteDefinitionSerializer.Instance.Load(input).Key);
            Assert.True(input.CanRead);
            Assert.Equal(11, (int)AssetTypes.SpriteDefinition);
            Assert.Equal(Enumerable.Range(0, 12), Enum.GetValues<AssetTypes>().Select(value => (int)value));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

}
