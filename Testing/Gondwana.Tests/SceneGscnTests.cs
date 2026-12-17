using System.Drawing;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Coordinates;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Physics.Collisions;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Scenes.Editing;
using Newtonsoft.Json.Linq;
using SkiaSharp;

namespace Gondwana.Tests;

/// <summary>
/// Verifies the GSCN scene-definition model and runtime parity.
/// </summary>
[Collection("Global engine state")]
public sealed class SceneGscnTests
{
    [Fact]
    public void NewLayerCellIdsSurviveEditsSaveAndRuntimeMaterialization()
    {
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.gscn");

        try
        {
            using var document = SceneDocument.Create(Path.GetDirectoryName(path)!);
            var layer = document.AddLayer();
            var ids = (from x in Enumerable.Range(0, layer.Columns)
                       from y in Enumerable.Range(0, layer.Rows)
                       select layer.GetDefaultTileId(x, y)).ToHashSet();
            Assert.Equal(layer.Columns * layer.Rows, ids.Count);
            Assert.DoesNotContain(Guid.Empty, ids);
            Assert.Empty(layer.Tiles);

            var id = layer.GetDefaultTileId(2, 3);
            document.EditTile(layer, 2, 3, "Name tile", tile => tile.Nickname = "gate");
            Assert.Equal(id, Assert.Single(layer.Tiles).Id);
            document.History.Undo();
            Assert.Empty(layer.Tiles);
            Assert.Equal(id, layer.GetDefaultTileId(2, 3));
            document.History.Redo();
            Assert.Equal(id, document.GetOrCreateTile(layer, 2, 3).Id);
            var painting = document.GetOrCreateTile(layer, 4, 1);
            Assert.Equal(layer.GetDefaultTileId(4, 1), painting.Id);
            document.EditTile(layer, 4, 1, "Move tile", tile => tile.Y = 2);
            Assert.Equal(layer.GetDefaultTileId(4, 2), painting.Id);

            document.Save(path);
            using var reopened = SceneDocument.Open(path);
            var saved = Assert.Single(reopened.Definition.Layers);
            Assert.Equal(2, saved.Tiles.Count);
            using var runtime = SceneDefinitionSerializer.Instance.ToScene(reopened.Definition);
            var runtimeLayer = Assert.Single(runtime.SceneLayers);
            Assert.True(ids.SetEquals(runtimeLayer.Select(tile => tile.Id)));
            Assert.Equal(id, runtimeLayer[2, 3]!.Id);
            Assert.Equal(saved.GetDefaultTileId(0, 1), runtimeLayer[0, 1]!.Id);

            var duplicate = Assert.Single(reopened.DuplicateDefinition().Layers);
            Assert.DoesNotContain(duplicate.GetDefaultTileId(0, 1), ids);
            Assert.All(duplicate.Tiles, tile => Assert.DoesNotContain(tile.Id, ids));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReadingLegacyEmptyAndMissingTileIdsAssignsPersistentIdentities()
    {
        var serializer = SceneDefinitionSerializer.Instance;
        var scene = serializer.FromJson("""
            {"ID":"legacy","Layers":[{"ID":"ground","Columns":3,"Rows":1,"Tiles":[
              {"X":0,"Y":0,"Id":"00000000-0000-0000-0000-000000000000"},{"X":1,"Y":0},
              {"X":2,"Y":0,"Id":"867d2b5d-31a7-4a4c-83aa-cc797236aab5"}]}]}
            """);
        var ids = scene.Layers[0].Tiles.Select(tile => tile.Id).ToArray();
        Assert.DoesNotContain(Guid.Empty, ids);
        Assert.Equal(3, ids.Distinct().Count());
        Assert.Equal(Guid.Parse("867d2b5d-31a7-4a4c-83aa-cc797236aab5"), ids[2]);
        Assert.Equal(ids, serializer.FromJson(serializer.ToJson(scene)).Layers[0].Tiles.Select(tile => tile.Id));
    }

    /// <summary>
    /// Verifies runtime scene round trips persistent graph through definition.
    /// </summary>
    [Fact]
    public void RuntimeScene_RoundTripsPersistentGraphThroughDefinition()
    {
        var sheetName = $"GSCN_{Guid.NewGuid():N}";

        using var sheet = TilesheetRegistry.Instance.LoadFromBitmap(
            sheetName,
            new SKBitmap(32, 16));

        sheet.DefaultRegion.TileSize = new Size(16, 16);

        using var original = new Scene();
        original.CollisionGroups.Define("Enemies");

        original.CollisionProfiles.Define(
            "EnemySensor",
            "Enemies",
            ["Actors"]);

        var layer = original.AddLayer(
            2,
            2,
            16,
            16,
            zOrder: 7,
            parallax: 0.5f,
            coordinateSystem: CoordinateSystemTypes.Orthogonal);

        layer.WrapHorizontally = true;
        layer.ShowGridLines = true;
        layer.ShowCollisionBoxes = true;
        layer.OriginPx = new Point(11, 13);
        layer.DefaultTileCollisionProfile = CollisionProfileNames.Sensor;

        var tile = layer[1, 0]!;
        tile.Nickname = "door";
        tile.Visible = false;
        tile.CurrentFrame = sheet.GetFrame(1, 0);
        tile.EnableFog = true;

        tile.AdjustCollisionArea = new CollisionAdjust(
            1,
            2,
            3,
            4);

        tile.CollisionType = TileCollisionType.Trigger;
        tile.SetCollisionProfile("EnemySensor");
        tile.EnableAnimator = true;

        var definition = SceneDefinitionSerializer.Instance.FromScene(original);
        var json = SceneDefinitionSerializer.Instance.ToJson(definition);
        var jsonDefinition = SceneDefinitionSerializer.Instance.FromJson(json);

        Assert.Equal(SceneDefinitionSourceKind.Generated, definition.Source.Kind);
        Assert.DoesNotContain("$id", json);
        Assert.DoesNotContain("$ref", json);
        Assert.DoesNotContain("parentSceneLayer", json);
        Assert.DoesNotContain("SceneLayerTileArray", json);
        Assert.DoesNotContain("\"CollisionsEnabled\"", json);

        using var restored = SceneDefinitionSerializer.Instance.ToScene(jsonDefinition);

        Assert.Equal(original.ID, restored.ID);
        var restoredLayer = Assert.Single(restored.SceneLayers);
        Assert.Equal(layer.ID, restoredLayer.ID);
        Assert.Same(restored, restoredLayer.Scene);
        Assert.Equal(2, restoredLayer.GridColumnCount);
        Assert.Equal(2, restoredLayer.GridRowCount);
        Assert.Equal(7, restoredLayer.ZOrder);
        Assert.Equal(0.5f, restoredLayer.Parallax);
        Assert.True(restoredLayer.WrapHorizontally);
        Assert.True(restoredLayer.ShowGridLines);
        Assert.True(restoredLayer.ShowCollisionBoxes);
        Assert.Equal(new Point(11, 13), restoredLayer.OriginPx);
        Assert.Equal(CollisionProfileNames.Sensor, restoredLayer.DefaultTileCollisionProfile);

        Assert.Equal(
            original.CollisionGroups.Get("Enemies"),
            restored.CollisionGroups.Get("Enemies"));

        var restoredProfile = restored.CollisionProfiles.Get("EnemySensor");
        Assert.Equal("Enemies", restoredProfile.CollisionGroup);
        Assert.Equal(["Actors"], restoredProfile.CollidesWith);

        var restoredTile = restoredLayer[1, 0]!;
        Assert.Equal(tile.Id, restoredTile.Id);
        Assert.Same(restoredLayer, restoredTile.SceneLayer);
        Assert.Equal("door", restoredTile.Nickname);
        Assert.False(restoredTile.Visible);
        Assert.Equal(sheetName, restoredTile.CurrentFrame.Tilesheet.Name);
        Assert.Equal(1, restoredTile.CurrentFrame.XTile);
        Assert.Equal(0, restoredTile.CurrentFrame.YTile);
        Assert.True(restoredTile.EnableFog);

        Assert.Equal(
            new CollisionAdjust(
                1,
                2,
                3,
                4),
            restoredTile.AdjustCollisionArea);

        Assert.Equal(TileCollisionType.Trigger, restoredTile.CollisionType);
        Assert.Equal("EnemySensor", restoredTile.CollisionProfileName);
        Assert.True(restoredTile.CollisionsEnabled);
        Assert.True(restoredTile.EnableAnimator);
    }

    /// <summary>
    /// Verifies runtime scene round trips gani assignment without embedding cycle graph.
    /// </summary>
    /// <param name="startAnimation">The start animation value for this test case.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RuntimeScene_RoundTripsGaniAssignmentWithoutEmbeddingCycleGraph(bool startAnimation)
    {
        var sheetName = $"GSCN_Animation_{Guid.NewGuid():N}";
        var animationKey = $"actor.walk.{Guid.NewGuid():N}";

        using var sheet = TilesheetRegistry.Instance.LoadFromBitmap(
            sheetName,
            new SKBitmap(32, 16));

        sheet.DefaultRegion.TileSize = new Size(16, 16);

        using var cycle = new Cycle(
            new FrameSequence(
            [
                sheet.GetFrame(0, 0),
                sheet.GetFrame(1, 0)
            ])
            {
                SequenceCycleType = CycleType.Repeating
            },
            0.1,
            animationKey);

        using var original = new Scene();

        var tile = original.AddLayer(
            1,
            1,
            16,
            16)[0, 0]!;

        tile.CurrentFrame = sheet.GetFrame(0, 0);
        tile.EnableAnimator = true;

        if (startAnimation)
            tile.TileAnimator.StartAnimation(animationKey);
        else
            tile.TileAnimator.SetCurrentCycle(animationKey);

        var definition = SceneDefinitionSerializer.Instance.FromScene(original);
        var tileDefinition = Assert.Single(Assert.Single(definition.Layers).Tiles);

        Assert.True(tileDefinition.EnableAnimator);
        Assert.Equal(animationKey, tileDefinition.AnimationKey);
        Assert.Equal(startAnimation, tileDefinition.StartAnimation);

        var json = SceneDefinitionSerializer.Instance.ToJson(definition);
        Assert.Contains($"\"AnimationKey\": \"{animationKey}\"", json);
        Assert.DoesNotContain("\"CurrentCycle\"", json);
        Assert.DoesNotContain("\"Sequence\"", json);

        using var restored = SceneDefinitionSerializer.Instance.ToScene(
            SceneDefinitionSerializer.Instance.FromJson(json));

        var restoredTile = Assert.Single(restored.SceneLayers)[0, 0]!;
        Assert.True(restoredTile.EnableAnimator);
        Assert.NotNull(restoredTile.TileAnimator.CurrentCycle);

        Assert.Equal(
            animationKey,
            restoredTile.TileAnimator.CurrentCycle.CycleKey);

        Assert.Equal(
            startAnimation,
            restoredTile.TileAnimator.IsCycling);
    }

    /// <summary>
    /// Verifies definition start animation requires animation key.
    /// </summary>
    [Fact]
    public void Definition_StartAnimationRequiresAnimationKey()
    {
        var definition = new SceneDefinition
        {
            Layers =
            [
                new SceneLayerDefinition
                {
                    Columns = 1,
                    Rows = 1,
                    Tiles =
                    [
                        new SceneLayerTileDefinition
                        {
                            X = 0,
                            Y = 0,
                            StartAnimation = true
                        }
                    ]
                }
            ]
        };

        var errors = SceneDefinitionValidator.Validate(definition);

        Assert.Contains(
            errors,
            error => error.Contains(
                "StartAnimation requires an AnimationKey",
                StringComparison.Ordinal));
    }

    /// <summary>
    /// Verifies definition animation key must resolve when scene is materialized.
    /// </summary>
    [Fact]
    public void Definition_AnimationKeyMustResolveWhenSceneIsMaterialized()
    {
        var key = $"missing.animation.{Guid.NewGuid():N}";

        var definition = new SceneDefinition
        {
            Layers =
            [
                new SceneLayerDefinition
                {
                    Columns = 1,
                    Rows = 1,
                    Tiles =
                    [
                        new SceneLayerTileDefinition
                        {
                            X = 0,
                            Y = 0,
                            AnimationKey = key
                        }
                    ]
                }
            ]
        };

        var exception = Assert.Throws<InvalidDataException>(() => SceneDefinitionSerializer.Instance.ToScene(definition));

        Assert.Contains(key, exception.Message, StringComparison.Ordinal);

        Assert.Contains(
            "no matching GANI/cycle is registered",
            exception.Message,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies definition by frame flags override omitted explicit collision defaults.
    /// </summary>
    [Fact]
    public void Definition_ByFrameFlagsOverrideOmittedExplicitCollisionDefaults()
    {
        var sheetName = $"GSCN_ByFrame_{Guid.NewGuid():N}";

        using var sheet = TilesheetRegistry.Instance.LoadFromBitmap(
            sheetName,
            new SKBitmap(16, 16));

        sheet.DefaultRegion.TileSize = new Size(16, 16);

        var frameAdjust = new CollisionAdjust(
            1,
            2,
            3,
            4);

        sheet.DefaultRegion.CollisionAdjust = frameAdjust;
        sheet.DefaultRegion.CollisionType = TileCollisionType.Trigger;

        var definition = new SceneDefinition
        {
            Layers =
            [
                new SceneLayerDefinition
                {
                    Columns = 1,
                    Rows = 1,
                    TileWidth = 16,
                    TileHeight = 16,
                    Tiles =
                    [
                        new SceneLayerTileDefinition
                        {
                            X = 0,
                            Y = 0,
                            Frame = new SceneFrameDefinition
                            {
                                Tilesheet = sheetName,
                                RegionName = TilesheetRegion.DefaultRegionName,
                                XTile = 0,
                                YTile = 0
                            },
                            AdjustCollisionAreaByFrame = true,
                            CollisionTypeByFrame = true
                        }
                    ]
                }
            ]
        };

        using var scene = SceneDefinitionSerializer.Instance.ToScene(definition);
        var tile = Assert.Single(scene.SceneLayers)[0, 0]!;

        Assert.Equal(frameAdjust, tile.AdjustCollisionArea);
        Assert.Equal(TileCollisionType.Trigger, tile.CollisionType);
        Assert.True(tile.CollisionsEnabled);
    }

    /// <summary>
    /// Verifies definition allows sparse tiles and materializes defaults for omitted cells.
    /// </summary>
    [Fact]
    public void Definition_AllowsSparseTilesAndMaterializesDefaultsForOmittedCells()
    {
        var definition = new SceneDefinition
        {
            Layers =
            [
                new SceneLayerDefinition
                {
                    Columns = 2,
                    Rows = 2,
                    Tiles =
                    [
                        new SceneLayerTileDefinition
                        {
                            X = 1,
                            Y = 1,
                            Nickname = "only explicit tile",
                            Visible = false
                        }
                    ]
                }
            ]
        };

        using var scene = SceneDefinitionSerializer.Instance.ToScene(definition);
        var layer = Assert.Single(scene.SceneLayers);

        Assert.Null(layer[0, 0]!.Nickname);
        Assert.True(layer[0, 0]!.Visible);
        Assert.Equal("only explicit tile", layer[1, 1]!.Nickname);
        Assert.False(layer[1, 1]!.Visible);
    }

    /// <summary>
    /// Verifies save and load stamp loose definition source without mutating original.
    /// </summary>
    [Fact]
    public void SaveAndLoad_StampLooseDefinitionSourceWithoutMutatingOriginal()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"GondwanaGscn_{Guid.NewGuid():N}");

        Directory.CreateDirectory(directory);

        try
        {
            var path = Path.Combine(directory, "scene.gscn");
            var definition = new SceneDefinition();

            SceneDefinitionSerializer.Instance.Save(path, definition);
            var loaded = SceneDefinitionSerializer.Instance.Load(path);

            Assert.Equal(SceneDefinitionSourceKind.None, definition.Source.Kind);
            Assert.Equal(SceneDefinitionSourceKind.LooseDefinitionFile, loaded.Source.Kind);
            Assert.Equal(Path.GetFullPath(path), loaded.Source.GscnFilePath);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Verifies validator reports duplicate and out of range tile entries.
    /// </summary>
    [Fact]
    public void Validator_ReportsDuplicateAndOutOfRangeTileEntries()
    {
        var definition = new SceneDefinition
        {
            Layers =
            [
                new SceneLayerDefinition
                {
                    Columns = 1,
                    Rows = 1,
                    Tiles =
                    [
                        new SceneLayerTileDefinition { X = 0, Y = 0 },
                        new SceneLayerTileDefinition { X = 0, Y = 0 },
                        new SceneLayerTileDefinition { X = 2, Y = 0 }
                    ]
                }
            ]
        };

        var errors = SceneDefinitionValidator.Validate(definition);

        Assert.Contains(errors, error => error.Contains("duplicate tile entry", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(errors, error => error.Contains("outside the layer grid", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Verifies definition authoring sources round trip without changing runtime references.
    /// </summary>
    [Fact]
    public void Definition_AuthoringSourcesRoundTripWithoutChangingRuntimeReferences()
    {
        var definition = new SceneDefinition
        {
            TilesheetSources =
            [
                SceneTilesheetSourceDefinition.Loose(
                    "terrain",
                    "../tiles/terrain.gts")
            ],
            AnimationSources =
            [
                SceneAnimationSourceDefinition.Loose(
                    "water",
                    "../animations/water.gani")
            ],
            Layers =
            [
                new SceneLayerDefinition
                {
                    Columns = 1,
                    Rows = 1,
                    Tiles =
                    [
                        new SceneLayerTileDefinition
                        {
                            X = 0,
                            Y = 0,
                            Frame = new SceneFrameDefinition
                            {
                                Tilesheet = "terrain",
                                RegionName = "default",
                                XTile = 0,
                                YTile = 0
                            },
                            AnimationKey = "water"
                        }
                    ]
                }
            ]
        };

        var json = SceneDefinitionSerializer.Instance.ToJson(definition);
        var restored = SceneDefinitionSerializer.Instance.FromJson(json);

        var tilesheet = Assert.Single(restored.TilesheetSources);
        Assert.Equal("terrain", tilesheet.Tilesheet);
        Assert.Equal("../tiles/terrain.gts", tilesheet.GtsPath);

        var animation = Assert.Single(restored.AnimationSources);
        Assert.Equal("water", animation.AnimationKey);
        Assert.Equal("../animations/water.gani", animation.GaniPath);

        var tile = Assert.Single(Assert.Single(restored.Layers).Tiles);
        Assert.Equal("terrain", tile.Frame!.Tilesheet);
        Assert.Equal("water", tile.AnimationKey);
    }

    /// <summary>
    /// Verifies animation source identities are unique regardless of key casing.
    /// </summary>
    [Fact]
    public void Validator_RejectsAnimationSourcesThatDifferOnlyByCase()
    {
        var definition = new SceneDefinition
        {
            AnimationSources =
            [
                SceneAnimationSourceDefinition.Loose("idle", "idle.gani"),
                SceneAnimationSourceDefinition.Loose("IDLE", "another.gani")
            ]
        };

        Assert.Contains(
            SceneDefinitionValidator.Validate(definition),
            error => error.Contains("duplicate source for animation", StringComparison.Ordinal));
    }

    /// <summary>
    /// Verifies authoring sources do not perform filesystem io during runtime materialization.
    /// </summary>
    [Fact]
    public void AuthoringSources_DoNotPerformFilesystemIoDuringRuntimeMaterialization()
    {
        var definition = new SceneDefinition
        {
            TilesheetSources =
            [
                SceneTilesheetSourceDefinition.Loose(
                    "not-used",
                    "definitely-does-not-exist.gts")
            ],
            AnimationSources =
            [
                SceneAnimationSourceDefinition.Loose(
                    "not-used",
                    "definitely-does-not-exist.gani")
            ]
        };

        using var scene = SceneDefinitionSerializer.Instance.ToScene(definition);

        Assert.NotNull(scene);
    }

    /// <summary>
    /// Verifies validator reports invalid and duplicate authoring sources.
    /// </summary>
    [Fact]
    public void Validator_ReportsInvalidAndDuplicateAuthoringSources()
    {
        var definition = new SceneDefinition
        {
            TilesheetSources =
            [
                SceneTilesheetSourceDefinition.Loose("terrain", "terrain.gts"),
                SceneTilesheetSourceDefinition.Loose("terrain", "other.gts")
            ],
            AnimationSources =
            [
                new SceneAnimationSourceDefinition
                {
                    AnimationKey = "walk",
                    Kind = SceneAnimationSourceKind.LooseDefinitionFile
                }
            ]
        };

        var errors = SceneDefinitionValidator.Validate(definition);

        Assert.Contains(
            errors,
            error => error.Contains(
                "duplicate source for tilesheet 'terrain'",
                StringComparison.OrdinalIgnoreCase));

        Assert.Contains(
            errors,
            error => error.Contains(
                "loose GANI source path is empty",
                StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Verifies json model uses named lists rather than runtime reference graph.
    /// </summary>
    [Fact]
    public void JsonModel_UsesNamedListsRatherThanRuntimeReferenceGraph()
    {
        using var scene = new Scene();
        scene.AddLayer(1, 1);

        var json = SceneDefinitionSerializer.Instance.ToJson(scene);
        var root = JObject.Parse(json);

        Assert.NotNull(root["Layers"]);
        Assert.NotNull(root["CollisionGroups"]);
        Assert.NotNull(root["CollisionProfiles"]);
        Assert.Null(root["_sceneLayers"]);
    }
}
