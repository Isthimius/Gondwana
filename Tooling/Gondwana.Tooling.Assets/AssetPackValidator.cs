using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Video.GVID;

namespace Gondwana.Tooling.Assets;

/// <summary>One provider in dependency order. Paths identify the inspected files, never credentials.</summary>
public sealed record AssetPackProvider(string Id, string Version, string Path);

/// <summary>A pack issue with a stable category and the physical source that needs attention.</summary>
public sealed record AssetPackDiagnostic(string Code, string Source, string Message, bool IsWarning = false);

/// <summary>Offline validation results. Only a successful report can be used as a load plan.</summary>
public sealed record AssetPackReport(
    IReadOnlyList<AssetPackProvider> LoadOrder,
    IReadOnlyList<AssetPackDiagnostic> Diagnostics)
{
    public bool IsValid => Diagnostics.All(issue => issue.IsWarning);
}

/// <summary>Inspects a bounded set of archives, independently of the authoring workspace and runtime registries.</summary>
public static class AssetPackValidator
{
    private sealed record ValidationScope(string? Directory, Dictionary<string, Snapshot>? Snapshots = null);

    /// <summary>Reuses saved pack data when inspecting sibling archives in one read-only scan.</summary>
    /// <remarks>Use one instance per directory per scan. Each root still gets its own dependency and identity checks.</remarks>
    public sealed class DirectoryScan
    {
        private readonly ValidationScope _scope = new(null, new(DefinitionReferenceDiscovery.Paths));

        /// <summary>Checks a saved pack against only the providers named by its own dependency tree.</summary>
        public AssetPackReport Validate(string path, CancellationToken cancellation = default) =>
            Inspect(path, _scope, null, null, null, cancellation);
    }

    /// <summary>Checks a saved pack and its exact dependencies from the specified directory or its own directory.</summary>
    public static AssetPackReport Validate(
        string path,
        string? scope = null,
        Func<string, string?>? credentials = null,
        CancellationToken cancellation = default) =>
        Inspect(path, new(scope), null, null, credentials, cancellation);

    /// <summary>Checks an open draft as it exists in memory. The caller retains ownership of the archive.</summary>
    public static AssetPackReport Validate(
        AssetsFile archive,
        string? scope = null,
        Func<string, string?>? credentials = null,
        CancellationToken cancellation = default) =>
        Inspect(archive.SourcePath ?? "draft.gaf", new(scope), archive, null, credentials, cancellation);

    /// <summary>Checks the game against exactly the selected packs. Each provider may still use only declared dependencies.</summary>
    public static AssetPackReport ValidateGame(
        string gamePath,
        IEnumerable<string> packPaths,
        Func<string, string?>? credentials = null,
        CancellationToken cancellation = default) =>
        Inspect(gamePath, null, null, packPaths.ToArray(), credentials, cancellation);

    // Validate candidate bytes under their final project paths without staging files during preview.
    internal static AssetPackReport ValidateInstallation(
        string gamePath,
        IReadOnlyDictionary<string, byte[]> providers,
        CancellationToken cancellation) =>
        Inspect(gamePath, null, null, providers.Keys.ToArray(), null, cancellation, providers);

    private sealed record Snapshot(
        string Path,
        AssetPackManifest? Manifest,
        DefinitionReferenceDiscovery.Content[] Entries)
    {
        internal AssetPackManifest RequiredManifest =>
            Manifest ?? throw new InvalidDataException($"Missing {AssetPackManifest.EntryName} in '{Path}'.");
    }

