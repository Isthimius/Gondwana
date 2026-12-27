using System.Text;
using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;

namespace Gondwana.Tooling.Studio.SceneViewer.WinForms.Tests;

/// <summary>
/// Contains regression tests for viewer.
/// </summary>
public sealed partial class ViewerTests
{
    /// <summary>Viewer snapshots find GSPR neighbors in the source directory, not the temporary snapshot directory.</summary>
    [Fact]
    public void SnapshotDiscoversSpritesFromOriginalContentRoot()
    {
        WriteContent();
        WriteTemplates("actors.gspr", false, Template("Hero"));
        Place("Hero");
        var snapshotDirectory = Path.Combine(_directory, "snapshots");
        Directory.CreateDirectory(snapshotDirectory);
        var snapshot = Path.Combine(snapshotDirectory, "preview.gscn");
        SceneDefinitionSerializer.Instance.SaveAll(snapshot, SceneDefinitionSerializer.Instance.LoadAll(ScenePath));
        using var scene = new ViewerSceneLoader().Load(snapshot, contentRoot: _directory);
        Assert.Equal("viewer-test", scene.ID);
        Assert.Single(SpriteManager.Instance.AllSprites);
    }

    private void Pack(
        string file,
        AssetTypes type,
        string entry,
        string json)
    {
        using var archive = AssetsFile.LoadOrCreate(Path.Combine(_directory, file));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        archive.Add(type, entry, stream);
        archive.Save();
    }

    private void PackSheet(bool removeLoose = true, string archive = "sheets.gaf")
    {
        var path = Path.Combine(_directory, "sheet.gts");

        Pack(
            archive,
            AssetTypes.TilesheetDefinition,
            "arbitrary-sheet-entry",
            File.ReadAllText(path));

        if (removeLoose)
            File.Delete(path);
    }

    /// <summary>
    /// Verifies gani dependencies use scene catalog.
    /// </summary>
    /// <param name="packedAnimation">The packed animation value for this test case.</param>
    /// <param name="packedSheet">The packed sheet value for this test case.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void GaniDependenciesUseSceneCatalog(bool packedAnimation, bool packedSheet)
    {
        WriteContent();
        var sceneDefinition = SceneDefinitionSerializer.Instance.Load(ScenePath);
        sceneDefinition.TilesheetSources.Clear();
        sceneDefinition.AnimationSources[0].GaniPath = "missing.gani";
        SceneDefinitionSerializer.Instance.Save(ScenePath, sceneDefinition);
        var animationPath = Path.Combine(_directory, "animation.gani");
        var animation = AnimationDefinitionSerializer.Instance.Load(animationPath);
        animation.TilesheetSources = [AnimationTilesheetSourceDefinition.Loose("sheet", "missing.gts")];
        AnimationDefinitionSerializer.Instance.Save(animationPath, animation);

        if (packedAnimation)
        {
            Pack(
                "animations.gaf",
                AssetTypes.AnimationDefinition,
                "unrelated-entry",
                File.ReadAllText(animationPath));

            File.Delete(animationPath);
        }

        if (packedSheet)
            PackSheet();

        using var scene = new ViewerSceneLoader().Load(ScenePath);
        Assert.True(scene[0]![0, 0]!.TileAnimator.IsCycling);
        Assert.Equal(32, TilesheetRegistry.Instance.GetOrNull("sheet")!.SkBitmap.Width);
    }

    /// <summary>
    /// Verifies scene sheet uses logical identity instead of filename.
    /// </summary>
    /// <param name="packed">The packed value for this test case.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SceneSheetUsesLogicalIdentityInsteadOfFilename(bool packed)
    {
        WriteContent();
        var definition = SceneDefinitionSerializer.Instance.Load(ScenePath);
        definition.TilesheetSources[0].GtsPath = "missing.gts";
        SceneDefinitionSerializer.Instance.Save(ScenePath, definition);

        if (packed)
            PackSheet();
        else
            File.Move(Path.Combine(_directory, "sheet.gts"), Path.Combine(_directory, "unrelated.gts"));

        using var scene = new ViewerSceneLoader().Load(ScenePath);
        Assert.NotNull(TilesheetRegistry.Instance.GetOrNull("sheet"));
    }

