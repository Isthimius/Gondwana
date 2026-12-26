using System.Security.Cryptography;
using Gondwana.Assets;
using ICSharpCode.SharpZipLib.Zip;

namespace Gondwana.Tooling.Assets;

/// <summary>Previews project-local pack changes. The game GAF and downloaded sources are never overwritten.</summary>
public sealed class AssetPackProject
{
    private readonly DefinitionReferenceDiscovery _scan;
    private readonly string _directory;
    private readonly string _inventory;
    private readonly Dictionary<string, Candidate> _installed = new(StringComparer.Ordinal);
    private readonly Dictionary<string, InstalledAssetPack> _records = new(StringComparer.Ordinal);
    private readonly HashSet<string> _roots = new(StringComparer.Ordinal);

    private sealed record Candidate(AssetPackManifest Manifest, byte[] Bytes)
    {
        internal string Hash => Convert.ToHexString(SHA256.HashData(Bytes));
    }

    /// <summary>Opens a snapshot of the game, inventory and installed files. No changes are made.</summary>
    public AssetPackProject(string gameArchive, CancellationToken cancellation = default)
    {
        GameArchive = Path.GetFullPath(gameArchive);

        if (!File.Exists(GameArchive))
            throw new FileNotFoundException($"Missing game archive: {GameArchive}");

        _directory = Path.GetDirectoryName(GameArchive)!;
        _inventory = Path.Combine(_directory, AssetPackInventory.FileName);
        _scan = DefinitionReferenceDiscovery.Inventory(GameArchive, null, cancellation);
        DefinitionReferenceDiscovery.CheckPath(_inventory);

        if (!File.Exists(_inventory))
        {
            _scan.Files.Add(_inventory, null);
            return;
        }

        using var stream = new MemoryStream(_scan.Read(_inventory), writable: false);
        var inventory = AssetPackInventory.Read(stream);

        foreach (var item in inventory.Packs)
        {
            var candidate = Read(Path.Combine(_directory, item.RelativePath));

            if (candidate.Manifest.Id != item.Id || candidate.Manifest.Version != item.Version)
                throw new InvalidDataException($"Installed identity differs from {item.Id} {item.Version}. Review {item.RelativePath}.");

            _installed.Add(item.Id, candidate);
            _records.Add(item.Id, item);

            if (item.IsRoot)
                _roots.Add(item.Id);
        }

        inventory.Verify(_installed.Values.Select(candidate => candidate.Manifest));
    }

    public string GameArchive { get; }

    /// <summary>Lists all installed packs in dependency order, including locally edited copies.</summary>
    public IEnumerable<string> List()
    {
        foreach (var (id, item) in _records)
        {
            var changed = Edited(id) ? " (locally modified)" : "";
            var role = item.IsRoot ? "root" : "dependency";
            yield return $"{id} {item.Version} [{role}] {item.RelativePath}{changed}";
        }
    }

    /// <summary>Installs or explicitly updates one selected root. Required archives are taken from its directory.</summary>
    public AssetPackChange Install(string file, bool update = false, CancellationToken cancellation = default)
    {
        var path = Path.GetFullPath(file);
        var incoming = Read(path);
        var id = incoming.Manifest.Id;
        var current = _installed.GetValueOrDefault(id);

        if (update && current is null)
            throw new InvalidOperationException($"Pack '{id}' is not installed.");

        if (!update && current is not null && !current.Bytes.AsSpan().SequenceEqual(incoming.Bytes))
            throw new InvalidOperationException($"'{id}' is already installed. Use packs update to review a replacement.");

        var selected = new Dictionary<string, Candidate>(_installed, StringComparer.Ordinal) { [id] = incoming };
        var roots = new HashSet<string>(_roots, StringComparer.Ordinal);

        if (!update)
            roots.Add(id);

        var pending = new Queue<Candidate>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        pending.Enqueue(incoming);

        while (pending.TryDequeue(out var parent))
        {
            cancellation.ThrowIfCancellationRequested();

            if (!visited.Add(parent.Manifest.Id))
                continue;

            foreach (var dependency in parent.Manifest.Dependencies)
            {
                if (selected.TryGetValue(dependency.Id, out var previous) &&
                    (previous.Manifest.Version == dependency.Version || roots.Contains(dependency.Id)))
                    continue;

                var source = Path.Combine(Path.GetDirectoryName(path)!, dependency.Id + ".gaf");
                var provider = Read(source);

                if (provider.Manifest.Id != dependency.Id || provider.Manifest.Version != dependency.Version)
                    throw new InvalidDataException($"Expected {dependency.Id} {dependency.Version} in {source}.");

                selected[dependency.Id] = provider;
                pending.Enqueue(provider);
            }
        }

        return Plan(selected, roots, cancellation);
    }

