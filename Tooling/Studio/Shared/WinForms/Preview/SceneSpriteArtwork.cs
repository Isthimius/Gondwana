using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Physics.Collisions;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

internal sealed record SceneSpriteArtwork(Bitmap Image, Rectangle Bounds, Size TileSize, int BottomOverhang);

internal sealed record SceneSpriteFrame(SceneSpriteArtwork? Artwork, TilesheetRegionDefinition Region, SceneFrameDefinition Frame)
{
    internal (CollisionAdjust Insets, TileCollisionType Type) Collision
    {
        get
        {
            var local = Region.Frames.FirstOrDefault(item => item.XTile == Frame.XTile && item.YTile == Frame.YTile);
            return (local?.CollisionAdjust ?? Region.CollisionAdjust, local?.CollisionType ?? Region.CollisionType);
        }
    }
}

internal sealed class SceneSpriteArtworkCache : IDisposable
{
    private readonly Dictionary<ResourceAddress, SceneTilesheetSource> _sheets = [];
    private readonly Dictionary<ResourceAddress, AnimationDefinition> _animations = [];
    private bool _disposed;

    internal bool ImageLoadFailed => _sheets.Values.Any(sheet => sheet.ImageLoadFailed);

    internal SceneSpriteFrame? Find(
        AssetLocation? location,
        SpriteDefinition? member,
        SpriteConfigurationDefinition sprite,
        AssetPackageCatalog packages,
        Func<string, SceneTilesheetSource?> sceneSheet,
        Func<string, SceneAnimationSource?> sceneAnimation,
        Func<AssetTypes, string, ResourceAddress?> neighbor,
        out Size initialFrameSize,
        bool followAnimation = true,
        bool requireArtwork = true)
    {
        var root = Path.GetDirectoryName(location?.Path);

        var initial = sprite.Frame is { } still
            ? ResolveSpriteFrame(Frame(still.Tilesheet, still.RegionName, still.XTile, still.YTile))
            : null;
        initialFrameSize = initial?.Artwork?.TileSize ?? Size.Empty;

        // Playback supplies the initial collision defaults when there is no static frame.
        // A stopped cycle can supply a preview thumbnail without supplying runtime collision data.
        bool useAnimation = sprite.StartAnimation
            ? followAnimation || sprite.Frame is null
            : requireArtwork && sprite.Frame is null;

        if (useAnimation && sprite.AnimationKey is { Length: > 0 } key)
        {
            var source = member?.AnimationSources
                .Where(item => !item.IsStateMachine && string.Equals(item.AnimationKey, key, StringComparison.OrdinalIgnoreCase))
                .SingleOrDefault();

            if (source is null && sceneAnimation(key) is { } authored && SceneAnimationSource.FirstPreviewFrame(authored.Definition) is
                { } sceneFrame)
                return ReadFrame(
                           authored.FindTilesheet(sceneFrame.Tilesheet) ?? sceneSheet(sceneFrame.Tilesheet),
                           sceneFrame, requireArtwork)
                       ?? ResolveSpriteFrame(sceneFrame);

            var animation = source is not null
                ? Address(
                    AssetTypes.AnimationDefinition,
                    key,
                    root,
                    source.Kind == SpriteAnimationSourceKind.PackedDefinitionFile,
                    source.GaniPath,
                    source.AssetsFilePath,
                    source.AssetEntryName)
                : neighbor(AssetTypes.AnimationDefinition, key);

            if (animation is not null)
            {
                if (!_animations.TryGetValue(animation, out var definition))
                {
                    definition = new AuthoringResourceResolver(packages).LoadAnimation(animation.Resource, key);

                    if (_disposed)
                        return null;

                    _animations.Add(animation, definition);
                }

                if (SceneAnimationSource.FirstPreviewFrame(definition) is { } frame)
                {
                    var sheet = definition.TilesheetSources.Where(item => item.Tilesheet == frame.Tilesheet)
                        .SingleOrDefault();

                    if (sheet is not null)
                    {
                        var resource = AuthoringResourceResolver.TilesheetSource(
                            sheet,
                            animation.Resource.BaseDirectory);

                        return Resolve(new ResourceAddress(resource, frame.Tilesheet), frame, packages, requireArtwork);
                    }

                    return ResolveSpriteFrame(frame);
                }
            }
        }

        return initial;

        SceneSpriteFrame? ResolveSpriteFrame(SceneFrameDefinition frame)
        {
            var source = member?.TilesheetSources.Where(item => item.Tilesheet == frame.Tilesheet).SingleOrDefault();

            if (source is not null)
                return Resolve(
                    Address(
                        AssetTypes.TilesheetDefinition,
                        frame.Tilesheet,
                        root,
                        source.Kind == SpriteTilesheetSourceKind.PackedDefinitionFile,
                        source.GtsPath,
                        source.AssetsFilePath,
                        source.AssetEntryName),
                    frame,
                    packages, requireArtwork);

            return ReadFrame(sceneSheet(frame.Tilesheet), frame, requireArtwork) ??
                   (neighbor(AssetTypes.TilesheetDefinition, frame.Tilesheet) is { } discovered
                       ? Resolve(discovered, frame, packages, requireArtwork)
                       : null);
        }
    }

    private SceneSpriteFrame? Resolve(
        ResourceAddress address,
        SceneFrameDefinition frame,
        AssetPackageCatalog packages, bool requireArtwork)
    {
        if (!_sheets.TryGetValue(address, out var source))
        {
            source = SceneTilesheetSource.LoadResource(address.Resource, address.Member, packages);

            // An archive password prompt can pump a close before the load returns.
            if (_disposed)
            {
                source.Dispose();
                return null;
            }

            _sheets.Add(address, source);
        }

        return ReadFrame(source, frame, requireArtwork);
    }

    private static SceneSpriteFrame? ReadFrame(SceneTilesheetSource? source, SceneFrameDefinition frame, bool requireArtwork)
    {
        if (source is null || !source.TryResolve(frame, out var region, out var bounds) || region is null)
            return null;

        SceneSpriteArtwork? artwork = source.Image is { } image && new Rectangle(Point.Empty, image.Size).Contains(bounds)
            ? new SceneSpriteArtwork(image, bounds, region.TileSize, region.Overhang.Bottom)
            : null;
        if (requireArtwork && artwork is null)
            return null;

        return new(artwork, region, frame);
    }

    private static SceneFrameDefinition Frame(
        string sheet,
        string region,
        int x,
        int y) =>
        new() { Tilesheet = sheet, RegionName = region, XTile = x, YTile = y };

    private static ResourceAddress Address(
        AssetTypes type,
        string member,
        string? root,
        bool packed,
        string? loose,
        string? archive,
        string? entry)
    {
        string? path = packed ? archive : loose;

        if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(path) || packed && string.IsNullOrWhiteSpace(entry))
            throw new InvalidDataException($"'{member}' has an incomplete source.");

        return new(
            new AssetLocation(type, AuthoringResourceResolver.ResolvePath(path, root), packed ? entry : null),
            member);
    }

    public void Dispose()
    {
        _disposed = true;

        foreach (var sheet in _sheets.Values)
            sheet.Dispose();

        _sheets.Clear();
        _animations.Clear();
    }
}
