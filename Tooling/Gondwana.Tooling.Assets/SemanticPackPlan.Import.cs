using Gondwana.Assets;

namespace Gondwana.Tooling.Assets;

internal sealed partial class SemanticPackPlan
{
    private bool _importDependencies;
    private bool _validateReusedTargets;
    private HashSet<string>? _importPreview;
    private readonly Queue<Entry> _importQueue = new();
    private readonly Queue<Entry> _reuseQueue = new();
    private readonly HashSet<Entry> _reuseChecked = [];
    private readonly HashSet<Entry> _replacementTargets = [];
    private readonly List<(AssetLocation Source, Entry Entry)> _importAliases = [];

    /// <summary>Prepares imports using the existing typed dependency analysis and Phase 1 relocation.</summary>
    /// <param name="archive">The current destination archive.</param>
    /// <param name="snapshot">Its current in-memory entries.</param>
    /// <param name="sources">Reviewed loose inputs.</param>
    /// <param name="dependencies">Whether to copy the known dependency closure.</param>
    /// <param name="allowReplacements">Whether explicitly selected inputs may replace matching typed entries.</param>
    /// <param name="cancellation">Cancellation token.</param>
    /// <returns>Prepared writes and review text.</returns>
    internal static (IReadOnlyDictionary<AssetsFileEntry, byte[]> Writes, IReadOnlyList<string> Preview)
        PrepareImport(
            AssetsFile archive,
            Dictionary<AssetsFileEntry, byte[]> snapshot,
            AssetImportSource[] sources,
            bool dependencies,
            bool allowReplacements,
            CancellationToken cancellation)
    {
        var root = sources.Length == 0
            ? Path.GetDirectoryName(Path.GetFullPath(archive.SourcePath!))!
            : Path.GetDirectoryName(Path.GetFullPath(sources[0].FilePath))!;

        var plan = new SemanticPackPlan(
                root,
                Path.GetFullPath(archive.SourcePath!),
                archive.Password,
                archive.UseEncryption,
                true,
                cancellation)
        { _resolveLooseFromInventory = false, _importDependencies = dependencies, _importPreview = [] };

        // Reserve only explicit destinations. Discovered dependencies still use AddImport's conflict checks.
        var selected = new Dictionary<AssetsFileEntry, string?>();

        if (allowReplacements)
        {
            foreach (var source in sources)
            {
                cancellation.ThrowIfCancellationRequested();
                SafeFilePath.ValidateRelative(source.EntryName);
                var key = new AssetsFileEntry { AssetType = source.AssetType, AssetName = source.EntryName };

                if (!selected.TryAdd(key, null))
                    throw new InvalidDataException(
                        $"Destination selected more than once: {source.AssetType} / {source.EntryName}.");
            }
        }

        foreach (var pair in snapshot)
        {
            // Analyze the final inventory, preserving the original spelling even for a case-only match.
            if (selected.ContainsKey(pair.Key))
            {
                selected[pair.Key] = pair.Key.AssetName;
                continue;
            }

            var location = new AssetLocation(pair.Key.AssetType, plan._output, pair.Key.AssetName);
            plan._entries.Add(pair.Key, ReadEntry(location, location, pair.Value));
        }

        foreach (var source in sources)
        {
            cancellation.ThrowIfCancellationRequested();

            if (!Enum.IsDefined(source.AssetType))
                throw new InvalidDataException("Unknown asset type.");

            var inferred = AssetImportPlan.InferType(source.FilePath);

            if (PackDefinitionDocument.IsNative(inferred) && inferred != source.AssetType)
                throw new InvalidDataException($"Native file '{source.FilePath}' requires type {inferred}.");

            var location = new AssetLocation(source.AssetType, Path.GetFullPath(source.FilePath));

            if (plan._entries.Values.Any(entry => Same(entry.Location, location)) ||
                plan._importAliases.Any(alias => Same(alias.Source, location)))
                throw new InvalidDataException($"Source selected more than once: {location}.");

            var originalName = allowReplacements
                ? selected[new() { AssetType = source.AssetType, AssetName = source.EntryName }]
                : null;

            var entry = ReadEntry(
                location,
                new(source.AssetType, plan._output, originalName ?? source.EntryName),
                File.ReadAllBytes(location.Path));

            plan.AddImport(entry);

            if (originalName is not null)
                plan._replacementTargets.Add(entry);
        }

        while (plan._importQueue.Count > 0 || plan._reuseQueue.Count > 0)
        {
            cancellation.ThrowIfCancellationRequested();
            bool incoming = plan._importQueue.TryDequeue(out var entry);
            entry ??= plan._reuseQueue.Dequeue();
            entry.Document?.Validate(entry.Location.ToString());
            // Reuse validates existing references without importing or changing their targets.
            plan._importDependencies = incoming && dependencies;
            plan._validateReusedTargets = !incoming;
            plan.Analyze(entry);
        }

        plan._importDependencies = dependencies;
        var writes = new Dictionary<AssetsFileEntry, byte[]>();

        foreach (var entry in plan._incoming.OrderBy(entry => entry.Destination.AssetType).ThenBy(
                     entry => entry.Destination.AssetEntryName,
                     StringComparer.Ordinal))
        {
            cancellation.ThrowIfCancellationRequested();

            var key = new AssetsFileEntry
            { AssetType = entry.Destination.AssetType, AssetName = entry.Destination.AssetEntryName! };

            var bytes = entry.Document?.Relocate(entry.Location, entry.Destination, entry.Mappings) ?? entry.Bytes;
            bool replacing = snapshot.TryGetValue(key, out var original);

            if (replacing && bytes.AsSpan().SequenceEqual(original))
            {
                plan._importPreview.Add($"Reuse identical bytes: {entry.Destination}");
                continue;
            }

            writes.Add(key, bytes);
            plan._importPreview.Add($"{(replacing ? "Replace" : "Add")}: {key.AssetType} / {key.AssetName}");

            foreach (var mapping in entry.Mappings)
                plan._importPreview.Add(
                    $"Rewrite {entry.Destination.AssetEntryName}: {mapping.Source} → {mapping.Destination}");

            if (entry.Document is not null)
                plan._importPreview.Add(
                    $"Document {entry.Destination.AssetEntryName}: {string.Join(", ", entry.Document.Members().Select(member => member.Identity))}; rebase dependencies for destination");
        }

        if (!allowReplacements)
            plan._importPreview.Add("Conflicts: none. Replacements: none (existing entries are never replaced).");

        plan.ValidateReplacementSelectors(writes);
        return (writes, Array.AsReadOnly(plan._importPreview.ToArray()));
    }

