using Gondwana;
using Gondwana.Assets;

namespace Keepocaplypse.Shared;

public sealed partial class GameContent
{
    private readonly List<AssetsFile> _packs = [];
    private readonly List<(string Path, byte[] Data)> _pendingPacks = [];
    private string _gamePath = ArchiveName;
    private byte[]? _gameBytes;
    private LoadedContent? _loaded;
    private bool _loadStarted;

    public LoadedContent Loaded => _loaded ?? throw new InvalidOperationException("Game content has not finished loading.");

    // From the game directory, preview an install, then repeat with --commit:
    //   gondwana packs install ../Packs/Towers.gaf
    //   gondwana packs install ../Packs/Towers.gaf --commit
    // Repeat for each additional GAF. Rebuild to copy Shared/assets/packs.json
    // and the selected archives. Packs load in inventory order before the game.
    // In this preview the installed Keepocaplypse.gaf supplies Main.
    // Removing its entry restores the original game archive beside packs.json.
    public async Task ReadAssetsAsync(
        Func<string, CancellationToken, Task<byte[]>> read,
        bool hasInventory,
        CancellationToken cancellationToken)
    {
        if (_loadStarted || _gameBytes is not null)
            throw new InvalidOperationException("Game content has already been opened.");

        var path = AssetPackInventory.FileName;

        try
        {
            var inventory = new AssetPackInventory();

            if (hasInventory)
            {
                using var stream = new MemoryStream(await read(path, cancellationToken), writable: false);
                inventory = AssetPackInventory.Read(stream);
            }

            // Use the installed copy as the game, never as a second provider of its own keys.
            var gamePack = inventory.Packs.Find(pack =>
                pack.FileName.Equals(ArchiveName, StringComparison.OrdinalIgnoreCase));
            _gamePath = gamePack?.RelativePath ?? ArchiveName;
            path = _gamePath;
            var game = await read(path, cancellationToken);

            foreach (var pack in inventory.Packs)
            {
                if (pack == gamePack)
                    continue;

                path = pack.RelativePath;
                _pendingPacks.Add((path, await read(path, cancellationToken)));
            }

            cancellationToken.ThrowIfCancellationRequested();
            _gameBytes = game;
        }
        catch (OperationCanceledException)
        {
            _pendingPacks.Clear();
            throw;
        }
        catch (Exception ex)
        {
            _pendingPacks.Clear();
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

    /// <summary>Open every archive before registering definitions on the host thread.</summary>
    public void LoadAll(Func<AssetsFile, LoadedContent> loadAtStartup)
    {
        if (_loadStarted || _gameBytes is null)
            throw new InvalidOperationException("Read the game assets once before loading content.");

        _loadStarted = true;

        try
        {
            _archive = OpenArchive(_gameBytes, _gamePath);

            foreach (var (path, data) in _pendingPacks)
                _packs.Add(OpenArchive(data, path));
        }
        catch
        {
            Dispose();
            throw;
        }
        finally
        {
            _pendingPacks.Clear();
            _gameBytes = null;
        }

        // Load installed packs first so the game can use their definitions.
        foreach (var pack in _packs)
            LoadArchive(pack);

        _loaded = LoadArchive(Archive);

        LoadedContent LoadArchive(AssetsFile archive)
        {
            try
            {
                return loadAtStartup(archive);
            }
            catch (Exception ex)
            {
                throw new InvalidDataException($"Cannot load '{archive.SourcePath}'. {ex.Message}", ex);
            }
        }
    }

    private void DisposePacks()
    {
        for (var i = _packs.Count - 1; i >= 0; i--)
            _packs[i].Dispose();

        _packs.Clear();
        _pendingPacks.Clear();
        _gameBytes = null;
        _loaded = null;
    }
}
