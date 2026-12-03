using System.Numerics;
using Gondwana.Assets;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Scenes;
using Gondwana.Serialization;
using Newtonsoft.Json;

namespace Gondwana.Drawing.Sprites.GSPR;

/// <summary>Clean GSPR persistence and explicit runtime materialization.</summary>
public static partial class SpriteDefinitionSerializer
{
    private static readonly JsonSerializerSettings Settings = new()
    {
        Formatting = Formatting.Indented,
        NullValueHandling = NullValueHandling.Ignore,
        MissingMemberHandling = MissingMemberHandling.Ignore
    };

    /// <summary>
    /// Loads a sprite definition from a loose definition file.
    /// </summary>
    /// <param name="filePath">The path of the definition file.</param>
    /// <returns>The resulting sprite definition.</returns>
    public static SpriteDefinition Load(string filePath)
    {
        return DefinitionDocumentJson.Select(LoadAll(filePath), definition => definition.Key);
    }

    /// <summary>
    /// Loads a sprite definition from a readable stream.
    /// </summary>
    /// <param name="stream">The stream supplying the serialized content. The stream remains open.</param>
    /// <returns>The resulting sprite definition.</returns>
    public static SpriteDefinition Load(Stream stream)
    {
        return DefinitionDocumentJson.Select(LoadAll(stream), definition => definition.Key);
    }

    /// <summary>
    /// Loads a sprite definition from an assets-file entry.
    /// </summary>
    /// <param name="assetsFile">The assets file containing the requested entry.</param>
    /// <param name="entryName">The entry name inside the assets file.</param>
    /// <returns>The resulting sprite definition.</returns>
    public static SpriteDefinition Load(AssetsFile assetsFile, string entryName)
    {
        return DefinitionDocumentJson.Select(LoadAll(assetsFile, entryName), definition => definition.Key);
    }

    /// <summary>
    /// Serializes the supplied content as JSON.
    /// </summary>
    /// <param name="definition">The persisted definition to process.</param>
    /// <returns>The serialized JSON text.</returns>
    public static string ToJson(SpriteDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return JsonConvert.SerializeObject(definition, Settings);
    }

    /// <summary>Serializes captured runtime content, optionally reconstructing authoring references.</summary>
    /// <param name="sprites">The runtime content to capture.</param>
    /// <param name="includeAuthoringReferences">Whether to capture optional physical authoring dependencies.</param>
    /// <returns>The runtime definition JSON.</returns>
    public static string ToJson(IEnumerable<Sprite> sprites, bool includeAuthoringReferences) =>
        ToJson(FromSprites(sprites, includeAuthoringReferences));

    /// <summary>
    /// Deserializes a definition from JSON.
    /// </summary>
    /// <param name="json">The JSON text to deserialize.</param>
    /// <returns>The deserialized definition.</returns>
    public static SpriteDefinition FromJson(string json) =>
        DefinitionDocumentJson.Select(FromDocumentJson(json).Definitions, definition => definition.Key);

    private static SpriteDefinition ParseDefinition(string json, bool runtimeOnly = false)
    {
        try
        {
            var definition = JsonConvert.DeserializeObject<SpriteDefinition>(json, Settings)
                             ?? throw new InvalidDataException("GSPR definition is null.");

            definition.Sprites ??= [];
            definition.TilesheetSources ??= [];
            definition.SceneSources ??= [];
            definition.AnimationSources ??= [];

            if (definition.Sprites.Any(sprite => sprite is null))
                throw new InvalidDataException("GSPR collections cannot contain null entries.");

            if (!runtimeOnly &&
                (definition.TilesheetSources.Any(source => source is null) ||
                 definition.SceneSources.Any(source => source is null) ||
                 definition.AnimationSources.Any(source => source is null)))
                throw new InvalidDataException("GSPR collections cannot contain null entries.");

            return definition;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Failed to deserialize GSPR JSON.", ex);
        }
    }

    /// <summary>
    /// Saves the supplied definition or runtime content to a definition file.
    /// </summary>
    /// <param name="filePath">The path of the definition file.</param>
    /// <param name="definition">The persisted definition to process.</param>
    public static void Save(string filePath, SpriteDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        SaveAll(filePath, [definition]);
    }

