using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Tilesheets.Sources;
using Gondwana.Video.GVID;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Preview;

/// <summary>One selection's bounded dependency cache; serialized worker access keeps it separate from editor caches.</summary>
internal sealed class AssetPreviewSession : IDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<object, AssetPreviewContent> _contents = [];
    private readonly Dictionary<(Type Type, AuthoringResource Resource, string Identity), IDisposable> _sources = [];
    private readonly Dictionary<AuthoringResource, Dictionary<string, SpriteDefinition>> _templateDocuments = [];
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
                    case VideoDefinition video:
                        var clip = selected as VideoResourceDefinition ?? video.Resources.FirstOrDefault()
                            ?? throw new InvalidDataException("Definition contains no video clips.");

                        if (clip.Validate().FirstOrDefault() is { } error)
                            throw new InvalidDataException(error);

                        content.Metadata = $"{video.Key} · {clip.Key}\nVolume {clip.Volume:0.##} · Speed {clip.PlaybackSpeed:0.##}× · Loop {clip.IsLooping}";

                        if (clip.ResolveLocation(Resource.BaseDirectory) is { } location)
                            content.Video = LocalVideo(new(location.Path, AssetTypes.Video, location.AssetEntryName), clip);
                        else
                            content.Metadata += "\nURI playback is unavailable in archive previews.";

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
                    case Gondwana.Drawing.Animation.AnimationStateMachineDefinition machine:
                        content.Metadata = $"{machine.Key} · Default state: {machine.DefaultState}\n{machine.States.Count} states · {machine.Transitions.Count} transitions";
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
        bool packed,
        string? loose,
        string? archive,
        string? entry) =>
        AuthoringResourceResolver.DefinitionSource(
            type,
            packed ? null : loose,
            packed ? archive : null,
            packed ? entry : null,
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
                reference.Kind == SceneTilesheetSourceKind.PackedDefinitionFile,
                reference.GtsPath,
                reference.AssetsFilePath,
                reference.AssetEntryName);
            var source = Source(address, reference.Tilesheet, () => SceneTilesheetSource.LoadResource(address, reference.Tilesheet, Packages));
            sheets.Add(source);

            if (source.PreviewWarning is { } warning)
                content.Metadata += "\n" + warning;
        }

        foreach (var reference in scene.AnimationSources.Where(item => !item.IsStateMachine))
        {
            Check();
            var resource = Dependency(
                AssetTypes.AnimationDefinition,
                reference.Kind == SceneAnimationSourceKind.PackedDefinitionFile,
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
        var spriteCount = scene.Layers.Sum(layer => (long)layer.Sprites.Count);

        if (spriteCount > 100_000)
            throw new InvalidDataException("Scene preview exceeds 100,000 sprite placements.");

        var templates = SceneTemplates(scene, content);

        foreach (var layer in scene.Layers)
        {
            foreach (var placement in layer.Sprites)
            {
                Check();

                if (string.IsNullOrWhiteSpace(placement.TemplateKey))
                {
                    content.Metadata += $"\nSprite placement on layer '{layer.ID}' requires a GSPR template key.";
                    continue;
                }

                if (!templates.TryGetValue(placement.TemplateKey, out var selected))
                    continue;

                var template = selected.Definition;
                var settings = placement.Overrides?.Apply(template) ?? template;

                if (!settings.Visible)
                    continue;

                var artwork = renderer.SpriteArtwork.Find(selected.Address.Location, template, settings, Packages,
                    key => sheets.FirstOrDefault(sheet => sheet.Definition.Name == key),
                    key => animations.FirstOrDefault(animation => string.Equals(animation.Definition.Key, key, StringComparison.OrdinalIgnoreCase)),
                    (_, _) => null,
                    out var initialFrameSize)?.Artwork;
                renderer.Placements.Add(new(placement, settings, layer, artwork, initialFrameSize));
            }
        }

        content.Metadata += $" · {spriteCount} sprite placements";
        content.SceneBounds = renderer.CalculateWorldBounds(scene.Layers.Where(layer => layer.Visible && layer.Columns > 0 && layer.Rows > 0).ToArray());
        content.Scene = scene;
    }

    private Dictionary<string, (ResourceAddress Address, SpriteDefinition Definition)> SceneTemplates(
        SceneDefinition scene, AssetPreviewContent content)
    {
        var templates = new Dictionary<string, (ResourceAddress, SpriteDefinition)>(StringComparer.OrdinalIgnoreCase);
        var sources = scene.SpriteSources.ToLookup(source => source.TemplateKey, StringComparer.OrdinalIgnoreCase);
        ILookup<string, (ResourceAddress Address, SpriteDefinition Definition)>? packed = null;
        var keys = scene.Layers.SelectMany(layer => layer.Sprites).Select(sprite => sprite.TemplateKey)
            .OfType<string>().Where(key => !string.IsNullOrWhiteSpace(key)).Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var key in keys)
        {
            Check();

            try
            {
                if (sources[key].SingleOrDefault() is { } reference)
                {
                    var address = AuthoringResourceResolver.SceneSpriteSource(reference, Resource.BaseDirectory);

                    if (!TemplateDocument(address.Resource).TryGetValue(key, out var definition))
                        throw new InvalidDataException($"Template is missing from '{address.Resource}'.");

                    templates.Add(key, (address, definition));
                }
                else
                {
                    if (Resource.ArchivePath is null)
                        throw new InvalidDataException("The scene has no authored GSPR source for this template.");

                    packed ??= ArchiveTemplates().ToLookup(item => item.Definition.Key, StringComparer.OrdinalIgnoreCase);
                    var matches = packed[key].ToArray();

                    if (matches.Length != 1)
                        throw new InvalidDataException($"Expected one matching packed template, found {matches.Length}.");

                    templates.Add(key, matches[0]);
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
            {
                content.Metadata += $"\nSprite template '{key}': {ex.Message}";
            }
        }

        return templates;

        IEnumerable<(ResourceAddress Address, SpriteDefinition Definition)> ArchiveTemplates()
        {
            if (Resource.ArchivePath is not { } archive)
                yield break;

            foreach (var resource in Packages.GetResources(archive, AssetTypes.SpriteDefinition))
            {
                Check();
                Dictionary<string, SpriteDefinition> members;

                try
                {
                    members = TemplateDocument(resource);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or Newtonsoft.Json.JsonException)
                {
                    content.Metadata += $"\nGSPR '{resource.EntryName}': {ex.Message}";
                    continue;
                }

                foreach (var member in members.Values)
                    yield return (new ResourceAddress(resource, member.Key), member);
            }
        }
    }

    private Dictionary<string, SpriteDefinition> TemplateDocument(AuthoringResource resource)
    {
        if (!_templateDocuments.TryGetValue(resource, out var members))
        {
            members = _resolver.LoadTemplates(resource).ToDictionary(member => member.Key, StringComparer.OrdinalIgnoreCase);
            _templateDocuments.Add(resource, members);
        }

        return members;
    }

    private void LoadSprite(AssetPreviewContent content, SpriteDefinition sprite)
    {
        var frame = sprite.Frame;
        AuthoringResource? sheetResource = null;

        if ((sprite.StartAnimation || frame is null) && !string.IsNullOrWhiteSpace(sprite.AnimationKey))
        {
            var reference = sprite.AnimationSources.SingleOrDefault(source => !source.IsStateMachine &&
                string.Equals(source.AnimationKey, sprite.AnimationKey, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException($"No authored source for animation '{sprite.AnimationKey}'.");
            var resource = Dependency(
                AssetTypes.AnimationDefinition,
                reference.Kind == SpriteAnimationSourceKind.PackedDefinitionFile,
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
                reference.Kind == SpriteTilesheetSourceKind.PackedDefinitionFile,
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

    private VideoPreviewSource LocalVideo(AuthoringResource resource, VideoResourceDefinition? clip = null)
    {
        Stream OpenStream()
        {
            lock (_gate)
            {
                Check();
                return _resolver.Open(resource, AssetTypes.Video);
            }
        }

        return new(resource.EntryName ?? resource.Path, OpenStream, Volume: clip?.Volume,
            Loop: clip?.IsLooping ?? false, Speed: clip?.PlaybackSpeed);
    }

    private void LoadRaw(AssetPreviewContent content, AuthoringResource resource)
    {
        if (resource.AssetType == AssetTypes.Video)
        {
            content.Video = LocalVideo(resource);
            return;
        }

        if (resource.AssetType == AssetTypes.Audio)
        {
            content.Audio = SerializeAudio(AudioPreviewSource.FromResource(resource, Packages));
            return;
        }

        string extension = Path.GetExtension(resource.EntryName ?? resource.Path).ToLowerInvariant();

        if (resource.AssetType == AssetTypes.Image)
        {
            if (extension == ".ico")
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
            _templateDocuments.Clear();
            Packages.Dispose();
        }
    }
}
