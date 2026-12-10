using System.Text;
using Gondwana.Assets;
using Gondwana.Drawing.Sprites.GSPR;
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
        var root = Directory.CreateTempSubdirectory("Gondwana-PlacementHistory-");

        try
        {
            using var document = SceneDocument.Create(root.FullName);
            var layer = document.AddLayer();
            var targetLayer = document.AddLayer();
            var file = Path.Combine(document.BaseDirectory, entry is null ? "actors.gspr" : "media.gaf");
            var template = new SpriteDefinition { Key = "Guard" };

            if (entry is null)
                SpriteDefinitionSerializer.Instance.Save(file, template);
            else
            {
                using var archive = AssetsFile.LoadOrCreate(file, null, false, register: false);
                using var data = new MemoryStream(Encoding.UTF8.GetBytes(
                    SpriteDefinitionSerializer.Instance.ToDocumentJson(new() { Definitions = [template] })));
                archive.Add(AssetTypes.SpriteDefinition, entry, data);
                archive.Save();
            }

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
                TemplateKey = second.TemplateKey,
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
            Assert.True(document.RemovePlacement(layer, second));
            document.History.Undo();
            Assert.Contains(second, layer.Sprites);
            Assert.Equal("Guard", second.TemplateKey);
            Assert.Same(source, Assert.Single(document.Definition.SpriteSources));
        }
        finally
        {
            root.Delete(true);
        }
    }
}
