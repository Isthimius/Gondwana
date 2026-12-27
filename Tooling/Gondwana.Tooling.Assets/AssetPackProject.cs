using System.Security.Cryptography;
using Gondwana.Assets;

namespace Gondwana.Tooling.Assets;

/// <summary>Previews project-local pack changes. The game GAF and downloaded sources are never overwritten.</summary>
public sealed class AssetPackProject
{
    private readonly DefinitionReferenceDiscovery _scan;
    private readonly string _directory;
    private readonly string _inventory;
    private readonly AssetPackInventory _installed = new();

    /// <summary>Opens a snapshot of the game, inventory and installed files. No changes are made.</summary>
    public AssetPackProject(string gameArchive, CancellationToken cancellation = default)
    {
        GameArchive = Path.GetFullPath(gameArchive);

        _directory = Path.GetDirectoryName(GameArchive)!;
        _inventory = Path.Combine(_directory, AssetPackInventory.FileName);
        DefinitionReferenceDiscovery.CheckPath(_inventory);

        if (!File.Exists(_inventory))
        {
            // Seed the first install for an older project. Only the commit writes packs.json.
            if (!File.Exists(GameArchive))
                throw new FileNotFoundException($"Missing game archive: {GameArchive}");

            _scan = DefinitionReferenceDiscovery.Inventory(GameArchive, null, cancellation);
            _scan.Files.Add(_inventory, null);
            _installed.Packs.Add(new(Path.GetFileName(GameArchive)));
            return;
        }

        // Scope the transaction to listed archives. The game may have been renamed or omitted.
        var bytes = File.ReadAllBytes(_inventory);
        using var stream = new MemoryStream(bytes, writable: false);
        _installed = AssetPackInventory.Read(stream);
        var first = _installed.Packs.FirstOrDefault();
        _scan = DefinitionReferenceDiscovery.Inventory(first is null ? GameArchive : Destination(first), null, cancellation);
        _scan.Files.Add(_inventory, bytes);

        foreach (var item in _installed.Packs)
            ReadArchive(Destination(item));
    }

    public string GameArchive { get; }

    /// <summary>Lists every startup GAF in load order, marking locally edited installations.</summary>
    public IEnumerable<string> List()
    {
        foreach (var item in _installed.Packs)
            yield return item.RelativePath + (Edited(item) ? " (locally modified)" : "");
    }

