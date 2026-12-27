using Gondwana.Assets;
using Gondwana.Drawing.Animation;

namespace Gondwana.Tooling.Assets;

internal sealed partial class SemanticPackPlan
{
    private Func<AssetLocation?, AssetTypes, string?, string, bool, Entry?>? _referenceResolver;
    private bool _discovering;
    private string _referenceMember = "";
    private Action<Exception>? _discoveryProblem;
    private Action<string, string, string>? _externalReference;

    /// <summary>Uses the existing typed format handlers to resolve and report physical dependencies.</summary>
    /// <param name="owner">Containing document location.</param>
    /// <param name="bytes">Original bytes.</param>
    /// <param name="resolve">Exact physical or unique logical resolver.</param>
    /// <param name="observe">Receives each resolved dependency.</param>
    /// <param name="cancellation">Cancellation token.</param>
    /// <param name="failed">Optional diagnostic receiver for inspection that continues past unresolved references.</param>
    /// <param name="external">Optional observer for URI references, which are never fetched.</param>
    /// <param name="resolvedMachine">Receives the referring member and the exact GANI machine selected for it.</param>
    /// <returns>The validated authoring document with inferred source metadata, if native.</returns>
    internal static PackDefinitionDocument? Discover(
        AssetLocation owner,
        byte[] bytes,
        Func<AssetLocation?, AssetTypes, string?, bool, (AssetLocation Location, byte[] Bytes)> resolve,
        Action<DefinitionReference> observe,
        CancellationToken cancellation,
        Action<DefinitionReference?, Exception>? failed = null,
        Action<string, string, string>? external = null,
        Action<string, AnimationStateMachineDefinition>? resolvedMachine = null)
    {
        var plan = new SemanticPackPlan(
            Path.GetDirectoryName(owner.Path)!,
            owner.Path,
            null,
            false,
            true,
            cancellation);

        var entry = ReadEntry(owner, owner, bytes);
        entry.Document?.Validate(owner.ToString());

        if (failed is not null)
            plan._discoveryProblem = error => failed(null, error);

        plan._externalReference = external;

        plan._referenceResolver = (
            location, type, selector,
            label, stateMachine) =>
        {
            DefinitionReference? reference = location is null
                ? null
                : new(
                    owner,
                    plan._referenceMember,
                    location,
                    selector,
                    label);

            try
            {
                var resolved = resolve(location, type, selector, stateMachine);

                reference = new(
                    owner,
                    plan._referenceMember,
                    resolved.Location,
                    selector,
                    label);

                var target = ReadEntry(resolved.Location, resolved.Location, resolved.Bytes);
                target.Document?.Validate(resolved.Location.ToString());

                if (selector is not null && !Contains(target, selector, stateMachine))
                    throw new ReferenceInspectionException(
                        ReferenceProblemKind.Missing,
                        $"Missing logical member '{selector}' in {resolved.Location}.");

                observe(reference);

                // A cycle can share a key with a machine. Keep the typed match and the authored source.
                if (stateMachine && selector is not null && resolvedMachine is not null)
                {
                    var machine = target.Document!.Members().Select(item => item.Member)
                        .OfType<AnimationStateMachineDefinition>()
                        .Single(item => string.Equals(item.Key, selector, StringComparison.OrdinalIgnoreCase));
                    resolvedMachine(plan._referenceMember, machine);
                }

                return target;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (failed is null)
                    throw new InvalidDataException($"{label}: {ex.Message}", ex);

                failed(reference, ex);
                return null;
            }
        };

        plan._discovering = true;
        plan.Analyze(entry);
        return entry.Document;
    }
}
