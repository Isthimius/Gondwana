namespace Gondwana.Assets;

/// <summary>Validates a selected set of manifests and orders providers before consumers without loading any assets.</summary>
public static class AssetPackLoadOrder
{
    /// <summary>Orders a closed set of packs with exact versions and a stable ID tie-breaker.</summary>
    /// <remarks>Every selected pack must be present once. The caller supplies the archives and chooses the scene.</remarks>
    /// <exception cref="InvalidDataException">A dependency is missing, incompatible, repeated or cyclic.</exception>
    public static IReadOnlyList<AssetPackManifest> Resolve(IEnumerable<AssetPackManifest> packs)
    {
        ArgumentNullException.ThrowIfNull(packs);
        var selected = new Dictionary<string, AssetPackManifest>(StringComparer.Ordinal);
        var engine = typeof(AssetPackManifest).Assembly.GetName().Version;

        foreach (var pack in packs)
        {
            pack.Validate();

            if (!selected.TryAdd(pack.Id, pack))
                throw new InvalidDataException($"Multiple providers of '{pack.Id}': {selected[pack.Id].Version} and {pack.Version}.");

            if (pack.MinimumEngineVersion is { } required && (engine is null || engine < Version.Parse(required)))
                throw new InvalidDataException($"Pack '{pack.Id}' requires Gondwana {required} or newer. Available engine: {engine}.");
        }

        var consumers = selected.Keys.ToDictionary(id => id, _ => new List<string>(), StringComparer.Ordinal);
        var pending = new Dictionary<string, int>(StringComparer.Ordinal);
        var ready = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var pack in selected.Values)
        {
            foreach (var dependency in pack.Dependencies)
            {
                if (!selected.TryGetValue(dependency.Id, out var provider) || provider.Version != dependency.Version)
                {
                    var found = provider is null ? "missing" : $"found {provider.Version}";
                    throw new InvalidDataException($"'{pack.Id}' requires '{dependency.Id}' {dependency.Version} ({found}).");
                }

                consumers[dependency.Id].Add(pack.Id);
            }

            pending.Add(pack.Id, pack.Dependencies.Count);

            if (pack.Dependencies.Count == 0)
                ready.Add(pack.Id);
        }

        var ordered = new List<AssetPackManifest>(selected.Count);

        while (ready.Count > 0)
        {
            var id = ready.Min!;
            ready.Remove(id);
            ordered.Add(selected[id]);

            foreach (var consumer in consumers[id])
            {
                if (--pending[consumer] == 0)
                    ready.Add(consumer);
            }
        }

        if (ordered.Count != selected.Count)
        {
            // Every blocked node still depends on another blocked node. Follow one chain to its cycle.
            var next = pending.First(item => item.Value > 0).Key;
            var chain = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            while (seen.Add(next))
            {
                chain.Add(next);
                next = selected[next].Dependencies.First(dep => pending[dep.Id] > 0).Id;
            }

            chain.Add(next);
            throw new InvalidDataException($"Asset pack dependency cycle: {string.Join(" -> ", chain)}.");
        }

        return ordered.AsReadOnly();
    }
}
