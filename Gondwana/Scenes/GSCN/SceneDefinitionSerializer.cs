using Gondwana.Assets;
using Gondwana.Drawing;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Gondwana.Scenes.GSCN;

/// <summary>
/// Provides loading, saving, conversion, and materialization helpers for Gondwana scene (.gscn) files.
/// </summary>
public sealed partial class SceneDefinitionSerializer
{
    /// <summary>Gets the stateless serializer shared by runtime and authoring workflows.</summary>
    public static SceneDefinitionSerializer Instance { get; } = new();

    private SceneDefinitionSerializer() { }

    private static readonly JsonSerializerSettings Settings = new()
    {
        Formatting = Formatting.Indented,
        NullValueHandling = NullValueHandling.Ignore,
        DefaultValueHandling = DefaultValueHandling.Include,
        MissingMemberHandling = MissingMemberHandling.Ignore
    };

    /// <summary>
    /// Loads a loose GSCN definition file.
    /// </summary>
    /// <param name="filePath">The path of the definition file.</param>
    /// <returns>The resulting scene definition.</returns>
    public SceneDefinition Load(string filePath)
    {
        return DefinitionDocumentJson.Select(LoadAll(filePath), definition => definition.ID);
    }

    /// <summary>
    /// Loads a GSCN definition from a readable stream.
    /// </summary>
    /// <param name="stream">The stream supplying the serialized content. The stream remains open.</param>
    /// <returns>The resulting scene definition.</returns>
    public SceneDefinition Load(Stream stream)
    {
        return DefinitionDocumentJson.Select(LoadAll(stream), definition => definition.ID);
    }

    /// <summary>
    /// Loads a GSCN definition stored in an assets file.
    /// </summary>
    /// <param name="assetsFile">The assets file containing the requested entry.</param>
    /// <param name="entryName">The entry name inside the assets file.</param>
    /// <returns>The resulting scene definition.</returns>
    public SceneDefinition Load(AssetsFile assetsFile, string entryName)
    {
        return DefinitionDocumentJson.Select(LoadAll(assetsFile, entryName), definition => definition.ID);
    }

    /// <summary>
    /// Saves a GSCN definition to a file.
    /// </summary>
    /// <param name="filePath">The path of the definition file.</param>
    /// <param name="definition">The persisted definition to process.</param>
    public void Save(string filePath, SceneDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        SaveAll(filePath, [definition]);
    }

    /// <summary>
    /// Converts and saves a runtime scene as a GSCN file.
    /// </summary>
    /// <param name="filePath">The path of the definition file.</param>
    /// <param name="scene">The scene.</param>
    public void Save(string filePath, Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        Save(filePath, FromScene(scene));
    }

    /// <summary>Saves captured runtime content, optionally reconstructing authoring references.</summary>
    /// <param name="filePath">The destination definition document.</param>
    /// <param name="scene">The runtime content to capture.</param>
    /// <param name="includeAuthoringReferences">Whether to capture optional physical authoring dependencies.</param>
    public void Save(string filePath, Scene scene, bool includeAuthoringReferences) =>
        Save(filePath, FromScene(scene, includeAuthoringReferences));

    /// <summary>
    /// Deserializes a GSCN definition from JSON.
    /// </summary>
    /// <param name="json">The JSON text to deserialize.</param>
    /// <returns>The deserialized definition.</returns>
    public SceneDefinition FromJson(string json) =>
        DefinitionDocumentJson.Select(FromDocumentJson(json).Definitions, definition => definition.ID);

    /// <summary>
    /// Serializes a GSCN definition to JSON.
    /// </summary>
    /// <param name="definition">The persisted definition to process.</param>
    /// <returns>The serialized JSON text.</returns>
    public string ToJson(SceneDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return JsonConvert.SerializeObject(definition, Settings);
    }

    /// <summary>
    /// Converts a runtime scene to the clean GSCN definition model.
    /// </summary>
    /// <param name="scene">The scene.</param>
    /// <returns>The resulting scene definition.</returns>
    public SceneDefinition FromScene(Scene scene) =>
        FromScene(scene, includeAuthoringReferences: true);

