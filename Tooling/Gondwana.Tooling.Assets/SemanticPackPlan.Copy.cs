using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation;

namespace Gondwana.Tooling.Assets;

internal sealed partial class SemanticPackPlan
{
    // Use the same typed discovery, relocation, transaction and history as an ordinary import.
    // Only the selected entries and their reachable dependencies participate in the copy.
    internal static (Dictionary<AssetsFileEntry, byte[]> Writes, IReadOnlyList<string> Preview) PrepareCopy(
        string destination,
        Dictionary<AssetsFileEntry, byte[]> before,
        AssetsFile? source,
        AssetLocation[] selected,
        bool includeDependencies,
        bool updateReferences,
        Func<string, string?>? credentials,
        CancellationToken cancellation)
    {
        var sourcePath = selected[0].Path;
        var plan = new SemanticPackPlan(
            Path.GetDirectoryName(sourcePath)!, destination, null, false, true, cancellation)
        {
            _importPreview = []
        };

        var snapshots = Capture(destination, before);

        if (source is not null)
            snapshots = snapshots.Concat(Capture(sourcePath, AssetImportPlan.Snapshot(source)));

        var scan = new DefinitionReferenceDiscovery(destination, snapshots, cancellation, credentials ?? (_ => null));
        var copies = new Dictionary<string, Entry>();
        var preview = plan._importPreview;
        var pending = new Queue<Entry>();

        foreach (var location in selected)
        {
            SafeFilePath.ValidateRelative(location.AssetEntryName ?? Path.GetFileName(location.Path));

            if (source is not null && !scan.Includes(location))
                throw new InvalidDataException($"The selected entry no longer exists in the source GAF. {location}");

            Enqueue(scan.Resolve(location, location.AssetType, null));
        }

        // Reserve the full selection first, so references between explicitly selected entries
        // are redirected even when the user opts out of copying additional dependencies.
        while (pending.TryDequeue(out var incoming))
        {
            cancellation.ThrowIfCancellationRequested();
            plan._referenceResolver = (location, type, selector, label, machine) =>
            {
                if (location is not null && copies.TryGetValue(DefinitionReferenceDiscovery.Key(location), out var copy))
                    return Verify(copy, selector, label, machine);

                if (location is not null && !includeDependencies)
                {
                    preview.Add($"External dependency remains at {location}");
                    return null;
                }

                var target = scan.Resolve(location, type, selector, machine, incoming.Location.Path);

                if (location is null && copies.TryGetValue(DefinitionReferenceDiscovery.Key(target.Location), out copy))
                    return Verify(copy, selector, label, machine);

                if (includeDependencies && !Paths.Equals(target.Location.Path, destination))
                    return Verify(Enqueue(target), selector, label, machine);

                var external = ReadEntry(target.Location, target.Location, target.Bytes);
                preview.Add($"Keep reference to {target.Location}");
                return Verify(external, selector, label, machine);
            };

            plan.Analyze(incoming);
        }

        var writes = new Dictionary<AssetsFileEntry, byte[]>();
        var keys = new Dictionary<(string, string), string>();
        var incomingTypes = copies.Values.Select(entry => entry.Location.AssetType).ToHashSet();

        // Inspect existing consumers without loading unrelated dependencies. Match by type,
        // absolute path and entry, never by a shared filename or logical key alone.
        plan._referenceResolver = (location, _, selector, label, machine) =>
            location is not null && copies.TryGetValue(DefinitionReferenceDiscovery.Key(location), out var copy)
                ? Verify(copy, selector, label, machine)
                : null;

        foreach (var (key, bytes) in before)
        {
            cancellation.ThrowIfCancellationRequested();

            if (!PackDefinitionDocument.IsNative(key.AssetType) || !updateReferences && !incomingTypes.Contains(key.AssetType))
                continue;

            var location = new AssetLocation(key.AssetType, destination, key.AssetName);
            var existing = ReadEntry(location, location, bytes);
            RegisterKeys(existing, added: false);

            if (!updateReferences || !existing.Document!.References(location, _ => { })
                    .Any(reference => copies.ContainsKey(DefinitionReferenceDiscovery.Key(reference))))
                continue;

            plan.Analyze(existing);

            if (existing.Mappings.Count == 0)
                continue;

            writes.Add(key, existing.Document!.Relocate(location, location, existing.Mappings));

            foreach (var mapping in existing.Mappings)
                preview.Add($"Update {key.AssetName} to use {mapping.Destination.AssetEntryName} from {Path.GetFileName(destination)}");
        }

        foreach (var entry in copies.Values)
        {
            cancellation.ThrowIfCancellationRequested();
            var target = entry.Destination;
            var key = new AssetsFileEntry { AssetType = target.AssetType, AssetName = target.AssetEntryName! };
            var bytes = entry.Document?.Relocate(entry.Location, target, entry.Mappings) ?? entry.Bytes;

            if (writes.TryGetValue(key, out var existing) || before.TryGetValue(key, out existing))
            {
                // An existing definition may use legacy singleton JSON. Preserve those
                // bytes if it describes exactly the same content after relocation.
                if (!existing.AsSpan().SequenceEqual(bytes) &&
                    !(entry.Document is not null && ReadEntry(target, target, existing).Document!
                        .Relocate(target, target, []).AsSpan().SequenceEqual(bytes)))
                    throw new InvalidDataException($"Cannot copy {entry.Location}. Different content already occupies {target}.");

                preview.Add($"Reuse identical {target}");
                continue;
            }

            RegisterKeys(entry, added: true);
            writes.Add(key, bytes);
            preview.Add($"Copy {entry.Location} → {target.AssetEntryName}");
        }

        return (writes, Array.AsReadOnly(preview.ToArray()));

        Entry Enqueue(DefinitionReferenceDiscovery.Content content)
        {
            var location = content.Location;
            var key = DefinitionReferenceDiscovery.Key(location);

            if (copies.TryGetValue(key, out var found))
                return found;

            var name = location.AssetEntryName ?? Path.GetFileName(location.Path);
            SafeFilePath.ValidateRelative(name);
            var entry = ReadEntry(location, new(location.AssetType, destination, name), content.Bytes);
            entry.Document?.Validate(location.ToString());
            copies.Add(key, entry);
            pending.Enqueue(entry);
            return entry;
        }

        void RegisterKeys(Entry entry, bool added)
        {
            if (entry.Document is null)
                return;

            var type = entry.Location.AssetType;

            foreach (var (identity, member) in entry.Document.Members())
            {
                if (member is AnimationStateMachineDefinition)
                    Register("state machine", identity.ToUpperInvariant());
                else
                    Register(type.ToString(), type is AssetTypes.AnimationDefinition or AssetTypes.SpriteDefinition
                        ? identity.ToUpperInvariant()
                        : identity);

                if (member is AudioDefinition group)
                    foreach (var resource in group.Resources)
                        Register("audio resource", resource.Key);
            }

            void Register(string kind, string name)
            {
                if (!keys.TryAdd((kind, name), entry.Destination.AssetEntryName!) && added)
                    throw new InvalidDataException($"Cannot copy {entry.Location}. {kind} '{name}' is already defined by {keys[(kind, name)]}.");
            }
        }
    }

    private static Entry Verify(Entry target, string? selector, string label, bool machine)
    {
        if (selector is not null && !Contains(target, selector, machine))
            throw new InvalidDataException($"{label} requires '{selector}', which is missing from {target.Location}.");

        return target;
    }

    private static IEnumerable<DefinitionReferenceDiscovery.Content> Capture(
        string path, Dictionary<AssetsFileEntry, byte[]> snapshot) =>
        snapshot.Select(pair => new DefinitionReferenceDiscovery.Content(
            new(pair.Key.AssetType, path, pair.Key.AssetName), pair.Value));
}
