using Gondwana.Assets;

namespace Keepocaplypse.Shared;

/// <summary>Owns the archives listed in packs.json until the host shuts down.</summary>
public sealed partial class GameContent : IDisposable
{
    public IReadOnlyList<AssetsFile> Archives => _packs;

    // TODO: Decode any extra images that have no packed tilesheet definition.
    // Example with an Image entry named hero.png in the starter archive:
    //   var archive = Archives.Single(file => Path.GetFileName(file.SourcePath) == "Keepocaplypse.gaf");
    //   using var image = archive.Get(AssetTypes.Image, "hero.png")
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
        for (var i = _packs.Count - 1; i >= 0; i--)
            _packs[i].Dispose();

        _packs.Clear();
        _pendingPacks = null;
        _scenes = null;
    }
}
