using Gondwana;
using Gondwana.Assets;
using Gondwana.Drawing.Tilesheets;

namespace ParapetPanic.Shared;

/// <summary>Owns the Studio archive and loads reusable definitions before scene creation.</summary>
public sealed class GameContent : IDisposable
{
    public const string ArchiveName = "ParapetPanic.gaf";
    private static Engine Engine => Engine.Instance;
    private AssetsFile? _archive;

    public AssetsFile Archive => _archive ?? throw new InvalidOperationException("Load assets first.");

    // TODO: Load non-tilesheet assets such as audio, fonts, and data files.
    // Engine.Managers.Assets.LoadOrCreate(...) loads a registered archive.
    // Engine.Managers also exposes Scenes, Animations, Timers and RenderSurfaces.
    public void LoadAssets(Stream stream)
    {
        // The host supplies a local file or the bytes already downloaded by the browser.
        // AssetsFile buffers the stream and uses the path to resolve packed references.
        _archive = AssetsFile.Load(stream, password: null, register: true,
            sourcePath: stream is FileStream file ? file.Name : Path.GetFullPath(Path.Combine("assets", ArchiveName)));
    }

    // TODO: Load tilesheets from the assets\ folder.
    // A Tilesheet is an image atlas; TileSize tells Gondwana the size of one frame.
    // Example:
    //   var sheet = new Tilesheet("mySprite", @"assets\my-sprite.png");
    //   sheet.TileSize = new System.Drawing.Size(64, 64);
    public void LoadTilesheets()
    {
    }

    // TODO: Load animation cycle definitions after tilesheets are available.
    public void LoadAnimationCycles()
    {
    }

    public void Dispose()
    {
        _archive?.Dispose();
        _archive = null;
    }
}
