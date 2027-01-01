using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Video.GVID;

namespace Gondwana.Tooling.Assets;

/// <summary>A pack issue with a stable category and the physical source that needs attention.</summary>
public sealed record AssetPackDiagnostic(string Code, string Source, string Message, bool IsWarning = false)
{
    /// <summary>The resolved file or typed archive entry for an external dependency warning.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public AssetLocation? ExternalLocation { get; init; }
}

/// <summary>Offline validation results. Authoring checks do not produce a runtime load order.</summary>
public sealed record AssetPackReport(
    IReadOnlyList<string> LoadOrder,
    IReadOnlyList<AssetPackDiagnostic> Diagnostics)
{
    public bool IsValid => Diagnostics.All(issue => issue.IsWarning);
}

/// <summary>Checks archive contents and dependencies without registering any runtime assets.</summary>
public static class AssetPackValidator
{
    /// <summary>Checks whether a single archive has everything it needs.</summary>
    public static AssetPackReport Validate(
        string path,
        Func<string, string?>? credentials = null,
        CancellationToken cancellation = default) =>
        Inspect([path], null, credentials, cancellation);

    /// <summary>Checks the open archive in memory. The caller retains ownership.</summary>
    public static AssetPackReport Validate(AssetsFile archive, CancellationToken cancellation = default) =>
        Inspect([archive.SourcePath ?? "draft.gaf"], new(archive), null, cancellation);

    /// <summary>Checks a saved archive and follows explicit dependencies in loose files and other archives.</summary>
    public static AssetPackReport ValidateAuthoring(
        string path,
        Func<string, string?>? credentials = null,
        CancellationToken cancellation = default) =>
        Inspect([path], new(null, FollowExternal: true), credentials, cancellation);

    /// <summary>Checks the draft and its external dependencies without reloading the draft from disk.</summary>
    public static AssetPackReport ValidateAuthoring(
        AssetsFile archive,
        Func<string, string?>? credentials = null,
        CancellationToken cancellation = default) =>
        Inspect([archive.SourcePath ?? "draft.gaf"], new(archive, FollowExternal: true), credentials, cancellation);

    private sealed record EditorInput(AssetsFile? Draft, bool FollowExternal = false);