    /// <summary>Captures runtime state, optionally reconstructing physical authoring references from source fidelity.</summary>
    /// <param name="scene">The runtime content to capture, without modification.</param>
    /// <param name="includeAuthoringReferences">Whether to traverse dependency provenance for optional authoring sources.</param>
    /// <returns>A definition retaining all logical runtime dependencies.</returns>
    /// <exception cref="InvalidDataException">A sprite has no originating template or its exact template is no longer registered.</exception>
    public SceneDefinition FromScene(Scene scene, bool includeAuthoringReferences)
    {
        ArgumentNullException.ThrowIfNull(scene);

        var definition = new SceneDefinition
        {
            ID = scene.ID,
            NavigationProfiles = scene.NavigationProfiles.GetProfileNames()
                .Select(name => SceneNavigationProfileDefinition.FromProfile(name, scene.NavigationProfiles.Get(name)))
                .ToList(),
            CollisionGroups = scene.CollisionGroups.GetGroupNames().ToList(),
            CollisionProfiles = scene.CollisionProfiles.GetProfileNames()
                .Select(name =>
                {
                    var profile = scene.CollisionProfiles.Get(name);

                    return new SceneCollisionProfileDefinition
                    {
                        Name = profile.Name,
                        CollisionGroup = profile.CollisionGroup,
                        CollidesWith = profile.CollidesWith.ToList(),
                        CollidesWithAll = profile.CollidesWithAll
                    };
                })
                .ToList(),
            Source = SceneDefinitionSource.Generated()
        };

        var sprites = SpriteManager.Instance.AllSprites.Where(sprite => !sprite._pendingDispose && sprite.SceneLayer.Scene == scene)
            .ToLookup(sprite => sprite.SceneLayer);

        foreach (var layer in scene.SceneLayers)
        {
            var member = CreateLayerDefinition(layer);
            member.Sprites.AddRange(sprites[layer].Select(CapturePlacement));
            definition.Layers.Add(member);
        }

        if (!includeAuthoringReferences)
            return definition;

        // Authoring dependencies are optional: only record physical sources known to
        // reproduce the current registered definitions. Generated or edited sources
        // remain logical references and must be provided by the caller on restore.
        var tilesheets = new HashSet<string>(StringComparer.Ordinal);
        var animations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var placements = definition.Layers.SelectMany(layer => layer.Sprites).ToList();
        var templateKeys = placements.Select(placement => placement.TemplateKey).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var key in templateKeys)
        {
            var template = SpriteManager.Instance.GetTemplate(key);
            var source = template is null ? null : DefinitionDependencyProvenance.ForTemplate(template);

            if (source?.FilePath is { } loose)
                definition.SpriteSources.Add(SceneSpriteSourceDefinition.Loose(key, loose));
            else if (source?.AssetsFilePath is { } archive && source.AssetEntryName is { } entry)
                definition.SpriteSources.Add(SceneSpriteSourceDefinition.Packed(key, archive, entry));
        }

        foreach (var key in placements.Select(p => p.Overrides?.AnimationStateMachineKey).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (AnimationManager.Instance.FindStateMachine(key)?.DefinitionProvenance is not { } machineSource)
                continue;

            var reference = machineSource.FilePath is { } path
                ? SceneAnimationSourceDefinition.Loose(key, path)
                : SceneAnimationSourceDefinition.Packed(key, machineSource.AssetsFilePath!, machineSource.AssetEntryName!);
            reference.IsStateMachine = true;
            definition.AnimationSources.Add(reference);
        }

        var dependencies = definition.Layers.SelectMany(layer => layer.Tiles)
            .Select(tile => (Sheet: tile.Frame?.Tilesheet, Animation: tile.AnimationKey))
            .Concat(placements.Select(placement => (
                placement.Overrides?.Frame?.Tilesheet,
                placement.Overrides?.AnimationKey)));

