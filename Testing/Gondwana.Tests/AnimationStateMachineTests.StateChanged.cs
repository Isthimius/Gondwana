using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Sprites;

namespace Gondwana.Tests;

public sealed partial class AnimationStateMachineTests
{
    [Fact]
    public void LocalStatesAndBindingsReportEachLogicalChangeOnce()
    {
        var sprite = NewSprite();
        var changes = new List<(string? Previous, string? Current)>();
        sprite.StateChanged += e =>
        {
            Assert.Same(sprite, e.Sprite);
            Assert.Equal(e.CurrentState, sprite.CurrentState);
            changes.Add((e.PreviousState, e.CurrentState));
        };

        sprite.ConfigureStates(["Idle", "Walk"]);
        Assert.False(sprite.SetState("IDLE"));
        Assert.True(sprite.SetState("walk"));
        sprite.ConfigureStates(["IDLE", "WALK"]);
        Assert.Throws<ArgumentException>(() => sprite.SetState("missing"));
        var machine = LoadMachine();
        sprite.BindStateMachine(machine, "walk", startAnimation: false);
        Assert.Throws<ArgumentException>(() => sprite.BindStateMachine(machine, "missing"));
        sprite.BindStateMachine(machine, "hurt", startAnimation: false);
        sprite.UnbindStateMachine();
        sprite.UnbindStateMachine();
        Assert.Equal([(null, "Idle"), ("Idle", "Walk"), ("Walk", "Hurt"), ("Hurt", null)], changes);
    }

    [Fact]
    public void StateChangePrecedesTheFirstTransitionClipAndIsSilentBetweenClips()
    {
        var sprite = NewSprite();
        sprite.BindStateMachine(LoadMachine());
        var events = new List<string>();
        sprite.StateChanged += e =>
        {
            Assert.True(sprite.StateMachine!.IsTransitioning);
            events.Add($"{e.PreviousState} to {e.CurrentState}");
        };
        sprite.TileAnimator.Started += e => events.Add(e.Animator.CurrentCycle.CycleKey);

        Assert.True(sprite.SetState("Walk"));
        Assert.False(sprite.SetState("WALK"));
        Assert.Equal(["Idle to Walk", "rise"], events);
        At(.41);
        At(.51);
        Assert.Equal(["Idle to Walk", "rise", "step", "walk"], events);
    }

    [Fact]
    public void TriggerAndCycleCompletionNotifyOnlyTheAffectedSpriteEvenForASharedCycle()
    {
        var strike = new Cycle(new FrameSequence(_sheet.GetFrame(0, 0)), .1, "strike");
        var machine = new AnimationStateMachine(new()
        {
            Key = "fighter",
            DefaultState = "idle",
            States =
            [
                new() { Name = "idle", AnimationKey = strike.CycleKey },
                new() { Name = "attack", AnimationKey = strike.CycleKey }
            ],
            Parameters = [new() { Name = "attackPressed", Kind = AnimationParameterKind.Trigger }],
            Transitions =
            [
                new()
                {
                    From = "idle", To = "attack",
                    Conditions = [new() { Parameter = "attackPressed", Comparison = AnimationComparison.Triggered }]
                },
                new() { From = "attack", To = "idle", Timing = AnimationTransitionTiming.OnCycleEnd }
            ]
        });
        var first = NewSprite();
        var second = NewSprite();
        first.BindStateMachine(machine);
        second.BindStateMachine(machine);
        var changes = new List<SpriteStateChangedEventArgs>();
        first.StateChanged += changes.Add;
        second.StateChanged += changes.Add;

        first.StateMachine!.Trigger("attackPressed");
        Assert.Empty(changes);
        At(1);
        Assert.Equal("attack", Assert.Single(changes).CurrentState);
        At(1.11);
        At(2);
        Assert.All(changes, e => Assert.Same(first, e.Sprite));
        Assert.Equal([("idle", "attack"), ("attack", "idle")], changes.Select(e => (e.PreviousState, e.CurrentState)));
    }

    [Fact]
    public void AStateRequestedByTheHandlerTakesPrecedenceOverPendingPlayback()
    {
        var sprite = NewSprite();
        sprite.BindStateMachine(LoadMachine());
        var started = new List<string>();
        var changes = new List<(string?, string?)>();
        sprite.TileAnimator.Started += e => started.Add(e.Animator.CurrentCycle.CycleKey);
        sprite.StateChanged += e =>
        {
            changes.Add((e.PreviousState, e.CurrentState));

            if (e.CurrentState == "Walk")
                e.Sprite.SetState("Hurt");
        };

        Assert.True(sprite.SetState("Walk"));
        Assert.Equal([("Idle", "Walk"), ("Walk", "Hurt")], changes);
        Assert.Equal(["step"], started);
        Assert.Equal("Hurt", sprite.CurrentState);
        Assert.Equal("step", sprite.TileAnimator.CurrentCycle.CycleKey);
    }

    [Fact]
    public void AThrowingStateHandlerLeavesPlaybackOnTheAcceptedState()
    {
        var sprite = NewSprite();
        sprite.BindStateMachine(LoadMachine());
        sprite.StateChanged += _ => throw new InvalidOperationException("handler failed");

        Assert.Throws<InvalidOperationException>(() => sprite.SetState("Walk"));
        Assert.Equal("Walk", sprite.CurrentState);
        Assert.Equal("rise", sprite.TileAnimator.CurrentCycle.CycleKey);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DetachingForStandalonePlaybackHonorsARebindInTheHandler(bool start)
    {
        var sprite = NewSprite();
        var machine = LoadMachine();
        sprite.BindStateMachine(machine, "Walk");
        var changes = new List<(string?, string?)>();
        var started = new List<string>();
        sprite.TileAnimator.Started += e => started.Add(e.Animator.CurrentCycle.CycleKey);
        sprite.StateChanged += e =>
        {
            changes.Add((e.PreviousState, e.CurrentState));

            if (e.CurrentState is null)
            {
                sprite.BindStateMachine(machine, "Walk");
                At(.11);
            }
        };

        if (start)
            sprite.TileAnimator.StartAnimation("rest");
        else
            sprite.TileAnimator.CurrentCycle = _animations.GetCycle("rest");

        Assert.Equal([("Walk", null), (null, "Walk")], changes);
        Assert.Equal(["walk"], started);
        Assert.Equal("Walk", sprite.CurrentState);
        Assert.Equal("walk", sprite.TileAnimator.CurrentCycle.CycleKey);
        Assert.Equal(1, sprite.TileAnimator.CurrentCycle.Sequence.CurrentFrameIdx);
    }
}
