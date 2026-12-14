using Gondwana.Assets;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Coordinates;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;

namespace Gondwana.Tooling.Studio.SceneViewer.WinForms.Tests;

public sealed partial class ViewerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ViewerLoadsMachineSourcesForTemplateAndPlacement(bool packed)
    {
        WriteContent();
        Place("actor", "inherited");
        Place("actor", "placed");
        var scenes = SceneDefinitionSerializer.Instance;
        var room = scenes.Load(ScenePath);
        var placements = room.Layers[0].Sprites;
        placements[1].Overrides = new() { AnimationStateMachineKey = "patrol" };
        var placementSource = packed ? SceneAnimationSourceDefinition.Packed("patrol", "logic.gaf", "states")
            : SceneAnimationSourceDefinition.Loose("patrol", "stale.gani");
        placementSource.IsStateMachine = true;
        room.AnimationSources.Add(placementSource);
        scenes.Save(ScenePath, room);

        var actor = Template("actor");
        actor.AnimationStateMachineKey = "motion";
        actor.StartAnimation = true;
        var source = packed ? SpriteAnimationSourceDefinition.Packed("motion", "logic.gaf", "states")
            : SpriteAnimationSourceDefinition.Loose("motion", "stale.gani");
        source.IsStateMachine = true;
        actor.AnimationSources.Add(source);
        WriteTemplates("actor.gspr", false, actor);

        var document = new AnimationDefinitionDocument
        {
            AnimationSources = [AnimationCycleSourceDefinition.Loose("walk", "animation.gani")],
            StateMachines = [
                new() { Key = "motion", DefaultState = "Idle", States = [new() { Name = "Idle" }] },
                new() { Key = "patrol", DefaultState = "Moving", States = [new() { Name = "Moving", AnimationKey = "walk" }] }
            ]
        };

        if (packed)
        {
            // The adjacent loose walk cycle takes precedence over this packed copy.
            document.Definitions = [new() { Key = "walk", ThrottleTime = .1, Frames = [new() { Tilesheet = "sheet", XTile = 1 }] }];
            Pack("logic.gaf", AssetTypes.AnimationDefinition, "states", AnimationDefinitionSerializer.Instance.ToDocumentJson(document));
        }
        else
            AnimationDefinitionSerializer.Instance.SaveDocument(Path.Combine(_directory, "logic.gani"), document);

        using var scene = new ViewerSceneLoader().Load(ScenePath);
        var actors = SpriteManager.Instance.AllSprites.ToDictionary(sprite => sprite.Nickname!);
        Assert.Equal("Idle", actors["inherited"].CurrentState);
        Assert.Equal("Moving", actors["placed"].CurrentState);
        Assert.Equal("walk", actors["placed"].TileAnimator.CurrentCycle.CycleKey);
        Assert.Equal(2, actors["placed"].TileAnimator.CurrentCycle.Sequence.FrameCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PlacementMachineResolvesExternalSceneOrTemplateClipsAndTemplateArtwork(bool sceneDeclaresClip)
    {
        WriteContent();
        Place("actor");
        var animations = AnimationDefinitionSerializer.Instance;
        var external = Directory.CreateDirectory(Path.Combine(_directory, "external")).FullName;
        var clipPath = Path.Combine(_directory, "animation.gani");
        var clip = animations.Load(clipPath);
        clip.TilesheetSources.Clear();
        animations.Save(Path.Combine(external, "walk.gani"), clip);
        File.Delete(clipPath);
        foreach (var file in new[] { "sheet.gts", "image.png" })
            File.Move(Path.Combine(_directory, file), Path.Combine(external, file));
        animations.SaveDocument(Path.Combine(external, "logic.gani"), new()
        {
            StateMachines = [new() { Key = "patrol", DefaultState = "Walking", States = [new() { Name = "Walking", AnimationKey = "walk" }] }]
        });

        var room = SceneDefinitionSerializer.Instance.Load(ScenePath);
        var machine = SceneAnimationSourceDefinition.Loose("patrol", "external/logic.gani");
        machine.IsStateMachine = true;
        room.AnimationSources = [machine];
        room.TilesheetSources.Clear();
        room.Layers[0].Tiles.Clear();
        room.Layers[0].Sprites[0].Overrides = new() { AnimationStateMachineKey = "patrol", StartAnimation = true };
        var template = new SpriteDefinition
        {
            Key = "actor",
            TilesheetSources = [SpriteTilesheetSourceDefinition.Loose("sheet", "external/sheet.gts")]
        };
        if (sceneDeclaresClip)
            room.AnimationSources.Add(SceneAnimationSourceDefinition.Loose("walk", "external/walk.gani"));
        else
            template.AnimationSources.Add(SpriteAnimationSourceDefinition.Loose("walk", "external/walk.gani"));
        SceneDefinitionSerializer.Instance.Save(ScenePath, room);
        WriteTemplates("actor.gspr", false, template);

        using var scene = new ViewerSceneLoader().Load(ScenePath);
        var actor = Assert.Single(SpriteManager.Instance.AllSprites);
        Assert.Equal("Walking", actor.CurrentState);
        Assert.Equal("sheet", actor.CurrentFrame.Tilesheet.Name);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ViewerMaterializesAuthoredPlacementAndItsSpriteAnimation(bool packed)
    {
        WriteContent();
        var scene = SceneDefinitionSerializer.Instance.Load(ScenePath);
        scene.AnimationSources.Clear();
        scene.Layers[0].Tiles.Clear();
        var layer = scene.Layers[1];
        layer.OriginPx = new(17, -9);
        layer.TileWidth = 48;
        layer.TileHeight = 32;
        layer.CoordinateSystemType = CoordinateSystemTypes.HexAxialFlatTop;
        SceneDefinitionSerializer.Instance.Save(ScenePath, scene);

        var sprite = new SpritePlacementDefinition
        {
            Id = Guid.NewGuid(),
            Nickname = "placed",
            TemplateKey = "actors",
            Position = new(-1.25f, 2.5f)
        };
        layer.Sprites.Add(sprite);
        scene.SpriteSources =
        [
            packed ? SceneSpriteSourceDefinition.Packed("actors", "actors.gaf", "sprites/nested/actors.gspr")
                   : SceneSpriteSourceDefinition.Loose("actors", "actors.gspr")
        ];
        if (packed)
            scene.SpriteSources[0].GsprPath = "unused.gspr";
        else
        {
            scene.SpriteSources[0].AssetsFilePath = "unused.gaf";
            scene.SpriteSources[0].AssetEntryName = "unused.gspr";
        }

        SceneDefinitionSerializer.Instance.Save(ScenePath, scene);
        var definition = Template("actors");
        definition.AnimationKey = "walk";
        definition.StartAnimation = true;
        definition.RenderSize = new(30, 20);
        definition.Rotation = 30;
        definition.NudgeX = 3;
        definition.NudgeY = -4;
        definition.AnimationSources = [SpriteAnimationSourceDefinition.Loose("walk", "animation.gani")];

        if (packed)
            Pack(
                "actors.gaf",
                AssetTypes.SpriteDefinition,
                "sprites/nested/actors.gspr",
                SpriteDefinitionSerializer.Instance.ToDocumentJson(
                    new() { Definitions = [new() { Key = "decoy" }, definition] }));
        else
            SpriteDefinitionSerializer.Instance.SaveAll(
                Path.Combine(_directory, "actors.gspr"),
                [new() { Key = "decoy" }, definition]);

        using var runtime = new ViewerSceneLoader().Load(ScenePath);
        var placed = Assert.Single(SpriteManager.Instance.AllSprites);
        Assert.NotNull(placed.Template);
        Assert.Same(SpriteManager.Instance.GetTemplate("actors"), placed.Template);
        Assert.Equal(sprite.Id, placed.Id);
        Assert.Equal(sprite.Position, placed.SceneLayerCoordinates);
        Assert.Equal(layer.ID, placed.SceneLayer.ID);
        Assert.True(placed.TileAnimator.IsCycling);
        Assert.Equal(30, placed.Rotation);

        // Hex anchor (-62, 101), centered horizontally and bottom-aligned, with (3,-4) nudge.
        Assert.Equal(
            new Rectangle(
                -50,
                109,
                30,
                20),
            placed.DrawLocationWorld);

        var runtimeLayer = runtime.SceneLayers.Single(item => item.ID == layer.ID);

        Assert.Equal(
            sprite.Position,
            runtimeLayer.WorldPxToContinuousGrid(runtimeLayer.GridToWorldPx(sprite.Position)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SpriteAnimationFallbackRejectsConflictingExternalSources(bool packed)
    {
        WriteContent();
        var scene = SceneDefinitionSerializer.Instance.Load(ScenePath);
        scene.AnimationSources.Clear();
        scene.Layers[0].Tiles.Clear();
        SceneDefinitionSerializer.Instance.Save(ScenePath, scene);

        Directory.CreateDirectory(Path.Combine(_directory, "external"));
        string animationPath = Path.Combine(_directory, "animation.gani");
        string json = File.ReadAllText(animationPath);
        File.Delete(animationPath);

        foreach (string actor in new[] { "one", "two" })
        {
            string loose = $"external/{actor}.gani";
            string entry = $"cycles/{actor}.gani";

            var source = packed
                ? SpriteAnimationSourceDefinition.Packed("walk", "external/walk.gaf", entry)
                : SpriteAnimationSourceDefinition.Loose("walk", loose);

            if (packed)
                Pack(
                    "external/walk.gaf",
                    AssetTypes.AnimationDefinition,
                    entry,
                    json);
            else
                File.WriteAllText(Path.Combine(_directory, loose), json);

            Place(actor);
            var sprite = Template(actor);
            sprite.AnimationKey = "walk";

            sprite.AnimationSources = [source];
            WriteTemplates(actor + ".gspr", false, sprite);
        }

        var error = Assert.Throws<InvalidDataException>(() => new ViewerSceneLoader().Load(ScenePath));
        Assert.Contains("Conflicting sources for animation 'walk'", error.Message);
        Assert.Contains("one.gani", error.Message);
        Assert.Contains("two.gani", error.Message);
    }

    [Fact]
    public void SpriteSourceCompletesTheSceneAnimationCycleChain()
    {
        WriteContent();
        string walkPath = Path.Combine(_directory, "animation.gani");
        var walk = AnimationDefinitionSerializer.Instance.Load(walkPath);
        walk.NextCycleKey = "return";
        AnimationDefinitionSerializer.Instance.Save(walkPath, walk);

        Directory.CreateDirectory(Path.Combine(_directory, "external"));

        AnimationDefinitionSerializer.Instance.Save(
            Path.Combine(_directory, "external", "return.gani"),
            new AnimationDefinition
            {
                Key = "return",
                NextCycleKey = "walk",
                ThrottleTime = .1,
                Frames = [new AnimationFrameDefinition { Tilesheet = "sheet" }]
            });

        Place("walker");
        var sprite = Template("walker");
        sprite.AnimationKey = "walk";
        sprite.StartAnimation = true;
        sprite.AnimationSources = [SpriteAnimationSourceDefinition.Loose("return", "external/return.gani")];
        WriteTemplates("walker.gspr", false, sprite);

        using var scene = new ViewerSceneLoader().Load(ScenePath);
        Assert.True(Assert.Single(SpriteManager.Instance.AllSprites).TileAnimator.IsCycling);
        var first = Assert.Single(AnimationManager.Instance.GetCycles(), candidate => candidate.CycleKey == "walk");
        Assert.Equal("return", first.NextCycle.CycleKey);
        Assert.Same(first, first.NextCycle.NextCycle);
    }
}
