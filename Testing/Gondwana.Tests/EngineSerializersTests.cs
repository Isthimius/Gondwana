using System.Drawing;
using System.Reflection;
using System.Text;
using Gondwana.Assets;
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
    public void IndependentAccessDoesNotCreateEngineOrTilesheetRegistry()
    {
        // Inspect lazy creation flags without invoking either singleton accessor.
        var engine = (Lazy<Engine>)typeof(Engine).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        var registry = (Lazy<TilesheetRegistry>)typeof(TilesheetRegistry).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        var engineCreated = engine.IsValueCreated;
        var registryCreated = registry.IsValueCreated;
        var serializers = new EngineSerializers();
        Assert.NotEmpty(serializers.Tilesheets.ToJson(new TilesheetDefinition()));
        Assert.NotEmpty(serializers.Animations.ToJson(new AnimationDefinition()));
        Assert.NotEmpty(serializers.Scenes.ToJson(new SceneDefinition()));
        Assert.NotEmpty(serializers.Sprites.ToJson(new SpriteDefinition { Key = "template" }));
        Assert.NotEmpty(serializers.Audio.ToJson(new()));
        Assert.Equal(engineCreated, engine.IsValueCreated);
        Assert.Equal(registryCreated, registry.IsValueCreated);
    }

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
            using var archive = AssetsFile.LoadOrCreate(Path.Combine(root, "packed.gaf"));
            using var media = new MemoryStream(png.ToArray());
            archive.Add(AssetTypes.Image, "image.png", media);
            definition.Image.FilePath = null;
            definition.Image.AssetEntryName = "image.png";
            using var json = new MemoryStream(Encoding.UTF8.GetBytes(serializer.ToJson(definition)));
            archive.Add(AssetTypes.TilesheetDefinition, "sheet.gts", json);
            sheet = serializer.LoadTilesheet(archive, "sheet.gts", "facade-sheet", trackProvenance: false);
            Assert.Null(sheet.DefinitionProvenance);
            Assert.Same(sheet, TilesheetRegistry.Instance.GetOrNull("facade-sheet"));
            TilesheetRegistry.Instance.Clear();
            sheet = Assert.Single(serializer.LoadAllTilesheets(archive, "sheet.gts", trackProvenance: true));
            Assert.NotNull(sheet.DefinitionProvenance);
            TilesheetRegistry.Instance.Clear();
            sheet = Assert.Single(serializer.LoadAllTilesheets(path));
            Assert.NotNull(sheet.DefinitionProvenance);
            TilesheetRegistry.Instance.Clear();
            definition.Image.FilePath = "image.png";
            definition.Image.AssetEntryName = null;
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
