using Gondwana;
using Gondwana.Assets;

namespace MyGame.Shared;

public sealed partial class GameContent
{
    private static readonly Lazy<AssetPackInventory> Inventory = new(ReadInventory);
    private readonly List<AssetsFile> _packs = [];
    private Func<AssetsFile, LoadedContent>? _loadAtStartup;
    private bool _loadStarted;

    /// <summary>App-relative paths beneath assets/ for the browser to download before startup.</summary>
    public static IEnumerable<string> PackPaths => Inventory.Value.Packs.Select(pack => pack.RelativePath);

    private static AssetPackInventory ReadInventory()
    {
        using var stream = typeof(GameContent).Assembly.GetManifestResourceStream("Gondwana.AssetPacks");
        return stream is null ? new AssetPackInventory() : AssetPackInventory.Read(stream);
    }

    private static AssetsFile OpenArchive(Stream stream, string path)
    {
        var origin = stream is FileStream file ? file.Name : Path.GetFullPath(Path.Combine("assets", path));
        return AssetsFile.Load(
            stream,
            password: null,
            register: true,
            sourcePath: origin);
    }

    /// <summary>Open and check every selected pack before registering any definitions.</summary>
    public void OpenPacks(Func<string, Stream> open, Func<AssetsFile, LoadedContent>? loadAtStartup = null)
    {
        if (_packs.Count != 0 || _loadStarted)
            throw new InvalidOperationException("Game content has already been opened.");

        var manifests = new List<AssetPackManifest>();
        var path = AssetPackInventory.FileName;

        try
        {
            foreach (var pack in Inventory.Value.Packs)
            {
                path = pack.RelativePath;
                using var stream = open(path);
                var archive = OpenArchive(stream, path);
                _packs.Add(archive);
                var manifest = AssetPackManifest.Read(archive);

                if (manifest?.Id != pack.Id || manifest.Version != pack.Version)
                    throw new InvalidDataException($"Expected pack '{pack.Id}' version {pack.Version}.");

                manifests.Add(manifest);
            }

            path = AssetPackInventory.FileName;
            Inventory.Value.Verify(manifests);
            _loadAtStartup = loadAtStartup;
        }
        catch (Exception ex)
        {
            DisposePacks();
            throw new InvalidDataException($"Cannot open '{path}'. {ex.Message}", ex);
        }
    }

    /// <summary>Load providers before consumers. Only the game chooses the initial scene.</summary>
    public LoadedContent LoadAll()
    {
        if (_loadStarted)
            throw new InvalidOperationException("Restart the game before loading content again.");

        if (_packs.Count != Inventory.Value.Packs.Count)
            throw new InvalidOperationException("Open the installed asset packs before loading the game.");

        // Rollback covers one LoadAll call. Keep earlier packs alive until engine shutdown.
        var game = Archive;
        _loadStarted = true;

        foreach (var pack in _packs)
            LoadArchive(pack);

        return LoadArchive(game);
    }

    private LoadedContent LoadArchive(AssetsFile archive)
    {
        try
        {
            return _loadAtStartup is null ? Engine.Serializers.LoadAll(archive) : _loadAtStartup(archive);
        }
        catch (Exception ex)
        {
            throw new InvalidDataException($"Cannot load '{archive.SourcePath}'. {ex.Message}", ex);
        }
    }

    private void DisposePacks()
    {
        for (var i = _packs.Count - 1; i >= 0; i--)
            _packs[i].Dispose();

        _packs.Clear();
        _loadAtStartup = null;
    }
}
