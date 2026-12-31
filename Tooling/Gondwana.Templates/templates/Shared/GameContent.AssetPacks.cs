using Gondwana.Assets;
using Gondwana.Scenes;
using Gondwana.Serialization;

namespace MyGame.Shared;

public sealed partial class GameContent
{
    private readonly List<AssetsFile> _packs = [];
    private List<(string Path, byte[] Data)>? _pendingPacks;
    private IReadOnlyDictionary<string, Scene>? _scenes;
    private bool _readStarted;

    public IReadOnlyDictionary<string, Scene> Scenes =>
        _scenes ?? throw new InvalidOperationException("Game content has not finished loading.");

    // From the game directory, preview an install, then repeat with --commit:
    //   gondwana packs install ../Packs/Towers.gaf
    //   gondwana packs install ../Packs/Towers.gaf --commit
    // Shared/assets/packs.json sets startup order. List providers before their consumers.
    // A normal build copies the list and GAFs. Desktop changes made directly in the
    // output assets folder take effect on the next launch.
    public async Task ReadAssetsAsync(
        Func<string, CancellationToken, Task<byte[]>> read,
        CancellationToken cancellationToken)
    {
        if (_readStarted)
            throw new InvalidOperationException("Game content has already been opened.");

        _readStarted = true;
        var path = AssetPackInventory.FileName;

        try
        {
            using var stream = new MemoryStream(await read(path, cancellationToken), writable: false);
            var inventory = AssetPackInventory.Read(stream);
            var pending = new List<(string Path, byte[] Data)>();

            foreach (var pack in inventory.Packs)
            {
                path = pack.RelativePath;
                pending.Add((path, await read(path, cancellationToken)));
            }

            cancellationToken.ThrowIfCancellationRequested();
            _pendingPacks = pending;
        }
        catch (OperationCanceledException)
        {
            _readStarted = false;
            throw;
        }
        catch (Exception ex)
        {
            _readStarted = false;
            throw new InvalidDataException($"Cannot read 'assets/{path}'. {ex.Message}", ex);
        }
    }

    private static AssetsFile OpenArchive(byte[] data, string path)
    {
        try
        {
            using var stream = new MemoryStream(data, writable: false);
            var origin = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "assets", path));
            return AssetsFile.Load(stream, password: null, register: true, sourcePath: origin);
        }
        catch (Exception ex)
        {
            throw new InvalidDataException($"Cannot open '{path}'. {ex.Message}", ex);
        }
    }

    /// <summary>Open all archives, then register their definitions in startup order on the host thread.</summary>
    public void LoadAll(Func<AssetsFile, LoadedContent> loadAtStartup)
    {
        if (_pendingPacks is null)
            throw new InvalidOperationException("Read the game assets once before loading content.");

        try
        {
            foreach (var (path, data) in _pendingPacks)
                _packs.Add(OpenArchive(data, path));
        }
        catch
        {
            Dispose();
            throw;
        }

        _pendingPacks = null;

        // Earlier packs must stay alive until the host rolls back a failed startup.
        var scenes = new Dictionary<string, Scene>(StringComparer.Ordinal);

        foreach (var archive in _packs)
        {
            try
            {
                var loaded = loadAtStartup(archive);

                foreach (var (id, scene) in loaded.Scenes)
                    scenes.Add(id, scene);
            }
            catch (Exception ex)
            {
                throw new InvalidDataException($"Cannot load '{archive.SourcePath}'. {ex.Message}", ex);
            }
        }

        _scenes = scenes;
    }
}