    /// <summary>Clones and rebases authoring locations without changing the source document.</summary>
    /// <param name="definition">The persisted definition to process.</param>
    /// <param name="directory">The directory.</param>
    /// <returns>The resulting sprite definition.</returns>
    public static SpriteDefinition Rebase(SpriteDefinition definition, string directory)
    {
        var clone = FromJson(ToJson(definition));
        var origin = definition.Source.GsprFilePath ?? definition.Source.AssetsFilePath;

        if (string.IsNullOrWhiteSpace(origin))
            return clone;

        var oldDirectory = Path.GetDirectoryName(Path.GetFullPath(origin))!;

        string? RebasePath(string? path) => string.IsNullOrWhiteSpace(path)
            ? path
            : Path.GetRelativePath(Path.GetFullPath(directory), Path.GetFullPath(path, oldDirectory));

        foreach (var source in clone.TilesheetSources)
        {
            source.GtsPath = RebasePath(source.GtsPath);
            source.AssetsFilePath = RebasePath(source.AssetsFilePath);
        }

        foreach (var source in clone.SceneSources)
        {
            source.GscnPath = RebasePath(source.GscnPath);
            source.AssetsFilePath = RebasePath(source.AssetsFilePath);
        }

        foreach (var source in clone.AnimationSources)
        {
            source.GaniPath = RebasePath(source.GaniPath);
            source.AssetsFilePath = RebasePath(source.AssetsFilePath);
        }

        return clone;
    }

    /// <summary>
    /// Saves the supplied definition or runtime content to a definition file.
    /// </summary>
    /// <param name="filePath">The path of the definition file.</param>
    /// <param name="sprites">The sprites.</param>
    public static void Save(string filePath, IEnumerable<Sprite> sprites) => Save(filePath, FromSprites(sprites));

    /// <summary>Saves captured runtime content, optionally reconstructing authoring references.</summary>
    /// <param name="filePath">The destination definition document.</param>
    /// <param name="sprites">The runtime content to capture.</param>
    /// <param name="includeAuthoringReferences">Whether to capture optional physical authoring dependencies.</param>
    public static void Save(string filePath, IEnumerable<Sprite> sprites, bool includeAuthoringReferences) =>
        Save(filePath, FromSprites(sprites, includeAuthoringReferences));

    /// <summary>
    /// Saves the supplied definition or runtime content to a definition file.
    /// </summary>
    /// <param name="filePath">The path of the definition file.</param>
    /// <param name="sprite">The sprite.</param>
    public static void Save(string filePath, Sprite sprite) => Save(filePath, FromSprites([sprite]));

    /// <summary>Saves one runtime sprite, optionally reconstructing authoring references.</summary>
    /// <param name="filePath">The destination definition document.</param>
    /// <param name="sprite">The runtime sprite to capture.</param>
    /// <param name="includeAuthoringReferences">Whether to capture optional physical authoring dependencies.</param>
    public static void Save(string filePath, Sprite sprite, bool includeAuthoringReferences) =>
        Save(filePath, FromSprites([sprite], includeAuthoringReferences));

    /// <summary>
    /// Captures the supplied sprites as a persistable sprite definition.
    /// </summary>
    /// <param name="sprites">The sprites.</param>
    /// <returns>The resulting sprite definition.</returns>
    public static SpriteDefinition FromSprites(IEnumerable<Sprite> sprites) =>
        FromSprites(sprites, includeAuthoringReferences: true);

