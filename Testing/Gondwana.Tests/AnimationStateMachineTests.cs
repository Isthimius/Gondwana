using System.Drawing;
using Gondwana.Assets;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Scenes;
using Gondwana.Timers;
using Gondwana.Tooling.Animations.Editing;
using SkiaSharp;

namespace Gondwana.Tests;

[Collection("Global engine state")]
public sealed partial class AnimationStateMachineTests : IDisposable
{
    private readonly AnimationDefinitionSerializer _serializer = AnimationDefinitionSerializer.Instance;
    private readonly AnimationManager _animations = AnimationManager.Instance;
    private readonly Tilesheet _sheet;
    private readonly Scene _scene = new();
    private readonly SceneLayer _layer;
    private readonly List<Sprite> _sprites = [];
    private readonly string _root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    public AnimationStateMachineTests()
    {
        EngineSimulationClock.BeginTimerDriven(0);
        _animations.ClearCycles();
        Directory.CreateDirectory(_root);
        _sheet = TilesheetRegistry.Instance.LoadFromBitmap("machine-test", new SKBitmap(64, 16));
        _sheet.DefaultRegion.TileSize = new Size(16, 16);
        _layer = _scene.AddLayer(4, 1, 16, 16);
    }

    private static string ActiveCycleKey(AnimatorEventArgs args)
    {
        Assert.NotNull(args.Animator.CurrentCycle);
        return args.Animator.CurrentCycle.CycleKey;
    }

    private static AnimationDefinition Cycle(string key, CycleType type, params int[] frames) => new()
    {
        Key = key,
        CycleType = type,
        ThrottleTime = .1,
        Frames = frames.Select(x => new AnimationFrameDefinition { Tilesheet = "machine-test", XTile = x }).ToList()
    };

    private static AnimationDefinitionDocument Locomotion() => new()
    {
        Definitions = [Cycle("walk", CycleType.Repeating, 2, 3)],
        AnimationSources = [AnimationCycleSourceDefinition.Loose("rise", "postures.gani")],
        StateMachines = [new()
        {
            Key = "locomotion",
            DefaultState = "Idle",
            States =
            [
                new() { Name = "Idle" },
                new() { Name = "Walk", AnimationKey = "walk" },
                new() { Name = "Hurt" }
            ],
            Transitions =
            [
                new() { From = "Idle", To = "Walk", AnimationKeys = ["rise", "step"] },
                new() { From = "Walk", To = "Hurt", AnimationKeys = ["step"] }
            ]
        }]
    };

    private AnimationStateMachine LoadMachine()
    {
        var rise = Cycle("rise", CycleType.Simple, 0, 1);
        rise.Frames[1].DurationSeconds = .3;
        var external = new AnimationDefinitionDocument
        {
            Definitions = [rise, Cycle("step", CycleType.Simple, 2)],
            AnimationSources = [AnimationCycleSourceDefinition.Loose("rest", "idle.gani")]
        };
        string externalPath = Path.Combine(_root, "postures.gani");
        string movementPath = Path.Combine(_root, "movement.gani");
        string idlePath = Path.Combine(_root, "idle.gani");
        _serializer.SaveDocument(idlePath, new() { Definitions = [Cycle("rest", CycleType.Repeating, 3)] });
        _serializer.LoadAllCycles(idlePath);
        _serializer.SaveDocument(externalPath, external);
        _serializer.SaveDocument(movementPath, Locomotion());
        _serializer.LoadAllCycles(externalPath);
        _serializer.LoadAllCycles(movementPath);
        return _animations.GetStateMachine("LOCOMOTION");
    }

    private Sprite NewSprite()
    {
        var sprite = SpriteManager.Instance.CreateSprite(_layer, _sheet.GetFrame(3, 0));
        _sprites.Add(sprite);
        return sprite;
    }

    private static void At(double seconds)
    {
        long tick = (long)(seconds * HighResTimer.TicksPerSecond);
        EngineSimulationClock.SetTimerDrivenTick(tick);
        AnimationManager.Instance.Update(tick);
    }

