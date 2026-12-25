using System.Collections.ObjectModel;

namespace Gondwana.Assets;

/// <summary>Owns registered asset archives independently of engine initialization.</summary>
/// <remarks>Membership and enumeration use the engine thread. Detached archives loaded with
/// register: false remain caller-owned and are excluded from enumeration and cleanup.</remarks>
public sealed class AssetManager
{
    private static readonly Lazy<AssetManager> _instance = new(() => new AssetManager());
    private readonly List<AssetsFile> _archives = new();
    private readonly ReadOnlyCollection<AssetsFile> _readOnlyArchives;

    /// <summary>Gets the independent asset manager singleton.</summary>
    public static AssetManager Instance => _instance.Value;

    private AssetManager()
    {
        _readOnlyArchives = _archives.AsReadOnly();
    }

    /// <summary>Gets the number of registered archives.</summary>
    public int Count => _archives.Count;

    /// <summary>Returns the cached live read-only view in registration order.</summary>
    /// <returns>Registered archives; their contents remain individually editable.</returns>
    public ReadOnlyCollection<AssetsFile> GetAll() => _readOnlyArchives;

    // A caller-owned archive may contain unsaved edits, even when a registered
    // archive has the same path. Never register or reopen it for a self-reference.
    internal AssetsFile? FindBySourcePath(string path, AssetsFile? preferred)
    {
        var fullPath = Path.GetFullPath(path);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        bool Matches(AssetsFile file) => !string.IsNullOrWhiteSpace(file.SourcePath) &&
                                         string.Equals(Path.GetFullPath(file.SourcePath), fullPath, comparison);

        return preferred is not null && Matches(preferred) ? preferred : _archives.FirstOrDefault(Matches);
    }

    /// <summary>Loads or creates a registered archive using the ordinary AssetsFile factory.</summary>
    /// <param name="path">The archive path.</param>
    /// <param name="password">Optional archive password.</param>
    /// <param name="encrypt">Whether saves use encryption.</param>
    /// <returns>The registered archive. No path-based deduplication is performed.</returns>
    public AssetsFile LoadOrCreate(string path, string? password = null, bool encrypt = false) =>
        AssetsFile.LoadOrCreate(path, password, encrypt);

    internal void Register(AssetsFile archive) => _archives.Add(archive);

    internal void Unregister(AssetsFile archive) => _archives.Remove(archive);

    /// <summary>Disposes all registered archives. Detached archives are unaffected.</summary>
    public void Clear()
    {
        foreach (var archive in _archives.ToList())
            archive.Dispose();
    }
}
