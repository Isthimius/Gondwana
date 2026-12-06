using Gondwana.Assets;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Scenes.Editing;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed class PlacementHistoryTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("actors/nested/templates.gspr")]
    public void RepeatedPlacementSharesAnExactSourceAndHasIndependentSceneHistory(string? entry)
    {
        using var document = SceneDocument.Create(Path.GetTempPath());
        var layer = document.AddLayer();
        var targetLayer = document.AddLayer();
        var file = Path.Combine(document.BaseDirectory, entry is null ? "actors.gspr" : "media.gaf");
        var address = new ResourceAddress(new AssetLocation(AssetTypes.SpriteDefinition, file, entry), "Guard");
        document.History.ResetSaved();
        var first = document.PlaceTemplate(layer, address, new(1, 2));
        var second = document.PlaceTemplate(layer, address, new(3.5f, 4));
        Assert.NotEqual(first.Id, second.Id);
        var source = Assert.Single(document.Definition.SpriteSources);
        Assert.Equal(address, AuthoringResourceResolver.SceneSpriteSource(source, document.BaseDirectory));
        var conflicting = new ResourceAddress(new AssetLocation(AssetTypes.SpriteDefinition, file + ".other", entry), "Guard");
        Assert.Throws<InvalidDataException>(() => document.PlaceTemplate(layer, conflicting, default));
        document.History.Undo();
        Assert.Same(first, Assert.Single(layer.Sprites));
        document.History.Undo();
        Assert.Empty(layer.Sprites);
        Assert.Empty(document.Definition.SpriteSources);
        Assert.False(document.IsDirty);
        document.History.Redo();
        document.History.Redo();
        var values = new SpritePlacementDefinition
        {
            Nickname = "gate guard",
            Position = new(2.5f, 3),
            Overrides = new() { Visible = false, AnimationKey = null }
        };
        document.UpdatePlacement(layer, targetLayer, second, values);
        Assert.Same(second, Assert.Single(targetLayer.Sprites));
        Assert.True(second.Overrides!.AnimationKeySpecified);
        document.History.Undo();
        Assert.Null(second.Overrides);
        Assert.Contains(second, layer.Sprites);
        Assert.Empty(targetLayer.Sprites);
        var inline = document.PlaceInline(layer, default);
        Assert.NotNull(inline.Configuration);
        Assert.True(document.RemovePlacement(layer, inline));
        document.History.Undo();
        Assert.Contains(inline, layer.Sprites);
    }
}