    [Fact]
    public void CodeFirstSpritePlaysTransitionWhileFixedTileHoldsItsFinalFrame()
    {
        var walkFrames = new FrameSequence([_sheet.GetFrame(1, 0), _sheet.GetFrame(2, 0)])
        {
            SequenceCycleType = CycleType.Repeating
        };
        var walk = new Cycle(walkFrames, 0.1, "rooster.walk");
        var rise = new Cycle(new FrameSequence(_sheet.GetFrame(0, 0)), 0.1, "rooster.rise");

        var machine = new AnimationStateMachine(new AnimationStateMachineDefinition
        {
            Key = "rooster.movement",
            DefaultState = "Idle",
            States = [new() { Name = "Idle" }, new() { Name = "Walk", AnimationKey = walk.CycleKey }],
            Transitions = [new() { From = "Idle", To = "Walk", AnimationKeys = [rise.CycleKey] }]
        });
        _animations.RegisterStateMachine(machine);
        var sprite = NewSprite();
        sprite.BindStateMachine(_animations.GetStateMachine("ROOSTER.MOVEMENT"));
        var tile = _layer[0, 0]!;
        tile.EnableAnimator = true;
        tile.TileAnimator.StartAnimation(rise.CycleKey);
        sprite.SetState("Walk");

        Assert.True(sprite.StateMachine!.IsTransitioning);
        At(.11);
        Assert.False(sprite.StateMachine.IsTransitioning);
        Assert.Equal(walk.CycleKey, sprite.TileAnimator.CurrentCycle?.CycleKey);
        Assert.Equal(rise.CycleKey, tile.TileAnimator.CurrentCycle?.CycleKey);
        Assert.False(tile.TileAnimator.IsCycling);
        At(.21);
        Assert.Equal(_sheet.GetFrame(2, 0), sprite.CurrentFrame);
        Assert.Equal(_sheet.GetFrame(0, 0), tile.CurrentFrame);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StandaloneHideOnEndOnlyAppliesOnNaturalCompletion(bool complete)
    {
        var cycle = new Cycle(new FrameSequence(_sheet.GetFrame(0, 0)), .1, "flash", hideTileOnCycleEnd: true);
        var tile = _layer[0, 0]!;
        tile.EnableAnimator = true;
        tile.TileAnimator.StartAnimation(cycle.CycleKey);

        if (complete)
            At(.11);
        else
            tile.TileAnimator.StopAnimation();

        Assert.False(tile.TileAnimator.IsCycling);
        Assert.Equal(!complete, tile.Visible);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NaturalCompletionReturnsOnlyTheAttackingSpriteToIdle(bool gateReturn)
    {
        var definition = new AnimationStateMachineDefinition
        {
            Key = "fighter",
            DefaultState = "idle",
            States = [new() { Name = "idle" }, new() { Name = "attack", AnimationKey = "strike" }],
            Parameters = [new() { Name = "ready", Kind = AnimationParameterKind.Boolean }],
            Transitions = [new()
            {
                From = "attack", To = "idle", Timing = AnimationTransitionTiming.OnCycleEnd,
                Conditions = gateReturn ? [new() { Parameter = "ready", Comparison = AnimationComparison.IsTrue }] : []
            }]
        };
        string path = Path.Combine(_root, "fighter.gani");
        _serializer.SaveDocument(path, new() { Definitions = [Cycle("strike", CycleType.Simple, 0, 1)], StateMachines = [definition] });
        _serializer.LoadAllCycles(path);
        var machine = _animations.GetStateMachine("fighter");
        var first = NewSprite();
        var second = NewSprite();
        first.BindStateMachine(machine);
        second.BindStateMachine(machine);
        first.SetState("attack");
        At(.11);
        Assert.Equal("attack", first.CurrentState);
        Assert.Equal("idle", second.CurrentState);
        At(.21);
        if (gateReturn)
        {
            Assert.Equal("attack", first.CurrentState);
            first.StateMachine!.SetBoolean("ready", true);
            At(.22);
        }
        Assert.Equal("idle", first.CurrentState);
        Assert.Equal("idle", second.CurrentState);

        first.SetState("attack");
        first.TileAnimator.StopAnimation();
        At(.5);
        Assert.Equal("attack", first.CurrentState);
    }

    [Theory]
    [InlineData(0.0, null)]
    [InlineData(0.1, 1e-20)]
    public void OnCycleEndRequiresPlayableEffectiveDurations(double throttle, double? lastFrameDuration)
    {
        var strike = Cycle("strike", CycleType.Simple, 0, 1);
        strike.ThrottleTime = throttle;
        strike.Frames[0].DurationSeconds = .1;
        strike.Frames[1].DurationSeconds = lastFrameDuration;
        var document = new AnimationDefinitionDocument
        {
            Definitions = [strike],
            StateMachines = [new()
            {
                Key = "fighter", DefaultState = "attack",
                States = [new() { Name = "attack", AnimationKey = "strike" }, new() { Name = "idle" }],
                Transitions = [new() { From = "attack", To = "idle", Timing = AnimationTransitionTiming.OnCycleEnd }]
            }]
        };

        var error = Assert.Throws<InvalidDataException>(() => _serializer.ToAllCycles(document));
        Assert.Contains("cycle 'strike' frame 1", error.Message);

        strike.Frames[1].DurationSeconds = .1;
        _serializer.ToAllCycles(document);
        var sprite = NewSprite();
        sprite.BindStateMachine(_animations.GetStateMachine("fighter"));
        At(.21);
        Assert.Equal("idle", sprite.CurrentState);
    }

    [Fact]
    public void RegisteringReplacementAffectsFutureLookupsAndPreservesExistingBindings()
    {
        AnimationStateMachine Create(string key) => new(new AnimationStateMachineDefinition
        {
            Key = key,
            DefaultState = "Idle",
            States = [new() { Name = "Idle" }]
        });
        var original = Create("door");
        var replacement = Create("DOOR");
        _animations.RegisterStateMachine(original);
        var sprite = NewSprite();
        sprite.BindStateMachine(_animations.GetStateMachine("door"));
        _animations.RegisterStateMachine(replacement);

        Assert.Same(original, sprite.StateMachine!.Definition);
        Assert.Same(replacement, _animations.GetStateMachine("door"));
        Assert.Throws<ArgumentNullException>(() => _animations.RegisterStateMachine(null!));
    }

    [Fact]
    public void ExternalOneShotStopsOnItsFinalFrameWhileTheMachineContinuesItsTransition()
    {
        var machine = LoadMachine();
        var sprite = NewSprite();
        var ordinary = NewSprite();
        sprite.BindStateMachine(machine);
        var originalFrame = sprite.CurrentFrame;
        Assert.Equal("Idle", sprite.CurrentState);
        Assert.Equal(["Idle", "Walk", "Hurt"], sprite.ValidStates);
        Assert.False(sprite.TileAnimator.IsCycling);

        ordinary.TileAnimator.StartAnimation("rise");
        Assert.True(sprite.SetState("WALK"));
        Assert.False(sprite.SetState("Walk"));
        Assert.Equal("Walk", sprite.CurrentState);
        Assert.True(sprite.StateMachine!.IsTransitioning);
        Assert.NotEqual(originalFrame, sprite.CurrentFrame);
        At(.11);
        Assert.Equal(_sheet.GetFrame(1, 0), sprite.CurrentFrame);
        At(.39);
        Assert.Equal("rise", sprite.TileAnimator.CurrentCycle?.CycleKey);
        At(.41);
        Assert.Equal("step", sprite.TileAnimator.CurrentCycle?.CycleKey);
        Assert.Equal("rise", ordinary.TileAnimator.CurrentCycle?.CycleKey);
        Assert.False(ordinary.TileAnimator.IsCycling);
        Assert.Equal(_sheet.GetFrame(1, 0), ordinary.CurrentFrame);
        At(.51);
        Assert.False(sprite.StateMachine.IsTransitioning);
        Assert.Equal("walk", sprite.TileAnimator.CurrentCycle?.CycleKey);
        Assert.Equal(0, sprite.TileAnimator.CurrentCycle?.Sequence.CurrentFrameIdx);
    }

    [Fact]
    public void InterruptionUsesAcceptedStateAndNoClipDestinationHoldsItsFrame()
    {
        var machine = LoadMachine();
        var first = NewSprite();
        var second = NewSprite();
        first.BindStateMachine(machine);
        second.BindStateMachine(machine);
        first.SetState("Walk");
        At(.11);
        second.SetState("Walk");
        Assert.NotSame(first.StateMachine, second.StateMachine);
        Assert.NotSame(first.TileAnimator.CurrentCycle, second.TileAnimator.CurrentCycle);
        Assert.Equal(0, second.TileAnimator.CurrentCycle?.Sequence.CurrentFrameIdx);
        Assert.Equal(1, first.TileAnimator.CurrentCycle?.Sequence.CurrentFrameIdx);

        Assert.Throws<ArgumentException>(() => first.SetState("missing"));
        Assert.Throws<ArgumentException>(() => first.BindStateMachine(machine, "missing"));
        Assert.Equal("Walk", first.CurrentState);
        first.SetState("Hurt");
        Assert.Equal("step", first.TileAnimator.CurrentCycle?.CycleKey);
        At(.22);
        Assert.Equal("Hurt", first.CurrentState);
        Assert.False(first.StateMachine!.IsTransitioning);
        Assert.False(first.TileAnimator.IsCycling);
        Assert.Equal(_sheet.GetFrame(2, 0), first.CurrentFrame);
        Assert.Equal("Walk", second.CurrentState);

        first.SetState("Walk");
        Assert.Equal("walk", first.TileAnimator.CurrentCycle?.CycleKey);
        var clone = SpriteManager.Instance.CloneSprite(first);
        _sprites.Add(clone);
        Assert.Equal("Walk", clone.CurrentState);
        Assert.NotSame(first.StateMachine, clone.StateMachine);
        Assert.Same(machine, clone.StateMachine!.Definition);
        clone.UnbindStateMachine();
        Assert.Null(clone.CurrentState);
        Assert.Equal("Walk", first.CurrentState);
    }

    [Fact]
    public void ReassigningCurrentCycleWhilePausedPreservesItsPendingFirstFrame()
    {
        LoadMachine();
        var sprite = NewSprite();
        sprite.PauseAnimation = true;
        sprite.TileAnimator.StartAnimation("rise");
        var current = sprite.TileAnimator.CurrentCycle;
        sprite.TileAnimator.CurrentCycle = current;
        At(1);
        Assert.Equal(_sheet.GetFrame(3, 0), sprite.CurrentFrame);

        sprite.PauseAnimation = false;
        At(1.5);
        Assert.Equal(_sheet.GetFrame(0, 0), sprite.CurrentFrame);
        At(1.61);
        Assert.Equal(_sheet.GetFrame(1, 0), sprite.CurrentFrame);
    }

    [Fact]
    public void StartingByKeyHonorsTheStateTransitionRequestedByAFrameCallback()
    {
        var machine = LoadMachine();
        var sprite = NewSprite();
        sprite.TileAnimator.StartAnimation("rest");

        void OnFrameChanged(Sprite owner)
        {
            owner.VisualBoundsChanged -= OnFrameChanged;
            owner.BindStateMachine(machine);
            owner.SetState("Walk");
        }

        sprite.VisualBoundsChanged += OnFrameChanged;
        sprite.TileAnimator.StartAnimation("step");

        Assert.Equal("Walk", sprite.CurrentState);
        Assert.True(sprite.StateMachine!.IsTransitioning);
        Assert.Equal("rise", sprite.TileAnimator.CurrentCycle?.CycleKey);
        At(.11);
        Assert.Equal(_sheet.GetFrame(1, 0), sprite.CurrentFrame);
    }

    [Fact]
    public void PausedRequestSelectsStateImmediatelyAndWaitsToShowItsFirstFrame()
    {
        var machine = LoadMachine();
        var sprite = NewSprite();
        sprite.BindStateMachine(machine);
        sprite.PauseAnimation = true;
        sprite.SetState("Walk");
        At(100);
        Assert.Equal("Walk", sprite.CurrentState);
        Assert.Equal(_sheet.GetFrame(3, 0), sprite.CurrentFrame);
        sprite.PauseAnimation = false;
        At(110);
        Assert.Equal(_sheet.GetFrame(0, 0), sprite.CurrentFrame);
        At(110.11);
        Assert.Equal(_sheet.GetFrame(1, 0), sprite.CurrentFrame);
        At(111);
        Assert.Equal("walk", sprite.TileAnimator.CurrentCycle?.CycleKey);
    }

    [Fact]
    public void StoppedEventDistinguishesInterruptedClipsFromCompletedClipsAndExplicitStops()
    {
        var sprite = NewSprite();
        sprite.BindStateMachine(LoadMachine());
        var events = new List<(string, AnimationStopReason?)>();
        sprite.TileAnimator.Stopped += args => events.Add((ActiveCycleKey(args), args.StopReason));
        sprite.SetState("Walk");
        sprite.SetState("Hurt");
        At(.11);
        sprite.SetState("Walk");
        sprite.TileAnimator.StopAnimation();
        Assert.Equal(
            [("rise", AnimationStopReason.Interrupted), ("step", AnimationStopReason.Completed), ("walk", AnimationStopReason.Stopped)],
            events);
    }

    [Fact]
    public void CompletionCallbackCanInterruptWithoutStartingTheOldDestination()
    {
        var sprite = NewSprite();
        sprite.BindStateMachine(LoadMachine());
        sprite.SetState("Walk");
        sprite.TileAnimator.Stopped += _ =>
        {
            if (sprite.CurrentState == "Walk")
                sprite.SetState("Hurt");
        };

        At(.41);
        Assert.Equal("Hurt", sprite.CurrentState);
        Assert.Equal("step", sprite.TileAnimator.CurrentCycle?.CycleKey);
        At(.52);
        Assert.False(sprite.TileAnimator.IsCycling);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MachineConditionsAndTransitionsSurviveLooseAndPackedEditorSaves(bool packed)
    {
        string path = Path.Combine(_root, "states.gani");
        string archivePath = Path.Combine(_root, "game.gaf");
        const string entry = "anim/states.gani";
        var original = Locomotion();
        var machine = original.StateMachines[0];
        machine.Parameters.Add(new() { Name = "moving", Kind = AnimationParameterKind.Boolean });
        machine.Transitions[0].Conditions.Add(new() { Parameter = "moving", Comparison = AnimationComparison.IsTrue });
        _serializer.SaveDocument(path, original);

        if (packed)
        {
            using var archive = AssetsFile.LoadOrCreate(archivePath, null, false, register: false);
            archive.Add(AssetTypes.AnimationDefinition, path, entry);
            archive.Save();
            using var session = AnimationDocument.Open(archive, entry);
            using var bytes = new MemoryStream(session.SerializePacked());
            archive.Add(AssetTypes.AnimationDefinition, entry, bytes);
            archive.Save();
        }
        else
        {
            using var session = AnimationDocument.Open(path);
            path = Path.Combine(_root, "saved-as.gani");
            session.Save(path);
        }

        using var reopened = packed ? AssetsFile.LoadOrCreate(archivePath, null, false, register: false) : null;
        var saved = packed ? _serializer.LoadDocument(reopened!, entry) : _serializer.LoadDocument(path);
        Assert.Equal(_serializer.ToDocumentJson(original), _serializer.ToDocumentJson(saved));
        Assert.DoesNotContain("StateMachines", _serializer.ToDocumentJson(new() { Definitions = original.Definitions }));

        LoadMachine(); // Supply the external clip dependencies before materializing the edited document.
        if (packed)
            _serializer.LoadAllCycles(reopened!, entry);
        else
        {
            using var stream = File.OpenRead(path);
            _serializer.LoadAllCycles(stream);
            Assert.True(stream.CanRead);
        }

        var sprite = NewSprite();
        sprite.BindStateMachine(_animations.GetStateMachine("locomotion"));
        sprite.StateMachine!.SetBoolean("moving", true);
        At(1);
        Assert.Equal("Walk", sprite.CurrentState);
        Assert.Equal("rise", sprite.TileAnimator.CurrentCycle?.CycleKey);
    }

    [Fact]
    public void CycleOnlyWritesCannotDiscardMachineDataIncludingOnSaveAs()
    {
        var path = Path.Combine(_root, "movement.gani");
        var copy = Path.Combine(_root, "copy.gani");
        _serializer.SaveDocument(path, Locomotion());
        var original = File.ReadAllText(path);
        var members = _serializer.LoadAll(path);
        Assert.Throws<InvalidOperationException>(() => _serializer.SaveAll(copy, members));
        Assert.Throws<InvalidOperationException>(() => _serializer.Save(path, Cycle("replacement", CycleType.Simple, 3)));
        Assert.False(File.Exists(copy));
        Assert.Equal(original, File.ReadAllText(path));
    }

    [Fact]
    public void CycleOnlySaveAsDistinguishesMachineOnlyAndEmptyCycleDocuments()
    {
        var machineOnly = Locomotion();
        machineOnly.Definitions.Clear();
        var path = Path.Combine(_root, "movement.gani");
        var copy = Path.Combine(_root, "copy.gani");
        _serializer.SaveDocument(path, machineOnly);
        var members = _serializer.LoadAll(path);
        Assert.Empty(members);
        Assert.Throws<InvalidOperationException>(() => _serializer.SaveAll(copy, members));
        Assert.False(File.Exists(copy));

        _serializer.SaveDocument(path, new AnimationDefinitionDocument());
        _serializer.SaveAll(copy, _serializer.LoadAll(path));
        Assert.Empty(_serializer.LoadDocument(copy).Definitions);
    }

    [Fact]
    public void MachineOnlyDocumentRebasesExternalSourceWhenMoved()
    {
        var doc = Locomotion();
        doc.Definitions.Clear();
        var path = Path.Combine(_root, "movement.gani");
        var moved = Path.Combine(_root, "sub", "movement.gani");
        _serializer.SaveDocument(path, doc);
        _serializer.SaveDocument(moved, _serializer.LoadDocument(path));
        var saved = _serializer.LoadDocument(moved);
        Assert.Equal(Path.Combine("..", "postures.gani"), Assert.Single(saved.AnimationSources).GaniPath);
        Assert.Equal("locomotion", Assert.Single(saved.StateMachines).Key);
    }

    [Fact]
    public void RestartAndResumeGiveTheDisplayedFrameItsDurationAfterAHostPause()
    {
        var sprite = NewSprite();
        sprite.BindStateMachine(LoadMachine(), "Walk");
        At(.11);
        Assert.Equal(1, sprite.TileAnimator.CurrentCycle?.Sequence.CurrentFrameIdx);
        sprite.TileAnimator.StartAnimation();
        Assert.Equal(_sheet.GetFrame(2, 0), sprite.CurrentFrame);
        At(.15);
        sprite.PauseAnimation = true;
        EngineSimulationClock.SetTimerDrivenTick(100 * HighResTimer.TicksPerSecond);
        sprite.PauseAnimation = false;
        At(100.05);
        Assert.Equal(_sheet.GetFrame(2, 0), sprite.CurrentFrame);
        At(100.11);
        Assert.Equal(_sheet.GetFrame(3, 0), sprite.CurrentFrame);
    }

    [Fact]
    public void ValidationAndFailedMachineResolutionLeavePreviousRegistrationsIntact()
    {
        var previous = LoadMachine();
        Assert.True(_animations.TryGetRegisteredCycle("walk", out var oldWalk));
        var doc = Locomotion();
        var replacement = doc.StateMachines[0];
        replacement.Transitions[0].AnimationKeys = ["walk"];
        Assert.Contains(_serializer.ValidateDocument(doc), error => error.Contains("Simple") && error.Contains("walk"));
        replacement.Transitions[0].AnimationKeys = ["absent"];
        Assert.Contains("absent", Assert.Throws<InvalidDataException>(() => _serializer.ToAllCycles(doc)).Message);
        Assert.Same(previous, _animations.GetStateMachine("locomotion"));
        Assert.True(_animations.TryGetRegisteredCycle("walk", out var stillWalk));
        Assert.Same(oldWalk, stillWalk);

        replacement.States.Add(new() { Name = "iDLe" });
        replacement.DefaultState = "invalid";
        replacement.Transitions[0].From = "missing";
        var errors = _serializer.ValidateDocument(doc);
        Assert.Contains(errors, e => e.Contains("duplicate state"));
        Assert.Contains(errors, e => e.Contains("DefaultState"));
        Assert.Contains(errors, e => e.Contains("invalid transition"));
    }

    [Fact]
    public void AutomaticTransitionsEvaluateInPriorityThenDeclarationOrderAndOnlyConsumeWinningTriggers()
    {
        var definition = new AnimationStateMachineDefinition
        {
            Key = "door",
            DefaultState = "Closed",
            States = [new() { Name = "Closed" }, new() { Name = "Open" }, new() { Name = "Locked" }],
            Parameters =
            [
                new() { Name = "open", Kind = AnimationParameterKind.Trigger },
                new() { Name = "lock", Kind = AnimationParameterKind.Boolean },
                new() { Name = "distance", Kind = AnimationParameterKind.Number }
            ],
            Transitions =
            [
                new() { From = "Closed", To = "Open", Conditions = [new() { Parameter = "open", Comparison = AnimationComparison.Triggered }] },
                new() { From = "Closed", To = "Locked", Priority = 1, Conditions = [new() { Parameter = "lock", Comparison = AnimationComparison.IsTrue }] },
                new() { From = "Locked", To = "Open", Conditions =
                [
                    new() { Parameter = "open", Comparison = AnimationComparison.Triggered },
                    new() { Parameter = "distance", Comparison = AnimationComparison.Less, Value = 10 }
                ] },
                new() { From = "Open", To = "Closed", Conditions = [new() { Parameter = "open", Comparison = AnimationComparison.Triggered }] }
            ]
        };
        var rules = new AnimationStateMachine(definition);
        var sprite = NewSprite();
        var second = NewSprite();
        sprite.BindStateMachine(rules);
        second.BindStateMachine(rules);
        var instance = sprite.StateMachine!;
        Assert.Throws<ArgumentException>(() => instance.SetNumber("open", 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => instance.SetNumber("distance", double.NaN));
        instance.Trigger("open");
        instance.SetBoolean("lock", true);
        instance.SetNumber("distance", 100);
        At(1);
        Assert.Equal("Locked", sprite.CurrentState);
        Assert.Equal("Closed", second.CurrentState);
        instance.SetNumber("distance", 5);
        At(1);
        Assert.Equal("Locked", sprite.CurrentState);
        At(2);
        Assert.Equal("Open", sprite.CurrentState);
        At(3);
        Assert.Equal("Open", sprite.CurrentState);
        sprite.UnbindStateMachine();
        Assert.DoesNotContain(_animations.AnimatingTiles, tile => ReferenceEquals(tile, sprite));

        definition.Transitions[1].Priority = 0;
        sprite.BindStateMachine(new AnimationStateMachine(definition));
        sprite.StateMachine!.Trigger("open");
        sprite.StateMachine.SetBoolean("lock", true);
        At(4);
        Assert.Equal("Open", sprite.CurrentState);
    }

    public void Dispose()
    {
        foreach (var sprite in _sprites)
            SpriteManager.Instance.RemoveImmediately(sprite);

        _scene.Dispose();
        _animations.ClearCycles();
        _sheet.Dispose();
        Directory.Delete(_root, recursive: true);
        EngineSimulationClock.UseWallClock();
    }
}