    /// <summary>
    /// Verifies loose definitions override packed and unify dependency paths.
    /// </summary>
    [Fact]
    public void LooseDefinitionsOverridePackedAndUnifyDependencyPaths()
    {
        WriteContent();
        var sheet = TilesheetDefinitionSerializer.Instance.Load(Path.Combine(_directory, "sheet.gts"));
        sheet.Image.FilePath = "missing-packed-image.png";

        Pack(
            "a.gaf",
            AssetTypes.TilesheetDefinition,
            "sheet",
            TilesheetDefinitionSerializer.Instance.ToJson(sheet));

        Pack(
            "b.gaf",
            AssetTypes.TilesheetDefinition,
            "sheet",
            TilesheetDefinitionSerializer.Instance.ToJson(sheet));

        var animation = AnimationDefinitionSerializer.Instance.Load(Path.Combine(_directory, "animation.gani"));
        animation.Frames[0].XTile = 99;

        Pack(
            "a.gaf",
            AssetTypes.AnimationDefinition,
            "walk",
            AnimationDefinitionSerializer.Instance.ToJson(animation));

        Pack(
            "b.gaf",
            AssetTypes.AnimationDefinition,
            "walk",
            AnimationDefinitionSerializer.Instance.ToJson(animation));

        var definition = SceneDefinitionSerializer.Instance.Load(ScenePath);
        definition.TilesheetSources = [SceneTilesheetSourceDefinition.Packed("sheet", "a.gaf", "sheet")];
        definition.AnimationSources = [SceneAnimationSourceDefinition.Packed("walk", "a.gaf", "walk")];
        SceneDefinitionSerializer.Instance.Save(ScenePath, definition);
        WriteTemplates("actor.gspr", false, Template("Player"));
        Place("Player");
        using var scene = new ViewerSceneLoader().Load(ScenePath);
        Assert.Single(SpriteManager.Instance.AllSprites);
        Assert.True(scene[0]![0, 0]!.TileAnimator.IsCycling);
    }

    /// <summary>
    /// Verifies duplicate definition identities report every source.
    /// </summary>
    /// <param name="animation">The animation value for this test case.</param>
    /// <param name="packed">The packed value for this test case.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void DuplicateDefinitionIdentitiesReportEverySource(bool animation, bool packed)
    {
        WriteContent();
        var extension = animation ? ".gani" : ".gts";
        var path = Path.Combine(_directory, animation ? "animation.gani" : "sheet.gts");

        if (packed)
        {
            var type = animation ? AssetTypes.AnimationDefinition : AssetTypes.TilesheetDefinition;

            Pack(
                "z.gaf",
                type,
                "z-entry",
                File.ReadAllText(path));

            Pack(
                "a.gaf",
                type,
                "a-entry",
                File.ReadAllText(path));

            File.Delete(path);
        }
        else
            File.Copy(path, Path.Combine(_directory, "duplicate" + extension));

        var error = Assert.Throws<InvalidDataException>(() => new ViewerSceneLoader().Load(ScenePath));
        Assert.Contains($"Multiple {(packed ? "packed" : "loose")} {(animation ? "GANI" : "GTS")}", error.Message);
        Assert.Contains(packed ? "a.gaf :: a-entry" : "duplicate" + extension, error.Message);
        Assert.Contains(packed ? "z.gaf :: z-entry" : Path.GetFileName(path), error.Message);
    }

    /// <summary>
    /// Verifies explicit fallback remains relative to containing gani.
    /// </summary>
    [Fact]
    public void ExplicitFallbackRemainsRelativeToContainingGani()
    {
        WriteContent();
        var external = Path.Combine(_directory, "external");
        Directory.CreateDirectory(external);

        foreach (var file in new[] { "sheet.gts", "animation.gani", "image.png" })
            File.Move(Path.Combine(_directory, file), Path.Combine(external, file));

        var definition = SceneDefinitionSerializer.Instance.Load(ScenePath);
        definition.TilesheetSources.Clear();
        definition.AnimationSources[0].GaniPath = "external/animation.gani";
        SceneDefinitionSerializer.Instance.Save(ScenePath, definition);
        using var scene = new ViewerSceneLoader().Load(ScenePath);
        Assert.True(scene[0]![0, 0]!.TileAnimator.IsCycling);
    }

