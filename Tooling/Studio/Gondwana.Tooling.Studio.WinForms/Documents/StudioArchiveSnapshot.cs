using System.Security.Cryptography;
using Gondwana.Assets;

namespace Gondwana.Tooling.Studio.WinForms.Documents;

/// <summary>Buffered bytes paired with the hash of the exact container that supplied them.</summary>
internal sealed class StudioArchiveSnapshot : IDisposable
{
    internal AssetsFile Archive { get; private set; }
    internal byte[] Hash { get; }
    private bool _detached;
    private HashSet<AssetsFileEntry>? _entries;
    private readonly Dictionary<AssetLocation, string?> _hashes = new(DocumentLocationComparer.Instance);

    internal AssetsFile Detach()
    {
        _detached = true;
        return Archive;
    }

    private StudioArchiveSnapshot(AssetsFile archive, byte[] hash)
    {
        Archive = archive;
        Hash = hash;
    }

    internal static StudioArchiveSnapshot Open(string path, string? password)
    {
        var bytes = File.ReadAllBytes(path);
        using var stream = new MemoryStream(bytes, writable: false);

        return new(
            AssetsFile.Load(
                stream,
                password,
                register: false,
                sourcePath: path),
            SHA256.HashData(bytes));
    }

    internal static byte[] Entry(AssetsFile archive, AssetLocation location)
    {
        if (!archive.GetAllEntries().Any(entry => entry.AssetType == location.AssetType &&
                                                  string.Equals(
                                                      entry.AssetName,
                                                      location.AssetEntryName,
                                                      StringComparison.OrdinalIgnoreCase)))
        {
            throw new FileNotFoundException($"Archive entry not found: {location}");
        }

        using var stream = archive.Get(location.AssetType, location.AssetEntryName!)!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);

        return bytes.ToArray();
    }

    internal string? ContentHash(AssetLocation location)
    {
        if (location.AssetEntryName is null)
            return Convert.ToHexString(Hash);

        if (_hashes.TryGetValue(location, out var hash))
            return hash;

        // AssetsFile.Get permits basename fallback. A missing typed entry must remain missing.
        _entries ??= Archive.GetAllEntries().ToHashSet();

        if (_entries.Contains(new() { AssetType = location.AssetType, AssetName = location.AssetEntryName }))
        {
            using var stream = Archive.Get(location.AssetType, location.AssetEntryName)!;
            hash = Convert.ToHexString(SHA256.HashData(stream));
        }

        _hashes.Add(location, hash);
        return hash;
    }

    internal void PreserveEncryption(string path, string? password)
    {
        var encrypted = AssetsFile.LoadOrCreate(path, password, true, register: false);
        Archive.Dispose();
        Archive = encrypted;
    }

    /// <summary>Disposes the snapshot archive unless ownership has been transferred by <see cref="Detach"/>.</summary>
    public void Dispose()
    {
        if (!_detached)
            Archive.Dispose();
    }
}