    /// <summary>Captures runtime state, optionally reconstructing physical authoring references from source fidelity.</summary>
    /// <param name="sprites">The runtime content to capture, without modification.</param>
    /// <param name="includeAuthoringReferences">Whether to traverse dependency provenance for optional authoring sources.</param>
    /// <returns>A definition retaining all logical runtime dependencies.</returns>
    public static SpriteDefinition FromSprites(IEnumerable<Sprite> sprites, bool includeAuthoringReferences)
    {
        ArgumentNullException.ThrowIfNull(sprites);
        var instances = sprites.ToList();

        var definition = new SpriteDefinition
        {
            Sprites = instances.Select(FromSprite).ToList(),
            Source = SpriteDefinitionSource.Generated()
        };

        if (!includeAuthoringReferences)
            return definition;

        var tilesheets = new HashSet<string>(StringComparer.Ordinal);
        var scenes = new HashSet<string>(StringComparer.Ordinal);
        var animations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var sprite in instances)
        {
            if (sprite.CurrentFrame.Tilesheet is { } sheet && tilesheets.Add(sheet.Name))
            {
                var source = DefinitionDependencyProvenance.ForTilesheet(sheet);

                if (source?.FilePath is { } loose)
                    definition.TilesheetSources.Add(SpriteTilesheetSourceDefinition.Loose(sheet.Name, loose));
                else if (source?.AssetsFilePath is { } archive && source.AssetEntryName is { } entry)
                    definition.TilesheetSources.Add(SpriteTilesheetSourceDefinition.Packed(sheet.Name, archive, entry));
            }

            if (sprite.SceneLayer.Scene is { } scene && scenes.Add(scene.ID))
            {
                var source = DefinitionDependencyProvenance.ForScene(scene);

                if (source?.FilePath is { } loose)
                    definition.SceneSources.Add(SpriteSceneSourceDefinition.Loose(scene.ID, loose));
                else if (source?.AssetsFilePath is { } archive && source.AssetEntryName is { } entry)
                    definition.SceneSources.Add(SpriteSceneSourceDefinition.Packed(scene.ID, archive, entry));
            }

            if (sprite.TileAnimator.CurrentCycle?.CycleKey is { Length: > 0 } key)
            {
                foreach (var (animationKey, source) in
                         DefinitionDependencyProvenance.ForAnimationChain(key, animations))
                {
                    if (source.FilePath is { } loose)
                        definition.AnimationSources.Add(SpriteAnimationSourceDefinition.Loose(animationKey, loose));
                    else if (source.AssetsFilePath is { } archive && source.AssetEntryName is { } entry)
                        definition.AnimationSources.Add(
                            SpriteAnimationSourceDefinition.Packed(animationKey, archive, entry));
                }
            }
        }