    /// <summary>Copies one GAF unchanged. Updating an existing copy preserves its load order.</summary>
    public AssetPackChange Install(string file, bool update = false, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        var path = Path.GetFullPath(file);
        var name = Path.GetFileName(path);

        if (!AssetPackInventory.IsValidFileName(name))
            throw new InvalidDataException($"Expected a portable .gaf filename. Cannot install '{name}'.");

        var previous = Find(name);

        if (_installed.Packs.Any(pack => pack.RelativePath.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"'{name}' is already a project archive. Choose a different pack filename.");

        if (update && previous is null)
            throw new InvalidOperationException($"'{name}' is not installed.");

        if (previous is not null && previous.FileName != name)
            throw new InvalidOperationException($"Use the exact installed filename '{previous.FileName}'.");

        var incoming = ReadArchive(path);

        if (!update && previous is not null && !_scan.Read(Destination(previous)).AsSpan().SequenceEqual(incoming))
            throw new InvalidOperationException($"'{name}' is already installed. Use packs update to review a replacement.");

        return Plan(previous ?? new($"packs/{name}", Hash(incoming)), incoming, cancellation);
    }

    /// <summary>Removes one installed GAF by filename or stem, keeping all other copies.</summary>
    public AssetPackChange Remove(string name, CancellationToken cancellation = default)
    {
        var item = Find(name) ?? Find(name + ".gaf")
            ?? throw new InvalidOperationException($"'{name}' is not installed.");

        return Plan(item, null, cancellation);
    }

    private InstalledAssetPack? Find(string name) =>
        _installed.Packs.Find(item => item.RelativePath.Equals($"packs/{name}", StringComparison.OrdinalIgnoreCase));

    private string Destination(InstalledAssetPack pack) => Path.GetFullPath(pack.RelativePath, _directory);

    private byte[] ReadArchive(string path)
    {
        var bytes = _scan.Read(path);
        AssetsFile.Validate(path);
        return bytes;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private bool Edited(InstalledAssetPack pack) =>
        pack.Sha256 is { } original && !Hash(_scan.Read(Destination(pack))).Equals(original, StringComparison.OrdinalIgnoreCase);

    private AssetPackChange Plan(InstalledAssetPack item, byte[]? incoming, CancellationToken cancellation)
    {
        var writes = new Dictionary<string, byte[]>(DefinitionReferenceDiscovery.Paths);
        var removals = new HashSet<string>(DefinitionReferenceDiscovery.Paths);
        var inventory = new AssetPackInventory { Packs = [.. _installed.Packs] };
        var preview = new List<string>();
        var path = Destination(item);
        var index = inventory.Packs.IndexOf(item);
        bool unchanged = index >= 0 && incoming is not null && _scan.Read(path).AsSpan().SequenceEqual(incoming);

        if (index >= 0 && item.Sha256 is null)
            throw new InvalidOperationException($"'{item.RelativePath}' is a manual entry. Manage it directly in packs.json.");

        if (index >= 0 && !unchanged && Edited(item))
            throw new InvalidOperationException($"Preserve local edits to {item.RelativePath} before updating or removing it.");

        if (incoming is null)
        {
            inventory.Packs.RemoveAt(index);
            removals.Add(path);
            preview.Add($"Remove {item.FileName} from {path}");
        }
        else if (index < 0)
        {
            DefinitionReferenceDiscovery.CheckPath(path);

            if (File.Exists(path) || Directory.Exists(path))
                throw new IOException($"Unmanaged destination already exists: {path}.");

            _scan.Files.TryAdd(path, null);
            var gameIndex = inventory.Packs.FindIndex(pack =>
                pack.RelativePath.Equals(Path.GetFileName(GameArchive), StringComparison.OrdinalIgnoreCase));
            inventory.Packs.Insert(gameIndex < 0 ? inventory.Packs.Count : gameIndex, item);
            writes.Add(path, incoming);
            preview.Add($"Install {item.FileName} at {path}");
            preview.Add(gameIndex < 0
                ? $"Append {item.RelativePath} to startup."
                : $"Load {item.RelativePath} before {Path.GetFileName(GameArchive)}.");
        }
        else if (!unchanged)
        {
            inventory.Packs[index] = item with { Sha256 = Hash(incoming) };
            writes.Add(path, incoming);
            preview.Add($"Update {item.FileName} at {path}");
        }

        var final = new Dictionary<string, byte[]>(DefinitionReferenceDiscovery.Paths);

        foreach (var pack in inventory.Packs)
        {
            var target = Destination(pack);
            final.Add(target, writes.GetValueOrDefault(target) ?? _scan.Read(target));
        }

        var validation = AssetPackValidator.ValidateInstallation(final, cancellation);

        if (!validation.IsValid)
            throw new InvalidDataException(string.Join(Environment.NewLine,
                validation.Diagnostics.Where(issue => !issue.IsWarning)
                    .Select(issue => $"{issue.Source}: {issue.Message}")));

        foreach (var warning in validation.Diagnostics)
            preview.Add($"Warning: {warning.Source}: {warning.Message}");

        if (writes.Count + removals.Count > 0)
        {
            writes.Add(_inventory, inventory.ToBytes());
            preview.Add($"Write {_inventory}");
        }

        _scan.Recheck();
        var transaction = new AssetFileTransaction(_scan, writes, new(), removals, [], preview);
        return new(transaction, preview.AsReadOnly(), writes.Count + removals.Count);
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
