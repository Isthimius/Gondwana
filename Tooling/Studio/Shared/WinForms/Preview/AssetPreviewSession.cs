using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Scenes.WinForms;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Preview;

/// <summary>One selection's bounded dependency cache; serialized worker access keeps it separate from editor caches.</summary>
internal sealed class AssetPreviewSession : IDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<object, AssetPreviewContent> _contents = [];
    private readonly Dictionary<(Type Type, AuthoringResource Resource, string Identity), IDisposable> _sources = [];
    private readonly CancellationToken _cancellation;
    private readonly AuthoringResourceResolver _resolver;
    private bool _disposed;
    private long _sceneCellsRemaining = 100_000;
    internal AssetPackageCatalog Packages { get; }
    internal AuthoringResource Resource { get; }

    internal AssetPreviewSession(AuthoringResource resource, AssetPackageCatalog packages, CancellationToken cancellation)
    {
        Resource = resource;
        Packages = packages;
        Packages.EnforcePreviewLimits = true;
        _cancellation = cancellation;
        _resolver = new(packages, _ => cancellation.ThrowIfCancellationRequested());
    }

    internal (string Identity, object Member)[] LoadDefinitions()
    {
        lock (_gate)
        {
            Check();
            return _resolver.LoadPreviewDefinitions(Resource);
        }
    }

    internal AssetPreviewContent Load(object member, object? selected = null)
    {
        lock (_gate)
        {
            Check();
            object key = selected ?? member;

            if (_contents.TryGetValue(key, out var cached))
                return cached;

            if (_contents.Count >= 64)
                throw new InvalidDataException("Preview cache limit reached. Reselect the asset to start a new preview.");

            var content = new AssetPreviewContent();

            try
            {
                switch (member)
                {
                    case TilesheetDefinition sheet:
                        content.Image = AuthoringPreviewImage.Load(
                            sheet,
                            Resource.BaseDirectory,
                            Packages,
                            Resource.ArchivePath);
                        var imageSource = string.IsNullOrWhiteSpace(sheet.Image?.AssetEntryName)
                            ? sheet.Image?.FilePath
                            : $"{sheet.Image.AssetsFilePath ?? Path.GetFileName(Resource.Path)} :: {sheet.Image.AssetEntryName}";
                        content.Metadata = $"{sheet.Name} · {content.Image.Width} × {content.Image.Height}\n{imageSource}";
                        break;
                    case AudioDefinition audio:
                        var sound = selected as AudioResourceDefinition ?? audio.Resources.FirstOrDefault()
                            ?? throw new InvalidDataException("Definition contains no audio resources.");
                        content.Audio = SerializeAudio(AudioPreviewSource.FromDefinition(
                            sound,
                            Resource.BaseDirectory,
                            Resource.ArchivePath,
                            Packages));
                        content.Metadata = $"{audio.Key} · {sound.Key}\nVolume {sound.Volume:0.##} · Pan {sound.Pan:0.##} · Speed {sound.PlaybackSpeed:0.##}×";
                        break;
                    case AnimationDefinition animation:
                        LoadAnimation(content, animation);
                        break;
                    case SceneDefinition scene:
                        LoadScene(content, scene);
                        break;
                    case SpriteDefinition sprites:
                        LoadSprite(content, sprites);
                        break;
                    case AuthoringResource raw:
                        LoadRaw(content, raw);
                        break;
                }

                Check();
                _contents.Add(key, content);
                return content;
            }
            catch
            {
                content.Dispose();
                throw;
            }
        }
    }

    private AudioPreviewSource SerializeAudio(AudioPreviewSource source)
    {
        if (source.ReadBytes is not { } read)
            return source;

        return source with
        {
            ReadBytes = () =>
            {
                lock (_gate)
                {
                    Check();
                    return read();
                }
            }
        };
    }

    private void LoadAnimation(AssetPreviewContent content, AnimationDefinition animation)
    {
        content.Animation = animation;
        content.Metadata = $"{animation.Key} · {animation.Frames.Count} frames · {animation.CycleType}";
        var sources = new List<TilesheetSource>();

        foreach (var reference in animation.TilesheetSources)
        {
            Check();
            var address = AuthoringResourceResolver.TilesheetSource(reference, Resource.BaseDirectory);
            var source = Source(address, reference.Tilesheet, () => TilesheetSource.LoadResource(address, reference.Tilesheet, Packages));
            sources.Add(source);

            if (source.PreviewWarning is { } warning)
                content.Metadata += "\n" + warning;
        }

        foreach (var frame in animation.Frames)
        {
            var source = sources.SingleOrDefault(candidate => candidate.Definition.Name == frame.Tilesheet);
            content.Frames[frame] = source?.Image is { } image && source.TryResolve(frame, out _, out var bounds) &&
                bounds.Width > 0 && bounds.Height > 0 && new Rectangle(Point.Empty, image.Size).Contains(bounds)
                ? new FramePreview(image, bounds)
                : null;
        }

        if (content.Frames.Values.Any(frame => frame is null))
            content.Metadata += "\nOne or more animation frames have missing or invalid sources.";
    }

    private AuthoringResource Dependency(
        AssetTypes type,
        string? loose,
        string? archive,
        string? entry) =>
        AuthoringResourceResolver.DefinitionSource(
            type,
            loose,
            archive,
            entry,
            Resource.BaseDirectory,
            Resource.ArchivePath);

    private void LoadScene(AssetPreviewContent content, SceneDefinition scene)
    {
        // ProjectionLayer materializes cells. Bound that work before constructing it.
        long cells = 0;

        foreach (var layer in scene.Layers)
        {
            cells += (long)Math.Max(0, layer.Columns) * Math.Max(0, layer.Rows);

            if (cells > 100_000 || layer.TileWidth > 16384 || layer.TileHeight > 16384)
                throw new InvalidDataException("Scene preview exceeds 100,000 cells or 16,384-pixel tile dimensions.");
        }

        if (cells > _sceneCellsRemaining)
            throw new InvalidDataException("Scene preview cache exceeds 100,000 cells. Reselect the asset to clear the cache.");

        _sceneCellsRemaining -= cells;
        var sheets = new List<SceneTilesheetSource>();
        var animations = new List<SceneAnimationSource>();
        content.Metadata = $"{scene.ID} · {scene.Layers.Count} layers · {cells:N0} cells";

        foreach (var reference in scene.TilesheetSources)
        {
            Check();
            var address = Dependency(
                AssetTypes.TilesheetDefinition,
                reference.GtsPath,
                reference.AssetsFilePath,
                reference.AssetEntryName);
            var source = Source(address, reference.Tilesheet, () => SceneTilesheetSource.LoadResource(address, reference.Tilesheet, Packages));
            sheets.Add(source);

            if (source.PreviewWarning is { } warning)
                content.Metadata += "\n" + warning;
        }

        foreach (var reference in scene.AnimationSources)
        {
            Check();
            var resource = Dependency(
                AssetTypes.AnimationDefinition,
                reference.GaniPath,
                reference.AssetsFilePath,
                reference.AssetEntryName);
            var source = Source(resource, reference.AnimationKey, () => new SceneAnimationSource(resource, _resolver.LoadAnimation(resource, reference.AnimationKey), Packages));
            animations.Add(source);
            content.Metadata += string.Concat(source.Diagnostics.Select(warning => "\n" + warning));
        }

        var renderer = new ScenePreviewRenderer();
        content.SceneRenderer = renderer;
        renderer.Configure(scene, key => sheets.SingleOrDefault(source => source.Definition.Name == key),
            key => animations.SingleOrDefault(source => string.Equals(source.Definition.Key, key, StringComparison.OrdinalIgnoreCase)));
        var templates = new Dictionary<string, (ResourceAddress Address, SpriteDefinition Definition)>(StringComparer.OrdinalIgnoreCase);
        var spriteCount = scene.Layers.Sum(layer => (long)layer.Sprites.Count);

        if (spriteCount > 100_000)
            throw new InvalidDataException("Scene preview exceeds 100,000 sprite placements.");

        foreach (var layer in scene.Layers)
        {
            foreach (var placement in layer.Sprites)
            {
                Check();
                SpriteDefinition? template = null;
                AssetLocation? location = null;

                if (placement.TemplateKey is { } key)
                {
                    if (!templates.TryGetValue(key, out var selected))
                    {
                        var refs = scene.SpriteSources.Where(item =>
                            string.Equals(item.TemplateKey, key, StringComparison.OrdinalIgnoreCase)).ToList();

                        if (refs.Count != 1)
                            throw new InvalidDataException($"Placement '{key}' requires exactly one authored GSPR source for asset preview.");

                        var resource = Dependency(AssetTypes.SpriteDefinition, refs[0].GsprPath, refs[0].AssetsFilePath, refs[0].AssetEntryName);
                        var definition = _resolver.LoadTemplates(resource).SingleOrDefault(item =>
                            string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase))
                            ?? throw new InvalidDataException($"Template '{key}' is missing from '{resource}'.");
                        selected = (new ResourceAddress(resource, key), definition);
                        templates.Add(key, selected);
                    }

                    (location, template) = (selected.Address.Location, selected.Definition);
                }

                var settings = placement.Configuration ?? (template is null ? null : placement.Overrides?.Apply(template) ?? template);

                if (settings?.Visible != true)
                    continue;

                var artwork = renderer.SpriteArtwork.Find(location, template, settings, Packages,
                    key => sheets.FirstOrDefault(sheet => sheet.Definition.Name == key),
                    key => animations.FirstOrDefault(animation => string.Equals(animation.Definition.Key, key, StringComparison.OrdinalIgnoreCase)),
                    (_, _) => null);
                renderer.Placements.Add(new(placement, settings, layer, artwork));
            }
        }

        content.Metadata += $" · {spriteCount} sprite placements";
        content.SceneBounds = renderer.CalculateWorldBounds(scene.Layers.Where(layer => layer.Visible && layer.Columns > 0 && layer.Rows > 0).ToArray());
        content.Scene = scene;
    }

    private void LoadSprite(AssetPreviewContent content, SpriteDefinition sprite)
    {
        var frame = sprite.Frame;
        AuthoringResource? sheetResource = null;

        if ((sprite.StartAnimation || frame is null) && !string.IsNullOrWhiteSpace(sprite.AnimationKey))
        {
            var reference = sprite.AnimationSources.SingleOrDefault(source =>
                string.Equals(source.AnimationKey, sprite.AnimationKey, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException($"No authored source for animation '{sprite.AnimationKey}'.");
            var resource = Dependency(
                AssetTypes.AnimationDefinition,
                reference.GaniPath,
                reference.AssetsFilePath,
                reference.AssetEntryName);
            var animation = _resolver.LoadAnimation(resource, reference.AnimationKey);
            var first = animation.Frames.FirstOrDefault() ?? throw new InvalidDataException("Animation contains no frames.");
            frame = new() { Tilesheet = first.Tilesheet, RegionName = first.RegionName, XTile = first.XTile, YTile = first.YTile };
            var source = animation.TilesheetSources.SingleOrDefault(source => source.Tilesheet == frame.Tilesheet);

            if (source is not null)
                sheetResource = AuthoringResourceResolver.TilesheetSource(source, resource.BaseDirectory);
        }

        if (frame is null)
            throw new InvalidDataException("Sprite has no representative frame.");

        if (sheetResource is null)
        {
            var reference = sprite.TilesheetSources.SingleOrDefault(source => source.Tilesheet == frame.Tilesheet)
                ?? throw new InvalidDataException($"No authored source for tilesheet '{frame.Tilesheet}'.");
            sheetResource = Dependency(
                AssetTypes.TilesheetDefinition,
                reference.GtsPath,
                reference.AssetsFilePath,
                reference.AssetEntryName);
        }

        var sheet = Source(sheetResource, frame.Tilesheet, () => SpriteTilesheetSource.LoadResource(sheetResource, frame.Tilesheet, Packages));

        if (sheet.Image is null || !sheet.TryResolve(frame, out var region, out var bounds) ||
            bounds.Width <= 0 || bounds.Height <= 0 || !new Rectangle(Point.Empty, sheet.Image.Size).Contains(bounds))
            throw new InvalidDataException(sheet.PreviewWarning ?? "Sprite frame does not resolve.");

        // A representative asset frame does not require loading the surrounding scene.
        content.SpriteLayer = new() { TileWidth = region!.TileSize.Width, TileHeight = region.TileSize.Height };
        content.Sprite = sprite;
        content.SpriteFrame = frame;
        content.SpriteSource = sheet;
        content.Metadata = $"{sprite.Key}\n{frame.Tilesheet} : {frame.RegionName} ({frame.XTile}, {frame.YTile})\n{region.TileSize.Width} × {region.TileSize.Height}";
    }

    private void LoadRaw(AssetPreviewContent content, AuthoringResource resource)
    {
        if (resource.AssetType == AssetTypes.Video)
        {
            content.Video = new(resource.EntryName ?? resource.Path, () =>
            {
                lock (_gate)
                {
                    Check();
                    return _resolver.Open(resource, AssetTypes.Video);
                }
            });
            return;
        }

        if (resource.AssetType == AssetTypes.Audio)
        {
            content.Audio = SerializeAudio(AudioPreviewSource.FromResource(resource, Packages));
            return;
        }

        string extension = Path.GetExtension(resource.EntryName ?? resource.Path).ToLowerInvariant();

        if (resource.AssetType is AssetTypes.Image or AssetTypes.Cursor)
        {
            if (extension is ".ico" or ".cur")
            {
                using var stream = _resolver.Open(resource, resource.AssetType);
                using var icon = new Icon(stream);
                content.Image = icon.ToBitmap();
            }
            else
            {
                using var stream = _resolver.Open(resource, resource.AssetType);
                content.Image = AuthoringPreviewImage.Decode(stream, Packages);
            }

            content.Metadata = $"{content.Image.Width} × {content.Image.Height}";
        }
        else if (extension is ".txt" or ".json" or ".xml" or ".svg" or ".csv" or ".md" or ".ini" or ".yaml" or ".yml" or ".log" or ".cs")
        {
            using var stream = Packages.OpenAsset(resource.Path, resource.AssetType, resource.EntryName!);
            var bytes = new byte[64 * 1024];
            int count = stream.ReadAtLeast(bytes, bytes.Length, false);
            content.Metadata = System.Text.Encoding.UTF8.GetString(bytes, 0, count).TrimStart('\uFEFF');

            if (stream.Length > count)
                content.Metadata += "\n[Preview truncated]";
        }
        else
            content.Metadata = "No inline preview for this format.";
    }

    private T Source<T>(AuthoringResource resource, string identity, Func<T> load) where T : IDisposable
    {
        var key = (typeof(T), resource, identity);

        if (!_sources.TryGetValue(key, out var existing))
        {
            existing = load();
            _sources.Add(key, existing);
        }

        return (T)existing;
    }

    private void Check()
    {
        _cancellation.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;

            foreach (var content in _contents.Values)
                content.Dispose();

            _contents.Clear();

            foreach (var source in _sources.Values)
                source.Dispose();

            _sources.Clear();
            Packages.Dispose();
        }
    }
}
