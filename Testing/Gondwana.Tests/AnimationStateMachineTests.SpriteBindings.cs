using Gondwana.Assets;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tests;

public sealed partial class AnimationStateMachineTests
{
    [Fact]
    public void HandwrittenDefinitionsLoadThroughCoreWithoutStudioOrAuthoringMetadata()
    {
        string gani = Path.Combine(_root, "walk.gani");
        string gspr = Path.Combine(_root, "rooster.gspr");
        string gscn = Path.Combine(_root, "farm.gscn");
        File.WriteAllText(gani, """
            {
              "Definitions": [{ "Key": "walk", "ThrottleTime": 0.1, "Frames": [{ "Tilesheet": "machine-test", "XTile": 1 }] }],
              "StateMachines": [{ "Key": "movement", "DefaultState": "Idle",
                "States": [{ "Name": "Idle" }, { "Name": "Walking", "AnimationKey": "walk" }] }]
            }
            """);
        File.WriteAllText(gspr, """
            { "Definitions": [{ "Key": "rooster", "AnimationStateMachineKey": "movement", "StartAnimation": true }] }
            """);
        File.WriteAllText(gscn, """
            { "Definitions": [{ "ID": "farm", "Layers": [{ "ID": "actors", "Rows": 1, "Columns": 1,
              "Sprites": [{ "TemplateKey": "rooster", "Overrides": { "CurrentState": "Walking" } }] }] }] }
            """);

        _serializer.LoadAllCycles(gani);
        var template = SpriteDefinitionSerializer.Instance.LoadTemplate(gspr);
        try
        {
            using var farm = SceneDefinitionSerializer.Instance.LoadScene(gscn);
            var rooster = Assert.Single(SpriteManager.Instance.AllSprites, actor => actor.SceneLayer.Scene == farm);
            Assert.Equal("Walking", rooster.CurrentState);
            Assert.Equal(_sheet.GetFrame(1, 0), rooster.CurrentFrame);
            Assert.True(rooster.TileAnimator.IsCycling);
        }
        finally
        {
            SpriteManager.Instance.RemoveTemplate(template);
        }
    }

    [Fact]
    public void TemplateAndIndependentPlacementBindingsSurviveSaveAndReopen()
    {
        var machine = LoadMachine();
        var manager = SpriteManager.Instance;
        var templates = SpriteDefinitionSerializer.Instance;
        var scenes = SceneDefinitionSerializer.Instance;
        string gspr = Path.Combine(_root, "actor.gspr");
        string gscn = Path.Combine(_root, "room.gscn");
        var template = manager.CreateTemplate("rooster");
        try
        {
            template.Frame = _sheet.GetFrame(3, 0);
            template.AnimationStateMachineKey = machine.Key;
            template.StartAnimation = true;
            templates.Save(gspr, template);
            manager.RemoveTemplate(template);
            template = templates.LoadTemplate(gspr);
            var source = Assert.Single(templates.Load(gspr).AnimationSources);
            Assert.True(source.IsStateMachine);
            Assert.Equal("movement.gani", source.GaniPath);

            var room = new SceneDefinition { ID = "room", Layers = [new() { ID = "actors", Columns = 4, Rows = 1 }] };
            room.Layers[0].Sprites.AddRange([
                new() { TemplateKey = template.Key, Nickname = "first" },
                new() { TemplateKey = template.Key, Nickname = "second", Overrides = new() { CurrentState = "Walk", ValidStates = [], StartAnimation = false } },
                new() { TemplateKey = template.Key, Nickname = "local", Overrides = new() { AnimationStateMachineKey = null, ValidStates = ["Up", "Down"] } }
            ]);
            scenes.Save(gscn, room);
            using (var scene = scenes.LoadScene(gscn))
            {
                var actors = manager.AllSprites.Where(sprite => sprite.SceneLayer.Scene == scene).ToDictionary(sprite => sprite.Nickname!);
                Assert.NotSame(actors["first"].StateMachine, actors["second"].StateMachine);
                Assert.Equal("Idle", actors["first"].CurrentState);
                Assert.Equal("Walk", actors["second"].CurrentState);
                Assert.False(actors["second"].TileAnimator.IsCycling);
                Assert.Equal(template.Frame, actors["second"].CurrentFrame);
                actors["second"].TileAnimator.StartAnimation();
                Assert.True(actors["second"].TileAnimator.IsCycling);
                actors["first"].SetState("Walk");
                Assert.True(actors["first"].StateMachine!.IsTransitioning);
                Assert.True(actors["local"].SetState("down"));
                scenes.Save(gscn, scene);
            }

            var saved = scenes.Load(gscn).Layers[0].Sprites.ToDictionary(item => item.Nickname!);
            var first = saved["first"].Overrides!;
            Assert.Equal("Walk", first.CurrentState);
            Assert.False(first.FrameSpecified);
            Assert.False(first.AnimationKeySpecified);
            Assert.False(first.AnimationStateMachineKeySpecified);
            Assert.True(saved["local"].Overrides!.AnimationStateMachineKeySpecified);
            using var reopened = scenes.LoadScene(gscn);
            var restored = manager.AllSprites.Where(sprite => sprite.SceneLayer.Scene == reopened).ToDictionary(sprite => sprite.Nickname!);
            Assert.Same(machine, restored["first"].StateMachine!.Definition);
            Assert.False(restored["first"].StateMachine!.IsTransitioning);
            Assert.Equal("walk", restored["first"].TileAnimator.CurrentCycle?.CycleKey);
            Assert.False(restored["second"].TileAnimator.IsCycling);
            Assert.Null(restored["local"].StateMachine);
            Assert.Equal("Down", restored["local"].CurrentState);
        }
        finally
        {
            manager.RemoveTemplate(template);
        }
    }

