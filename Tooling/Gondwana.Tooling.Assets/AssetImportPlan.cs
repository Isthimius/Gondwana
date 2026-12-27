using Gondwana.Assets;

namespace Gondwana.Tooling.Assets;

/// <summary>A reviewed loose input and its exact destination identity.</summary>
/// <param name="FilePath">The loose source. Add keeps it. Move removes it only on a successful disk commit.</param>
/// <param name="AssetType">The selected asset type.</param>
/// <param name="EntryName">The destination entry name.</param>
public sealed record AssetImportSource(string FilePath, AssetTypes AssetType, string EntryName);

/// <summary>Prepares semantic imports against a borrowed archive's current in-memory state.</summary>
public sealed class AssetImportPlan
{
    private readonly AssetsFile _destination;
    private readonly Dictionary<AssetsFileEntry, byte[]> _before;
    private readonly string _path;

    private AssetImportPlan(
        AssetsFile destination,
        Dictionary<AssetsFileEntry, byte[]> before,
        IReadOnlyDictionary<AssetsFileEntry, byte[]> writes,
        IReadOnlyList<string> preview)
    {
        _destination = destination;
        _path = destination.SourcePath!;
        _before = before;
        Writes = writes;
        ReplacementCount = writes.Keys.Count(before.ContainsKey);
        Preview = preview;
    }

    /// <summary>Gets additions, replacements, reused entries, rewritten references, and external dependencies.</summary>
    public IReadOnlyList<string> Preview { get; }

    internal IReadOnlyDictionary<AssetsFileEntry, byte[]> Writes { get; }

    internal IEnumerable<KeyValuePair<AssetsFileEntry, byte[]>> Additions =>
        Writes.Where(pair => !_before.ContainsKey(pair.Key));

    internal byte[]? Original(AssetsFileEntry key) => _before.GetValueOrDefault(key);

    /// <summary>Gets the number of new physical entries.</summary>
    public int AdditionCount => Writes.Count - ReplacementCount;

    /// <summary>Gets the number of selected existing entries whose stored bytes will change.</summary>
    public int ReplacementCount { get; }

    /// <summary>Gets whether this plan belongs to the supplied borrowed archive instance.</summary>
    /// <param name="archive">The editor's current archive.</param>
    /// <returns>Whether the exact instance owns this plan.</returns>
    public bool Targets(AssetsFile archive) => ReferenceEquals(_destination, archive);

    /// <summary>Infers standard asset types using the CLI defaults without reading configuration files.</summary>
    /// <param name="path">The source filename.</param>
    /// <returns>The inferred type, or Misc for an unknown extension.</returns>
    public static AssetTypes InferType(string path) => AssetTypeMap.BuildDefault().Infer(path, AssetTypes.Misc);

    /// <summary>Prepares complete documents and optionally their explicit dependency closure without mutation or saving.</summary>
    /// <param name="destination">The borrowed current archive, including unsaved edits.</param>
    /// <param name="sources">Reviewed source types and entry names.</param>
    /// <param name="importDependencies">Whether resolvable physical dependencies should also be copied.</param>
    /// <param name="cancellation">Cancellation token.</param>
    /// <returns>A prepared plan containing the reviewed additions and reference rewrites.</returns>
    public static AssetImportPlan Create(
        AssetsFile destination,
        IEnumerable<AssetImportSource> sources,
        bool importDependencies,
        CancellationToken cancellation = default) =>
        Prepare(destination, sources, importDependencies, allowReplacements: false, cancellation);

    /// <summary>Allows replacement of explicit selections only. Inspect the preview before applying.</summary>
    /// <param name="destination">The borrowed current archive, including unsaved edits.</param>
    /// <param name="sources">Reviewed loose inputs with unique typed destination names.</param>
    /// <param name="importDependencies">Whether to copy dependencies without replacing conflicting entries.</param>
    /// <param name="cancellation">Cancellation token.</param>
    /// <returns>A plan listing each replacement and excluding unchanged bytes from writes.</returns>
    public static AssetImportPlan CreateWithReplacements(
        AssetsFile destination,
        IEnumerable<AssetImportSource> sources,
        bool importDependencies,
        CancellationToken cancellation = default) =>
        Prepare(destination, sources, importDependencies, allowReplacements: true, cancellation);

    /// <summary>Copies complete typed entries from a borrowed GAF, including its unsaved edits.</summary>
    /// <param name="destination">Destination draft, which remains unchanged until Apply.</param>
    /// <param name="source">Source draft. Neither archive is saved or disposed.</param>
    /// <param name="entries">Whole entries to copy under their existing names.</param>
    /// <param name="includeDependencies">Also copy recursively referenced files and entries.</param>
    /// <param name="updateReferences">Redirect matching references within the destination.</param>
    /// <param name="credentials">Passwords for other referenced archives.</param>
    /// <param name="cancellation">Cancellation token.</param>
    public static AssetImportPlan CreateCopy(
        AssetsFile destination,
        AssetsFile source,
        IEnumerable<AssetsFileEntry> entries,
        bool includeDependencies,
        bool updateReferences,
        Func<string, string?>? credentials = null,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentException.ThrowIfNullOrWhiteSpace(source.SourcePath);
        var path = Path.GetFullPath(source.SourcePath);
        var selected = entries.Select(entry => new AssetLocation(entry.AssetType, path, entry.AssetName)).ToArray();

        return PrepareCopy(destination, source, selected, includeDependencies, updateReferences, credentials, cancellation);
    }

