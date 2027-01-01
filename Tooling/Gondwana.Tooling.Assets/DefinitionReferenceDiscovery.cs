using Gondwana.Assets;
using ICSharpCode.SharpZipLib.Zip;

namespace Gondwana.Tooling.Assets;

/// <summary>A resolved Gondwana dependency, separate from the referring document's identity.</summary>
/// <param name="Document">Containing physical document.</param>
/// <param name="Member">Containing logical member.</param>
/// <param name="Target">Exact typed dependency location.</param>
/// <param name="Selector">Logical member selected within the target, when applicable.</param>
/// <param name="ReferencePath">Format-specific diagnostic path.</param>
public sealed record DefinitionReference(
    AssetLocation Document,
    string Member,
    AssetLocation Target,
    string? Selector,
    string ReferencePath);

/// <summary>An inspection failure; a reference is present when an explicit endpoint was available.</summary>
public sealed record ReferenceScanProblem(
    string Source,
    string Message,
    DefinitionReference? Reference = null,
    ReferenceProblemKind Kind = ReferenceProblemKind.Invalid)
{
    /// <summary>The document or packed entry that reported the problem, when known.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public ResourceAddress? SourceResource { get; private init; }

    internal ReferenceScanProblem(
        AssetLocation source,
        string message,
        DefinitionReference? reference = null,
        ReferenceProblemKind kind = ReferenceProblemKind.Invalid)
        : this(source.ToString(), message, reference, kind)
    {
        SourceResource = new(source);
    }

    internal static ReferenceScanProblem ForFile(string path, Exception error) =>
        new(path, error.Message, Kind: DefinitionReferenceDiscovery.Classify(error))
        {
            SourceResource = new(new AssetLocation(AssetImportPlan.InferType(path), path))
        };
}

/// <summary>Actionable categories for diagnostic inspection failures.</summary>
public enum ReferenceProblemKind
{
    /// <summary>Malformed content, incorrect types, or unsafe entries.</summary>
    Invalid,

    /// <summary>A file, typed entry, or selected member was not found.</summary>
    Missing,

    /// <summary>More than one definition matches the selector.</summary>
    Ambiguous,

    /// <summary>File or directory access failed.</summary>
    Inaccessible,

    /// <summary>An archive requires a valid credential.</summary>
    Authentication
}

internal sealed class ReferenceInspectionException(ReferenceProblemKind kind, string message, Exception? inner = null)
    : IOException(message, inner)
{
    internal ReferenceProblemKind Kind { get; } = kind;
}

/// <summary>Discovers validated physical references in an explicit directory or single archive scope.</summary>
public sealed class DefinitionReferenceDiscovery
{
    /// <summary>Filesystem path identity for this platform.</summary>
    internal static readonly StringComparer Paths = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    private static readonly HashSet<string> Excluded = new(StringComparer.OrdinalIgnoreCase)
        { "bin", "obj", ".git", ".vs", "node_modules" };

    private Func<string, string?> _credentials;
    private readonly CancellationToken _cancellation;

    /// <summary>Original file bytes; null marks a verified absent destination.</summary>
    internal readonly Dictionary<string, byte[]?> Files = new(Paths);

    /// <summary>Independent archive snapshots and individual credentials.</summary>
    internal readonly Dictionary<string, Archive> Archives = new(Paths);

    /// <summary>Typed resources, including dependencies validated outside discovery scope.</summary>
    internal readonly Dictionary<string, Content> Contents = new(StringComparer.Ordinal);

    /// <summary>References owned by explicitly included documents.</summary>
    internal readonly List<DefinitionReference> Found = [];

    /// <summary>Resources authorized for discovery, separate from external validation.</summary>
    internal readonly HashSet<string> Included = [];

    private readonly string[] _scopeFiles;
    private readonly bool _gafOnly;
    private readonly HashSet<string> _ordinaryZips = new(Paths);

    /// <summary>Archive configuration and typed bytes.</summary>
    /// <param name="Password">This archive's password.</param>
    /// <param name="Encrypt">Whether AES encryption is enabled.</param>
    /// <param name="Entries">Independent entry contents.</param>
    internal sealed record Archive(string? Password, bool Encrypt, Dictionary<AssetsFileEntry, byte[]> Entries);

