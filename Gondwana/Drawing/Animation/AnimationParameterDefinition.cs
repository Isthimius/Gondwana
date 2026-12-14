using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace Gondwana.Drawing.Animation;

/// <summary>The three kinds of per-sprite input available to automatic transitions.</summary>
[JsonConverter(typeof(StringEnumConverter))]
public enum AnimationParameterKind
{
    Boolean,
    Number,
    Trigger
}

/// <summary>A typed input. Numbers initially equal zero, booleans and one-shot triggers start false.</summary>
public sealed class AnimationParameterDefinition
{
    public string Name { get; set; } = string.Empty;
    public AnimationParameterKind Kind { get; set; }
}

/// <summary>A comparison applied to one parameter. Numeric operators require a finite Value.</summary>
[JsonConverter(typeof(StringEnumConverter))]
public enum AnimationComparison
{
    IsTrue,
    IsFalse,
    Triggered,
    Equal,
    NotEqual,
    Less,
    LessOrEqual,
    Greater,
    GreaterOrEqual
}

/// <summary>One condition on an automatic edge. All conditions must match.</summary>
public sealed class AnimationConditionDefinition
{
    public string Parameter { get; set; } = string.Empty;
    public AnimationComparison Comparison { get; set; }
    public double? Value { get; set; }

    /// <summary>Tests a numeric input, or a Boolean or trigger encoded as zero or one, using the runtime comparison.</summary>
    public bool MatchesInput(double input) =>
        new AnimationStateMachine.Condition(0, Comparison, Value ?? 0).Matches(input);

    internal AnimationParameterKind RequiredKind => Comparison switch
    {
        AnimationComparison.IsTrue or AnimationComparison.IsFalse => AnimationParameterKind.Boolean,
        AnimationComparison.Triggered => AnimationParameterKind.Trigger,
        _ => AnimationParameterKind.Number
    };
}
