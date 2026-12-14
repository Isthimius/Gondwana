namespace Gondwana.Drawing.Animation;

/// <summary>One sprite's logical state and progress through its current transition.</summary>
public sealed class SpriteStateMachine
{
    private AnimationStateMachine.State _state;
    private Cycle[] _clips = [];
    private int _nextClip;
    // Numeric inputs keep their finite value. Boolean and trigger slots contain zero or one.
    private readonly double[] _parameters;
    private long? _evaluatedTick;
    private bool _stateCycleEnded;

    internal SpriteStateMachine(AnimationStateMachine definition, string? initialState, Frame bindingFrame, bool startAnimation)
    {
        BindingFrame = bindingFrame;
        StartOnBind = startAnimation;
        Activated = startAnimation;
        Definition = definition;
        _parameters = new double[definition.ParameterCount];
        _state = definition.GetState(initialState ?? definition.DefaultState);
    }

    internal Frame BindingFrame { get; }
    internal bool StartOnBind { get; }
    internal bool Activated { get; set; }
    internal bool EvaluatesAutomatically => Activated && Definition.HasAutomaticTransitions;

    /// <summary>Resolved machine shared by sprites bound to the same definition.</summary>
    public AnimationStateMachine Definition { get; }

    /// <summary>Accepted state, even while the animator is displaying a transition clip.</summary>
    public string CurrentState => _state.Name;

    /// <summary>True from the start of a transition clip until the last clip finishes or is interrupted.</summary>
    public bool IsTransitioning => _clips.Length != 0;

    /// <summary>Sets a boolean input on this sprite only.</summary>
    public void SetBoolean(string name, bool value) =>
        _parameters[Definition.ParameterIndex(name, AnimationParameterKind.Boolean)] = value ? 1 : 0;

    /// <summary>Sets a finite numeric input on this sprite only.</summary>
    public void SetNumber(string name, double value)
    {
        if (!double.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value));

        _parameters[Definition.ParameterIndex(name, AnimationParameterKind.Number)] = value;
    }

    /// <summary>Sets a trigger. Only the winning automatic transition consumes it.</summary>
    public void Trigger(string name) =>
        _parameters[Definition.ParameterIndex(name, AnimationParameterKind.Trigger)] = 1;

    internal bool Evaluate(long tick)
    {
        if (_evaluatedTick == tick)
            return false;

        _evaluatedTick = tick;

        return Advance(onlyCompletion: false);
    }

    internal bool CompleteStateCycle()
    {
        _stateCycleEnded = true;
        return Advance(onlyCompletion: true);
    }

    private bool Advance(bool onlyCompletion)
    {
        foreach (var edge in Definition.AutomaticEdges(_state))
        {
            bool atEnd = edge.Timing == AnimationTransitionTiming.OnCycleEnd;

            if ((onlyCompletion && !atEnd) || (atEnd && !_stateCycleEnded) || !Matches(edge))
                continue;

            foreach (var condition in edge.Conditions)
            {
                if (condition.Comparison == AnimationComparison.Triggered)
                    _parameters[condition.Parameter] = 0;
            }

            return SelectState(edge.Destination.Name);
        }

        return false;
    }

    private bool Matches(AnimationStateMachine.AutomaticEdge edge)
    {
        foreach (var condition in edge.Conditions)
        {
            if (!condition.Matches(_parameters[condition.Parameter]))
                return false;
        }

        return true;
    }

    internal bool SelectState(string name)
    {
        var next = Definition.GetState(name);

        if (ReferenceEquals(next, _state))
            return false;

        _stateCycleEnded = false;
        _clips = Definition.Transition(_state, next);
        _nextClip = 0;
        _state = next;
        return true;
    }

    internal Cycle? TakeNextCycle()
    {
        if (_nextClip < _clips.Length)
            return _clips[_nextClip++];

        CancelTransition();
        _stateCycleEnded = false;
        return _state.Cycle;
    }

    internal void CancelTransition()
    {
        _clips = [];
        _nextClip = 0;
    }
}