    /// <summary>A typed physical snapshot.</summary>
    /// <param name="Location">Exact physical location.</param>
    /// <param name="Bytes">Original bytes.</param>
    internal sealed record Content(AssetLocation Location, byte[] Bytes)
    {
        /// <summary>Gets or sets the validated authoring document.</summary>
        internal PackDefinitionDocument? Document { get; set; }
    }

    /// <summary>Gets the actual directory or single-file scope searched.</summary>
    public string Scope { get; }

    /// <summary>Gets all discovered references, including every logical member.</summary>
    public IReadOnlyList<DefinitionReference> References => Found.AsReadOnly();

    /// <summary>Gets the files inspected, including dependencies checked outside scope.</summary>
    public IReadOnlyList<string> InspectedFiles => _inspectedFiles ?? Files.Keys.ToArray();

    private string[]? _inspectedFiles;

    /// <summary>Exact physical versions retained for host invalidation after diagnostic buffers are released.</summary>
    internal IReadOnlyDictionary<string, DocumentSourceVersion> SourceVersions { get; private set; } =
        new Dictionary<string, DocumentSourceVersion>(Paths);

    /// <summary>Gets failures encountered by a diagnostic scan. Strict scans still throw.</summary>
    public IReadOnlyList<ReferenceScanProblem> Problems => _problems.AsReadOnly();

    private readonly List<ReferenceScanProblem> _problems = [];
    private readonly List<(ResourceAddress Source, string Uri)> _externalReferences = [];

    /// <summary>Gets remote references as authored, without treating their URIs as local files.</summary>
    public IReadOnlyList<(ResourceAddress Source, string Uri)> ExternalReferences => _externalReferences.AsReadOnly();

    /// <summary>Gets whether cancellation prevented completion.</summary>
    public bool IsCancelled { get; private set; }

    /// <summary>Gets whether the entire declared scope was successfully inspected.</summary>
    public bool IsComplete => !IsCancelled && _problems.Count == 0;

    /// <summary>Tests whether a typed endpoint was included, rather than merely validated externally.</summary>
    public bool Includes(AssetLocation location) => Included.Contains(Key(location));

    /// <summary>Tests the physical scope boundary, including media not enumerated as definitions.</summary>
    public bool IsWithinScope(AssetLocation location) => Paths.Equals(location.Path, Scope) ||
                                                         location.Path.StartsWith(
                                                             Path.EndsInDirectorySeparator(Scope)
                                                                 ? Scope
                                                                 : Scope + Path.DirectorySeparatorChar,
                                                             OperatingSystem.IsWindows()
                                                                 ? StringComparison.OrdinalIgnoreCase
                                                                 : StringComparison.Ordinal);

    /// <summary>Checks explicitly referenced loose media against the same exclusions used during enumeration.</summary>
    internal bool IsDiscoverable(AssetLocation location) =>
        IsWithinScope(location) && !Path.GetRelativePath(Scope, location.Path)
            .Split(Path.DirectorySeparatorChar).Any(Excluded.Contains);

    internal static ReferenceProblemKind Classify(Exception error) => error switch
    {
        ReferenceInspectionException inspection => inspection.Kind,
        FileNotFoundException or DirectoryNotFoundException => ReferenceProblemKind.Missing,
        UnauthorizedAccessException => ReferenceProblemKind.Inaccessible,
        _ when error.InnerException is not null => Classify(error.InnerException),
        IOException when error is not InvalidDataException => ReferenceProblemKind.Inaccessible,
        _ => ReferenceProblemKind.Invalid
    };

    /// <summary>Scopes a transaction to an inventory file and only the dependencies read by its planner.</summary>
    internal DefinitionReferenceDiscovery(string inventoryFile, CancellationToken cancellation)
    {
        Scope = Path.GetFullPath(inventoryFile);
        _scopeFiles = [Scope];
        _credentials = _ => null;
        _cancellation = cancellation;
    }

    // A snapshot is authoritative, even if the saved archive still contains a deleted entry.
    private readonly bool _snapshotOnly;
    private readonly HashSet<string>? _snapshotPaths;

    internal DefinitionReferenceDiscovery(
        string scope,
        IEnumerable<Content> snapshots,
        CancellationToken cancellation,
        Func<string, string?>? externalCredentials = null)
    {
        Scope = scope;
        _scopeFiles = [];
        _credentials = externalCredentials ?? (_ => null);
        _cancellation = cancellation;
        _snapshotOnly = externalCredentials is null;
        _snapshotPaths = new(Paths) { scope };

        foreach (var content in snapshots)
        {
            cancellation.ThrowIfCancellationRequested();
            _snapshotPaths.Add(content.Location.Path);
            var key = Key(content.Location);
            Contents.Add(key, content);
            Included.Add(key);
        }
    }

