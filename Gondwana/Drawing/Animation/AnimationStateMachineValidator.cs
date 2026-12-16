namespace Gondwana.Drawing.Animation;

internal static class AnimationStateMachineValidator
{
    internal static IEnumerable<string> Validate(AnimationStateMachineDefinition machine,
        IReadOnlyDictionary<string, CycleType>? cycles = null)
    {
        string label = $"State machine '{machine.Key}'";
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(machine.Key))
            yield return "State machine requires a nonblank Key.";

        foreach (var state in machine.States ?? [])
        {
            if (state is null || string.IsNullOrWhiteSpace(state.Name) || !names.Add(state.Name))
                yield return $"{label} has a missing or duplicate state name '{state?.Name}'.";

            if (state?.AnimationKey is { } key && string.IsNullOrWhiteSpace(key))
                yield return $"{label}, state '{state.Name}' requires a nonblank AnimationKey or null.";
        }

        if (!names.Contains(machine.DefaultState))
            yield return $"{label} requires a DefaultState from its States ('{machine.DefaultState}').";

        var parameters = new Dictionary<string, AnimationParameterKind>(StringComparer.OrdinalIgnoreCase);

        foreach (var parameter in machine.Parameters ?? [])
        {
            if (parameter is null || string.IsNullOrWhiteSpace(parameter.Name) || !Enum.IsDefined(parameter.Kind) ||
                !parameters.TryAdd(parameter.Name, parameter.Kind))
                yield return $"{label} has an invalid or duplicate parameter '{parameter?.Name}'.";
        }

        var destinations = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var transition in machine.Transitions ?? [])
        {
            if (transition is null || !names.Contains(transition.From) || !names.Contains(transition.To))
            {
                yield return $"{label} has an invalid transition '{transition?.From}' to '{transition?.To}'.";
                continue;
            }

            if (!destinations.TryGetValue(transition.From, out var targets))
                destinations.Add(transition.From, targets = new(StringComparer.OrdinalIgnoreCase));

            string edge = $"{label}, transition '{transition.From}' to '{transition.To}'";

            if (!Enum.IsDefined(transition.Timing))
                yield return $"{edge} has an unsupported transition timing.";

            if (transition.Timing == AnimationTransitionTiming.OnCycleEnd)
            {
                var state = machine.States!.First(s => s is not null && StringComparer.OrdinalIgnoreCase.Equals(s.Name, transition.From));

                if (state.AnimationKey is not { } key || (cycles is not null && cycles.TryGetValue(key, out var type) && type != CycleType.Simple))
                    yield return $"{edge} requires a Simple cycle on its source state.";
            }

            if (!targets.Add(transition.To))
                yield return $"{edge} is duplicated. Remove one copy or choose a different source or destination state.";

            foreach (var condition in transition.Conditions ?? [])
            {
                if (condition is null || string.IsNullOrWhiteSpace(condition.Parameter) ||
                    !parameters.TryGetValue(condition.Parameter, out var kind) ||
                    !Enum.IsDefined(condition.Comparison) || kind != condition.RequiredKind)
                    yield return $"{edge} has an unknown parameter or incompatible comparison on '{condition?.Parameter}'.";
                else if (kind == AnimationParameterKind.Number
                    ? condition.Value is not { } value || !double.IsFinite(value)
                    : condition.Value.HasValue)
                    yield return $"{edge}, parameter '{condition.Parameter}' has an invalid comparison value.";
            }

            foreach (string key in transition.AnimationKeys ?? [])
            {
                if (string.IsNullOrWhiteSpace(key))
                    yield return $"{edge} contains a blank animation key.";
                else if (cycles is not null && cycles.TryGetValue(key, out var cycleType) && cycleType != CycleType.Simple)
                    yield return $"{edge} requires a Simple one-shot cycle, but '{key}' is {cycleType}.";
            }
        }
    }
}
