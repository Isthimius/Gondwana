using System.Drawing;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using Gondwana.Serialization;
using SkiaSharp;

namespace Gondwana.Tests;

/// <summary>
/// Ensures runtime-to-definition capture carries only valid, known physical dependency sources.
/// </summary>
[Collection("Global engine state")]
public sealed class RuntimeDefinitionDependencyProvenanceTests : IDisposable
{
    private readonly List<string> _images = [];

    [Fact]
    public void FromScene_CapturesDistinctLooseAndPackedSourcesAndRebasesOnSave()
    {
        using var looseSheet = NewSheet();
        using var packedSheet = NewSheet();
        var root = Path.Combine(Path.GetTempPath(), $"GondwanaSources_{Guid.NewGuid():N}");
        var looseGts = Path.Combine(root, "tiles", "loose.gts");
        var archive = Path.Combine(root, "assets", "world.gaf");
        var gani = Path.Combine(root, "animations", "walk.gani");
        var output = Path.Combine(root, "scenes", "world.gscn");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);

        try
        {
            looseSheet.DefinitionProvenance = CaptureSheet(looseSheet, looseGts);
            packedSheet.DefinitionProvenance = CaptureSheet(packedSheet, archive: archive, entry: "packed-tiles");

            var key = $"walk.{Guid.NewGuid():N}";
            using var cycle = new Cycle(new FrameSequence([looseSheet.GetFrame(0, 0)]), 0.1, key);

            cycle.DefinitionProvenance = DefinitionProvenance.Capture(
                gani,
                null,
                null,
                () => AnimationDefinitionSerializer.Instance.FromCycle(cycle),
                key);

            using var scene = new Scene();

            var layer = scene.AddLayer(
                3,
                1,
                16,
                16);

            layer[0, 0]!.CurrentFrame = looseSheet.GetFrame(0, 0);
            layer[1, 0]!.CurrentFrame = packedSheet.GetFrame(0, 0);
            layer[2, 0]!.CurrentFrame = looseSheet.GetFrame(0, 0);
            layer[0, 0]!.EnableAnimator = true;
            layer[0, 0]!.TileAnimator.SetCurrentCycle(key);

            var projected = SceneDefinitionSerializer.Instance.FromScene(scene);
            Assert.Equal(2, projected.TilesheetSources.Count);

            Assert.Equal(
                looseGts,
                Assert.Single(projected.TilesheetSources, s => s.Tilesheet == looseSheet.Name).GtsPath);

            var packed = Assert.Single(projected.TilesheetSources, s => s.Tilesheet == packedSheet.Name);
            Assert.Equal(SceneTilesheetSourceKind.PackedDefinitionFile, packed.Kind);
            Assert.Equal(archive, packed.AssetsFilePath);
            Assert.Equal("packed-tiles", packed.AssetEntryName);
            Assert.Equal(gani, Assert.Single(projected.AnimationSources).GaniPath);

            SceneDefinitionSerializer.Instance.Save(output, scene);
            var saved = SceneDefinitionSerializer.Instance.Load(output);
            var outputDirectory = Path.GetDirectoryName(output)!;

            Assert.Equal(
                Path.GetRelativePath(outputDirectory, looseGts),
                Assert.Single(saved.TilesheetSources, s => s.Tilesheet == looseSheet.Name).GtsPath);

            Assert.Equal(
                Path.GetRelativePath(outputDirectory, archive),
                Assert.Single(saved.TilesheetSources, s => s.Tilesheet == packedSheet.Name).AssetsFilePath);

            Assert.Equal(
                Path.GetRelativePath(outputDirectory, gani),
                Assert.Single(saved.AnimationSources).GaniPath);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void FromScene_OmitsUnknownOrChangedSources()
    {
        using var modifiedSheet = NewSheet();
        using var generatedSheet = NewSheet();
        var gts = Path.Combine(Path.GetTempPath(), $"source-{Guid.NewGuid():N}.gts");
        modifiedSheet.DefinitionProvenance = CaptureSheet(modifiedSheet, gts);
        modifiedSheet.DefaultRegion.TileSize = new Size(8, 8);

        using var scene = new Scene();

        var layer = scene.AddLayer(
            2,
            1,
            16,
            16);

        layer[0, 0]!.CurrentFrame = modifiedSheet.GetFrame(0, 0);
        layer[1, 0]!.CurrentFrame = generatedSheet.GetFrame(0, 0);

        var projected = SceneDefinitionSerializer.Instance.FromScene(scene);
        Assert.Empty(projected.TilesheetSources);
        Assert.Equal(2, projected.Layers.Single().Tiles.Count(t => t.Frame is not null));
    }

    [Fact]
    public void FromCycle_RecordsValidTilesheetSourceAndDropsStaleSource()
    {
        using var sheet = NewSheet();
        var archive = Path.Combine(Path.GetTempPath(), $"cycles-{Guid.NewGuid():N}.gaf");
        sheet.DefinitionProvenance = CaptureSheet(sheet, archive: archive, entry: "terrain");

        using var cycle = new Cycle(
            new FrameSequence([sheet.GetFrame(0, 0), sheet.GetFrame(1, 0)]),
            0.1,
            $"cycle.{Guid.NewGuid():N}");

        var source = Assert.Single(AnimationDefinitionSerializer.Instance.FromCycle(cycle).TilesheetSources);
        Assert.Equal(AnimationTilesheetSourceKind.PackedDefinitionFile, source.Kind);
        Assert.Equal(archive, source.AssetsFilePath);
        Assert.Equal("terrain", source.AssetEntryName);

        sheet.DefaultRegion.TileSize = new Size(8, 8);
        Assert.Empty(AnimationDefinitionSerializer.Instance.FromCycle(cycle).TilesheetSources);
    }

    [Fact]
    public void ScenePlacementOverridesCaptureTilesheetAndAnimationSources()
    {
        using var sheet = NewSheet();
        var baseDirectory = Path.Combine(Path.GetTempPath(), $"spr-{Guid.NewGuid():N}");
        var gts = Path.Combine(baseDirectory, "terrain.gts");
        var gscn = Path.Combine(baseDirectory, "scene.gscn");
        var ganiArchive = Path.Combine(baseDirectory, "cycles.gaf");
        sheet.DefinitionProvenance = CaptureSheet(sheet, gts);

        var key = $"sprite.run.{Guid.NewGuid():N}";
        using var cycle = new Cycle(new FrameSequence([sheet.GetFrame(0, 0)]), 0.1, key);

        cycle.DefinitionProvenance = DefinitionProvenance.Capture(
            null,
            ganiArchive,
            "movement",
            () => AnimationDefinitionSerializer.Instance.FromCycle(cycle),
            key);

        using var scene = new Scene();

        var layer = scene.AddLayer(
            1,
            1,
            16,
            16);

        scene.DefinitionProvenance = DefinitionProvenance.Capture(
            gscn,
            null,
            null,
            () => SceneDefinitionSerializer.Instance.FromScene(scene),
            scene.ID);

        var template = SpriteManager.Instance.CreateTemplate("override-origin-" + Guid.NewGuid());
        var sprite = SpriteManager.Instance.CreateSprite(template, layer, System.Numerics.Vector2.Zero, $"sprite-{Guid.NewGuid():N}");

        try
        {
            sprite.CurrentFrame = sheet.GetFrame(0, 0);
            sprite.TileAnimator.SetCurrentCycle(key);
            var definition = SceneDefinitionSerializer.Instance.FromScene(scene);
            Assert.Equal(gts, Assert.Single(definition.TilesheetSources).GtsPath);
            Assert.Empty(definition.SpriteSources);
            var animation = Assert.Single(definition.AnimationSources);
            Assert.Equal(SceneAnimationSourceKind.PackedDefinitionFile, animation.Kind);
            Assert.Equal(ganiArchive, animation.AssetsFilePath);
            Assert.Equal("movement", animation.AssetEntryName);
            var placement = Assert.Single(definition.Layers.SelectMany(member => member.Sprites));
            Assert.Equal(template.Key, placement.TemplateKey);
            Assert.Equal(sheet.Name, placement.Overrides!.Frame!.Tilesheet);
            Assert.Equal(key, placement.Overrides.AnimationKey);
        }
        finally
        {
            SpriteManager.Instance.RemoveImmediately(sprite);
            SpriteManager.Instance.RemoveTemplate(template);
        }
    }

    [Fact]
    public void FromScene_ExportsIndirectNextCycleSourceAndDeduplicatesLoops()
    {
        using var sheet = NewSheet();
        var firstKey = $"scene.first.{Guid.NewGuid():N}";
        var nextKey = $"scene.next.{Guid.NewGuid():N}";
        var firstPath = Path.Combine(Path.GetTempPath(), $"first-{Guid.NewGuid():N}.gani");
        var nextArchive = Path.Combine(Path.GetTempPath(), $"next-{Guid.NewGuid():N}.gaf");

        using var first = new Cycle(new FrameSequence([sheet.GetFrame(0, 0)]), 0.1, firstKey);
        using var next = new Cycle(new FrameSequence([sheet.GetFrame(1, 0)]), 0.1, nextKey);
        first.NextCycle = next;
        next.NextCycle = first; // An intentional cycle must not recurse indefinitely.

        first.DefinitionProvenance = DefinitionProvenance.Capture(
            firstPath,
            null,
            null,
            () => AnimationDefinitionSerializer.Instance.FromCycle(first),
            firstKey);

        next.DefinitionProvenance = DefinitionProvenance.Capture(
            null,
            nextArchive,
            "next-cycle",
            () => AnimationDefinitionSerializer.Instance.FromCycle(next),
            nextKey);

        using var scene = new Scene();

        var layer = scene.AddLayer(
            2,
            1,
            16,
            16);

        foreach (var tile in new[] { layer[0, 0]!, layer[1, 0]! })
        {
            tile.CurrentFrame = sheet.GetFrame(0, 0);
            tile.EnableAnimator = true;
            tile.TileAnimator.SetCurrentCycle(firstKey);
        }

        var definition = SceneDefinitionSerializer.Instance.FromScene(scene);
        Assert.Equal(2, definition.AnimationSources.Count);

        Assert.Equal(
            firstPath,
            Assert.Single(definition.AnimationSources, source => source.AnimationKey == firstKey).GaniPath);

        var indirect = Assert.Single(definition.AnimationSources, source => source.AnimationKey == nextKey);
        Assert.Equal(SceneAnimationSourceKind.PackedDefinitionFile, indirect.Kind);
        Assert.Equal(nextArchive, indirect.AssetsFilePath);
        Assert.Equal("next-cycle", indirect.AssetEntryName);

        Assert.DoesNotContain(
            definition.Layers.SelectMany(layer => layer.Tiles),
            tile => tile.AnimationKey == nextKey);
    }

    [Fact]
    public void ScenePlacementOverrideExportsIndirectNextCycleSource()
    {
        using var sheet = NewSheet();
        var firstKey = $"sprites.first.{Guid.NewGuid():N}";
        var nextKey = $"sprites.next.{Guid.NewGuid():N}";
        var firstPath = Path.Combine(Path.GetTempPath(), $"sprite-first-{Guid.NewGuid():N}.gani");
        var nextPath = Path.Combine(Path.GetTempPath(), $"sprite-next-{Guid.NewGuid():N}.gani");

        using var first = new Cycle(new FrameSequence([sheet.GetFrame(0, 0)]), 0.1, firstKey);
        using var next = new Cycle(new FrameSequence([sheet.GetFrame(1, 0)]), 0.1, nextKey);
        first.NextCycle = next;

        first.DefinitionProvenance = DefinitionProvenance.Capture(
            firstPath,
            null,
            null,
            () => AnimationDefinitionSerializer.Instance.FromCycle(first),
            firstKey);

        next.DefinitionProvenance = DefinitionProvenance.Capture(
            nextPath,
            null,
            null,
            () => AnimationDefinitionSerializer.Instance.FromCycle(next),
            nextKey);

        using var scene = new Scene();

        var layer = scene.AddLayer(
            1,
            1,
            16,
            16);

        var template = SpriteManager.Instance.CreateTemplate("override-origin-" + Guid.NewGuid());
        template.Frame = sheet.GetFrame(0, 0);
        var sprite = SpriteManager.Instance.CreateSprite(
            template,
            layer,
            System.Numerics.Vector2.Zero,
            $"sprite-{Guid.NewGuid():N}");

        try
        {
            sprite.TileAnimator.SetCurrentCycle(firstKey);
            var definition = SceneDefinitionSerializer.Instance.FromScene(scene);
            Assert.Equal(2, definition.AnimationSources.Count);

            Assert.Equal(
                firstPath,
                Assert.Single(definition.AnimationSources, source => source.AnimationKey == firstKey).GaniPath);

            Assert.Equal(
                nextPath,
                Assert.Single(definition.AnimationSources, source => source.AnimationKey == nextKey).GaniPath);

            var placement = Assert.Single(definition.Layers.SelectMany(member => member.Sprites));
            Assert.Equal(template.Key, placement.TemplateKey);
            Assert.Equal(firstKey, placement.Overrides!.AnimationKey);
        }
        finally
        {
            SpriteManager.Instance.RemoveImmediately(sprite);
            SpriteManager.Instance.RemoveTemplate(template);
        }
    }

    private Tilesheet NewSheet()
    {
        var sheet = TilesheetRegistry.Instance.LoadFromBitmap(
            $"source.{Guid.NewGuid():N}",
            new SKBitmap(32, 16));

        sheet.DefaultRegion.TileSize = new Size(16, 16);
        // FromTilesheet requires an actual image source, even when definition
        // provenance itself is simulated by these tests.
        var imagePath = Path.Combine(Path.GetTempPath(), $"GondwanaSource_{Guid.NewGuid():N}.png");
        sheet.PersistImageToFile(imagePath);
        _images.Add(imagePath);
        return sheet;
    }

    public void Dispose()
    {
        foreach (var image in _images)
            if (File.Exists(image))
                File.Delete(image);
    }

    private static DefinitionProvenance CaptureSheet(
        Tilesheet sheet,
        string? loose = null,
        string? archive = null,
        string? entry = null) =>
        DefinitionProvenance.Capture(
            loose,
            archive,
            entry,
            () => TilesheetDefinitionSerializer.Instance.FromTilesheet(sheet),
            sheet.Name)!;
}