    private DefinitionReferenceDiscovery(
        string scope,
        Func<string, string?>? credentials,
        CancellationToken cancellation,
        bool diagnostic = false,
        string? explicitTargetPath = null,
        bool gafOnly = false)
    {
        _gafOnly = gafOnly;
        Scope = Path.TrimEndingDirectorySeparator(Path.GetFullPath(scope));
        _credentials = credentials ?? (_ => null);
        _cancellation = cancellation;
        var paths = new List<string>();

        try
        {
            foreach (var path in Enumerate(Scope, cancellation))
            {
                cancellation.ThrowIfCancellationRequested();
                paths.Add(path);

                try
                {
                    bool explicitScope = Paths.Equals(path, Scope);

                    if (!explicitScope &&
                        !Paths.Equals(path, explicitTargetPath) &&
                        AssetArchiveFormat.IsArchive(path) &&
                        !AssetArchiveFormat.IsDiscoveryCandidate(path, cancellation))
                    {
                        _ordinaryZips.Add(path);
                        continue;
                    }

                    Include(path, archive: explicitScope);
                }
                catch (Exception ex) when (diagnostic && ex is not OperationCanceledException)
                {
                    _problems.Add(ReferenceScanProblem.ForFile(path, ex));
                }
            }
        }
        catch (OperationCanceledException) when (diagnostic)
        {
            IsCancelled = true;
        }
        catch (Exception ex) when (diagnostic)
        {
            _problems.Add(new(Scope, ex.Message, Kind: Classify(ex)));
        }

        _scopeFiles = paths.ToArray();
    }

    /// <summary>Scans all relevant resources or fails clearly; inaccessible resources are never skipped.</summary>
    /// <param name="scope">An existing directory or single .gaf file.</param>
    /// <param name="credentials">Per-archive password provider; paths are absolute. Null means no password.</param>
    /// <param name="cancellation">Cancellation token.</param>
    /// <returns>A complete, validated inventory for the declared scope.</returns>
    public static DefinitionReferenceDiscovery Scan(
        string scope,
        Func<string, string?>? credentials = null,
        CancellationToken cancellation = default)
    {
        var result = new DefinitionReferenceDiscovery(scope, credentials, cancellation);
        result.Analyze();
        return result;
    }

    /// <summary>Uses the same inventory and semantic handlers for read-only exploration, retaining failures and partial results.</summary>
    /// <remarks>Failures can prevent discovery of later references in the affected document. Never use this partial inventory for mutation planning.</remarks>
    public static DefinitionReferenceDiscovery Inspect(
        string scope,
        Func<string, string?>? credentials = null,
        CancellationToken cancellation = default) =>
        InspectCore(scope, credentials, null, cancellation: cancellation);

    /// <summary>Whether an explicit archive query inside the scope needs an additional full-scope inspection.</summary>
    public bool RequiresExplicitArchiveInspection(AssetLocation target) =>
        IsWithinScope(target) &&
        (target.AssetEntryName is not null || AssetArchiveFormat.IsArchive(target.Path)) &&
        (_ordinaryZips.Contains(target.Path) || !_scopeFiles.Contains(target.Path, Paths));

    /// <summary>Inspects the full scope, treating an explicitly queried archive as a package regardless of its entry names.</summary>
    /// <remarks>Only in-scope archives are inspected. Other automatically discovered ZIPs still use the normal heuristic.</remarks>
    public static DefinitionReferenceDiscovery InspectIncludingArchive(
        string scope,
        string archivePath,
        Func<string, string?>? credentials = null,
        CancellationToken cancellation = default) =>
        InspectCore(scope, credentials, null, explicitArchivePath: Path.GetFullPath(archivePath), cancellation: cancellation);

