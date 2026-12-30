using System.Drawing;
using System.Numerics;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Navigation;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using Newtonsoft.Json.Linq;

namespace Gondwana.Tests;

[Collection("Global engine state")]
public sealed class SpriteNavigationProfileTests : IDisposable
{
    private readonly SpriteManager _manager = SpriteManager.Instance;
    private readonly SceneDefinitionSerializer _scenes = SceneDefinitionSerializer.Instance;
    private readonly SpriteTemplate _template;
    private readonly Scene _scene = new();

    public SpriteNavigationProfileTests()
    {
        var serializer = SpriteDefinitionSerializer.Instance;
        var definition = new SpriteDefinition
        {
            Key = $"Guard-{Guid.NewGuid()}",
            NavigationProfileName = "Infantry"
        };

        // A GSPR only names the profile. It can be loaded before the scene defines it.
        _template = serializer.ToTemplate(serializer.FromJson(serializer.ToJson(definition)));
        _scene.NavigationProfiles.Define("Infantry", new NavigationProfile().Block("Water"));
        _scene.NavigationProfiles.Define("Swimmer", new NavigationProfile().Allow("Water"));
    }

    public void Dispose()
    {
        _manager.RollbackSprites(_manager.AllSprites.Where(sprite => sprite.Template == _template));
        _manager.RemoveTemplate(_template);
        _scene.Dispose();
    }

    [Fact]
    public void TemplateAndPlacementRoundTripsDistinguishInheritOverrideAndExplicitClear()
    {
        var serializer = SpriteDefinitionSerializer.Instance;
        Assert.Equal("Infantry", serializer.FromJson(serializer.ToJson(_template)).NavigationProfileName);

        _scene.AddLayer(3, 1);
        var definition = _scenes.FromScene(_scene);
        var placements = definition.Layers[0].Sprites;
        placements.Add(new() { TemplateKey = _template.Key, Nickname = "inherited" });
        placements.Add(new()
        {
            TemplateKey = _template.Key,
            Nickname = "override",
            Overrides = new() { NavigationProfileName = "Swimmer" }
        });
        placements.Add(new()
        {
            TemplateKey = _template.Key,
            Nickname = "cleared",
            Overrides = new() { NavigationProfileName = null }
        });

        var json = _scenes.ToJson(definition);
        var stored = JObject.Parse(json)["Layers"]![0]!["Sprites"]!;
        Assert.Equal(JTokenType.Null, stored[2]!["Overrides"]!["NavigationProfileName"]!.Type);
        var parsed = _scenes.FromJson(json);
        Assert.True(parsed.Layers[0].Sprites[2].Overrides!.NavigationProfileNameSpecified);

        using var loaded = _scenes.ToScene(parsed);
        var sprites = _manager.AllSprites.Where(sprite => sprite.SceneLayer.Scene == loaded)
            .ToDictionary(sprite => sprite.Nickname!);
        Assert.Same(loaded.NavigationProfiles.Get("Infantry"), sprites["inherited"].NavigationProfile);
        Assert.Same(loaded.NavigationProfiles.Get("Swimmer"), sprites["override"].NavigationProfile);
        Assert.Null(sprites["cleared"].NavigationProfile);

        var captured = _scenes.FromJson(_scenes.ToJson(loaded)).Layers[0].Sprites.ToDictionary(sprite => sprite.Nickname!);
        Assert.False(captured["inherited"].Overrides?.NavigationProfileNameSpecified ?? false);
        Assert.Equal("Swimmer", captured["override"].Overrides!.NavigationProfileName);
        var cleared = captured["cleared"].Overrides!;
        Assert.True(cleared.NavigationProfileNameSpecified);
        Assert.Null(cleared.NavigationProfileName);

        cleared.NavigationProfileNameSpecified = false;
        Assert.Equal("Infantry", cleared.Apply(serializer.FromTemplate(_template)).NavigationProfileName);
    }

    [Fact]
    public void NavigateToUsesTheSpriteProfileUnlessTheCallerSpecifiesOneForThisTrip()
    {
        var layer = _scene.AddLayer(3, 1);
        var grid = new NavigationGrid(layer);
        grid.SetTerrain(new Point(1, 0), "Water");
        var goal = new Point(2, 0);
        var sprite = _manager.CreateSprite(_template, layer, Vector2.Zero);
        var blocked = new List<Point>();
        sprite.Movement.PathBlocked += blocked.Add;

        sprite.Movement.NavigateTo(grid, goal, speed: 1f);
        sprite.Movement.AdvanceMovement(2f);
        Assert.Equal(goal, Assert.Single(blocked));
        Assert.Equal(Vector2.Zero, sprite.GetPosition());

        sprite.Movement.NavigateTo(grid, goal, speed: 1f, profile: _scene.NavigationProfiles.Get("Swimmer"));
        sprite.Movement.AdvanceMovement(2f);
        Assert.Equal(new Vector2(2, 0), sprite.GetPosition());

        sprite.Movement.NavigateTo(grid, Point.Empty, speed: 1f, profile: null);
        sprite.Movement.AdvanceMovement(2f);
        Assert.Equal(Vector2.Zero, sprite.GetPosition());
        Assert.Equal("Infantry", sprite.NavigationProfileName);

        sprite.SetNavigationProfile("swimmer");
        sprite.Movement.NavigateTo(grid, goal, speed: 1f);
        sprite.Movement.AdvanceMovement(2f);
        Assert.Equal(new Vector2(2, 0), sprite.GetPosition());

        sprite.SetNavigationProfile(null);
        Assert.Null(sprite.NavigationProfile);
        Assert.Equal("Infantry", _template.NavigationProfileName);
    }