    private static SpriteDefinition Template(string key) => new()
    {
        Key = key,
        Frame = new() { Tilesheet = "sheet" },
        TilesheetSources = [SpriteTilesheetSourceDefinition.Loose("sheet", "missing.gts")]
    };

    private SpritePlacementDefinition Place(string key, string? nickname = null)
    {
        var scene = SceneDefinitionSerializer.Instance.Load(ScenePath);
        var placement = new SpritePlacementDefinition
        {
            Id = Guid.NewGuid(),
            Nickname = nickname,
            TemplateKey = key,
            Position = new(7, 11)
        };
        scene.Layers[0].Sprites.Add(placement);
        SceneDefinitionSerializer.Instance.Save(ScenePath, scene);
        return placement;
    }

    private void WriteTemplates(string file, bool packed, params SpriteDefinition[] templates)
    {
        if (packed)
            Pack(file, AssetTypes.SpriteDefinition, "sprites",
                SpriteDefinitionSerializer.Instance.ToDocumentJson(new() { Definitions = templates.ToList() }));
        else
            SpriteDefinitionSerializer.Instance.SaveAll(Path.Combine(_directory, file), templates);
    }

    /// <summary>
    /// Verifies sprites resolve frames and only materialize viewed scene.
    /// </summary>
    /// <param name="packedSprites">The packed sprites value for this test case.</param>
    /// <param name="packedSheet">The packed sheet value for this test case.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void SpritesResolveFramesAndOnlyMaterializeViewedScene(bool packedSprites, bool packedSheet)
    {
        WriteContent();
        var definition = SceneDefinitionSerializer.Instance.Load(ScenePath);
        definition.TilesheetSources.Clear();
        definition.AnimationSources.Clear();

        foreach (var layer in definition.Layers)
            layer.Tiles.Clear();

        SceneDefinitionSerializer.Instance.Save(ScenePath, definition);

        if (packedSheet)
            PackSheet();

        var current = Place("Player");
        var other = Template("Other");
        other.Frame!.Tilesheet = "unavailable-other-scene-sheet";

        WriteTemplates(
            packedSprites ? "sprites.gaf" : "sprites.gspr",
            packedSprites,
            Template("Player"),
            other);

        using var scene = new ViewerSceneLoader().Load(ScenePath);
        var sprite = Assert.Single(SpriteManager.Instance.AllSprites);
        Assert.Equal(current.Id, sprite.Id);
        Assert.Equal(current.Position, sprite.SceneLayerCoordinates);
        Assert.Same(scene[0], sprite.SceneLayer);
        Assert.Equal("sheet", sprite.CurrentFrame.Tilesheet.Name);
    }

