using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Video.GVID;

namespace Gondwana.Tooling.Assets;

/// <summary>A pack issue with a stable category and the physical source that needs attention.</summary>
public sealed record AssetPackDiagnostic(string Code, string Source, string Message, bool IsWarning = false);

/// <summary>Offline validation results. Only a successful report can be used as a load plan.</summary>
public sealed record AssetPackReport(
    IReadOnlyList<string> LoadOrder,
    IReadOnlyList<AssetPackDiagnostic> Diagnostics)
{
    public bool IsValid => Diagnostics.All(issue => issue.IsWarning);
}

/// <summary>Inspects a bounded set of archives, independently of the authoring workspace and runtime registries.</summary>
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
        Inspect([archive.SourcePath ?? "draft.gaf"], archive, null, cancellation);

    /// <summary>Checks the selected archives in load order, followed by the game.</summary>
    public static AssetPackReport ValidateGame(
        string gamePath,
        IEnumerable<string> packPaths,
        Func<string, string?>? credentials = null,
        CancellationToken cancellation = default) =>
        Inspect(packPaths.Append(gamePath), null, credentials, cancellation);

    // Inspect candidate bytes under their final paths before writing any files.
    internal static AssetPackReport ValidateInstallation(
        string gamePath,
        IReadOnlyDictionary<string, byte[]> providers,
        CancellationToken cancellation) =>
        Inspect(providers.Keys.Append(gamePath), null, null, cancellation, providers);

    private sealed record Snapshot(string Path, DefinitionReferenceDiscovery.Content[] Entries);

    private static AssetPackReport Inspect(
        IEnumerable<string> paths,
        AssetsFile? draft,
        Func<string, string?>? credentials,
        CancellationToken cancellation,
        IReadOnlyDictionary<string, byte[]>? candidates = null)
    {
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
                Check(pack, available, keys, problems, cancellation);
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
        CancellationToken cancellation)
    {
        var scan = new DefinitionReferenceDiscovery(pack.Path, allowed, cancellation);
        var diagnostics = new ProjectContentDiagnostics();
        var collections = new Dictionary<(string Kind, string Key), string>();

        foreach (var entry in pack.Entries)
        {
            cancellation.ThrowIfCancellationRequested();

            if (!PackDefinitionDocument.IsNative(entry.Location.AssetType))
                continue;

            var source = entry.Location.ToString();

            try
            {
                var first = scan.Found.Count;
                entry.Document = SemanticPackPlan.Discover(
                    entry.Location, entry.Bytes, Resolve, scan.Found.Add, cancellation,
                    (reference, error) => problems.Add(new("pack.reference", reference?.ReferencePath ?? source, error.Message)),
                    (member, uri, field) => problems.Add(new("pack.uri", source, $"{member}.{field} uses external URI {uri}.", true)));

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
                            CheckTransitions(machine, scan, source, problems);
                            break;
                        default:
                            var type = entry.Location.AssetType;
                            Register(type.ToString(), identity, type is AssetTypes.AnimationDefinition or AssetTypes.SpriteDefinition);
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
                // Native paths guide the editor. Runtime lookup uses the logical key. A stale
                // hint is recoverable only if a selected archive supplies the key.
                var logical = selector is not null && PackDefinitionDocument.IsNative(type);
                var dependency = scan.Resolve(logical ? null : location, type, selector, machine);

                if (logical && location is not null && !DefinitionReferenceDiscovery.Same(location, dependency.Location))
                    problems.Add(new("pack.hint", source,
                        $"Stale source {location} for '{selector}'. Found {dependency.Location}.", true));

                return (dependency.Location, dependency.Bytes);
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
        DefinitionReferenceDiscovery scan,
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

            var entry = scan.Resolve(null, AssetTypes.AnimationDefinition, key);
            var document = entry.Document ?? PackDefinitionDocument.Read(
                AssetTypes.AnimationDefinition, entry.Bytes, entry.Location.AssetEntryName!);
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
