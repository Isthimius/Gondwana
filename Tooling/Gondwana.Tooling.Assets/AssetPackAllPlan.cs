using Gondwana.Assets;
using ICSharpCode.SharpZipLib.Zip;

namespace Gondwana.Tooling.Assets;

/// <summary>Reviews one transaction that packs active loose definitions and their media by directory.</summary>
public sealed class AssetPackAllPlan
{
    private readonly DefinitionReferenceDiscovery _scan;

    private AssetPackAllPlan(DefinitionReferenceDiscovery scan, string destination)
    {
        _scan = scan;
        Destination = destination;
    }

    /// <summary>The root output, or the first nested output when only subdirectories contribute files.</summary>
    public string Destination { get; }

    /// <summary>All archives receiving loose files, with the root first when used. Planning writes nothing.</summary>
    public IReadOnlyList<string> Destinations { get; private init; } = [];

    /// <summary>The transaction to commit after review, or null if there are no active loose definitions.</summary>
    public AssetRelocationPlan? Relocation { get; private init; }

    /// <summary>Number of loose documents selected, including unreferenced definitions.</summary>
    public int DefinitionCount { get; private init; }

    /// <summary>Number of loose documents left in place because their editor is inactive.</summary>
    public int SkippedDefinitionCount { get; private init; }

    /// <summary>Number of distinct media files retired, even when a file supplies multiple entry types.</summary>
    public int MediaCount { get; private init; }

    /// <summary>Number of existing typed entries replaced if the transaction is committed.</summary>
    public int ReplacementCount => Relocation?.ReplacementCount ?? 0;

    /// <summary>Review of the selected definitions, dependencies, exclusions, replacements and files affected.</summary>
    public IReadOnlyList<string> Preview { get; private init; } = [];