        return definition;
    }

    /// <summary>
    /// Captures a sprite's frame, placement, visual settings, and collision settings.
    /// </summary>
    /// <param name="sprite">The sprite.</param>
    /// <returns>The resulting sprite instance definition.</returns>
    public static SpriteInstanceDefinition FromSprite(Sprite sprite)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        var frame = sprite.CurrentFrame;

        return new()
        {
            Id = sprite.Id,
            Nickname = sprite.Nickname,
            SceneId = sprite.SceneLayer.Scene?.ID ?? string.Empty,
            SceneLayerId = sprite.SceneLayer.ID,
            Position = sprite.SceneLayerCoordinates,
            Frame = frame.Tilesheet is null
                ? null
                : new()
                {
                    Tilesheet = frame.Tilesheet.Name,
                    RegionName = frame.RegionName,
                    XTile = frame.XTile,
                    YTile = frame.YTile
                },
            AnimationKey = sprite.TileAnimator.CurrentCycle?.CycleKey,
            StartAnimation = sprite.TileAnimator.IsCycling,
            Visible = sprite.Visible,
            ZOrder = sprite.ZOrder,
            Rotation = sprite.Rotation,
            HorizAlign = sprite.HorizAlign,
            VertAlign = sprite.VertAlign,
            NudgeX = sprite.NudgeX,
            NudgeY = sprite.NudgeY,
            RenderSize = sprite.RenderSize,
            EnableFog = sprite.EnableFog,
            AdjustCollisionArea = sprite.AdjustCollisionArea,
            AdjustCollisionAreaByFrame = sprite.AdjustCollisionAreaByFrame,
            CollisionType = sprite.CollisionType,
            CollisionTypeByFrame = sprite.CollisionTypeByFrame,
            CollisionProfileName = sprite.CollisionProfileName,
            CollisionsEnabled = sprite.CollisionsEnabled
        };
    }

    /// <summary>
    /// Loads a sprite definition and creates sprites using registered runtime dependencies.
    /// </summary>
    /// <param name="filePath">The path of the definition file.</param>
    /// <returns>The resulting collection of sprite entries.</returns>
    public static List<Sprite> LoadSprites(string filePath) =>
        LoadSprites(filePath, trackProvenance: true);

    /// <summary>Materializes runtime content with optional source-fidelity tracking. Required dependencies are always resolved.</summary>
    /// <param name="filePath">The physical definition document path.</param>
    /// <param name="trackProvenance">Whether to retain optional source-fidelity baselines. Required media resolution is unaffected.</param>
    /// <returns>The materialized runtime content.</returns>
    public static List<Sprite> LoadSprites(string filePath, bool trackProvenance) =>
        ToSprites(
            LoadRuntimeDefinition(filePath, trackProvenance: trackProvenance),
            trackProvenance: trackProvenance);

    /// <summary>
    /// Loads a sprite definition and creates sprites using registered runtime dependencies.
    /// </summary>
    /// <param name="assetsFile">The assets file containing the requested entry.</param>
    /// <param name="entryName">The entry name inside the assets file.</param>
    /// <returns>The resulting collection of sprite entries.</returns>
    public static List<Sprite> LoadSprites(AssetsFile assetsFile, string entryName) =>
        LoadSprites(assetsFile, entryName, trackProvenance: true);

    /// <summary>Materializes runtime content with optional source-fidelity tracking. Required dependencies are always resolved.</summary>
    /// <param name="assetsFile">The containing asset archive.</param>
    /// <param name="entryName">The typed definition document entry name.</param>
    /// <param name="trackProvenance">Whether to retain optional source-fidelity baselines. Required media resolution is unaffected.</param>
    /// <returns>The materialized runtime content.</returns>
    public static List<Sprite> LoadSprites(AssetsFile assetsFile, string entryName, bool trackProvenance) =>
        ToSprites(
            LoadRuntimeDefinition(assetsFile, entryName, trackProvenance: trackProvenance),
            trackProvenance: trackProvenance);

    /// <summary>
    /// Creates a runtime sprite from its persisted definition.
    /// </summary>
    /// <param name="definition">The persisted definition to process.</param>
    /// <returns>The resulting sprite.</returns>
    public static Sprite ToSprite(SpriteInstanceDefinition definition) =>
        ToSprites(new() { Sprites = [definition] })[0];

    /// <summary>Resolves only registered runtime dependencies. Rolls back on any failure.</summary>
    /// <param name="definition">The persisted definition to process.</param>
    /// <returns>The resulting collection of sprite entries.</returns>
    public static List<Sprite> ToSprites(SpriteDefinition definition) =>
        ToSprites(definition, trackProvenance: true);

    /// <summary>Materializes runtime content with optional source-fidelity tracking. Required dependencies are always resolved.</summary>
    /// <param name="definition">The runtime definition to materialize.</param>
    /// <param name="trackProvenance">Whether to retain optional source-fidelity baselines. Required media resolution is unaffected.</param>
    /// <returns>The materialized runtime content.</returns>
    public static List<Sprite> ToSprites(SpriteDefinition definition, bool trackProvenance) =>
        MaterializeSprites(definition, allowDuplicateNicknames: false, trackProvenance: trackProvenance);

    // EngineState retains its historical last-incoming-nickname-wins merge contract.
    internal static List<Sprite> MaterializeSprites(
        SpriteDefinition definition,
        bool allowDuplicateNicknames,
        bool trackProvenance = true)
    {
        var errors = SpriteDefinitionValidator.ValidateRuntime(definition, allowDuplicateNicknames);

        if (errors.Count != 0)
            throw new InvalidDataException("Invalid GSPR definition:\n" + string.Join("\n", errors));

        var created = new List<Sprite>();

        try
        {
            foreach (var entry in definition.Sprites)
            {
                var scenes = Scene._allScenes.Where(scene => scene.ID == entry.SceneId).Take(2).ToArray();

                if (scenes.Length != 1)
                    throw new InvalidDataException(
                        $"Sprite '{entry.Nickname}': Scene '{entry.SceneId}' is missing or ambiguous.");

                var scene = scenes[0];
                var layers = scene.SceneLayers.Where(layer => layer.ID == entry.SceneLayerId).Take(2).ToArray();

                if (layers.Length != 1)
                    throw new InvalidDataException(
                        $"Sprite '{entry.Nickname}': SceneLayer '{entry.SceneLayerId}' is missing or ambiguous.");

                var layer = layers[0];
                var frame = entry.Frame is null ? default : ResolveFrame(entry.Frame);

                if (!string.IsNullOrWhiteSpace(entry.CollisionProfileName) && !scene.CollisionProfiles.GetProfileNames()
                        .Contains(entry.CollisionProfileName))
                    throw new InvalidDataException(
                        $"Sprite '{entry.Nickname}': collision profile '{entry.CollisionProfileName}' does not exist.");

                var sprite = SpriteManager.Instance.CreateSprite(
                    layer,
                    frame,
                    entry.Nickname,
                    entry.CollisionProfileName);

                created.Add(sprite);

                if (entry.Id != Guid.Empty)
                    sprite.Id = entry.Id;

                sprite.SetPosition(new Vector2(entry.Position.X, entry.Position.Y));
                sprite.Visible = entry.Visible;
                sprite.ZOrder = entry.ZOrder;
                sprite.Rotation = entry.Rotation;
                sprite.HorizAlign = entry.HorizAlign;
                sprite.VertAlign = entry.VertAlign;
                sprite.NudgeX = entry.NudgeX;
                sprite.NudgeY = entry.NudgeY;

                if (!entry.RenderSize.IsEmpty)
                    sprite.RenderSize = entry.RenderSize;

                sprite.EnableFog = entry.EnableFog;
                sprite.AdjustCollisionArea = entry.AdjustCollisionArea;
                sprite.CollisionType = entry.CollisionType;
                sprite.AdjustCollisionAreaByFrame = entry.AdjustCollisionAreaByFrame;
                sprite.CollisionTypeByFrame = entry.CollisionTypeByFrame;
                sprite.CollisionsEnabled = entry.CollisionsEnabled;

                if (!string.IsNullOrWhiteSpace(entry.AnimationKey))
                {
                    // Cycle.GetAnimationCycle returns a per-sprite clone with independent playback state.
                    var cycle = Cycle.GetAnimationCycle(entry.AnimationKey)
                                ?? throw new InvalidDataException(
                                    $"Sprite '{entry.Nickname}': animation '{entry.AnimationKey}' is not registered.");

                    sprite.TileAnimator.CurrentCycle = cycle;

                    if (entry.StartAnimation)
                        sprite.TileAnimator.StartAnimation();
                }
            }

            SpriteManager.Instance.DefinitionProvenance = trackProvenance && definition.Sprites.All(sprite => sprite.Id != Guid.Empty &&
                !string.IsNullOrWhiteSpace(sprite.Nickname))
                ? definition.LoadStamp?.Materialized(definition, () => FromSprites(created))
                : null;

            foreach (var sprite in created)
                sprite.DefinitionProvenance = SpriteManager.Instance.DefinitionProvenance;

            return created;
        }
        catch
        {
            foreach (var sprite in created)
            {
                SpriteManager.Instance._spriteList.Remove(sprite);
                sprite.DisposeImmediate();
            }

            throw;
        }
    }

    private static Frame ResolveFrame(SpriteFrameDefinition definition)
    {
        var sheet = TilesheetRegistry.Instance.GetOrNull(definition.Tilesheet)
                    ?? throw new InvalidDataException($"GSPR tilesheet '{definition.Tilesheet}' is not registered.");

        var region = sheet.GetRegion(definition.RegionName)
                     ?? throw new InvalidDataException(
                         $"GSPR region '{definition.RegionName}' is missing on '{definition.Tilesheet}'.");

        if (definition.XTile >= region.Columns || definition.YTile >= region.Rows)
            throw new InvalidDataException(
                $"GSPR frame ({definition.XTile}, {definition.YTile}) is outside region '{definition.RegionName}'.");

        return sheet.GetFrame(definition.RegionName, definition.XTile, definition.YTile);
    }
}