    private static AssetPackReport Inspect(
        string path,
        ValidationScope? scope,
        AssetsFile? draft,
        string[]? gameProviders,
        Func<string, string?>? credentials,
        CancellationToken cancellation,
        IReadOnlyDictionary<string, byte[]>? candidates = null)
    {
        var problems = new List<AssetPackDiagnostic>();
        var providers = new Dictionary<string, Snapshot>(StringComparer.Ordinal);
        var order = new List<AssetPackProvider>();
        var source = Path.GetFullPath(path);

        try
        {
            var root = draft is null ? Read(source) : Capture(source, draft);

            // A game can be an ordinary GAF. A missing provider manifest is still a dependency error.
            if (gameProviders is null && root.Manifest is null)
                return new(order, [new("pack.manifest.missing", root.Path, $"This archive has no {AssetPackManifest.EntryName} manifest.")]);

            if (gameProviders is null)
            {
                var directory = Path.GetFullPath(scope?.Directory ?? Path.GetDirectoryName(source)!);
                providers.Add(root.RequiredManifest.Id, root);
                var pending = new Queue<Snapshot>();
                pending.Enqueue(root);

                while (pending.TryDequeue(out var consumer))
                {
                    foreach (var dependency in consumer.RequiredManifest.Dependencies)
                    {
                        cancellation.ThrowIfCancellationRequested();

                        if (providers.ContainsKey(dependency.Id))
                            continue;

                        // IDs are validated portable file stems. Do not probe arbitrary archive paths from content.
                        var candidate = Path.Combine(directory, dependency.Id + ".gaf");
                        source = $"{consumer.Path} requires '{dependency.Id}' {dependency.Version} at {candidate}";
                        var provider = Read(candidate);

                        if (provider.RequiredManifest.Id != dependency.Id)
                            throw new InvalidDataException($"Found pack '{provider.RequiredManifest.Id}' instead.");

                        providers.Add(dependency.Id, provider);
                        pending.Enqueue(provider);
                    }
                }
            }
            else
            {
                foreach (var file in gameProviders)
                {
                    source = Path.GetFullPath(file);
                    var provider = Read(source);

                    if (!providers.TryAdd(provider.RequiredManifest.Id, provider))
                        throw new InvalidDataException($"Multiple providers of '{provider.RequiredManifest.Id}'.");
                }
            }

            source = root.Path;
            var selected = AssetPackLoadOrder.Resolve(providers.Values.Select(pack => pack.RequiredManifest));
            var closures = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            var keys = new Dictionary<(string Kind, string Key), string>();

            foreach (var manifest in selected)
            {
                var pack = providers[manifest.Id];
                var allowed = new HashSet<string>(StringComparer.Ordinal) { manifest.Id };

                foreach (var dependency in manifest.Dependencies)
                    allowed.UnionWith(closures[dependency.Id]);

                closures.Add(manifest.Id, allowed);
                order.Add(new(manifest.Id, manifest.Version, pack.Path));
                Check(pack, allowed.SelectMany(id => providers[id].Entries), keys, problems, cancellation);
            }

            if (gameProviders is not null)
                Check(root, providers.Values.SelectMany(pack => pack.Entries).Concat(root.Entries), keys, problems, cancellation);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            problems.Add(new("pack.dependency", source, ex.Message));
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

            if (scope?.Snapshots?.TryGetValue(file, out var saved) is true)
            {
                // The semantic checks attach parsed documents. Share immutable bytes, never that mutable state.
                return saved with { Entries = saved.Entries.Select(entry => entry with { Document = null }).ToArray() };
            }

            if (!File.Exists(file))
                throw new FileNotFoundException($"Archive not found: {file}", file);

            var password = credentials?.Invoke(file);
            AssetsFile.Validate(file, password);
            using var archive = AssetsFile.LoadOrCreate(file, password, encrypt: false, register: false);
            var snapshot = Capture(file, archive);
            scope?.Snapshots?.Add(file, snapshot);
            return snapshot;
        }

        Snapshot Capture(string file, AssetsFile archive)
        {
            var manifest = AssetPackManifest.Read(archive);
            var entries = new List<DefinitionReferenceDiscovery.Content>();

            foreach (var (entry, bytes) in AssetImportPlan.Snapshot(archive))
            {
                cancellation.ThrowIfCancellationRequested();
                SafeFilePath.ValidateRelative(entry.AssetName);
                entries.Add(new(new(entry.AssetType, file, entry.AssetName), bytes));
            }

            return new(file, manifest, entries.ToArray());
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
                // hint is recoverable only if the declared closure itself supplies the key.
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
                if (pack.Manifest is { } manifest && !key.StartsWith(manifest.Id + ".", StringComparison.Ordinal))
                    problems.Add(new("pack.prefix", source,
                        $"{kind} '{key}' lacks the recommended '{manifest.Id}.' prefix.", IsWarning: true));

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
