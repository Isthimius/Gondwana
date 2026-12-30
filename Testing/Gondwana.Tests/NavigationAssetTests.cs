using System.Drawing;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Navigation;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Tilesheets.WinForms;
using Gondwana.Tooling.Studio.Tilesheets.WinForms.Editing;
using SkiaSharp;

namespace Gondwana.Tests;

/// <summary>Checks that authored values keep their inheritance through editing, loading and saving.</summary>
[Collection("Global engine state")]
public sealed class NavigationAssetTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory().FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void SavedRegionFrameAndPlacementResolveEachSettingIndependently()
    {
        var imagePath = Path.Combine(_directory, "terrain.png");
        var sheetPath = Path.Combine(_directory, "terrain.gts");
        var scenePath = Path.Combine(_directory, "level.gscn");
        using var bitmap = new SKBitmap(32, 16);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(imagePath, data.ToArray());

        using var tiles = TilesheetDocument.Create(_directory);
        tiles.Definition.Name = $"Terrain_{Guid.NewGuid():N}";
        tiles.SetImage(imagePath);

        var region = new TilesheetRegionDefinition
        {
            Area = new Rectangle(0, 0, 32, 16),
            TileSize = new Size(16, 16),
            Navigation = new NavigationSettings { Terrain = "Water", Walkable = false, TraversalCost = 4 }
        };

        tiles.AddRegion(region);
        var bridge = new NavigationSettings
        {
            Terrain = "Bridge",
            Walkable = true,
            Entry = NavigationDirections.W | NavigationDirections.E
        };

        tiles.EditFrame(
            region,
            1,
            0,
            "Add bridge",
            frame => frame.Navigation = bridge);
        tiles.Save(sheetPath);
        using var sheet = TilesheetRegistry.Instance.LoadFromDefinitionFile(sheetPath);
        var captured = Assert.Single(TilesheetDefinitionSerializer.Instance.FromTilesheet(sheet).Regions);
        Assert.Equal(region.Navigation, captured.Navigation);
        Assert.Null(captured.Frames[0].Navigation);
        Assert.Equal(bridge, captured.Frames[1].Navigation);

        using var copy = new Tilesheet(sheet, $"Copy_{Guid.NewGuid():N}", imagePath);
        Assert.Equal(region.Navigation, copy.DefaultRegion.Navigation);
        Assert.Equal(bridge, copy.GetFrame(1, 0).Navigation);

        using var scene = SceneDocument.Create(_directory);
        var layer = scene.AddLayer();
        var placement = new NavigationSettings { TraversalCost = 4, Exit = NavigationDirections.E };

        scene.EditTile(
            layer,
            0,
            0,
            "Place one-way bridge",
            tile =>
            {
                tile.Frame = new SceneFrameDefinition { Tilesheet = sheet.Name, XTile = 1 };
                tile.Navigation = placement;
            });

        scene.Save(scenePath);
        using var reopened = SceneDocument.Open(scenePath);
        var cell = Assert.Single(Assert.Single(reopened.Definition.Layers).Tiles);
        Assert.Equal(placement, cell.Navigation);

        var serializer = SceneDefinitionSerializer.Instance;
        using var runtime = serializer.ToScene(reopened.Definition);
        var runtimeLayer = Assert.Single(runtime.SceneLayers);
        var grid = new NavigationGrid(runtimeLayer);
        var tile = runtimeLayer[0, 0]!;
        Assert.Equal("Bridge", grid.GetTerrain(Point.Empty));
        Assert.Equal(4d, grid.GetTraversalCost(Point.Empty));
        Assert.Equal("Bridge", tile.EffectiveNavigation.Terrain);
        Assert.True(tile.EffectiveNavigation.Walkable);
        Assert.Equal(bridge.Entry, tile.EffectiveNavigation.Entry);
        Assert.Equal(placement.Exit, tile.EffectiveNavigation.Exit);

        // The placement explicitly costs 4, even though the region initially costs 4 too.
        sheet.DefaultRegion.Navigation = region.Navigation with { TraversalCost = 7 };
        Assert.Equal(7d, tile.CurrentFrame.EffectiveNavigation.TraversalCost);
        Assert.Equal(4d, tile.EffectiveNavigation.TraversalCost);
        Assert.Equal(placement, serializer.FromScene(runtime).Layers[0].Tiles[0].Navigation);

        tile.Navigation = null;
        Assert.Equal(7d, tile.EffectiveNavigation.TraversalCost);
        Assert.Equal(NavigationDirections.All, tile.EffectiveNavigation.Exit);
        tile.CurrentFrame = sheet.GetFrame(0, 0);
        Assert.False(tile.EffectiveNavigation.Walkable);
        Assert.False(grid.IsWalkable(Point.Empty));

        // A temporary opening must not write into the asset or freeze its cost.
        grid.SetWalkable(Point.Empty, true);
        sheet.DefaultRegion.Navigation = region.Navigation with { TraversalCost = 9 };
        Assert.True(grid.IsWalkable(Point.Empty));
        Assert.Equal(9d, grid.GetTraversalCost(Point.Empty));
        Assert.Null(tile.Navigation);
        grid.SetSettings(Point.Empty, null);
        Assert.False(grid.IsWalkable(Point.Empty));
    }

    [Fact]
    public void EntryAndExitAreRelativeToTheCellEvenDuringBackwardSearch()
    {
        using var scene = new Scene();
        var layer = scene.AddLayer(3, 1);
        var grid = new NavigationGrid(layer);
        var goal = new Point(2, 0);
        layer[1, 0]!.Navigation = new NavigationSettings
        {
            Entry = NavigationDirections.W,
            Exit = NavigationDirections.E,
            TraversalCost = 3
        };

        Assert.Equal(4, grid.FindPath(Point.Empty, goal).TotalCost);
        Assert.Equal(4, grid.CreateDistanceField(goal).GetDistance(Point.Empty));
        Assert.False(grid.FindPath(goal, Point.Empty).Found);
        Assert.Null(grid.CreateStepField(Point.Empty).GetNextStep(goal));

        layer.WrapHorizontally = true;
        grid.SetSettings(Point.Empty, new NavigationSettings { Exit = NavigationDirections.W });
        grid.SetSettings(goal, new NavigationSettings { Entry = NavigationDirections.E });
        Assert.Equal(1, grid.FindPath(Point.Empty, goal).TotalCost);
        Assert.Equal(1, grid.CreateDistanceField(goal).GetDistance(Point.Empty));
    }

    [Theory]
    [InlineData(32)] // One frame remains.
    [InlineData(64)] // No complete frame fits.
    public void FramesCanRestoreInheritanceAndRemovedFramesDoNotResurrectOverrides(int tileWidth)
    {
        using var sheet = TilesheetFactory.FromBitmap("terrain", new SKBitmap(32, 16));
        var region = sheet.DefaultRegion;
        region.TileSize = new Size(16, 16);
        region.Navigation = new NavigationSettings { Walkable = false };
        var frame = sheet.GetFrame(1, 0);
        frame.Navigation = new NavigationSettings { Walkable = true };
        Assert.True(frame.EffectiveNavigation.Walkable);
        frame.Navigation = null;
        Assert.False(frame.EffectiveNavigation.Walkable);

        frame.Navigation = new NavigationSettings { Terrain = "road" };
        region.TileSize = new Size(tileWidth, 16);
        region.TileSize = new Size(16, 16);
        Assert.Null(frame.Navigation);
        Assert.Throws<ArgumentOutOfRangeException>(() => region.SetFrameNavigation(2, 0, new NavigationSettings()));
    }

    [Fact]
    public void LegacyCellsRemainWalkableWithoutWritingNewMetadata()
    {
        var serializer = SceneDefinitionSerializer.Instance;
        var definition = serializer.FromJson("""
            {"ID":"legacy","Layers":[{"ID":"ground","Columns":2,"Rows":1,"Tiles":[{"X":0,"Y":0}]}]}
            """);
        using var scene = serializer.ToScene(definition);
        var layer = Assert.Single(scene.SceneLayers);

        foreach (var tile in new[] { layer[0, 0]!, layer[1, 0]! })
        {
            Assert.Null(tile.Navigation);
            Assert.True(tile.EffectiveNavigation.Walkable);
            Assert.Equal(1d, tile.EffectiveNavigation.TraversalCost);
            Assert.Equal(NavigationDirections.All, tile.EffectiveNavigation.Entry);
        }

        Assert.DoesNotContain("\"Navigation\"", serializer.ToJson(scene));
    }

    [Fact]
    public void NavigationFieldsUseReversibleSparseEditsAndAllowBlankValues()
    {
        using var document = TilesheetDocument.Create(_directory);
        var region = new TilesheetRegionDefinition
        {
            Area = new Rectangle(0, 0, 16, 16),
            TileSize = new Size(16, 16)
        };

        document.AddRegion(region);

        var defaults = new PropertyFields(document);
        defaults.AddModel(region, document.MarkChanged, "Frames");
        defaults.GetProperties()["Terrain"]!.SetValue(defaults, "Mud");
        Assert.Equal("Mud", region.Navigation!.Terrain);
        document.History.Undo();
        Assert.Null(region.Navigation);
        document.History.Redo();

        var editor = PropertyFields.Frame(
            document,
            region,
            0,
            0,
            document.MarkChanged);
        var fields = editor.GetProperties();
        Assert.Contains("Mud", fields["Terrain"]!.Description);
        Assert.Empty(region.Frames);

        foreach (string field in new[] { "Walkable", "TraversalCost", "Entry", "Exit" })
            Assert.Null(fields[field]!.Converter.ConvertFromString(string.Empty));

        fields["Walkable"]!.SetValue(editor, false);
        var frame = Assert.Single(region.Frames);
        Assert.False(frame.Navigation!.Walkable);
        Assert.Null(frame.Navigation.Terrain);
        document.History.Undo();
        Assert.Empty(region.Frames);
        document.History.Redo();

        var entry = fields["Entry"]!;
        entry.SetValue(editor, entry.Converter.ConvertFromString("W, E"));
        Assert.Equal(NavigationDirections.W | NavigationDirections.E, frame.Navigation!.Entry);
        fields["Walkable"]!.SetValue(editor, null);
        Assert.Null(frame.Navigation.Walkable);
        entry.SetValue(editor, null);
        Assert.Null(frame.Navigation);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.MaxValue)]
    public void InvalidNavigationHasSourceSpecificDiagnostics(double cost)
    {
        var settings = new NavigationSettings { TraversalCost = cost };
        var sheet = new TilesheetDefinition
        {
            Regions =
            [
                new()
                {
                    Area = new Rectangle(0, 0, 16, 16),
                    TileSize = new Size(16, 16),
                    Navigation = settings,
                    Frames = [new() { Navigation = new NavigationSettings { Entry = (NavigationDirections)256 } }]
                }
            ]
        };

        var errors = TilesheetDefinitionValidator.Validate(sheet);
        Assert.Contains(errors, error => error.Contains("TraversalCost", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Contains("frame (0, 0): Navigation Entry", StringComparison.Ordinal));

        var scene = new SceneDefinition
        {
            Layers = [new() { Columns = 1, Rows = 1, Tiles = [new() { Navigation = settings }] }]
        };

        Assert.Contains(
            SceneDefinitionValidator.ValidateRuntime(scene),
            error => error.Contains("tile (0, 0): Navigation TraversalCost", StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => SceneDefinitionSerializer.Instance.ToScene(scene));
    }
}
