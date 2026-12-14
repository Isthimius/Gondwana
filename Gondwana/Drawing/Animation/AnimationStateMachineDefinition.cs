namespace Gondwana.Drawing.Animation;

/// <summary>Reusable named sprite states and directed transitions. Cycle references are logical keys.</summary>
public sealed class AnimationStateMachineDefinition
{
    internal Gondwana.Serialization.DefinitionLoadStamp? LoadStamp { get; set; }

    /// <summary>Distinct cycle keys used for state playback and transition clips.</summary>
    public IEnumerable<string> ReferencedCycleKeys() =>
        States.Select(state => state.AnimationKey).OfType<string>()
            .Concat(Transitions.SelectMany(transition => transition.AnimationKeys))
            .Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>Logical identity of the machine.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Initial state when the caller does not select one.</summary>
    public string DefaultState { get; set; } = string.Empty;

    /// <summary>Valid states, in authoring order.</summary>
    public List<AnimationStateDefinition> States { get; set; } = [];

    /// <summary>Optional typed inputs for automatic state selection.</summary>
    public List<AnimationParameterDefinition> Parameters { get; set; } = [];

    /// <summary>Optional clips between states. A missing edge switches directly to the destination.</summary>
    public List<AnimationTransitionDefinition> Transitions { get; set; } = [];
}

/// <summary>A logical sprite state with an optional cycle. An unmapped state retains the displayed frame.</summary>
public sealed class AnimationStateDefinition
{
    /// <summary>Name local to this machine.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Logical cycle to play while in this state.</summary>
    public string? AnimationKey { get; set; }
}

/// <summary>Specifies when a state machine evaluates this transition.</summary>
[Newtonsoft.Json.JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
public enum AnimationTransitionTiming
{
    /// <summary>Evaluate when conditions are present. An edge without conditions is for direct state requests.</summary>
    Conditional,

    /// <summary>Evaluate every update, including when there are no conditions.</summary>
    Automatic,

    /// <summary>Evaluate when the source state's one-shot cycle completes.</summary>
    OnCycleEnd
}

/// <summary>A directed transition whose finite clips run once in the declared order.</summary>
public sealed class AnimationTransitionDefinition
{
    /// <summary>Whether a one-shot frame duration spans at least one representable engine tick.</summary>
    public static bool IsPlayableDuration(double seconds)
    {
        double ticks = seconds * Timers.HighResTimer.TicksPerSecond;
        return double.IsFinite(ticks) && ticks >= 1 && ticks < long.MaxValue;
    }

    /// <summary>Previously accepted logical state.</summary>
    public string From { get; set; } = string.Empty;

    /// <summary>New logical state.</summary>
    public string To { get; set; } = string.Empty;

    /// <summary>Higher priority wins. Equal priorities use authored order.</summary>
    public int Priority { get; set; }

    /// <summary>Evaluation timing. The default retains conditional transitions and direct state requests.</summary>
    [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
    public AnimationTransitionTiming Timing { get; set; }

    /// <summary>Inputs that must all match for automatic selection. Direct requests can always select any valid state.</summary>
    public List<AnimationConditionDefinition> Conditions { get; set; } = [];

    /// <summary>Ordered logical cycle keys. An empty list selects the destination cycle immediately.</summary>
    public List<string> AnimationKeys { get; set; } = [];
}
