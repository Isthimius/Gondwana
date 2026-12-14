namespace Gondwana.Drawing.Animation;

/// <summary>Resolved, shareable animation state machine. Each sprite has its own current state, transition index and frame cursor.</summary>
public sealed class AnimationStateMachine
{
    internal sealed record State(string Name, Cycle? Cycle);

    internal readonly record struct Condition(int Parameter, AnimationComparison Comparison, double Value)
    {
        internal bool Matches(double input) => Comparison switch
        {
            AnimationComparison.IsTrue or AnimationComparison.Triggered => input == 1,
            AnimationComparison.IsFalse => input == 0,
            AnimationComparison.Equal => input == Value,
            AnimationComparison.NotEqual => input != Value,
            AnimationComparison.Less => input < Value,
            AnimationComparison.LessOrEqual => input <= Value,
            AnimationComparison.Greater => input > Value,
            AnimationComparison.GreaterOrEqual => input >= Value,
            _ => false
        };
    }

    internal sealed record AutomaticEdge(State Destination, Condition[] Conditions, int Priority, AnimationTransitionTiming Timing);

    private readonly Dictionary<string, (int Index, AnimationParameterKind Kind)> _parameters = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<State, AutomaticEdge[]> _automatic = [];
    private readonly Dictionary<string, State> _states = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(State From, State To), Cycle[]> _transitions = [];

    /// <summary>Compiles the definition against the cycles currently registered with the animation manager.</summary>
    public AnimationStateMachine(AnimationStateMachineDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var errors = AnimationStateMachineValidator.Validate(definition).ToArray();

        if (errors.Length > 0)
            throw new InvalidDataException(string.Join(Environment.NewLine, errors));

        Key = definition.Key;

        foreach (var state in definition.States)
        {
            var cycle = state.AnimationKey is null ? null : ResolveCycle(state.AnimationKey, $"state '{state.Name}'");
            _states.Add(state.Name, new(state.Name, cycle));
        }

        DefaultState = _states[definition.DefaultState].Name;
        ValidStates = Array.AsReadOnly(_states.Keys.ToArray());

        foreach (var parameter in definition.Parameters ?? [])
            _parameters.Add(parameter.Name, (_parameters.Count, parameter.Kind));

        var automatic = new List<(State From, AutomaticEdge Edge)>();

        foreach (var edge in definition.Transitions ?? [])
        {
            string label = $"transition '{edge.From}' to '{edge.To}'";
            var clips = (edge.AnimationKeys ?? []).Select(key => ResolveCycle(key, label)).ToArray();

            foreach (var clip in clips)
            {
                if (clip.Sequence.SequenceCycleType != CycleType.Simple)
                    throw new InvalidDataException($"Machine '{Key}', {label} requires a Simple cycle for '{clip.CycleKey}'.");

                ValidateFrameDurations(clip, label);
            }

            var from = _states[edge.From];
            var to = _states[edge.To];
            _transitions.Add((from, to), clips);

            if (edge.Timing == AnimationTransitionTiming.OnCycleEnd)
            {
                if (from.Cycle is not { } sourceCycle || sourceCycle.Sequence.SequenceCycleType != CycleType.Simple)
                    throw new InvalidDataException($"Machine '{Key}', {label} requires a Simple source state cycle.");

                ValidateFrameDurations(sourceCycle, label);
            }

            if ((edge.Timing != AnimationTransitionTiming.Conditional || edge.Conditions is { Count: > 0 }) && from != to)
            {
                var conditions = (edge.Conditions ?? []).Select(condition =>
                    new Condition(_parameters[condition.Parameter].Index, condition.Comparison, condition.Value ?? 0)).ToArray();
                automatic.Add((from, new(to, conditions, edge.Priority, edge.Timing)));
            }
        }

        foreach (var group in automatic.GroupBy(pair => pair.From))
            _automatic.Add(group.Key, group.Select(pair => pair.Edge).OrderByDescending(edge => edge.Priority).ToArray());
    }

    internal Gondwana.Serialization.DefinitionProvenance? DefinitionProvenance { get; set; }

    internal bool HasAutomaticTransitions => _automatic.Count != 0;
    internal int ParameterCount => _parameters.Count;

    internal int ParameterIndex(string name, AnimationParameterKind kind) =>
        name is not null && _parameters.TryGetValue(name, out var parameter) && parameter.Kind == kind ? parameter.Index :
            throw new ArgumentException($"Machine '{Key}' has no {kind} parameter '{name}'.", nameof(name));

    internal AutomaticEdge[] AutomaticEdges(State state) => _automatic.GetValueOrDefault(state) ?? [];

    /// <summary>Logical identity of this machine.</summary>
    public string Key { get; }

    /// <summary>Initial state used when binding without an explicit selection.</summary>
    public string DefaultState { get; }

    /// <summary>Names in the authored order. Lookup is case-insensitive.</summary>
    public IReadOnlyList<string> ValidStates { get; }

    internal State GetState(string name) =>
        name is not null && _states.TryGetValue(name, out var state) ? state :
            throw new ArgumentException($"Machine '{Key}' has no state '{name}'.", nameof(name));

    internal Cycle[] Transition(State from, State to) =>
        _transitions.TryGetValue((from, to), out var clips) ? clips : [];

    private void ValidateFrameDurations(Cycle cycle, string context)
    {
        for (int i = 0; i < cycle.Sequence.FrameCount; i++)
        {
            double seconds = cycle.Sequence.GetDurationSeconds(i) ?? cycle.ThrottleTime;

            if (!AnimationTransitionDefinition.IsPlayableDuration(seconds))
                throw new InvalidDataException($"Machine '{Key}', {context}, cycle '{cycle.CycleKey}' frame {i} requires a positive playable duration.");
        }
    }

    private Cycle ResolveCycle(string key, string context)
    {
        // Keep a snapshot of the frame sequence and its timings. Playback clones it for each sprite.
        var cycle = AnimationManager.Instance.GetCycle(key);

        if (cycle is null || cycle.Sequence.FrameCount == 0)
            throw new InvalidDataException($"Machine '{Key}', {context} requires registered, nonempty cycle '{key}'.");

        return cycle;
    }
}
