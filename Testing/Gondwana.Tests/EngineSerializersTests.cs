using System.Drawing;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using SkiaSharp;

namespace Gondwana.Tests;

/// <summary>Verifies serializer access and registry delegation without an engine lifecycle.</summary>
[Collection("Global engine state")]
public sealed class EngineSerializersTests
{
    [Fact]
    public void FacadeExposesStableIndependentSingletons()
    {
        var serializers = Engine.Instance.Serializers;
        var initialized = Engine.Instance.IsInitialized;
        var sheets = TilesheetRegistry.Instance.GetAll().ToArray();
        Assert.Same(serializers, Engine.Instance.Serializers);
        Assert.Same(TilesheetDefinitionSerializer.Instance, serializers.Tilesheets);
        Assert.Same(AnimationDefinitionSerializer.Instance, serializers.Animations);
        Assert.Same(SceneDefinitionSerializer.Instance, serializers.Scenes);
        Assert.Same(SpriteDefinitionSerializer.Instance, serializers.Sprites);
        Assert.Same(AudioDefinitionSerializer.Instance, serializers.Audio);
        var independent = new EngineSerializers();
        Assert.Same(serializers.Scenes, independent.Scenes);
        var document = independent.Scenes.FromDocumentJson("{\"ID\":\"independent\"}");
        Assert.Equal("independent", Assert.Single(document.Definitions).ID);
        Assert.Equal(initialized, Engine.Instance.IsInitialized);
        Assert.Equal(sheets, TilesheetRegistry.Instance.GetAll().ToArray());
    }

    [Fact]
    public void TilesheetConveniencesRetainSelectionRegistrationAndProvenanceOptions()
    {
        var root = Path.Combine(Path.GetTempPath(), "SerializerFacade-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        var serializer = TilesheetDefinitionSerializer.Instance;

        try
        {
            using var bitmap = new SKBitmap(16, 16);
            using var image = SKImage.FromBitmap(bitmap);
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(root, "image.png"), png.ToArray());
            var definition = new TilesheetDefinition
            {
                Name = "facade-sheet",
                Image = new() { FilePath = "image.png" },
                Regions = [new() { Name = "default", Area = new Rectangle(0, 0, 16, 16), TileSize = new Size(16, 16) }]
            };
            var path = Path.Combine(root, "sheet.gts");
            serializer.Save(path, definition);
            var sheet = serializer.LoadTilesheet(path, "facade-sheet", trackProvenance: false);
            Assert.Same(sheet, TilesheetRegistry.Instance.GetOrNull("facade-sheet"));
            Assert.Null(sheet.DefinitionProvenance);
            TilesheetRegistry.Instance.Clear();
            sheet = Assert.Single(serializer.LoadAllTilesheets(path));
            Assert.NotNull(sheet.DefinitionProvenance);
            TilesheetRegistry.Instance.Clear();
            sheet = serializer.ToTilesheet(definition, root, trackProvenance: false);
            Assert.Same(sheet, TilesheetRegistry.Instance.GetOrNull("facade-sheet"));
            Assert.Null(sheet.DefinitionProvenance);
        }
        finally
        {
            TilesheetRegistry.Instance.Clear();
            Directory.Delete(root, recursive: true);
        }
    }
}