    [Fact]
    public void ReplanningKeepsTheProfileChosenAtTheStartOfTheTrip()
    {
        var layer = _scene.AddLayer(3, 2);
        var grid = new NavigationGrid(layer);
        grid.SetTerrain(new Point(0, 1), "Water");
        var sprite = _manager.CreateSprite(_template, layer, Vector2.Zero);
        var goal = new Point(2, 0);
        var blocked = new List<Point>();
        sprite.Movement.PathBlocked += blocked.Add;
        sprite.Movement.NavigateTo(grid, goal, speed: 1f);

        // Close the dry route. The new assignment only applies to the next command.
        grid.SetWalkable(1, 0, false);
        sprite.SetNavigationProfile("Swimmer");
        sprite.Movement.AdvanceMovement(4f);
        Assert.Equal(goal, Assert.Single(blocked));
        Assert.Equal(Vector2.Zero, sprite.GetPosition());

        sprite.Movement.NavigateTo(grid, goal, speed: 1f);
        sprite.Movement.AdvanceMovement(4f);
        Assert.Equal(new Vector2(2, 0), sprite.GetPosition());
    }

    [Fact]
    public void CloneResolvesTheCurrentNameInTheDestinationAndInvalidAssignmentsAreAtomic()
    {
        var source = _manager.CreateSprite(_template, _scene.AddLayer(2, 1), Vector2.Zero);
        source.SetNavigationProfile("Swimmer");
        Assert.Throws<KeyNotFoundException>(() => source.SetNavigationProfile("Unknown"));
        Assert.Equal("Swimmer", source.NavigationProfileName);

        using var other = new Scene();
        var target = other.AddLayer(2, 1);
        int count = _manager.Count;
        Assert.Throws<KeyNotFoundException>(() => _manager.CloneSprite(source, target));
        Assert.Throws<KeyNotFoundException>(() => _manager.CreateSprite(_template, target, Vector2.Zero));
        Assert.Equal(count, _manager.Count);
        Assert.Empty(target.ColliderRegistry.DynamicColliders);

        var local = new NavigationProfile().Block("Lava");
        other.NavigationProfiles.Define("Swimmer", local);
        var clone = _manager.CloneSprite(source, target);

        try
        {
            Assert.Same(local, clone.NavigationProfile);
            Assert.NotSame(source.NavigationProfile, clone.NavigationProfile);
        }
        finally
        {
            _manager.RemoveImmediately(clone);
        }
    }

    [Fact]
    public void MissingInheritedProfileRollsBackEarlierPlacementsButAnExplicitClearCanStandAlone()
    {
        var definition = new SceneDefinition { ID = "demo", Layers = [new() { ID = "actors", Columns = 2, Rows = 1 }] };
        var placements = definition.Layers[0].Sprites;
        placements.Add(new() { TemplateKey = _template.Key, Overrides = new() { NavigationProfileName = null } });
        placements.Add(new() { TemplateKey = _template.Key });
        var existing = _manager.AllSprites.ToArray();
        var error = Assert.Throws<InvalidDataException>(() => _scenes.ToScene(definition));
        Assert.Contains("Infantry", error.Message);
        Assert.Equal(existing, _manager.AllSprites);

        placements.RemoveAt(1);
        using var scene = _scenes.ToScene(definition);
        var sprite = Assert.Single(_manager.AllSprites, candidate => candidate.SceneLayer.Scene == scene);
        Assert.Null(sprite.NavigationProfileName);
    }

    [Fact]
    public void CaptureRejectsAnUnknownProfileAfterTransferringTheLayer()
    {
        var layer = _scene.AddLayer(2, 1);
        var sprite = _manager.CreateSprite(_template, layer, Vector2.Zero, "sentry");
        _scene.RemoveLayer(layer);

        using var destination = new Scene();
        destination.AddLayer(layer);
        var error = Assert.Throws<InvalidDataException>(() => _scenes.FromScene(destination));
        Assert.Contains("sentry", error.Message);
        Assert.Contains("Infantry", error.Message);
        Assert.Contains(layer.ID, error.Message);

        sprite.SetNavigationProfile(null);
        var placement = Assert.Single(_scenes.FromScene(destination).Layers[0].Sprites);
        Assert.True(placement.Overrides!.NavigationProfileNameSpecified);
        Assert.Null(placement.Overrides.NavigationProfileName);
    }

    [Fact]
    public void DetachedLayerResolvesItsRetainedNameAfterAttachment()
    {
        var layer = new SceneLayer(2, 1);
        var sprite = _manager.CreateSprite(_template, layer, Vector2.Zero);
        Assert.Equal("Infantry", sprite.NavigationProfileName);
        Assert.Throws<InvalidOperationException>(() => sprite.NavigationProfile);

        _scene.AddLayer(layer);
        Assert.Same(_scene.NavigationProfiles.Get("Infantry"), sprite.NavigationProfile);
    }
}