    internal static DefinitionReferenceDiscovery InspectCore(
        string scope,
        Func<string, string?>? credentials,
        ProjectContentDiagnostics? project,
        AssetLocation? target = null,
        string? explicitArchivePath = null,
        CancellationToken cancellation = default)
    {
        var result = new DefinitionReferenceDiscovery(
            scope,
            credentials,
            cancellation,
            diagnostic: true,
            explicitTargetPath: explicitArchivePath ?? target?.Path);

        // Explicit queries may target an archive that was not enumerated (for
        // example a new file after a cached scan). Do not widen the scope.
        if (!result.IsCancelled && explicitArchivePath is not null)
        {
            if (!result.IsWithinScope(new(AssetTypes.Misc, explicitArchivePath)))
                throw new ArgumentException("The explicit archive must be inside the declared scope.");

            if (!result._scopeFiles.Contains(explicitArchivePath, Paths))
            {
                try
                {
                    result.Include(explicitArchivePath, archive: true);
                }
                catch (OperationCanceledException)
                {
                    result.IsCancelled = true;
                }
                catch (Exception ex)
                {
                    result._problems.Add(ReferenceScanProblem.ForFile(explicitArchivePath, ex));
                }
            }
        }

        project?.CaptureInventory(result, result._scopeFiles.Where(path => !result._ordinaryZips.Contains(path)));

        var pending = new Queue<Content>();
        var visited = new HashSet<string>(StringComparer.Ordinal);

        void Enqueue(Content content)
        {
            if (visited.Add(Key(content.Location)))
                pending.Enqueue(content);
        }

        void EnqueueDependency(Content content)
        {
            if (target is not null && Native(content.Location.AssetType))
                Enqueue(content);
        }

        if (target is null)
        {
            foreach (var key in result.Included)
                Enqueue(result.Contents[key]);
        }
        else if (!result.IsCancelled)
        {
            try
            {
                cancellation.ThrowIfCancellationRequested();

                if (!result.IsWithinScope(target))
                    throw new ArgumentException("The diagnostics target must be inside the declared scope.");

                if (target.AssetEntryName is null && AssetArchiveFormat.IsArchive(target.Path))
                {
                    result.ReadArchive(target.Path);

                    foreach (var entry in result.Contents.Values.Where(c => Paths.Equals(c.Location.Path, target.Path)))
                        Enqueue(entry);
                }
                else
                {
                    if (!Native(target.AssetType))
                        throw new ArgumentException("A diagnostics target must be a native definition or archive.");

                    if (!result.Included.Contains(Key(target)))
                        throw new ReferenceInspectionException(ReferenceProblemKind.Missing,
                            $"Target is missing from the scoped inventory: {target}.");

                    Enqueue(result.Contents[Key(target)]);
                }
            }
            catch (OperationCanceledException)
            {
                result.IsCancelled = true;
            }
            catch (Exception ex)
            {
                result._problems.Add(new(target, ex.Message, kind: Classify(ex)));
            }
        }

        while (pending.TryDequeue(out var content))
        {
            try
            {
                cancellation.ThrowIfCancellationRequested();
                project?.CountDocument(content.Location);

                int referenceStart = result.Found.Count;
                content.Document = SemanticPackPlan.Discover(
                    content.Location,
                    content.Bytes,
                    (location, type, selector, stateMachine) =>
                    {
                        var dependency = result.Resolve(location, type, selector, stateMachine);
                        EnqueueDependency(dependency);
                        return (dependency.Location, dependency.Bytes);
                    },
                    result.Found.Add,
                    cancellation,
                    (reference, error) =>
                        result._problems.Add(
                            new(
                                content.Location,
                                error.Message,
                                reference,
                                Classify(error))),
                    (member, uri, field) =>
                        result._externalReferences.Add((new(content.Location, member, field), uri)));

                project?.CheckDocument(result, content, referenceStart, cancellation);
            }
            catch (OperationCanceledException)
            {
                result.IsCancelled = true;
                break;
            }
            catch (Exception ex)
            {
                result._problems.Add(new(content.Location, ex.Message, kind: Classify(ex)));
            }
        }

        // Exploration needs identities and diagnostics, not retained media bytes or passwords.
        result._inspectedFiles = result.Files.Keys.ToArray();

        result.SourceVersions = result.Files.ToDictionary(
            pair => pair.Key,
            pair =>
            {
                var hash = pair.Value is null ? null : DocumentSourceVersion.Hash(pair.Value);

                return new DocumentSourceVersion(
                    pair.Value is null ? DocumentSourceStatus.Missing : DocumentSourceStatus.Available,
                    hash,
                    hash);
            },
            Paths);

        result.Files.Clear();
        result.Archives.Clear();
        result.Contents.Clear();
        result._credentials = _ => null;
        return result;
    }

