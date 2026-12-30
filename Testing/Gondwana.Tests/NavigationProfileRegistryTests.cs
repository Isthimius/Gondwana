using System.Drawing;
using Gondwana.Navigation;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Sprites.WinForms;

namespace Gondwana.Tests;

[Collection("Global engine state")]
public sealed class NavigationProfileRegistryTests
{
    private static readonly SceneDefinitionSerializer Serializer = SceneDefinitionSerializer.Instance;

    [Fact]
    public void NamesAreLocalToTheSceneAndReplacementAffectsOnlyFutureLookups()
    {
        using var first = new Scene();
        using var second = new Scene();
        var registry = first.NavigationProfiles;
        var original = registry.Define("Guard", new NavigationProfile().Block("Water"));
        Assert.Same(original, registry.Get("guard"));
        Assert.False(second.NavigationProfiles.TryGet("Guard", out _));
        Assert.False(registry.TryGet(null, out _));
        Assert.Throws<KeyNotFoundException>(() => registry.Get("Unknown"));
        Assert.Throws<ArgumentException>(() => registry.Define(" ", original));
        Assert.Throws<ArgumentNullException>(() => registry.Define("Scout", null!));

        var replacement = registry.Define("GUARD", new NavigationProfile().Allow("Water"));
        Assert.Same(replacement, registry.Get("Guard"));
        Assert.Single(registry.GetProfileNames());
    }

    [Fact]
    public void SavingAndLoadingTerrainRulesPreservesTheRoutesShownInTheEditor()
    {
        var definition = new SceneNavigationProfileDefinition
        {
            Name = "Scout",
            Rules =
            [
                new() { Terrain = "Water", Blocked = true },
                new() { Terrain = "Road", Cost = 1.5 }
            ]
        };
        using var scene = new Scene();
        var preview = definition.ToProfile();
        scene.NavigationProfiles.Define(definition.Name, preview);
        string json = Serializer.ToJson(scene);
        Assert.DoesNotContain("Infinity", json);

        using var restored = Serializer.ToScene(Serializer.FromJson(json));
        var profile = restored.NavigationProfiles.Get("scout");
        var grid = new NavigationGrid(3, 2);
        var river = new Point(1, 0);
        var detour = new Point(1, 1);
        var goal = new Point(2, 0);
        grid.SetTerrain(river, "WATER");
        grid.SetTerrain(detour, "road");
        grid.SetTraversalCost(detour, 5);

        Assert.False(grid.IsWalkable(river, profile));
        Assert.Equal(5d, grid.GetTraversalCost(detour));
        Assert.Equal(1.5, grid.GetTraversalCost(detour, profile));
        Assert.Equal(4.5, grid.FindPath(Point.Empty, goal, profile).TotalCost);
        Assert.Equal(grid.FindPath(Point.Empty, goal, preview).Waypoints, grid.FindPath(Point.Empty, goal, profile).Waypoints);
        grid.SetWalkable(detour, false);
        Assert.False(grid.FindPath(Point.Empty, goal, profile).Found);
    }

    [Fact]
    public void RuntimeCallbacksStayInCodeAndOldScenesNeedNoNewProperties()
    {
        var blank = Serializer.FromJson("""{"ID":"old"}""");
        Assert.Empty(blank.NavigationProfiles);
        Assert.DoesNotContain("NavigationProfiles", Serializer.ToJson(blank));

        using var scene = Serializer.ToScene(blank);
        var profile = new NavigationProfile { AdjustCost = (_, _, cost) => cost + 1 };
        scene.NavigationProfiles.Define("Scout", profile.Allow("Grass", 2));

        var json = Serializer.ToJson(scene);
        Assert.DoesNotContain("AdjustCost", json);
        using var restored = Serializer.ToScene(Serializer.FromJson(json));
        Assert.Null(restored.NavigationProfiles.Get("Scout").AdjustCost);
        Assert.NotNull(profile.AdjustCost);
    }

    [Fact]
    public void DiagnosticsIdentifyBadNamesDuplicateRulesAndUnresolvedPlacements()
    {
        var definition = new SceneDefinition
        {
            NavigationProfiles =
            [
                new() { Name = " " },
                new() { Name = "Guard", Rules = [new() { Terrain = "Water" }, new() { Terrain = "WATER" }] },
                new() { Name = "GUARD", Rules = [new()] }
            ],
            Layers =
            [
                new()
                {
                    ID = "Units",
                    Sprites = [new() { TemplateKey = "Knight", Overrides = new() { NavigationProfileName = "Missing" } }]
                }
            ]
        };

        var errors = SceneDefinitionValidator.ValidateRuntime(definition);
        Assert.Contains(errors, message => message.Contains("empty name"));
        Assert.Contains(errors, message => message.Contains("'GUARD' is duplicated"));
        Assert.Contains(errors, message => message.Contains("repeats terrain 'WATER'"));
        Assert.Contains(errors, message => message.Contains("empty terrain"));
        Assert.Contains(errors, message => message.Contains("Knight") && message.Contains("Missing"));
        Assert.Throws<InvalidDataException>(() => Serializer.ToScene(definition));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.MaxValue)]
    public void InvalidEntryCostsFailValidationAndPreview(double cost)
    {
        var profile = new SceneNavigationProfileDefinition
        {
            Name = "Scout",
            Rules = [new() { Terrain = "Sand", Cost = cost }]
        };

        Assert.Contains("Sand", Assert.Single(profile.GetValidationErrors()));
        Assert.Throws<InvalidOperationException>(() => profile.ToProfile());
    }

    [Fact]
    public void TemplateEditorAcceptsSceneNamesAndCanUndoClearingThem()
    {
        var document = SpriteDocument.Create(Path.GetTempPath());
        var properties = new SpriteProperties(document.Definition, document);
        properties.NavigationProfileName = " Infantry ";
        Assert.Equal("Infantry", document.Definition.NavigationProfileName);
        properties.NavigationProfileName = " ";
        Assert.Null(document.Definition.NavigationProfileName);
        document.History.Undo();
        Assert.Equal("Infantry", properties.NavigationProfileName);
    }
}