    /// <summary>Copies a referenced loose resource under its filename, preserving the original.</summary>
    /// <param name="destination">Destination draft, which remains unchanged until Apply.</param>
    /// <param name="looseSource">A typed physical loose file identified by validation.</param>
    /// <param name="includeDependencies">Also copy recursively referenced files and entries.</param>
    /// <param name="updateReferences">Redirect matching references within the destination.</param>
    /// <param name="credentials">Passwords for other referenced archives.</param>
    /// <param name="cancellation">Cancellation token.</param>
    public static AssetImportPlan CreateCopy(
        AssetsFile destination,
        AssetLocation looseSource,
        bool includeDependencies,
        bool updateReferences,
        Func<string, string?>? credentials = null,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(looseSource);

        if (looseSource.AssetEntryName is not null || AssetArchiveFormat.IsArchive(looseSource.Path))
            throw new ArgumentException("Select a loose file or open the source archive.", nameof(looseSource));

        return PrepareCopy(destination, null, [looseSource], includeDependencies, updateReferences, credentials, cancellation);
    }

    private static AssetImportPlan PrepareCopy(
        AssetsFile destination,
        AssetsFile? source,
        AssetLocation[] selected,
        bool includeDependencies,
        bool updateReferences,
        Func<string, string?>? credentials,
        CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentException.ThrowIfNullOrWhiteSpace(destination.SourcePath);
        cancellation.ThrowIfCancellationRequested();
        var path = Path.GetFullPath(destination.SourcePath);

        if (selected.Length == 0 || DefinitionReferenceDiscovery.Paths.Equals(path, selected[0].Path))
            throw new InvalidDataException("Select entries from a different source.");

        var before = Snapshot(destination);
        var (writes, preview) = SemanticPackPlan.PrepareCopy(
            path, before, source, selected, includeDependencies, updateReferences, credentials, cancellation);

        return new(destination, before, writes, preview);
    }

    private static AssetImportPlan Prepare(
        AssetsFile destination,
        IEnumerable<AssetImportSource> sources,
        bool importDependencies,
        bool allowReplacements,
        CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(sources);
        cancellation.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(destination.SourcePath))
            throw new InvalidOperationException(
                "The destination archive requires a physical path before importing definitions.");

        var before = Snapshot(destination);

        var (writes, preview) = SemanticPackPlan.PrepareImport(
            destination,
            before,
            sources.ToArray(),
            importDependencies,
            allowReplacements,
            cancellation);

        return new(
            destination,
            before,
            writes,
            preview);
    }

    /// <summary>Applies all prepared writes or rolls them back without saving or disposing the borrowed archive.</summary>
    /// <param name="cancellation">Cancellation token.</param>
    /// <returns>The number of added and replaced entries.</returns>
    public int Apply(CancellationToken cancellation = default) => ApplyCore(null, cancellation);

    /// <summary>Executes the transaction with an optional per-entry writer for fault-injection tests.</summary>
    /// <param name="cancellation">Cancellation token.</param>
    /// <param name="write">Optional writer; null uses the archive's ordinary byte add operation.</param>
    /// <returns>The number of added and replaced entries.</returns>
    internal int ApplyCore(Action<AssetsFileEntry, byte[]>? write, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        ValidateCurrent();
        var attempted = new List<AssetsFileEntry>();

        try
        {
            foreach (var pair in Writes)
            {
                cancellation.ThrowIfCancellationRequested();
                attempted.Add(pair.Key);

                if (write is not null)
                    write(pair.Key, pair.Value);
                else
                    Store(pair.Key, pair.Value);
            }

            cancellation.ThrowIfCancellationRequested();
        }
        catch
        {
            foreach (var key in attempted)
            {
                if (_before.TryGetValue(key, out var original))
                    Store(key, original);
                else
                    _destination.Remove(key.AssetType, key.AssetName);
            }

            throw;
        }

        return Writes.Count;
    }

    private void Store(AssetsFileEntry key, byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        _destination.Add(key.AssetType, key.AssetName, stream);
    }

    internal void ValidateCurrent()
    {
        var current = Snapshot(_destination);

        if (_path != _destination.SourcePath || current.Count != _before.Count ||
            _before.Any(pair =>
                !current.TryGetValue(pair.Key, out var bytes) || !bytes.AsSpan().SequenceEqual(pair.Value)))
            throw new InvalidOperationException("The archive changed after preview. Prepare a new import plan.");
    }

    /// <summary>Copies current in-memory entry bytes without saving or assuming disk contents match.</summary>
    /// <param name="archive">The borrowed archive.</param>
    /// <returns>An independent typed snapshot.</returns>
    internal static Dictionary<AssetsFileEntry, byte[]> Snapshot(AssetsFile archive)
    {
        var result = new Dictionary<AssetsFileEntry, byte[]>();

        foreach (var entry in archive.GetAllEntries())
        {
            using var stream = archive.Get(entry.AssetType, entry.AssetName)!;
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            result.Add(new() { AssetType = entry.AssetType, AssetName = entry.AssetName }, buffer.ToArray());
        }

        return result;
    }
}