    /// <summary>
    /// Verifies loose templates take precedence when no physical source was selected.
    /// </summary>
    [Fact]
    public void LooseTemplateTakesPrecedenceInCatalog()
    {
        WriteContent();
        var loose = Template("Actor");
        loose.NudgeX = 3;
        WriteTemplates("z.gspr", false, loose);
        WriteTemplates("a.gaf", true, Template("ACTOR"));
        WriteTemplates("b.gaf", true, Template("actor"));
        Place("actor");
        using var scene = new ViewerSceneLoader().Load(ScenePath);
        Assert.Equal(3, Assert.Single(SpriteManager.Instance.AllSprites).NudgeX);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AmbiguousTemplateSourcesIdentifyEveryCandidate(bool packed)
    {
        WriteContent();
        var extension = packed ? ".gaf" : ".gspr";
        WriteTemplates("z" + extension, packed, Template("Player"));
        WriteTemplates("a" + extension, packed, Template("PLAYER"));
        Place("player");
        var error = Assert.Throws<InvalidDataException>(() => new ViewerSceneLoader().Load(ScenePath));
        Assert.Contains($"Multiple {(packed ? "packed" : "loose")} GSPR", error.Message);
        Assert.Contains("a" + extension, error.Message);
        Assert.Contains("z" + extension, error.Message);
        Assert.Empty(SpriteManager.Instance.AllSprites);
    }

    [Fact]
    public void RepeatedAndAnonymousPlacementsLeaveTemplateFilesIntact()
    {
        WriteContent();
        WriteTemplates("a.gspr", false, Template("First"));
        WriteTemplates("b.gaf", true, Template("Second"));
        Place("First", "entrance");
        Place("First");
        Place("Second");
        var original = File.ReadAllText(Path.Combine(_directory, "a.gspr"));
        using var scene = new ViewerSceneLoader().Load(ScenePath);
        Assert.Equal(3, SpriteManager.Instance.AllSprites.Count);
        Assert.Equal(original, File.ReadAllText(Path.Combine(_directory, "a.gspr")));
    }

    [Fact]
    public void InvalidPlacementRemovesPreviouslyMaterializedSpritesAndTemplates()
    {
        WriteContent();
        WriteTemplates("sprites.gspr", false, Template("Valid"));
        Place("Valid");
        Place("Valid");
        var definition = SceneDefinitionSerializer.Instance.Load(ScenePath);
        definition.Layers[0].Sprites[1].Overrides = new() { CollisionProfileName = "missing-profile" };
        SceneDefinitionSerializer.Instance.Save(ScenePath, definition);
        var error = Assert.Throws<InvalidDataException>(() => new ViewerSceneLoader().Load(ScenePath));
        Assert.Contains("missing-profile", error.Message);
        Assert.Empty(SpriteManager.Instance.AllSprites);
        Assert.Null(SpriteManager.Instance.GetTemplate("Valid"));
    }

    /// <summary>
    /// Verifies catalog selection and diagnostics ignore creation order.
    /// </summary>
    /// <param name="reversed">The reversed value for this test case.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CatalogSelectionAndDiagnosticsIgnoreCreationOrder(bool reversed)
    {
        WriteContent();
        var json = File.ReadAllText(Path.Combine(_directory, "sheet.gts"));

        foreach (var name in reversed ? new[] { "z", "a" } : new[] { "a", "z" })
            Pack(
                name + ".gaf",
                AssetTypes.TilesheetDefinition,
                name + "-entry",
                json);

        var loosePath = Path.Combine(_directory, "sheet.gts");
        var filesBefore = Directory.GetFiles(_directory).Order(StringComparer.Ordinal).ToArray();
        var catalog = new ViewerContentCatalog(_directory, path => AssetsFile.LoadOrCreate(path));
        Assert.Equal(loosePath, catalog.Tilesheet("sheet")!.Path);
        Assert.Equal(filesBefore, Directory.GetFiles(_directory).Order(StringComparer.Ordinal).ToArray());
        AssetManager.Instance.Clear();
        File.Delete(loosePath);
        catalog = new ViewerContentCatalog(_directory, path => AssetsFile.LoadOrCreate(path));
        var error = Assert.Throws<InvalidDataException>(() => catalog.Tilesheet("sheet"));

        Assert.Equal(
            $"Multiple packed GTS definitions claim 'sheet':\n{Path.Combine(_directory, "a.gaf")} :: a-entry\n{Path.Combine(_directory, "z.gaf")} :: z-entry",
            error.Message);
    }

    /// <summary>
    /// Verifies child directory definitions are not discovered.
    /// </summary>
    [Fact]
    public void ChildDirectoryDefinitionsAreNotDiscovered()
    {
        WriteContent();
        var child = Path.Combine(_directory, "child");
        Directory.CreateDirectory(child);
        File.Copy(Path.Combine(_directory, "sheet.gts"), Path.Combine(child, "duplicate.gts"));
        File.WriteAllText(Path.Combine(child, "broken.gspr"), "invalid json");
        using var scene = new ViewerSceneLoader().Load(ScenePath);
        Assert.NotNull(TilesheetRegistry.Instance.GetOrNull("sheet"));
    }

    /// <summary>
    /// Verifies scene explicit sheet fallback works outside content root.
    /// </summary>
    /// <param name="packed">The packed value for this test case.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SceneExplicitSheetFallbackWorksOutsideContentRoot(bool packed)
    {
        WriteContent();
        var child = Path.Combine(_directory, "external");
        Directory.CreateDirectory(child);

        if (packed)
        {
            PackSheet();
            File.Move(Path.Combine(_directory, "sheets.gaf"), Path.Combine(child, "sheets.gaf"));
        }
        else
            File.Move(Path.Combine(_directory, "sheet.gts"), Path.Combine(child, "sheet.gts"));

        File.Move(Path.Combine(_directory, "image.png"), Path.Combine(child, "image.png"));
        var definition = SceneDefinitionSerializer.Instance.Load(ScenePath);

        definition.TilesheetSources =
        [
            packed
                ? SceneTilesheetSourceDefinition.Packed("sheet", "external/sheets.gaf", "arbitrary-sheet-entry")
                : SceneTilesheetSourceDefinition.Loose("sheet", "external/sheet.gts")
        ];

        definition.AnimationSources.Clear();

        foreach (var layer in definition.Layers)
            layer.Tiles.Clear();

        SceneDefinitionSerializer.Instance.Save(ScenePath, definition);
        using var scene = new ViewerSceneLoader().Load(ScenePath);
        Assert.NotNull(TilesheetRegistry.Instance.GetOrNull("sheet"));
    }

    /// <summary>
    /// Verifies sprite explicit fallback is relative and other scene sources are not opened.
    /// </summary>
    [Fact]
    public void SpriteExplicitFallbackIsRelativeAndOtherSceneSourcesAreNotOpened()
    {
        WriteContent();
        var child = Path.Combine(_directory, "external");
        Directory.CreateDirectory(child);
        File.Move(Path.Combine(_directory, "sheet.gts"), Path.Combine(child, "sheet.gts"));
        File.Move(Path.Combine(_directory, "image.png"), Path.Combine(child, "image.png"));
        var definition = SceneDefinitionSerializer.Instance.Load(ScenePath);
        definition.TilesheetSources.Clear();
        definition.AnimationSources.Clear();

        foreach (var layer in definition.Layers)
            layer.Tiles.Clear();

        SceneDefinitionSerializer.Instance.Save(ScenePath, definition);

        var template = Template("Player");
        template.TilesheetSources = [SpriteTilesheetSourceDefinition.Loose("sheet", "external/sheet.gts")];
        WriteTemplates("sprites.gspr", false, template, Template("Unused"));
        Place("Player", "Player");
        using var scene = new ViewerSceneLoader().Load(ScenePath);
        Assert.Equal("Player", Assert.Single(SpriteManager.Instance.AllSprites).Nickname);
    }

    /// <summary>
    /// Verifies missing fallback archive is not created.
    /// </summary>
    [Fact]
    public void MissingFallbackArchiveIsNotCreated()
    {
        WriteContent();
        File.Delete(Path.Combine(_directory, "sheet.gts"));
        var definition = SceneDefinitionSerializer.Instance.Load(ScenePath);
        definition.TilesheetSources = [SceneTilesheetSourceDefinition.Packed("sheet", "missing.gaf", "sheet")];
        SceneDefinitionSerializer.Instance.Save(ScenePath, definition);
        var error = Assert.Throws<InvalidDataException>(() => new ViewerSceneLoader().Load(ScenePath));
        Assert.Contains("missing.gaf", error.Message);
        Assert.False(File.Exists(Path.Combine(_directory, "missing.gaf")));
    }

    /// <summary>
    /// Verifies unreadable adjacent archive identifies its path.
    /// </summary>
    [Fact]
    public void UnreadableAdjacentArchiveIdentifiesItsPath()
    {
        WriteContent();
        var path = Path.Combine(_directory, "broken.gaf");
        File.WriteAllText(path, "not an archive");
        var error = Assert.Throws<InvalidDataException>(() => new ViewerSceneLoader().Load(ScenePath));
        Assert.Contains(path, error.Message);
    }

    /// <summary>An exact packed address selects the intended sheet even after Studio rebases a snapshot.</summary>
    [Theory]
    [InlineData("scene")]
    [InlineData("animation")]
    [InlineData("sprite")]
    public void PackedTilesheetAddressResolvesDuplicateClaims(string owner)
    {
        WriteContent();
        const string archive = "world.gaf";
        const string entry = "arbitrary-sheet-entry";
        var sheets = TilesheetDefinitionSerializer.Instance;
        var other = sheets.Load(Path.Combine(_directory, "sheet.gts"));
        other.Image.FilePath = "wrong-source.png";
        Pack("another.gaf", AssetTypes.TilesheetDefinition, entry, sheets.ToJson(other));
        Pack(archive, AssetTypes.TilesheetDefinition, "another-entry", sheets.ToJson(other));
        PackSheet(archive: archive);

        var animations = AnimationDefinitionSerializer.Instance;
        var path = Path.Combine(_directory, "animation.gani");
        var animation = animations.Load(path);
        animation.TilesheetSources.Clear();

        if (owner == "animation")
            animation.TilesheetSources.Add(AnimationTilesheetSourceDefinition.Packed("sheet", archive, entry));

        animations.Save(path, animation);
        var scenes = SceneDefinitionSerializer.Instance;
        var definition = scenes.Load(ScenePath);
        definition.TilesheetSources.Clear();

        if (owner == "scene")
            definition.TilesheetSources.Add(SceneTilesheetSourceDefinition.Packed("sheet", archive, entry));
        else if (owner == "sprite")
        {
            var template = Template("actor");
            template.TilesheetSources = [SpriteTilesheetSourceDefinition.Packed("sheet", archive, entry)];
            WriteTemplates("actor.gspr", false, template);
            definition.Layers[0].Sprites.Add(new() { TemplateKey = "actor" });
        }

        var snapshot = Path.Combine(Directory.CreateDirectory(Path.Combine(_directory, "snapshots")).FullName, "view.gscn");
        scenes.SaveAll(snapshot, [definition]);
        using var scene = new ViewerSceneLoader().Load(snapshot, definition.ID, _directory);
        Assert.Equal(32, TilesheetRegistry.Instance.GetOrNull("sheet")!.SkBitmap.Width);
        Assert.True(scene[0]![0, 0]!.TileAnimator.IsCycling);
    }

    /// <summary>A unique catalog match does not require resolving an unusable authoring hint.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UniqueTilesheetIgnoresMalformedPackedHint(bool packed)
    {
        WriteContent();

        if (packed)
            PackSheet();

        var scenes = SceneDefinitionSerializer.Instance;
        var definition = scenes.Load(ScenePath);
        definition.TilesheetSources = [SceneTilesheetSourceDefinition.Packed("sheet", "stale\0path.gaf", "sheet.gts")];

        // Save rebases paths. Serialize directly to retain the invalid archive path on disk.
        File.WriteAllText(ScenePath, scenes.ToJson(definition));
        using var scene = new ViewerSceneLoader().Load(ScenePath);
        Assert.True(scene[0]![0, 0]!.TileAnimator.IsCycling);
        Assert.Equal(32, TilesheetRegistry.Instance.GetOrNull("sheet")!.SkBitmap.Width);
    }

    private void PackCompetingSheets()
    {
        var sheets = TilesheetDefinitionSerializer.Instance;
        var other = sheets.Load(Path.Combine(_directory, "sheet.gts"));
        other.Image.FilePath = "wrong-source.png";
        Pack("another.gaf", AssetTypes.TilesheetDefinition, "arbitrary-sheet-entry", sheets.ToJson(other));
        PackSheet();
    }

    /// <summary>Either the scene or the animation can disambiguate the other document's stale loose reference.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SceneAndAnimationShareTheExactPackedTilesheet(bool sceneHasAddress)
    {
        WriteContent();
        PackCompetingSheets();

        if (sceneHasAddress)
        {
            var scene = SceneDefinitionSerializer.Instance.Load(ScenePath);
            scene.TilesheetSources = [SceneTilesheetSourceDefinition.Packed("sheet", "sheets.gaf", "arbitrary-sheet-entry")];
            SceneDefinitionSerializer.Instance.Save(ScenePath, scene);
        }
        else
        {
            var path = Path.Combine(_directory, "animation.gani");
            var animation = AnimationDefinitionSerializer.Instance.Load(path);
            animation.TilesheetSources = [AnimationTilesheetSourceDefinition.Packed("sheet", "sheets.gaf", "arbitrary-sheet-entry")];
            AnimationDefinitionSerializer.Instance.Save(path, animation);
        }

        using var loaded = new ViewerSceneLoader().Load(ScenePath);
        Assert.True(loaded[0]![0, 0]!.TileAnimator.IsCycling);
        Assert.Equal(32, TilesheetRegistry.Instance.GetOrNull("sheet")!.SkBitmap.Width);
    }

    /// <summary>A frame without a source can use another placed template's exact address in either order.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TemplateFramesShareTheExactPackedTilesheetRegardlessOfPlacementOrder(bool addressedFirst)
    {
        WriteContent();
        PackCompetingSheets();
        File.Delete(Path.Combine(_directory, "animation.gani"));
        var definition = SceneDefinitionSerializer.Instance.Load(ScenePath);
        definition.TilesheetSources.Clear();
        definition.AnimationSources.Clear();

        foreach (var layer in definition.Layers)
            layer.Tiles.Clear();

        SceneDefinitionSerializer.Instance.Save(ScenePath, definition);
        var addressed = Template("Addressed");
        addressed.TilesheetSources = [SpriteTilesheetSourceDefinition.Packed("sheet", "sheets.gaf", "arbitrary-sheet-entry")];
        var implicitFrame = Template("Implicit");
        implicitFrame.TilesheetSources.Clear();
        WriteTemplates("actors.gspr", false, addressed, implicitFrame);
        Place(addressedFirst ? "Addressed" : "Implicit");
        Place(addressedFirst ? "Implicit" : "Addressed");

        using var scene = new ViewerSceneLoader().Load(ScenePath);
        var sheet = TilesheetRegistry.Instance.GetOrNull("sheet");
        Assert.NotNull(sheet);
        Assert.Equal(2, SpriteManager.Instance.AllSprites.Count);
        Assert.All(SpriteManager.Instance.AllSprites, sprite => Assert.Same(sheet, sprite.CurrentFrame.Tilesheet));
    }

    /// <summary>An unmatched address cannot silently select another packed entry with the same logical name.</summary>
    [Fact]
    public void MissingPackedTilesheetEntryKeepsBothCandidatesInDiagnostics()
    {
        WriteContent();
        PackSheet(false, "a.gaf");
        PackSheet(true, "z.gaf");
        var scene = SceneDefinitionSerializer.Instance.Load(ScenePath);
        scene.TilesheetSources = [SceneTilesheetSourceDefinition.Packed("sheet", "a.gaf", "missing.gts")];
        SceneDefinitionSerializer.Instance.Save(ScenePath, scene);
        var error = Assert.Throws<InvalidDataException>(() => new ViewerSceneLoader().Load(ScenePath));
        Assert.Contains("Multiple packed GTS", error.Message);
        Assert.Contains("a.gaf :: arbitrary-sheet-entry", error.Message);
        Assert.Contains("z.gaf :: arbitrary-sheet-entry", error.Message);
    }

    /// <summary>Two different addresses for one runtime sheet are still a conflict.</summary>
    [Fact]
    public void ConflictingPackedTilesheetDeclarationsIdentifyBothSources()
    {
        WriteContent();
        PackSheet(false, "a.gaf");
        PackSheet(true, "z.gaf");
        var scene = SceneDefinitionSerializer.Instance.Load(ScenePath);
        scene.TilesheetSources = [SceneTilesheetSourceDefinition.Packed("sheet", "a.gaf", "arbitrary-sheet-entry")];
        SceneDefinitionSerializer.Instance.Save(ScenePath, scene);
        var path = Path.Combine(_directory, "animation.gani");
        var animation = AnimationDefinitionSerializer.Instance.Load(path);
        animation.TilesheetSources = [AnimationTilesheetSourceDefinition.Packed("sheet", "z.gaf", "arbitrary-sheet-entry")];
        AnimationDefinitionSerializer.Instance.Save(path, animation);
        var error = Assert.Throws<InvalidDataException>(() => new ViewerSceneLoader().Load(ScenePath));
        Assert.Contains("Conflicting sources for tilesheet 'sheet'", error.Message);
        Assert.Contains("a.gaf :: arbitrary-sheet-entry", error.Message);
        Assert.Contains("z.gaf :: arbitrary-sheet-entry", error.Message);
    }

    /// <summary>
    /// Verifies gani tilesheet ambiguity uses shared diagnostics.
    /// </summary>
    [Fact]
    public void GaniTilesheetAmbiguityUsesSharedDiagnostics()
    {
        WriteContent();
        var definition = SceneDefinitionSerializer.Instance.Load(ScenePath);
        definition.TilesheetSources.Clear();
        SceneDefinitionSerializer.Instance.Save(ScenePath, definition);
        PackSheet(false, "a.gaf");
        PackSheet(true, "z.gaf");
        var error = Assert.Throws<InvalidDataException>(() => new ViewerSceneLoader().Load(ScenePath));
        Assert.Contains("Animation source 'walk'", error.Message);
        Assert.Contains("Multiple packed GTS", error.Message);
        Assert.Contains("a.gaf :: arbitrary-sheet-entry", error.Message);
        Assert.Contains("z.gaf :: arbitrary-sheet-entry", error.Message);
    }

    /// <summary>
    /// Verifies packed animation fallback still uses local loose tilesheet.
    /// </summary>
    [Fact]
    public void PackedAnimationFallbackStillUsesLocalLooseTilesheet()
    {
        WriteContent();
        Directory.CreateDirectory(Path.Combine(_directory, "external"));
        var animationPath = Path.Combine(_directory, "animation.gani");
        var animation = AnimationDefinitionSerializer.Instance.Load(animationPath);
        animation.TilesheetSources = [AnimationTilesheetSourceDefinition.Loose("sheet", "missing.gts")];

        Pack(
            "external/animations.gaf",
            AssetTypes.AnimationDefinition,
            "walk",
            AnimationDefinitionSerializer.Instance.ToJson(animation));

        File.Delete(animationPath);
        var sheet = TilesheetDefinitionSerializer.Instance.Load(Path.Combine(_directory, "sheet.gts"));
        sheet.Image.FilePath = "missing-packed-image.png";

        Pack(
            "sheets.gaf",
            AssetTypes.TilesheetDefinition,
            "sheet",
            TilesheetDefinitionSerializer.Instance.ToJson(sheet));

        var definition = SceneDefinitionSerializer.Instance.Load(ScenePath);
        definition.TilesheetSources.Clear();

        definition.AnimationSources =
            [SceneAnimationSourceDefinition.Packed("walk", "external/animations.gaf", "walk")];

        SceneDefinitionSerializer.Instance.Save(ScenePath, definition);
        using var scene = new ViewerSceneLoader().Load(ScenePath);
        Assert.True(scene[0]![0, 0]!.TileAnimator.IsCycling);
    }

    /// <summary>
    /// Verifies sprite only sheet prefers loose over packed.
    /// </summary>
    [Fact]
    public void SpriteOnlySheetPrefersLooseOverPacked()
    {
        WriteContent();
        var definition = SceneDefinitionSerializer.Instance.Load(ScenePath);
        definition.TilesheetSources.Clear();
        definition.AnimationSources.Clear();

        foreach (var layer in definition.Layers)
            layer.Tiles.Clear();

        SceneDefinitionSerializer.Instance.Save(ScenePath, definition);
        var sheet = TilesheetDefinitionSerializer.Instance.Load(Path.Combine(_directory, "sheet.gts"));
        sheet.Image.FilePath = "missing-packed-image.png";

        Pack(
            "sheets.gaf",
            AssetTypes.TilesheetDefinition,
            "sheet",
            TilesheetDefinitionSerializer.Instance.ToJson(sheet));

        WriteTemplates("sprites.gspr", false, Template("Player"));
        Place("Player");
        using var scene = new ViewerSceneLoader().Load(ScenePath);
        Assert.Equal("sheet", Assert.Single(SpriteManager.Instance.AllSprites).CurrentFrame.Tilesheet.Name);
    }
}
