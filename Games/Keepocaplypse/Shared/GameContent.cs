using Gondwana;
using Gondwana.Assets;
using Gondwana.Drawing.Tilesheets;

namespace Keepocaplypse.Shared;

/// <summary>Opens the Studio archive and owns it for the lifetime of the game.</summary>
public sealed class GameContent : IDisposable
{
    public const string ArchiveName = "Keepocaplypse.gaf";
    private static Engine Engine => Engine.Instance;
    private AssetsFile? _archive;

    public AssetsFile Archive => _archive ?? throw new InvalidOperationException("Load assets first.");

    // GameScene.CreateInitialScene calls LoadAll once for the archive's definitions.
    // Use these earlier hooks only for additional content, such as fonts or raw images.
    public void LoadAssets(Stream stream)
    {
        // The host supplies a local file or the bytes already downloaded by the browser.
        // AssetsFile buffers the stream and uses the path to resolve packed references.
        _archive = AssetsFile.Load(stream, password: null, register: true,
            sourcePath: stream is FileStream file ? file.Name : Path.GetFullPath(Path.Combine("assets", ArchiveName)));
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
    }
}
