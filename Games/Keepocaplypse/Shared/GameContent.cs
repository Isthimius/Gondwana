using Gondwana.Assets;

namespace Keepocaplypse.Shared;

/// <summary>Owns the game archive and any installed packs until the host shuts down.</summary>
public sealed partial class GameContent : IDisposable
{
    public const string ArchiveName = "Keepocaplypse.gaf";
    private AssetsFile? _archive;

    public AssetsFile Archive => _archive ?? throw new InvalidOperationException("Load assets first.");

    // TODO: Decode any extra images that have no packed tilesheet definition.
    // Example with an Image entry named hero.png in the archive:
    //   using var image = Archive.Get(AssetTypes.Image, "hero.png")
    //       ?? throw new InvalidOperationException("Missing hero.png");
    //   var sheet = Gondwana.Engine.Instance.Managers.Tilesheets.LoadFromStream("hero", image);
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
