using Gondwana.Assets;

namespace Gondwana.Tooling.Assets;

/// <summary>Reviews and installs loose copies beside one GAF or every GAF in the working directory.</summary>
internal sealed class AssetUnpackPlan
{
    private readonly DefinitionReferenceDiscovery _scan;
    private readonly Dictionary<string, byte[]> _writes = new(DefinitionReferenceDiscovery.Paths);
    private readonly List<string> _preview = [];

    private AssetUnpackPlan(DefinitionReferenceDiscovery scan)
    {
        _scan = scan;
        Archives = scan.Archives.Keys.ToArray();
    }

    internal IReadOnlyList<string> Archives { get; }
    internal IReadOnlyCollection<string> Outputs => _writes.Keys;
    internal int Replacements { get; private set; }
    internal IReadOnlyList<string> Preview => _preview;

    internal static AssetUnpackPlan Create(
        string scope,
        Func<string, string?>? credentials = null,
        CancellationToken cancellation = default)
    {
        if (!Directory.Exists(scope) && !Path.GetExtension(scope).Equals(".gaf", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a working directory or a .gaf file.", nameof(scope));

        var scan = DefinitionReferenceDiscovery.UnpackInventory(scope, credentials, cancellation);
        var plan = new AssetUnpackPlan(scan);
        var mappings = DestinationMappings(scan);

        // One mapping set lets loose copies refer to each other across the per-directory
        // packages. An archive reached only as a dependency is never selected for export.
        scan.Analyze();
        var bySource = mappings.ToDictionary(mapping => DefinitionReferenceDiscovery.Key(mapping.Source));
        var references = scan.References.ToLookup(
            reference => DefinitionReferenceDiscovery.Key(reference.Document),
            reference => DefinitionReferenceDiscovery.Key(reference.Target));

        var dependencies = scan.Files.Keys.ToHashSet(DefinitionReferenceDiscovery.Paths);
        var targets = new HashSet<string>(StringComparer.Ordinal);

        foreach (var mapping in mappings)
        {
            cancellation.ThrowIfCancellationRequested();
            var target = mapping.Destination.Path;
            DefinitionReferenceDiscovery.CheckPath(target);

            if (Directory.Exists(target) || (File.Exists(target) && AssetArchiveFormat.IsArchive(target)))
                throw new IOException($"Cannot unpack over an archive or directory: {target}.");

            // The relocator checks mappings pairwise. Validate only this document's
            // exported dependencies, once per physical target even if several members share it.
            var key = DefinitionReferenceDiscovery.Key(mapping.Source);
            var content = scan.Contents[key];
            var bytes = content.Document?.Relocate(
                mapping.Source,
                mapping.Destination,
                references[key].Distinct().Where(bySource.ContainsKey).Select(id => bySource[id]),
                requireAllMappings: false) ?? content.Bytes;

            if (!targets.Add(target))
            {
                plan._preview.Add($"Reuse identical bytes: {mapping.Source} → {target}");
                continue;
            }

            bool exists = File.Exists(target);

            if (exists)
            {
                if (scan.Read(target).AsSpan().SequenceEqual(bytes))
                {
                    plan._preview.Add($"Reuse identical bytes: {target}");
                    continue;
                }

                if (dependencies.Contains(target))
                    throw new IOException($"Cannot unpack over a referenced external file: {target}.");

                plan.Replacements++;
            }
            else
                scan.Files.Add(target, null);

            plan._writes.Add(target, bytes);
            plan._preview.Add($"{(exists ? "Replace" : "Add")}: {mapping.Source} → {target}");
        }

        SafeFilePath.ValidateDestinations(targets.Select(path => (path, false)));
        return plan;
    }

    private static ReferenceRelocation[] DestinationMappings(DefinitionReferenceDiscovery scan)
    {
        var groups = scan.Included.Select(key => scan.Contents[key])
            .OrderBy(item => item.Location.Path, StringComparer.Ordinal)
            .ThenBy(item => item.Location.AssetEntryName, StringComparer.Ordinal)
            .ThenBy(item => item.Location.AssetType)
            .GroupBy(item => SafeFilePath.Resolve(Path.GetDirectoryName(item.Location.Path)!,
                item.Location.AssetEntryName!), StringComparer.OrdinalIgnoreCase).ToArray();
        var reserved = groups.Select(group => group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var mappings = new List<ReferenceRelocation>();

        foreach (var group in groups)
        {
            // Identical media can share one file, even under different typed keys.
            // Native documents can have different implicit owners even with identical JSON.
            var first = group.First();
            bool qualify = group.Count() > 1 && group.Any(item =>
                PackDefinitionDocument.IsNative(item.Location.AssetType) ||
                !item.Bytes.AsSpan().SequenceEqual(first.Bytes));

            foreach (var content in group)
            {
                var source = content.Location;
                string path = group.Key;

                if (qualify)
                {
                    // Reserve every original name first so a generated suffix cannot
                    // displace another entry. Number further ties deterministically.
                    var directory = Path.GetDirectoryName(path)!;
                    var stem = Path.GetFileNameWithoutExtension(path) + "." + Path.GetFileNameWithoutExtension(source.Path);
                    var extension = Path.GetExtension(path);
                    path = Path.Combine(directory, stem + extension);

                    for (int index = 2; !reserved.Add(path); index++)
                        path = Path.Combine(directory, $"{stem}.{index}{extension}");
                }

                mappings.Add(new(source, new AssetLocation(source.AssetType, path)));
            }
        }

        return mappings.ToArray();
    }

    internal void Commit(Action<string, int>? checkpoint = null, CancellationToken cancellation = default)
    {
        if (_writes.Count == 0)
            return;

        // No archive writes or retirements. Reuse Studio's reviewed-version checks,
        // staging, backups and rollback across every participating directory.
        var transaction = new AssetFileTransaction(_scan, _writes, [], [], [], _preview);
        transaction.CommitCore(checkpoint, cancellation);
    }
}