    // Check surviving consumers of changed definitions without opening unrelated external files
    // or rewriting the consumers. Incoming documents were already checked against the final inventory.
    private void ValidateReplacementSelectors(Dictionary<AssetsFileEntry, byte[]> writes)
    {
        var changed = writes.Keys.Select(key => _entries[key])
            .Where(entry => entry.Document is not null && _replacementTargets.Contains(entry)).ToHashSet();

        if (changed.Count == 0)
            return;

        _referenceResolver = (location, type, selector, label, machine) =>
        {
            if (selector is null)
                return null;

            if (location is null)
            {
                if (changed.Any(entry => entry.Destination.AssetType == type) &&
                    _entries.Values.Count(entry => entry.Destination.AssetType == type && Contains(entry, selector, machine)) != 1)
                    throw new InvalidDataException(
                        $"{label}: replacement leaves no unique {type} member '{selector}'.");
            }
            else if (location.AssetEntryName is not null && FindPacked(location) is { } target &&
                     changed.Contains(target) && !Contains(target, selector, machine))
                throw new InvalidDataException(
                    $"{label}: replacement for {location} does not contain logical member '{selector}'.");

            return null;
        };

        foreach (var owner in _entries.Values)
        {
            _cancellation.ThrowIfCancellationRequested();

            if (!_incoming.Contains(owner))
                Analyze(owner);
        }
    }

    private void TrackReuse(Entry entry)
    {
        if (_importPreview is null || _incoming.Contains(entry))
            return;

        bool external = _external.Contains(entry);
        _importPreview.Add($"{(external ? "External" : "Reuse")}: {entry.Destination}");

        if (!external && entry.Document is not null && _reuseChecked.Add(entry))
            _reuseQueue.Enqueue(entry);
    }

    private Entry AddImport(Entry entry)
    {
        SafeFilePath.ValidateRelative(entry.Destination.AssetEntryName!);

        var key = new AssetsFileEntry
        { AssetType = entry.Destination.AssetType, AssetName = entry.Destination.AssetEntryName! };

        if (_entries.TryGetValue(key, out var existing))
        {
            if (entry.Document is null && existing.Document is null &&
                existing.Bytes.AsSpan().SequenceEqual(entry.Bytes))
            {
                _importPreview!.Add($"Reuse identical bytes: {existing.Destination}");
                _importAliases.Add((entry.Location, existing));
                return existing;
            }

            throw new InvalidDataException(
                $"Destination conflict: {entry.Destination}. Existing content will not be replaced. Choose another entry name or explicitly reference the existing packed definition.");
        }

        _entries.Add(key, entry);
        _incoming.Add(entry);
        _importQueue.Enqueue(entry);
        return entry;
    }

    private Entry? FindImportAlias(AssetLocation location)
    {
        foreach (var alias in _importAliases)
            if (Same(alias.Source, location))
                return alias.Entry;

        return null;
    }

    private Entry ImportDependency(Entry source)
    {
        string name;

        if (source.Location.AssetEntryName is not null)
            name = "dependencies/" + Path.GetFileNameWithoutExtension(source.Location.Path) + "/" +
                   source.Location.AssetEntryName;
        else
        {
            name = Path.GetRelativePath(_source, source.Location.Path).Replace('\\', '/');

            if (name.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(name))
                name = "dependencies/" + source.Location.AssetType + "/" + Path.GetFileName(source.Location.Path);
        }

        return AddImport(ReadEntry(source.Location, new(source.Location.AssetType, _output, name), source.Bytes));
    }
}