    /// <summary>Checks the reviewed inputs before confirmation. Commit independently rechecks them before installation.</summary>
    public bool IsCurrent()
    {
        try
        {
            _scan.Recheck();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Plans a recursive batch without modifying files, opening editors or registering engine resources.</summary>
    /// <param name="scope">Working directory whose definitions and inbound references should be inspected.</param>
    /// <param name="archivePath">New or existing GAF for root files. Each participating subdirectory gets its own namesake GAF.</param>
    /// <param name="activeDefinitionTypes">Native document types with active editor registrations.</param>
    /// <param name="credentials">Password provider for protected archives and each new destination.</param>
    /// <param name="encryptEmptyArchive">Known protection setting for an existing, empty destination.</param>
    /// <param name="cancellation">Cancels the scan or plan before any files change.</param>
    /// <returns>A reviewable plan. Resolve outside loose dependencies before retrying.</returns>
    public static AssetPackAllPlan Create(
        string scope,
        string archivePath,
        IEnumerable<AssetTypes> activeDefinitionTypes,
        Func<string, string?>? credentials = null,
        bool? encryptEmptyArchive = null,
        CancellationToken cancellation = default) =>
        Create(scope, archivePath, activeDefinitionTypes, true, credentials, encryptEmptyArchive, cancellation);

    /// <summary>Plans a batch without modifying files, opening editors or registering engine resources.</summary>
    /// <param name="scope">Working directory whose definitions and inbound references should be inspected.</param>
    /// <param name="archivePath">New or existing GAF for root files. Each participating subdirectory gets its own namesake GAF.</param>
    /// <param name="activeDefinitionTypes">Native document types with active editor registrations.</param>
    /// <param name="includeSubdirectories">Allow nested loose definitions and media to move.
    /// The full working directory is always checked for references to moved files.</param>
    /// <param name="credentials">Password provider for protected archives and each new destination.</param>
    /// <param name="encryptEmptyArchive">Known protection setting for an existing, empty destination.</param>
    /// <param name="cancellation">Cancels the scan or plan before any files change.</param>
    /// <returns>A reviewable plan. Resolve outside loose dependencies before retrying.</returns>
    public static AssetPackAllPlan Create(
        string scope,
        string archivePath,
        IEnumerable<AssetTypes> activeDefinitionTypes,
        bool includeSubdirectories,
        Func<string, string?>? credentials = null,
        bool? encryptEmptyArchive = null,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(activeDefinitionTypes);
        cancellation.ThrowIfCancellationRequested();

        if (!Directory.Exists(scope))
            throw new DirectoryNotFoundException($"Choose an existing working directory: {scope}");

        var destination = Path.GetFullPath(archivePath);

        if (!Path.GetExtension(destination).Equals(".gaf", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a .gaf destination.", nameof(archivePath));

        DefinitionReferenceDiscovery.CheckPath(destination);
        var existing = File.Exists(destination);
        var active = activeDefinitionTypes.ToHashSet();

        string? Password(string path)
        {
            if (!File.Exists(path))
                return credentials?.Invoke(path);

            using var zip = new ZipFile(path);

            if (DefinitionReferenceDiscovery.Paths.Equals(path, destination) && zip.Count == 0 && encryptEmptyArchive.HasValue)
            {
                var password = credentials?.Invoke(path);

                if (encryptEmptyArchive.Value && string.IsNullOrEmpty(password))
                    throw new InvalidDataException($"A password is required for the protected destination: {path}");

                return password;
            }

            return zip.Cast<ZipEntry>().Any(entry => entry.IsCrypted) ? credentials?.Invoke(path) : null;
        }

        var scan = DefinitionReferenceDiscovery.Inventory(scope, Password, cancellation);

        if (existing)
            scan.Include(destination, archive: true);

        // Limit what can be retired without hiding nested consumers from reference repair.
        bool InRoot(string path) => DefinitionReferenceDiscovery.Paths.Equals(Path.GetDirectoryName(path), scan.Scope);
        bool CanMove(AssetLocation location) => includeSubdirectories || InRoot(location.Path);

        var loose = scan.Included.Select(key => scan.Contents[key].Location)
            .Where(location => location.AssetEntryName is null && PackDefinitionDocument.IsNative(location.AssetType))
            .Where(CanMove)
            .OrderBy(location => location.Path, StringComparer.Ordinal).ToArray();
        var selected = loose.Where(location => active.Contains(location.AssetType)).ToArray();
        var skipped = loose.Where(location => !active.Contains(location.AssetType)).ToArray();
        var preview = new List<string>
        {
            includeSubdirectories
                ? "Move files into a separate GAF for each directory with selected content."
                : "Move files from the working directory only. Nested references are still checked.",
            $"Loose definitions: {selected.Length}. Skipped (inactive editor): {skipped.Length}."
        };

        foreach (var document in skipped)
            preview.Add($"Keep loose: {document}");

        if (selected.Length == 0)
        {
            preview.Add("No active loose definitions to move.");

            return new(scan, destination)
            {
                SkippedDefinitionCount = skipped.Length,
                Preview = preview.AsReadOnly()
            };
        }

        var outputs = new Dictionary<string, string>(DefinitionReferenceDiscovery.Paths);

        AssetLocation Packed(AssetLocation source)
        {
            var directory = Path.GetDirectoryName(source.Path)!;
            var archive = InRoot(source.Path)
                ? destination
                : Path.Combine(directory, Path.GetFileName(directory) + ".gaf");

            if (!outputs.TryAdd(archive, directory) && !DefinitionReferenceDiscovery.Paths.Equals(outputs[archive], directory))
                throw new InvalidDataException($"Choose a different root GAF. A subdirectory already targets {destination}.");

            return new(source.AssetType, archive, Path.GetFileName(source.Path));
        }

        // Discover referenced media only after the complete set of incoming documents is visible.
        foreach (var document in selected)
            scan.OverlayIncoming(Packed(document), scan.Contents[DefinitionReferenceDiscovery.Key(document)]);

        scan.Analyze();
        var sources = selected.Select(document => document.Path).ToHashSet(DefinitionReferenceDiscovery.Paths);
        var dependencies = scan.References.Where(reference => reference.Document.AssetEntryName is null &&
                sources.Contains(reference.Document.Path))
            .Select(reference => reference.Target).DistinctBy(DefinitionReferenceDiscovery.Key)
            .OrderBy(target => target.Path, StringComparer.Ordinal).ToArray();
        var outside = dependencies.Where(target => target.AssetEntryName is null && !scan.IsDiscoverable(target))
            .Select(target => target.Path).Distinct(DefinitionReferenceDiscovery.Paths).ToArray();

        if (outside.Length != 0)
            throw new InvalidDataException(
                "Loose dependencies outside the working directory or in excluded folders cannot be moved. " +
                "Choose a wider working directory or relocate these files and update their references first:" +
                Environment.NewLine + string.Join(Environment.NewLine, outside));

        foreach (var target in dependencies.Where(target => target.AssetEntryName is not null))
            preview.Add($"Keep packed dependency: {target}");

        foreach (var target in dependencies.Where(target => target.AssetEntryName is null && !CanMove(target)))
            preview.Add($"Keep loose dependency in subdirectory: {target}");

        foreach (var remote in scan.ExternalReferences.Where(item => item.Source.Location.AssetEntryName is null &&
                     sources.Contains(item.Source.Location.Path)))
            preview.Add($"Keep URI for {remote.Source}: {remote.Uri}");

        var media = dependencies.Where(target => target.AssetEntryName is null && !PackDefinitionDocument.IsNative(target.AssetType))
            .Where(CanMove)
            .Select(target => target.Path).ToHashSet(DefinitionReferenceDiscovery.Paths);

        // A surviving document (including a skipped GVID) can use the same bytes under
        // another asset type. Give each type its own entry while retiring each path once.
        var sharedMedia = scan.References.Select(reference => reference.Target)
            .Where(target => target.AssetEntryName is null && media.Contains(target.Path))
            .DistinctBy(DefinitionReferenceDiscovery.Key);
        var mappings = selected.Concat(sharedMedia)
            .OrderBy(source => source.Path, StringComparer.Ordinal).ThenBy(source => source.AssetType)
            .Select(source => new ReferenceRelocation(source, Packed(source)))
            .ToArray();

        var destinations = outputs.Keys
            .OrderByDescending(path => DefinitionReferenceDiscovery.Paths.Equals(path, destination))
            .ThenBy(path => path, StringComparer.Ordinal)
            .ToArray();

        foreach (var path in destinations)
            preview.Add($"Destination: {path}");

        foreach (var group in mappings.GroupBy(mapping => mapping.Source.AssetType).OrderBy(group => group.Key))
            preview.Add($"{group.Key}: {group.Count()}");

        sources.UnionWith(media);
        var relocation = AssetRelocationPlan.CreateArchiveMove(
            scan, destination, mappings, sources, encryptEmptyArchive, cancellation, Password);

        preview.Add($"Original files to remove: {relocation.RetiredFiles.Count}. Entries to replace: {relocation.ReplacementCount}.");

        if (!includeSubdirectories)
        {
            foreach (var path in relocation.AffectedFiles)
                if (!InRoot(path) && !DefinitionReferenceDiscovery.Paths.Equals(path, destination))
                    preview.Add($"Update references in subdirectory: {path}");
        }

        preview.AddRange(relocation.Preview);

        return new(scan, destinations[0])
        {
            Destinations = Array.AsReadOnly(destinations),
            DefinitionCount = selected.Length,
            SkippedDefinitionCount = skipped.Length,
            MediaCount = media.Count,
            Relocation = relocation,
            Preview = preview.AsReadOnly()
        };
    }
}