        foreach (var (sheet, animation) in dependencies)
        {
            if (sheet is { Length: > 0 } name && tilesheets.Add(name))
            {
                var source = DefinitionDependencyProvenance.ForTilesheet(
                    TilesheetRegistry.Instance.GetOrNull(name));

                if (source?.FilePath is { } loose)
                    definition.TilesheetSources.Add(SceneTilesheetSourceDefinition.Loose(name, loose));
                else if (source?.AssetsFilePath is { } archive && source.AssetEntryName is { } entry)
                    definition.TilesheetSources.Add(SceneTilesheetSourceDefinition.Packed(name, archive, entry));
            }

            if (animation is { Length: > 0 } key && animations.Add(key))
            {
                var source = DefinitionDependencyProvenance.ForAnimation(key);
                if (source?.FilePath is { } loose)
                    definition.AnimationSources.Add(SceneAnimationSourceDefinition.Loose(key, loose));
                else if (source?.AssetsFilePath is { } archive && source.AssetEntryName is { } entry)
                    definition.AnimationSources.Add(SceneAnimationSourceDefinition.Packed(key, archive, entry));
            }
        }

        return definition;
    }

    /// <summary>
    /// Serializes a runtime scene directly to GSCN JSON.
    /// </summary>
    /// <param name="scene">The scene.</param>
    /// <returns>The serialized JSON text.</returns>
    public string ToJson(Scene scene) => ToJson(FromScene(scene));

    /// <summary>Serializes captured runtime content, optionally reconstructing authoring references.</summary>
    /// <param name="scene">The runtime content to capture.</param>
    /// <param name="includeAuthoringReferences">Whether to capture optional physical authoring dependencies.</param>
    /// <returns>The runtime definition JSON.</returns>
    public string ToJson(Scene scene, bool includeAuthoringReferences) =>
        ToJson(FromScene(scene, includeAuthoringReferences));

    /// <summary>
    /// Materializes a runtime scene from a GSCN definition.
    /// Referenced tilesheets must already be registered in <see cref="TilesheetRegistry"/>,
    /// referenced animation keys must already exist in the GANI/cycle registry,
    /// and sprite templates must already be registered in <see cref="SpriteManager"/>.
    /// </summary>
    /// <param name="definition">The persisted definition to process.</param>
    /// <returns>The resulting scene.</returns>
    public Scene ToScene(SceneDefinition definition) =>
        ToScene(definition, trackProvenance: true);

    /// <summary>Materializes runtime content with optional source-fidelity tracking. Required dependencies are always resolved.</summary>
    /// <param name="definition">The runtime definition to materialize.</param>
    /// <param name="trackProvenance">Whether to retain optional source-fidelity baselines. Required media resolution is unaffected.</param>
    /// <returns>The materialized runtime content.</returns>
    public Scene ToScene(SceneDefinition definition, bool trackProvenance)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var errors = SceneDefinitionValidator.ValidateRuntime(definition);

        if (errors.Count != 0)
        {
            throw new InvalidDataException(
                "GSCN definition is invalid:" + Environment.NewLine +
                string.Join(Environment.NewLine, errors.Select(error => "- " + error)));
        }

        var scene = new Scene();

        try
        {
            if (!string.IsNullOrWhiteSpace(definition.ID))
                scene.ID = definition.ID;

            foreach (var group in definition.CollisionGroups ?? [])
                scene.CollisionGroups.Define(group);

            foreach (var profile in definition.CollisionProfiles ?? [])
            {
                scene.CollisionProfiles.Define(
                    profile.Name,
                    profile.CollisionGroup,
                    profile.CollidesWith,
                    profile.CollidesWithAll);
            }

            // Sprites resolve their template or placement name as each layer is created.
            foreach (var profile in definition.NavigationProfiles ?? [])
                scene.NavigationProfiles.Define(profile.Name, profile.ToProfile());

            foreach (var layerDefinition in definition.Layers ?? [])
                MaterializeLayer(scene, layerDefinition);

            // Generated scene/layer IDs would change on replay and break external bindings.
            if (trackProvenance && definition.ID == scene.ID &&
                (definition.Layers ?? []).All(layer => !string.IsNullOrWhiteSpace(layer.ID)))
                scene.DefinitionProvenance = definition.LoadStamp?.Materialized(definition, () => FromScene(scene));

            return scene;
        }
        catch (Exception failure)
        {
            RollbackScenes([scene], failure);
            throw;
        }
    }

    /// <summary>
    /// Loads a loose GSCN file and materializes a runtime scene.
    /// </summary>
    /// <param name="filePath">The path of the definition file.</param>
    /// <returns>The resulting scene.</returns>
    public Scene LoadScene(string filePath) =>
        LoadScene(filePath, trackProvenance: true);

    /// <summary>Materializes runtime content with optional source-fidelity tracking. Required dependencies are always resolved.</summary>
    /// <param name="filePath">The physical definition document path.</param>
    /// <param name="trackProvenance">Whether to retain optional source-fidelity baselines. Required media resolution is unaffected.</param>
    /// <returns>The materialized runtime content.</returns>
    public Scene LoadScene(string filePath, bool trackProvenance) =>
        ToScene(
            LoadRuntimeDefinition(filePath, trackProvenance: trackProvenance),
            trackProvenance: trackProvenance);

    /// <summary>
    /// Loads a packed GSCN definition and materializes a runtime scene.
    /// </summary>
    /// <param name="assetsFile">The assets file containing the requested entry.</param>
    /// <param name="entryName">The entry name inside the assets file.</param>
    /// <returns>The resulting scene.</returns>
    public Scene LoadScene(AssetsFile assetsFile, string entryName) =>
        LoadScene(assetsFile, entryName, trackProvenance: true);

    /// <summary>Materializes runtime content with optional source-fidelity tracking. Required dependencies are always resolved.</summary>
    /// <param name="assetsFile">The containing asset archive.</param>
    /// <param name="entryName">The typed definition document entry name.</param>
    /// <param name="trackProvenance">Whether to retain optional source-fidelity baselines. Required media resolution is unaffected.</param>
    /// <returns>The materialized runtime content.</returns>
    public Scene LoadScene(AssetsFile assetsFile, string entryName, bool trackProvenance) =>
        ToScene(
            LoadRuntimeDefinition(assetsFile, entryName, trackProvenance: trackProvenance),
            trackProvenance: trackProvenance);

    private static SceneDefinition ParseDefinition(string json, string? sourceDescription, bool runtimeOnly = false)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new ArgumentException("GSCN JSON content must be a non-empty string.", nameof(json));

        try
        {
            var member = JObject.Parse(json);
            RejectLegacySpriteConfigurations(member);
            var definition = DefinitionDocumentJson.DeserializeMember<SceneDefinition>(
                member, Settings, runtimeOnly, out bool discardedSources,
                nameof(SceneDefinition.TilesheetSources), nameof(SceneDefinition.AnimationSources), nameof(SceneDefinition.SpriteSources));

            if (definition is null)
            {
                var source = string.IsNullOrWhiteSpace(sourceDescription)
                    ? "GSCN JSON content"
                    : sourceDescription;

                throw new InvalidDataException($"Failed to deserialize {source}. Result was null.");
            }

            definition.DiscardedAuthoringSources = discardedSources;
            definition.CollisionGroups ??= [];
            definition.CollisionProfiles ??= [];
            definition.NavigationProfiles ??= [];
            definition.TilesheetSources ??= [];
            definition.AnimationSources ??= [];
            definition.SpriteSources ??= [];
            definition.Layers ??= [];

            if (!runtimeOnly)
            {
                if (definition.SpriteSources.Any(source => source is null))
                    throw new InvalidDataException("GSCN SpriteSources cannot contain null entries.");

                for (int i = 0; i < definition.TilesheetSources.Count; i++)
                {
                    if (definition.TilesheetSources[i] is null)
                        throw new InvalidDataException($"GSCN TilesheetSources cannot contain a null entry at index {i}.");
                }

                for (int i = 0; i < definition.AnimationSources.Count; i++)
                {
                    if (definition.AnimationSources[i] is null)
                        throw new InvalidDataException($"GSCN AnimationSources cannot contain a null entry at index {i}.");
                }
            }

            foreach (var profile in definition.CollisionProfiles)
            {
                if (profile is null)
                    throw new InvalidDataException("GSCN CollisionProfiles cannot contain null entries.");

                profile.CollidesWith ??= [];
            }

            foreach (var profile in definition.NavigationProfiles)
            {
                if (profile is null)
                    throw new InvalidDataException("GSCN NavigationProfiles cannot contain null entries.");

                profile.Rules ??= [];

                if (profile.Rules.Any(rule => rule is null))
                    throw new InvalidDataException($"GSCN navigation profile '{profile.Name}' contains a null rule.");
            }

            foreach (var layer in definition.Layers)
            {
                if (layer is null)
                    throw new InvalidDataException("GSCN Layers cannot contain null entries.");

                layer.Tiles ??= [];
                layer.Sprites ??= [];
            }

            return definition;
        }
        catch (JsonException ex)
        {
            var source = string.IsNullOrWhiteSpace(sourceDescription)
                ? "GSCN JSON content"
                : sourceDescription;

            throw new InvalidDataException($"Failed to deserialize {source}.", ex);
        }
    }

    private static void RejectLegacySpriteConfigurations(JObject definition)
    {
        var layers = definition.Properties()
            .Where(property => string.Equals(property.Name, nameof(SceneDefinition.Layers), StringComparison.OrdinalIgnoreCase))
            .Select(property => property.Value).OfType<JArray>()
            .SelectMany(array => array.OfType<JObject>());

        foreach (var layer in layers)
        {
            var placements = layer.Properties()
                .Where(property => string.Equals(property.Name, nameof(SceneLayerDefinition.Sprites), StringComparison.OrdinalIgnoreCase))
                .Select(property => property.Value).OfType<JArray>()
                .SelectMany(array => array.OfType<JObject>());

            foreach (var placement in placements)
            {
                if (placement.Properties().Any(property => string.Equals(property.Name, "Configuration", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException(
                        $"GSCN sprite placement '{placement.Path}' uses unsupported Configuration. Supply a nonblank TemplateKey and optional Overrides instead.");
            }
        }
    }

    private static SceneLayerDefinition CreateLayerDefinition(SceneLayer layer)
    {
        var definition = new SceneLayerDefinition
        {
            ID = layer.ID,
            TileIdSeed = layer.TileIdSeed,
            CoordinateSystemType = layer.CoordinateSystemType,
            Columns = layer.GridColumnCount,
            Rows = layer.GridRowCount,
            TileWidth = layer.TileWidth,
            TileHeight = layer.TileHeight,
            ZOrder = layer.ZOrder,
            Parallax = layer.Parallax,
            Visible = layer.Visible,
            WrapHorizontally = layer.WrapHorizontally,
            WrapVertically = layer.WrapVertically,
            ShowGridLines = layer.ShowGridLines,
            ShowCollisionBoxes = layer.ShowCollisionBoxes,
            OriginPx = layer.OriginPx,
            DefaultTileCollisionProfile = layer.DefaultTileCollisionProfile
        };

        for (int x = 0; x < layer.GridColumnCount; x++)
        {
            for (int y = 0; y < layer.GridRowCount; y++)
            {
                var tile = layer[x, y]!;
                definition.Tiles.Add(CreateTileDefinition(tile, x, y));
            }
        }

        return definition;
    }

    private static SceneLayerTileDefinition CreateTileDefinition(
        SceneLayerTile tile,
        int x,
        int y)
    {
        SceneFrameDefinition? frame = null;

        if (tile.CurrentFrame.Tilesheet is not null)
        {
            frame = new SceneFrameDefinition
            {
                Tilesheet = tile.CurrentFrame.Tilesheet.Name,
                RegionName = tile.CurrentFrame.RegionName,
                XTile = tile.CurrentFrame.XTile,
                YTile = tile.CurrentFrame.YTile
            };
        }

        return new SceneLayerTileDefinition
        {
            X = x,
            Y = y,
            Id = tile.Id,
            Nickname = tile.Nickname,
            Visible = tile.Visible,
            Transform = tile.Transform,
            Frame = frame,
            EnableAnimator = tile.EnableAnimator,
            AnimationKey = tile.EnableAnimator
                ? tile.TileAnimator.CurrentCycle?.CycleKey
                : null,
            StartAnimation = tile.EnableAnimator &&
                             tile.TileAnimator.IsCycling,
            EnableFog = tile.EnableFog,
            Navigation = tile.Navigation,
            AdjustCollisionAreaByFrame = tile.AdjustCollisionAreaByFrame,
            AdjustCollisionArea = tile.AdjustCollisionArea,
            CollisionType = tile.CollisionType,
            CollisionTypeByFrame = tile.CollisionTypeByFrame,
            CollisionProfileName = tile.CollisionProfileName
        };
    }

    private static void MaterializeLayer(
        Scene scene,
        SceneLayerDefinition definition)
    {
        var layer = new SceneLayer(
            definition.Columns,
            definition.Rows,
            definition.TileWidth,
            definition.TileHeight,
            definition.Parallax,
            definition.CoordinateSystemType,
            definition.TileIdSeed)
        {
            ZOrder = definition.ZOrder
        };
        scene.AddLayer(layer);

        if (!string.IsNullOrWhiteSpace(definition.ID))
            layer.ID = definition.ID;

        layer.Visible = definition.Visible;
        layer.WrapHorizontally = definition.WrapHorizontally;
        layer.WrapVertically = definition.WrapVertically;
        layer.ShowGridLines = definition.ShowGridLines;
        layer.ShowCollisionBoxes = definition.ShowCollisionBoxes;
        layer.OriginPx = definition.OriginPx;
        layer.DefaultTileCollisionProfile = definition.DefaultTileCollisionProfile;

        foreach (var tileDefinition in definition.Tiles ?? [])
        {
            var tile = layer[tileDefinition.X, tileDefinition.Y]!;
            MaterializeTile(tile, tileDefinition);
        }

        foreach (var placement in definition.Sprites ?? [])
            MaterializePlacement(layer, placement);
    }

    private static void MaterializeTile(
        SceneLayerTile tile,
        SceneLayerTileDefinition definition)
    {
        tile.Id = definition.Id;

        tile.Nickname = definition.Nickname;

        if (definition.Frame is { } frame)
            tile.CurrentFrame = ResolveFrame(frame);

        tile.Visible = definition.Visible;
        tile.Transform = definition.Transform;
        tile.EnableFog = definition.EnableFog;
        tile.Navigation = definition.Navigation;

        // Apply explicit values first. Enabling a *ByFrame flag immediately
        // derives the effective value from CurrentFrame, so those flags must be last.
        tile.AdjustCollisionArea = definition.AdjustCollisionArea;
        tile.CollisionType = definition.CollisionType;

        if (!string.IsNullOrWhiteSpace(definition.CollisionProfileName))
            tile.SetCollisionProfile(definition.CollisionProfileName);

        tile.AdjustCollisionAreaByFrame = definition.AdjustCollisionAreaByFrame;
        tile.CollisionTypeByFrame = definition.CollisionTypeByFrame;

        var animationKey = string.IsNullOrWhiteSpace(definition.AnimationKey)
            ? null
            : definition.AnimationKey.Trim();

        tile.EnableAnimator =
            definition.EnableAnimator ||
            animationKey is not null;

        if (animationKey is not null)
        {
            var cycle = AnimationManager.Instance.GetCycle(animationKey)
                        ?? throw new InvalidDataException(
                            $"GSCN references animation '{animationKey}', but no matching GANI/cycle is registered.");

            tile.TileAnimator.CurrentCycle = cycle;

            if (definition.StartAnimation)
                tile.TileAnimator.StartAnimation();
        }
    }

    private static Frame ResolveFrame(SceneFrameDefinition definition)
    {
        var tilesheet = TilesheetRegistry.Instance.GetOrNull(definition.Tilesheet)
                        ?? throw new InvalidDataException(
                            $"GSCN references tilesheet '{definition.Tilesheet}', but it is not registered.");

        var region = tilesheet.GetRegion(definition.RegionName)
                     ?? throw new InvalidDataException(
                         $"GSCN references region '{definition.RegionName}' on tilesheet '{definition.Tilesheet}', but it does not exist.");

        if (definition.XTile < 0 ||
            definition.YTile < 0 ||
            definition.XTile >= region.Columns ||
            definition.YTile >= region.Rows)
        {
            throw new InvalidDataException(
                $"GSCN frame ({definition.XTile}, {definition.YTile}) is outside region '{definition.RegionName}' on tilesheet '{definition.Tilesheet}'.");
        }

        return tilesheet.GetFrame(
            definition.RegionName,
            definition.XTile,
            definition.YTile);
    }
}
