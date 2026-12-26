using Gondwana.Assets;

namespace Gondwana.Tooling.Assets;

/// <summary>One declared dependency. The requested and actual provider identities can differ.</summary>
public sealed record AssetPackRequirement(
    AssetPackProvider Consumer,
    AssetPackProvider Requested,
    AssetPackProvider? Found,
    ReferenceProblemKind? Problem,
    string Status);

public sealed partial class DefinitionReferenceDiscovery
{
    private Dictionary<string, AssetPackManifest>? _manifests;

    /// <summary>Direct pack declarations in a saved diagnostic snapshot, separate from physical references.</summary>
    public IReadOnlyList<AssetPackRequirement> PackRequirements { get; private set; } = [];

    private void InspectManifest(string path, AssetsFile archive)
    {
        try
        {
            if (AssetPackManifest.Read(archive) is { } manifest)
                _manifests!.Add(path, manifest);
        }
        catch (InvalidDataException error)
        {
            _problems.Add(new(new AssetLocation(AssetTypes.Misc, path), error.Message));
        }
    }

    // Inspect the scoped inventory before a reference walk can introduce outside archives.
    // Use the same sibling filename as AssetPackValidator. A copy elsewhere cannot satisfy a pin.
    private void ResolvePackRequirements()
    {
        var manifests = _manifests;
        _manifests = null;

        if (IsCancelled || manifests is not { Count: > 0 })
            return;

        var results = new List<AssetPackRequirement>();
        var failures = new Dictionary<string, ReferenceProblemKind>(Paths);

        foreach (var issue in _problems)
            if (issue.SourceResource is { } source)
                failures.TryAdd(source.Location.Path, issue.Kind);

        foreach (var (path, manifest) in manifests)
        {
            var consumer = new AssetPackProvider(manifest.Id, manifest.Version, path);

            foreach (var dependency in manifest.Dependencies)
            {
                if (_cancellation.IsCancellationRequested)
                {
                    IsCancelled = true;
                    break;
                }

                var candidate = Path.Combine(Path.GetDirectoryName(path)!, dependency.Id + ".gaf");
                var requested = new AssetPackProvider(dependency.Id, dependency.Version, candidate);
                var requirement = Resolve(consumer, requested);
                results.Add(requirement);

                if (requirement.Problem is { } problem)
                {
                    var message = $"'{manifest.Id}' requires '{dependency.Id}' {dependency.Version}. " +
                        $"{requirement.Status} at {candidate}.";
                    _problems.Add(new(new AssetLocation(AssetTypes.Misc, path), message, kind: problem));
                }
            }

            if (IsCancelled)
                break;
        }

        PackRequirements = results.AsReadOnly();

        AssetPackRequirement Resolve(AssetPackProvider consumer, AssetPackProvider requested)
        {
            if (failures.TryGetValue(requested.Path, out var kind))
            {
                string status = kind == ReferenceProblemKind.Authentication ? "Locked provider" : "Unavailable provider";
                return new(consumer, requested, null, kind, status);
            }

            if (!manifests.TryGetValue(requested.Path, out var provider))
            {
                if (Archives.ContainsKey(requested.Path))
                    return new(consumer, requested, null, ReferenceProblemKind.Invalid, "Missing pack manifest");

                if (!IsWithinScope(new(AssetTypes.Misc, requested.Path)))
                    return new(consumer, requested, null, ReferenceProblemKind.Inaccessible, "Outside scan scope");

                return new(consumer, requested, null, ReferenceProblemKind.Missing, "Missing provider");
            }

            var found = new AssetPackProvider(provider.Id, provider.Version, requested.Path);

            if (provider.Id != requested.Id || provider.Version != requested.Version)
            {
                string mismatch = provider.Id != requested.Id ? "ID mismatch" : "Version mismatch";
                return new(consumer, requested, found, ReferenceProblemKind.Invalid, $"{mismatch}, found '{provider.Id}' {provider.Version}");
            }

            return new(consumer, requested, found, null, $"Resolved {provider.Version}");
        }
    }
}
