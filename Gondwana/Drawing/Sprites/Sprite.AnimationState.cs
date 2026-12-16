using Gondwana.Drawing.Animation;
using Gondwana.Timers;

namespace Gondwana.Drawing.Sprites;

public partial class Sprite
{
    private IReadOnlyList<string> _localStates = Array.Empty<string>();
    private string? _localState;

    /// <summary>Occurs when the sprite accepts a different logical state, including automatic transitions.</summary>
    /// <remarks>State names are compared case-insensitively. Transition clips play after the notification.</remarks>
    public event Action<SpriteStateChangedEventArgs>? StateChanged;

    /// <summary>This sprite's independent state-machine instance, if bound.</summary>
    public SpriteStateMachine? StateMachine { get; private set; }

    /// <summary>The accepted logical state, including while its transition is playing.</summary>
    public string? CurrentState => StateMachine?.CurrentState ?? _localState;

    /// <summary>The valid local state names, or the states supplied by the bound machine.</summary>
    public IReadOnlyList<string> ValidStates => StateMachine?.Definition.ValidStates ?? _localStates;

    /// <summary>Configures local states. Keep the current state, or supply its replacement when removing it.</summary>
    public void ConfigureStates(IEnumerable<string> states, string? initialState = null)
    {
        ArgumentNullException.ThrowIfNull(states);
        ObjectDisposedException.ThrowIf(IsDisposed || _pendingDispose, this);

        if (StateMachine is not null)
            throw new InvalidOperationException("Unbind the state machine before configuring local states.");

        var names = states.ToArray();
        var selected = initialState ?? _localState ?? names.FirstOrDefault();
        var error = ValidateStateConfiguration(null, null, names, selected);

        if (error is not null)
            throw new ArgumentException(error, nameof(states));

        string? previousState = _localState;
        _localState = names.FirstOrDefault(name => StringComparer.OrdinalIgnoreCase.Equals(name, selected));
        _localStates = Array.AsReadOnly(names);
        RaiseStateChanged(previousState);
    }

    internal void RaiseStateChanged(string? previousState)
    {
        string? currentState = CurrentState;

        if (!StringComparer.OrdinalIgnoreCase.Equals(previousState, currentState))
            StateChanged?.Invoke(new SpriteStateChangedEventArgs(this, previousState, currentState));
    }

    internal static string? ValidateStateConfiguration(string? machineKey, string? cycleKey,
        IReadOnlyList<string>? names, string? current, bool allowInheritedStates = false)
    {
        if (machineKey is not null && string.IsNullOrWhiteSpace(machineKey))
            return "AnimationStateMachineKey cannot be blank.";

        if (machineKey is not null && cycleKey is not null)
            return "AnimationStateMachineKey and AnimationKey cannot both be assigned.";

        if (machineKey is not null && names is { Count: > 0 })
            return "A bound state machine supplies ValidStates.";

        if (current is not null && string.IsNullOrWhiteSpace(current))
            return "CurrentState cannot be blank.";

        if (names is { Count: > 0 })
        {
            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var name in names)
            {
                if (string.IsNullOrWhiteSpace(name) || !unique.Add(name))
                    return $"Invalid or duplicate ValidStates name '{name}'.";
            }

            if (current is not null && !unique.Contains(current))
                return $"CurrentState '{current}' is absent from ValidStates.";
        }
        else if (current is not null && machineKey is null && !allowInheritedStates)
            return $"CurrentState '{current}' requires ValidStates or AnimationStateMachineKey.";

        return null;
    }

    /// <summary>Binds a machine and starts the selected state, or its default. Initial binding skips transition clips.</summary>
    public void BindStateMachine(AnimationStateMachine machine, string? initialState = null)
        => BindStateMachine(machine, initialState, startAnimation: true);

    /// <summary>Binds a machine, optionally deferring visual playback and automatic evaluation until started.</summary>
    public void BindStateMachine(AnimationStateMachine machine, string? initialState, bool startAnimation)
        => BindStateMachine(machine, initialState, CurrentFrame, startAnimation, startAnimation);

    private void BindStateMachine(AnimationStateMachine machine, string? initialState, Frame bindingFrame, bool startOnBind, bool activate)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ObjectDisposedException.ThrowIf(IsDisposed || _pendingDispose, this);
        string? previousState = CurrentState;
        StateMachine = new SpriteStateMachine(machine, initialState, bindingFrame, startOnBind) { Activated = activate };
        _localState = null;
        _localStates = Array.Empty<string>();
        var cycle = activate ? StateMachine.TakeNextCycle() : null;
        TileAnimator.PlayStateChange(this, previousState, cycle, EngineSimulationClock.GetCurrentTick());
    }

    /// <summary>Accepts any valid state. An interruption uses the last accepted state as the source of the new edge.</summary>
    /// <returns>False when the sprite is already in that state.</returns>
    public bool SetState(string name)
    {
        ObjectDisposedException.ThrowIf(IsDisposed || _pendingDispose, this);
        string? previousState = CurrentState;

        if (StateMachine is not { } machine)
        {
            var selected = _localStates.FirstOrDefault(state => StringComparer.OrdinalIgnoreCase.Equals(state, name))
                ?? throw new ArgumentException($"Unknown local sprite state '{name}'.", nameof(name));

            if (selected == _localState)
                return false;

            _localState = selected;
            RaiseStateChanged(previousState);
            return true;
        }

        if (!machine.SelectState(name))
            return false;

        machine.Activated = true;
        TileAnimator.PlayStateChange(this, previousState, machine.TakeNextCycle(), EngineSimulationClock.GetCurrentTick());
        return true;
    }

    /// <summary>Releases the binding, stops playback, and retains the displayed frame.</summary>
    public void UnbindStateMachine()
    {
        if (StateMachine is not { } machine)
            return;

        ClearStateBinding();
        TileAnimator.PlayStateChange(this, machine.CurrentState, null, EngineSimulationClock.GetCurrentTick());
    }

    internal void ClearStateBinding() => StateMachine = null;
}
