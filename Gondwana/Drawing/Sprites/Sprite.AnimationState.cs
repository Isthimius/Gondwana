using Gondwana.Drawing.Animation;
using Gondwana.Timers;

namespace Gondwana.Drawing.Sprites;

public partial class Sprite
{
    /// <summary>This sprite's independent state-machine instance, if bound.</summary>
    public SpriteStateMachine? StateMachine { get; private set; }

    /// <summary>The accepted logical state, including while its transition is playing.</summary>
    public string? CurrentState => StateMachine?.CurrentState;

    /// <summary>The names available from this sprite's machine.</summary>
    public IReadOnlyList<string> ValidStates => StateMachine?.Definition.ValidStates ?? Array.Empty<string>();

    /// <summary>Binds a machine and starts the selected state, or its default. Initial binding skips transition clips.</summary>
    public void BindStateMachine(AnimationStateMachine machine, string? initialState = null)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ObjectDisposedException.ThrowIf(IsDisposed || _pendingDispose, this);
        StateMachine = new SpriteStateMachine(machine, initialState);
        TileAnimator.PlayStateCycle(StateMachine.TakeNextCycle(), EngineSimulationClock.GetCurrentTick());
    }

    /// <summary>Accepts any valid state. An interruption uses the last accepted state as the source of the new edge.</summary>
    /// <returns>False when the sprite is already in that state.</returns>
    public bool SetState(string name)
    {
        ObjectDisposedException.ThrowIf(IsDisposed || _pendingDispose, this);
        var machine = StateMachine ?? throw new InvalidOperationException("Bind an animation state machine first.");

        if (!machine.SelectState(name))
            return false;

        TileAnimator.PlayStateCycle(machine.TakeNextCycle(), EngineSimulationClock.GetCurrentTick());
        return true;
    }

    /// <summary>Releases the binding, stops playback, and retains the displayed frame.</summary>
    public void UnbindStateMachine()
    {
        if (StateMachine is null)
            return;

        ClearStateBinding();
        TileAnimator.PlayStateCycle(null, EngineSimulationClock.GetCurrentTick());
    }

    internal void ClearStateBinding() => StateMachine = null;
}