    /// <summary>Removes an explicit root and any dependencies no longer reachable from another root.</summary>
    public AssetPackChange Remove(string id, CancellationToken cancellation = default)
    {
        var roots = new HashSet<string>(_roots, StringComparer.Ordinal);

        if (!roots.Remove(id))
            throw new InvalidOperationException($"'{id}' is not a directly installed pack.");

        if (_installed.Values.Any(pack => pack.Manifest.Dependencies.Any(dependency => dependency.Id == id)))
            throw new InvalidOperationException($"Another installed pack requires '{id}'.");

        return Plan(_installed, roots, cancellation);
    }

    private Candidate Read(string path)
    {
        DefinitionReferenceDiscovery.CheckPath(path);
        var bytes = _scan.Read(path);
        AssetsFile.Validate(path);
        using var stream = new MemoryStream(bytes, writable: false);
        using var archive = AssetsFile.Load(stream, password: null, register: false, sourcePath: path);
        var manifest = AssetPackManifest.Read(archive) ??
            throw new InvalidDataException($"No asset pack manifest in {path}.");
        var name = manifest.Id + ".gaf";

        if (!StringComparer.Ordinal.Equals(Path.GetFileName(path), name))
            bytes = RenameDownload(archive, path, name);

        return new(manifest, bytes);
    }

    private static byte[] RenameDownload(AssetsFile archive, string path, string name)
    {
        // First rebase self-references as a sibling rename. Moving the resulting set
        // together preserves relative paths to the other declared providers.
        var entries = AssetArchiveCopy.RelocateEntries(path, AssetImportPlan.Snapshot(archive),
            Path.Combine(Path.GetDirectoryName(path)!, name));
        using var bytes = new MemoryStream();

        using (var zip = new ZipOutputStream(bytes) { IsStreamOwner = false })
        {
            foreach (var (key, data) in entries.OrderBy(entry => entry.Key.ToString(), StringComparer.Ordinal))
            {
                // Fixed entry times make repeated previews and installs byte-identical.
                zip.PutNextEntry(new ZipEntry(key.ToString()) { DateTime = new DateTime(2000, 1, 1) });
                zip.Write(data, 0, data.Length);
                zip.CloseEntry();
            }

            zip.Finish();
        }

        return bytes.ToArray();
    }

    private bool Edited(string id) => !_installed[id].Hash.Equals(_records[id].Sha256, StringComparison.OrdinalIgnoreCase);