    [Fact]
    public void LocalNamesAreCopiedAndRejectedEditsLeaveTheSpriteAndItsCloneIntact()
    {
        var sprite = NewSprite();
        var names = new List<string> { "Open", "Closed" };
        sprite.ConfigureStates(names);
        names.Clear();
        var clone = SpriteManager.Instance.CloneSprite(sprite);
        _sprites.Add(clone);
        Assert.True(sprite.SetState("closed"));
        Assert.Equal("Open", clone.CurrentState);
        Assert.Throws<ArgumentException>(() => sprite.ConfigureStates(["Open"]));
        Assert.Throws<ArgumentException>(() => sprite.ConfigureStates(["Open", "OPEN"]));
        Assert.Equal("Closed", sprite.CurrentState);
        Assert.Equal(["Open", "Closed"], sprite.ValidStates);
        sprite.ConfigureStates(["Open"], "open");
        Assert.Equal("Open", sprite.CurrentState);
        Assert.Null(sprite.TileAnimator.CurrentCycle);
    }

    [Fact]
    public void InvalidPlacementStateRollsBackEarlierPlacements()
    {
        LoadMachine();
        var manager = SpriteManager.Instance;
        var template = manager.CreateTemplate("rollback-machine");
        try
        {
            template.AnimationStateMachineKey = "locomotion";
            var room = new SceneDefinition { ID = "invalid", Layers = [new() { ID = "actors", Columns = 1, Rows = 1 }] };
            room.Layers[0].Sprites.AddRange([new() { TemplateKey = template.Key },
                new() { TemplateKey = template.Key, Overrides = new() { CurrentState = "Missing" } }]);
            var before = manager.AllSprites.ToArray();
            Assert.Contains("Missing", Assert.Throws<InvalidDataException>(() => SceneDefinitionSerializer.Instance.ToScene(room)).Message);
            Assert.Equal(before, manager.AllSprites);
        }
        finally
        {
            manager.RemoveTemplate(template);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MachineDependencyResolvesEvenWhenADifferentGaniDefinesACycleWithTheSameKey(bool packed)
    {
        var machine = new AnimationDefinitionDocument
        {
            StateMachines = [new()
        {
            Key = "motion", DefaultState = "Idle", States = [new() { Name = "Idle" }]
        }]
        };
        string path = Path.Combine(_root, "machine.gani");
        string archivePath = Path.Combine(_root, "content.gaf");
        _serializer.SaveDocument(path, machine);
        if (packed)
        {
            using var archive = AssetsFile.LoadOrCreate(archivePath, null, false, register: false);
            archive.Add(AssetTypes.AnimationDefinition, path, "machines/move.gani");
            archive.Save();
            File.Delete(path);
        }

        _serializer.SaveDocument(Path.Combine(_root, "cycle.gani"), new() { Definitions = [Cycle("motion", CycleType.Repeating, 0)] });
        string template = Path.Combine(_root, "actor.gspr");
        SpriteDefinitionSerializer.Instance.Save(template, new SpriteDefinition { Key = "actor", AnimationStateMachineKey = "MOTION" });
        var report = DefinitionReferenceDiscovery.Inspect(_root);
        var target = Assert.Single(report.References, reference => reference.Document.Path == template).Target;
        Assert.Equal(packed ? archivePath : path, target.Path);
        Assert.Equal(packed ? "machines/move.gani" : null, target.AssetEntryName);
    }
}