    /// <summary>Inventories scope before a move adds its explicitly selected endpoints and performs validation.</summary>
    /// <param name="scope">Directory or single archive.</param>
    /// <param name="credentials">Per-archive credential provider.</param>
    /// <param name="cancellation">Cancellation token.</param>
    /// <returns>An unvalidated inventory owned by the planner.</returns>
    internal static DefinitionReferenceDiscovery Inventory(
        string scope,
        Func<string, string?>? credentials,
        CancellationToken cancellation)
        => new(scope, credentials, cancellation);

    /// <summary>Read only GAFs for bulk export. Loose documents are potential outputs, not inputs.</summary>
    internal static DefinitionReferenceDiscovery UnpackInventory(
        string scope,
        Func<string, string?>? credentials,
        CancellationToken cancellation) =>
        new(scope, credentials, cancellation, gafOnly: true);

    /// <summary>Finds inbound references using exact typed physical identity.</summary>
    /// <param name="target">The physical resource to find.</param>
    /// <returns>References in the declared scope, never a project-wide claim.</returns>
    public IReadOnlyList<DefinitionReference> FindInbound(AssetLocation target) =>
        Found.Where(r => Same(r.Target, target)).ToArray();

    /// <summary>Computes exact typed physical identity using platform and GAF comparison rules.</summary>
    /// <param name="location">Physical endpoint.</param>
    /// <returns>Normalized dictionary key.</returns>
    internal static string Key(AssetLocation location) =>
        $"{(int)location.AssetType}|{(OperatingSystem.IsWindows() ? location.Path.ToUpperInvariant() : location.Path)}|{location.AssetEntryName?.ToUpperInvariant()}";

    /// <summary>Compares exact typed endpoints.</summary>
    /// <param name="a">First endpoint.</param>
    /// <param name="b">Second endpoint.</param>
    /// <returns>Whether the endpoints identify the same resource.</returns>
    internal static bool Same(AssetLocation a, AssetLocation b) => Key(a) == Key(b);

    /// <summary>Recognizes the five native definition types.</summary>
    /// <param name="type">Asset type.</param>
    /// <returns>Whether the type contains a native document.</returns>
    internal static bool Native(AssetTypes type) => PackDefinitionDocument.IsNative(type);

    /// <summary>Rejects unsafe names, links, parent-file collisions, and case collisions.</summary>
    /// <param name="path">Absolute physical path.</param>
    internal static void CheckPath(string path)
    {
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

        if (Path.GetDirectoryName(path) is { } root)
            SafeFilePath.Resolve(root, Path.GetFileName(path));
        else if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
                 new DirectoryInfo(path).LinkTarget is not null)
            throw new IOException($"Refusing symbolic link or junction root: {path}.");