    private AssetPackChange Plan(
        Dictionary<string, Candidate> selected,
        HashSet<string> roots,
        CancellationToken cancellation)
    {
        var reachable = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Queue<string>(roots);

        while (pending.TryDequeue(out var id))
        {
            if (!reachable.Add(id))
                continue;

            foreach (var dependency in selected[id].Manifest.Dependencies)
                pending.Enqueue(dependency.Id);
        }

        var order = AssetPackLoadOrder.Resolve(reachable.Select(id => selected[id].Manifest));
        var final = new Dictionary<string, byte[]>(DefinitionReferenceDiscovery.Paths);
        var writes = new Dictionary<string, byte[]>(DefinitionReferenceDiscovery.Paths);
        var removals = new HashSet<string>(DefinitionReferenceDiscovery.Paths);
        var inventory = new AssetPackInventory();
        var preview = new List<string>();

        foreach (var pack in order)
        {
            var candidate = selected[pack.Id];
            var previous = _installed.GetValueOrDefault(pack.Id);
            bool unchanged = previous is not null && previous.Bytes.AsSpan().SequenceEqual(candidate.Bytes);
            var hash = unchanged ? _records[pack.Id].Sha256 : candidate.Hash;
            var item = new InstalledAssetPack(pack.Id, pack.Version, hash, roots.Contains(pack.Id));
            var path = Path.Combine(_directory, item.RelativePath);
            inventory.Packs.Add(item);
            final.Add(path, candidate.Bytes);

            if (unchanged)
            {
                if (_records[pack.Id].IsRoot != item.IsRoot)
                    preview.Add($"Keep {pack.Id} {pack.Version} as a directly installed pack.");

                continue;
            }

            DefinitionReferenceDiscovery.CheckPath(path);

            if (previous is null)
            {
                if (File.Exists(path) || Directory.Exists(path))
                    throw new IOException($"Unmanaged destination already exists: {path}.");

                _scan.Files.TryAdd(path, null);
            }
            else
                ProtectChanges(pack.Id);

            preview.Add($"{(previous is null ? "Install" : "Update")} {pack.Id} {pack.Version} at {path}");
            writes.Add(path, candidate.Bytes);
        }

        foreach (var (id, pack) in _records)
        {
            if (reachable.Contains(id))
                continue;

            ProtectChanges(id);
            var path = Path.Combine(_directory, pack.RelativePath);
            preview.Add($"Remove {id} {pack.Version} from {path}");
            removals.Add(path);
        }

        var validation = AssetPackValidator.ValidateInstallation(GameArchive, final, cancellation);

        if (!validation.IsValid)
            throw new InvalidDataException(string.Join(Environment.NewLine,
                validation.Diagnostics.Where(issue => !issue.IsWarning)
                    .Select(issue => $"{issue.Source}: {issue.Message}")));

        foreach (var warning in validation.Diagnostics)
            preview.Add($"Warning: {warning.Source}: {warning.Message}");

        if (inventory.Packs.Count == 0)
            removals.Add(_inventory);
        else
        {
            var bytes = inventory.ToBytes();

            if (!_scan.Files[_inventory].AsSpan().SequenceEqual(bytes))
                writes.Add(_inventory, bytes);
        }

        if (writes.ContainsKey(_inventory) || removals.Contains(_inventory))
            preview.Add($"{(writes.ContainsKey(_inventory) ? "Write" : "Remove")} {_inventory}");

        _scan.Recheck();
        var transaction = new AssetFileTransaction(_scan, writes, new(), removals, [], preview);
        return new(transaction, preview.AsReadOnly(), writes.Count + removals.Count);
    }

    private void ProtectChanges(string id)
    {
        if (Edited(id))
            throw new InvalidOperationException($"Preserve local edits to {_records[id].RelativePath} before updating or removing '{id}'.");
    }
}

/// <summary>Reviewed project changes. Commit checks input bytes again before installation.</summary>
public sealed class AssetPackChange
{
    private readonly AssetFileTransaction _transaction;

    internal AssetPackChange(AssetFileTransaction transaction, IReadOnlyList<string> preview, int changedFiles)
    {
        _transaction = transaction;
        Preview = preview;
        ChangedFiles = changedFiles;
    }

    public IReadOnlyList<string> Preview { get; }
    public int ChangedFiles { get; }

    public void Commit(CancellationToken cancellation = default) => CommitCore(null, cancellation);

    internal void CommitCore(Action<string, int>? checkpoint, CancellationToken cancellation)
    {
        if (ChangedFiles > 0)
            _transaction.CommitCore(checkpoint, cancellation);
    }
}
