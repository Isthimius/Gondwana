using Gondwana;
using Gondwana.Assets;
using Gondwana.Drawing.Tilesheets;

namespace MyGame.Shared;

/// <summary>Owns the game archive and any installed packs until the host shuts down.</summary>
public sealed partial class GameContent : IDisposable
{
    public const string ArchiveName = "__GameName__.gaf";
    private static Engine Engine => Engine.Instance;
    private AssetsFile? _archive;

    public AssetsFile Archive => _archive ?? throw new InvalidOperationException("Load assets first.");

    // GameScene.CreateInitialScene calls LoadAll once for each archive.
    // Use these earlier hooks only for additional content, such as fonts or raw images.
    public void LoadAssets(Stream stream)
    {
        // The host supplies a local file or the bytes already downloaded by the browser.
        // AssetsFile buffers the stream and uses the path to resolve packed references.
        if (_archive is not null || _loadStarted)
            throw new InvalidOperationException("Game content has already been opened.");

        try
        {
            _archive = OpenArchive(stream, ArchiveName);
        }
        catch (Exception ex)
        {
            throw new InvalidDataException($"Cannot open '{ArchiveName}'. {ex.Message}", ex);
        }
    }

    // TODO: Decode any extra images that have no packed tilesheet definition.
    // Example with an Image entry named hero.png in the archive:
    //   using var image = Archive.Get(AssetTypes.Image, "hero.png")
    //       ?? throw new InvalidOperationException("Missing hero.png");
    //   var sheet = Engine.Managers.Tilesheets.LoadFromStream("hero", image);
    //   sheet.DefaultRegion.TileSize = new System.Drawing.Size(64, 64);
    public void LoadTilesheets()
    {
    }

    // TODO: Define additional cycles in code using the sheets created above.
    // Leave packed animations and their tilesheets to LoadAll.
    public void LoadAnimationCycles()
    {
    }

    public void Dispose()
    {
        _archive?.Dispose();
        _archive = null;
        DisposePacks();
    }
}