        for (var current = path; current is not null; current = Path.GetDirectoryName(current))
        {
            if (current != path && File.Exists(current))
                throw new IOException($"Parent is a file: {current}.");

            var parent = Path.GetDirectoryName(current);

            if (!OperatingSystem.IsWindows() && parent is not null && Directory.Exists(parent) && Directory
                    .EnumerateFileSystemEntries(parent).Any(p =>
                        StringComparer.OrdinalIgnoreCase.Equals(Path.GetFileName(p), Path.GetFileName(current)) &&
                        Path.GetFileName(p) != Path.GetFileName(current)))
                throw new IOException($"Case-only path collision: {current}.");
        }
    }

    private IEnumerable<string> Enumerate(string scope, CancellationToken cancellation = default)
    {
        CheckPath(scope);

        if (File.Exists(scope))
        {
            yield return scope;
            yield break;
        }

        if (!Directory.Exists(scope))
            throw new DirectoryNotFoundException(scope);

        var pending = new Stack<string>();
        pending.Push(scope);

        while (pending.TryPop(out var directory))
            foreach (var path in Directory.EnumerateFileSystemEntries(directory).Order(StringComparer.Ordinal))
            {
                cancellation.ThrowIfCancellationRequested();

                if (Excluded.Contains(Path.GetFileName(path)))
                    continue;

                CheckPath(path); // Reject links rather than silently producing an incomplete inventory.

                if (Directory.Exists(path))
                    pending.Push(path);
                else if (_gafOnly
                    ? Path.GetExtension(path).Equals(".gaf", StringComparison.OrdinalIgnoreCase)
                    : AssetArchiveFormat.IsArchive(path) || Native(AssetImportPlan.InferType(path)))
                    yield return path;
            }
    }

    /// <summary>Snapshots a dependency without following links.</summary>
    /// <param name="path">Absolute physical path.</param>
    /// <returns>Original bytes.</returns>
    internal byte[] Read(string path)
    {
        _cancellation.ThrowIfCancellationRequested();
        CheckPath(path);

        if (!Files.TryGetValue(path, out var bytes))
            Files.Add(path, bytes = File.ReadAllBytes(path));

        return bytes ?? throw new FileNotFoundException("Missing dependency", path);
    }

    /// <summary>Adds an explicitly authorized loose file or complete archive to discovery.</summary>
    /// <param name="path">Absolute physical path.</param>
    /// <param name="archive">Whether the endpoint explicitly identifies an archive, regardless of extension.</param>
    internal void Include(string path, bool archive = false)
    {
        if (archive || AssetArchiveFormat.IsArchive(path))
        {
            ReadArchive(path);

            foreach (var content in Contents.Values.Where(c => Paths.Equals(c.Location.Path, path)))
                Included.Add(Key(content.Location));
        }
        else
        {
            var location = new AssetLocation(AssetImportPlan.InferType(path), path);
            Contents.TryAdd(Key(location), new(location, Read(path)));
            Included.Add(Key(location));
        }
    }

    /// <summary>Opens an archive with its own credential and snapshots all entries.</summary>
    /// <param name="path">Absolute archive path.</param>
    /// <returns>Validated independent snapshot.</returns>
    internal Archive ReadArchive(string path)
    {
        if (Archives.TryGetValue(path, out var result))
            return result;

        var bytes = Read(path);

        try
        {
            using var zip = new ZipFile(new MemoryStream(bytes));
            bool encrypt = zip.Cast<ZipEntry>().Any(entry => entry.AESKeySize > 0);
            bool encrypted = zip.Cast<ZipEntry>().Any(entry => entry.IsCrypted);
            var password = encrypted || (!_gafOnly && _snapshotPaths is null) ? _credentials(path) : null;

            try
            {
                AssetsFile.Validate(path, password);
            }
            catch (Exception ex) when (encrypted)
            {
                throw new ReferenceInspectionException(
                    ReferenceProblemKind.Authentication,
                    $"Authentication required or failed for '{path}'. Open the archive with its correct password and rescan.",
                    ex);
            }

            using var archive = AssetsFile.LoadOrCreate(
                path,
                password,
                encrypt,
                register: false);

            result = new(password, encrypt, AssetImportPlan.Snapshot(archive));
            Archives.Add(path, result);

            foreach (var pair in result.Entries)
            {
                _cancellation.ThrowIfCancellationRequested();
                SafeFilePath.ValidateRelative(pair.Key.AssetName);
                var location = new AssetLocation(pair.Key.AssetType, path, pair.Key.AssetName);
                Contents.Add(Key(location), new(location, pair.Value));
            }

            if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
                throw new IOException($"Archive changed while scanning: {path}.");

            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new InvalidDataException(
                $"Cannot inspect archive '{path}'; verify its contents and credential. {ex.Message}",
                ex);
        }
    }

    /// <summary>Resolves an exact physical reference or an unambiguous logical member.</summary>
    /// <param name="location">Explicit location, or null for logical lookup.</param>
    /// <param name="type">Required type.</param>
    /// <param name="selector">Required member identity when applicable.</param>
    /// <param name="stateMachine">Whether the selector identifies a GANI machine.</param>
    /// <param name="archivePath">Restrict logical lookup to an already opened dependency's own archive.</param>
    /// <returns>The matching resource.</returns>
    internal Content Resolve(
        AssetLocation? location,
        AssetTypes type,
        string? selector,
        bool stateMachine = false,
        string? archivePath = null)
    {
        _cancellation.ThrowIfCancellationRequested();

        if (location is null)
        {
            var comparer = type is AssetTypes.AnimationDefinition or AssetTypes.SpriteDefinition
                ? StringComparer.OrdinalIgnoreCase
                : StringComparer.Ordinal;

            var scope = archivePath is null
                ? Included.Select(key => Contents[key])
                : Contents.Values.Where(c => Paths.Equals(c.Location.Path, archivePath));
            var matches = scope.Where(c => c.Location.AssetType == type &&
                PackDefinitionDocument.Read(type, c.Bytes, c.Location.AssetEntryName ?? c.Location.Path)
                    ?.ContainsMember(selector!, comparer, stateMachine) == true).ToArray();

            if (matches.Length != 1)
            {
                // Runtime pack lookups use registered keys, even if an authoring path is present.
                var advice = (_snapshotOnly, matches.Length) switch
                {
                    (true, 0) => "Define it in this GAF or load the GAF that supplies it first.",
                    (true, _) => "Use unique keys across the loaded GAFs.",
                    _ => "Specify an explicit physical source."
                };

                throw new ReferenceInspectionException(
                    matches.Length == 0 ? ReferenceProblemKind.Missing : ReferenceProblemKind.Ambiguous,
                    $"Logical {type} '{selector}' has {matches.Length} matching documents in scope. {advice}");
            }

            return matches[0];
        }

        if (Contents.TryGetValue(Key(location), out var found))
            return found;

        if (_snapshotOnly || _snapshotPaths?.Contains(location.Path) == true)
            throw new ReferenceInspectionException(
                ReferenceProblemKind.Missing,
                $"Missing packed resource {location} in the archives being validated.");

        if (location.AssetEntryName is not null)
        {
            ReadArchive(location.Path);

            return Contents.GetValueOrDefault(Key(location)) ?? throw new ReferenceInspectionException(
                ReferenceProblemKind.Missing,
                $"Missing typed entry {location}.");
        }

        var inferred = AssetImportPlan.InferType(location.Path);

        if (Native(inferred) && inferred != type)
            throw new InvalidDataException($"Incompatible dependency type: {location}.");

        var loose = new Content(location, Read(location.Path));

        if (_snapshotPaths is not null)
            Contents.Add(Key(location), loose);

        return loose;
    }

    /// <summary>Resolve explicit destination selectors against incoming members, retaining loose origins for analysis.</summary>
    internal void OverlayIncoming(AssetLocation destination, Content incoming)
    {
        // Logical lookup must see only the loose copy, even when an old entry has the same member.
        // Files and Archives keep their original bytes for replacement review and transaction checks.
        var key = Key(destination);
        Included.Remove(key);
        Contents[key] = new(destination, incoming.Bytes);
    }

    /// <summary>Validates and enumerates all included documents using existing format handlers.</summary>
    internal void Analyze()
    {
        Found.Clear();
        _externalReferences.Clear();

        foreach (var content in Included.Select(key => Contents[key]).ToArray())
            content.Document = SemanticPackPlan.Discover(
                content.Location,
                content.Bytes,
                (location, type, selector, stateMachine) =>
                {
                    // Implicit keys belong to the exporting archive. An explicit reference
                    // may still point at a sibling package or an external loose file.
                    var target = Resolve(location, type, selector, stateMachine,
                        archivePath: _gafOnly ? content.Location.Path : null);
                    return (target.Location, target.Bytes);
                },
                Found.Add,
                _cancellation,
                external: (member, uri, field) => _externalReferences.Add((new(content.Location, member, field), uri)));
    }

    /// <summary>Rejects changed scope inventory, changed bytes, or newly occupied destinations.</summary>
    internal void Recheck()
    {
        if (!_scopeFiles.Order(StringComparer.Ordinal).SequenceEqual(Enumerate(Scope).Order(StringComparer.Ordinal)))
            throw new IOException("Search scope changed after planning; scan again.");

        // Keep skipped ZIP paths in the scope inventory and reclassify them
        // before mutation: a newly recognizable package may contain inbound references.
        foreach (var path in _ordinaryZips)
        {
            CheckPath(path);

            if (AssetArchiveFormat.IsDiscoveryCandidate(path))
                throw new IOException($"Archive classification changed after planning: {path}.");
        }

        foreach (var pair in Files)
        {
            CheckPath(pair.Key);

            if (pair.Value is null
                    ? File.Exists(pair.Key) || Directory.Exists(pair.Key)
                    : !File.Exists(pair.Key) || !File.ReadAllBytes(pair.Key).AsSpan().SequenceEqual(pair.Value))
                throw new IOException($"Resource changed after planning: {pair.Key}.");
        }
    }
}