    /// <summary>Checks exactly the startup archives listed in packs.json, in the order the host loads them.</summary>
    public static AssetPackReport ValidateInventory(string inventoryPath, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        var path = Path.GetFullPath(inventoryPath);
        AssetPackInventory inventory;

        try
        {
            DefinitionReferenceDiscovery.CheckPath(path);
            using var stream = File.OpenRead(path);
            inventory = AssetPackInventory.Read(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            return new([], [new("pack.inventory", path, ex.Message)]);
        }

        // The game archive itself is optional. A provider must precede its consumers.
        var directory = Path.GetDirectoryName(path)!;
        var paths = inventory.Packs.Select(pack => Path.GetFullPath(pack.RelativePath, directory));
        return Inspect(paths, null, null, cancellation);
    }

    /// <summary>Checks the selected archives in load order, followed by the game.</summary>
    public static AssetPackReport ValidateGame(
        string gamePath,
        IEnumerable<string> packPaths,
        Func<string, string?>? credentials = null,
        CancellationToken cancellation = default) =>
        Inspect(packPaths.Append(gamePath), null, credentials, cancellation);

    // Inspect candidate bytes under their final paths before writing any files.
    internal static AssetPackReport ValidateInstallation(
        IReadOnlyDictionary<string, byte[]> providers,
        CancellationToken cancellation) =>
        Inspect(providers.Keys, null, null, cancellation, providers);

    private sealed record Snapshot(string Path, DefinitionReferenceDiscovery.Content[] Entries);

    private static AssetPackReport Inspect(
        IEnumerable<string> paths,
        EditorInput? editor,
        Func<string, string?>? credentials,
        CancellationToken cancellation,
        IReadOnlyDictionary<string, byte[]>? candidates = null)
    {
        var draft = editor?.Draft;
        Func<string, string?>? externalCredentials = editor?.FollowExternal is true ? credentials ?? (_ => null) : null;
        var problems = new List<AssetPackDiagnostic>();
        var order = new List<string>();
        var seen = new HashSet<string>(DefinitionReferenceDiscovery.Paths);
        var keys = new Dictionary<(string Kind, string Key), string>();
        var available = new List<DefinitionReferenceDiscovery.Content>();

        foreach (var path in paths)
        {
            cancellation.ThrowIfCancellationRequested();

            try
            {
                var source = Path.GetFullPath(path);

                if (!seen.Add(source))
                    throw new InvalidDataException($"Archive selected more than once: {source}");

                var pack = draft is null ? Read(source) : Capture(source, draft);

                // LoadAll can use definitions in this archive and previously loaded archives.
                available.AddRange(pack.Entries);
                Check(pack, available, keys, problems, externalCredentials, cancellation);

                if (externalCredentials is null)
                    order.Add(source);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                problems.Add(new("pack.archive", path, ex.Message));
                break;
            }
        }

        return new(order, problems);

        Snapshot Read(string file)
        {
            cancellation.ThrowIfCancellationRequested();
            if (candidates is not null && candidates.TryGetValue(file, out var bytes))
            {
                using var stream = new MemoryStream(bytes, writable: false);
                using var staged = AssetsFile.Load(stream, password: null, register: false, sourcePath: file);
                return Capture(file, staged);
            }

            DefinitionReferenceDiscovery.CheckPath(file);

            if (!File.Exists(file))
                throw new FileNotFoundException($"Archive not found: {file}", file);

            var password = credentials?.Invoke(file);
            AssetsFile.Validate(file, password);
            using var archive = AssetsFile.LoadOrCreate(file, password, encrypt: false, register: false);
            return Capture(file, archive);
        }

        Snapshot Capture(string file, AssetsFile archive)
        {
            var entries = new List<DefinitionReferenceDiscovery.Content>();

            foreach (var (entry, bytes) in AssetImportPlan.Snapshot(archive))
            {
                cancellation.ThrowIfCancellationRequested();
                SafeFilePath.ValidateRelative(entry.AssetName);
                entries.Add(new(new(entry.AssetType, file, entry.AssetName), bytes));
            }

            return new(file, entries.ToArray());
        }
    }

    private static void Check(
        Snapshot pack,
        IEnumerable<DefinitionReferenceDiscovery.Content> allowed,
        Dictionary<(string Kind, string Key), string> keys,
        List<AssetPackDiagnostic> problems,
        Func<string, string?>? externalCredentials,
        CancellationToken cancellation)
    {
        var scan = new DefinitionReferenceDiscovery(pack.Path, allowed, cancellation, externalCredentials);
        var diagnostics = new ProjectContentDiagnostics();
        var collections = new Dictionary<(string Kind, string Key), string>();
        var pending = new Queue<DefinitionReferenceDiscovery.Content>(pack.Entries);
        var external = new HashSet<string>(StringComparer.Ordinal);

        while (pending.TryDequeue(out var entry))
        {
            cancellation.ThrowIfCancellationRequested();

            if (!PackDefinitionDocument.IsNative(entry.Location.AssetType))
                continue;

            var source = entry.Location.ToString();
            var first = scan.Found.Count;
            var owner = externalCredentials is null ? null : entry.Location.Path;
            Dictionary<(string Member, string Key), AnimationStateMachineDefinition>? machines = null;

            try
            {
                entry.Document = SemanticPackPlan.Discover(
                    entry.Location, entry.Bytes, Resolve, Observe, cancellation,
                    (reference, error) => problems.Add(new("pack.reference", reference?.ReferencePath ?? source, error.Message)),
                    (member, uri, field) => problems.Add(new("pack.uri", source, $"{member}.{field} uses external URI {uri}.", true)),
                    resolvedMachine: entry.Location.AssetType == AssetTypes.SpriteDefinition ? RememberMachine : null,
                    missingNavigationProfile: message => problems.Add(new("pack.navigation", source, message)));

                foreach (var (identity, member) in entry.Document!.Members())
                {
                    switch (member)
                    {
                        case AudioDefinition group:
                            RegisterCollection("audio group", identity);

                            foreach (var resource in group.Resources)
                                Register("audio resource", resource.Key);

                            break;
                        case VideoDefinition:
                            RegisterCollection("video collection", identity);
                            break;
                        case AnimationStateMachineDefinition machine:
                            Register("state machine", identity, ignoreCase: true);
                            CheckTransitions(machine, ResolveClip, source, problems);
                            break;
                        case SpriteDefinition sprite:
                            Register(AssetTypes.SpriteDefinition.ToString(), identity, ignoreCase: true);

                            if (sprite.AnimationStateMachineKey is { } key && sprite.CurrentState is { } state &&
                                machines is not null && machines.TryGetValue((identity, key.ToUpperInvariant()), out var selected) &&
                                !selected.States.Any(item => string.Equals(item.Name, state, StringComparison.OrdinalIgnoreCase)))
                            {
                                problems.Add(new("pack.state", source,
                                    $"Sprite '{identity}' references state '{state}' which does not exist in machine '{key}'."));
                            }

                            break;
                        default:
                            var type = entry.Location.AssetType;
                            Register(type.ToString(), identity, type == AssetTypes.AnimationDefinition);
                            break;
                    }
                }

                diagnostics.CheckDocument(scan, entry, first, cancellation);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                problems.Add(new("pack.definition", source, ex.Message));
            }

            (AssetLocation, byte[]) Resolve(AssetLocation? location, AssetTypes type, string? selector, bool machine)
            {
                // Authoring follows the exact typed source. Runtime checks use registered keys.
                var logical = owner is null && selector is not null && PackDefinitionDocument.IsNative(type);
                var dependency = scan.Resolve(logical ? null : location, type, selector, machine, owner);

                if (logical && location is not null && !DefinitionReferenceDiscovery.Same(location, dependency.Location))
                    problems.Add(new("pack.hint", source,
                        $"Stale source {location} for '{selector}'. Found {dependency.Location}.", true));

                return (dependency.Location, dependency.Bytes);
            }

            void Observe(DefinitionReference reference)
            {
                scan.Found.Add(reference);
                var target = reference.Target;

                if (owner is null || DefinitionReferenceDiscovery.Paths.Equals(target.Path, pack.Path) ||
                    !external.Add(DefinitionReferenceDiscovery.Key(target)))
                {
                    return;
                }

                // Only follow reachable documents. The other GAF may have unrelated or conflicting assets.
                bool native = PackDefinitionDocument.IsNative(target.AssetType);

                if (native)
                    pending.Enqueue(scan.Resolve(target, target.AssetType, reference.Selector));

                if (DefinitionReferenceDiscovery.Paths.Equals(target.Path, owner))
                    return;

                var advice = native
                    ? "Load this definition before its consumers at runtime, or copy it into this GAF."
                    : "Keep this file accessible, or copy the resource into this GAF.";
                problems.Add(new("pack.external", reference.ReferencePath, $"External dependency {target}. {advice}", true)
                {
                    ExternalLocation = target
                });
            }

            DefinitionReferenceDiscovery.Content ResolveClip(string key)
            {
                var target = owner is null ? null : scan.Found.Skip(first).FirstOrDefault(reference =>
                    reference.Target.AssetType == AssetTypes.AnimationDefinition &&
                    string.Equals(reference.Selector, key, StringComparison.OrdinalIgnoreCase))?.Target;
                return scan.Resolve(target, AssetTypes.AnimationDefinition, key, archivePath: owner);
            }

            void RememberMachine(string member, AnimationStateMachineDefinition machine)
            {
                machines ??= [];
                machines[(member, machine.Key.ToUpperInvariant())] = machine;
            }

            void RegisterCollection(string kind, string key)
            {
                // LoadAll combines GSND and GVID documents within this archive only.
                if (!collections.TryAdd((kind, key), source))
                    problems.Add(new("pack.duplicate", source, $"{kind} '{key}' also supplied by {collections[(kind, key)]}."));
            }

            void Register(string kind, string key, bool ignoreCase = false)
            {
                var identity = (kind, ignoreCase ? key.ToUpperInvariant() : key);

                if (!keys.TryAdd(identity, source))
                    problems.Add(new("pack.duplicate", source, $"{kind} '{key}' also supplied by {keys[identity]}."));
            }
        }

        foreach (var issue in diagnostics.Problems)
            problems.Add(new("pack.media", issue.Source, issue.Message));
    }

    private static void CheckTransitions(
        AnimationStateMachineDefinition machine,
        Func<string, DefinitionReferenceDiscovery.Content> resolveClip,
        string source,
        List<AssetPackDiagnostic> problems)
    {
        var checkedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var edge in machine.Transitions)
        {
            foreach (var key in edge.AnimationKeys)
                CheckClip(key);

            if (edge.Timing == AnimationTransitionTiming.OnCycleEnd)
            {
                var state = machine.States.Single(state => string.Equals(state.Name, edge.From, StringComparison.OrdinalIgnoreCase));

                if (state.AnimationKey is { } key)
                    CheckClip(key);
            }
        }

        void CheckClip(string key)
        {
            if (!checkedKeys.Add(key))
                return;

            var entry = resolveClip(key);
            var document = entry.Document ?? PackDefinitionDocument.Read(
                AssetTypes.AnimationDefinition, entry.Bytes, entry.Location.AssetEntryName ?? entry.Location.Path);
            var cycle = document!.Members().Select(item => item.Member).OfType<AnimationDefinition>()
                .Single(item => string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase));
            var context = $"Machine '{machine.Key}', transition cycle '{key}' from {entry.Location}";

            if (cycle.CycleType != CycleType.Simple)
                problems.Add(new("pack.transition", source, $"{context} must be Simple."));

            if (cycle.Frames.Any(frame => !AnimationTransitionDefinition.IsPlayableDuration(frame.DurationSeconds ?? cycle.ThrottleTime)))
                problems.Add(new("pack.transition", source, $"{context} requires a positive playable duration for every frame."));
        }
    }
}
