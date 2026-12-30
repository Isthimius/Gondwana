using Gondwana.Assets;
using Gondwana.Drawing.Animation;
using Gondwana.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Gondwana.Drawing.Sprites.GSPR;

/// <summary>Clean GSPR persistence and explicit runtime materialization.</summary>
public sealed partial class SpriteDefinitionSerializer
{
    /// <summary>Gets the stateless serializer shared by runtime and authoring workflows.</summary>
    public static SpriteDefinitionSerializer Instance { get; } = new();

    private SpriteDefinitionSerializer() { }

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
    public SpriteDefinition Load(string filePath)
    {
        return DefinitionDocumentJson.Select(LoadAll(filePath), definition => definition.Key);
    }

    /// <summary>
    /// Loads a sprite definition from a readable stream.
    /// </summary>
    /// <param name="stream">The stream supplying the serialized content. The stream remains open.</param>
    /// <returns>The resulting sprite definition.</returns>
    public SpriteDefinition Load(Stream stream)
    {
        return DefinitionDocumentJson.Select(LoadAll(stream), definition => definition.Key);
    }

    /// <summary>
    /// Loads a sprite definition from an assets-file entry.
    /// </summary>
    /// <param name="assetsFile">The assets file containing the requested entry.</param>
    /// <param name="entryName">The entry name inside the assets file.</param>
    /// <returns>The resulting sprite definition.</returns>
    public SpriteDefinition Load(AssetsFile assetsFile, string entryName)
    {
        return DefinitionDocumentJson.Select(LoadAll(assetsFile, entryName), definition => definition.Key);
    }

    /// <summary>
    /// Serializes the supplied content as JSON.
    /// </summary>
    /// <param name="definition">The persisted definition to process.</param>
    /// <returns>The serialized JSON text.</returns>
    public string ToJson(SpriteDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return JsonConvert.SerializeObject(definition, Settings);
    }

    /// <summary>Captures and serializes a reusable template.</summary>
    public string ToJson(SpriteTemplate template, bool includeAuthoringReferences = true) =>
        ToJson(FromTemplate(template, includeAuthoringReferences));

    /// <summary>
    /// Deserializes a definition from JSON.
    /// </summary>
    /// <param name="json">The JSON text to deserialize.</param>
    /// <returns>The deserialized definition.</returns>
    public SpriteDefinition FromJson(string json) =>
        DefinitionDocumentJson.Select(FromDocumentJson(json).Definitions, definition => definition.Key);

    private static SpriteDefinition ParseDefinition(string json, bool runtimeOnly = false)
    {
        try
        {
            var member = JObject.Parse(json);

            if (member.Properties().Any(property => ObsoletePlacementFields.Contains(property.Name)))
                throw new InvalidDataException("Placed-sprite GSPR content is unsupported. Place sprites in GSCN layers.");

            var definition = DefinitionDocumentJson.DeserializeMember<SpriteDefinition>(member, Settings, runtimeOnly,
                out bool discardedSources, nameof(SpriteDefinition.TilesheetSources), nameof(SpriteDefinition.AnimationSources))
                             ?? throw new InvalidDataException("GSPR definition is null.");

            if (string.IsNullOrWhiteSpace(definition.Key))
                throw new InvalidDataException("A GSPR template requires a non-empty Key.");

            definition.DiscardedAuthoringSources = discardedSources;
            definition.TilesheetSources ??= [];
            definition.AnimationSources ??= [];

            if (!runtimeOnly &&
                (definition.TilesheetSources.Any(source => source is null) ||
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
    public void Save(string filePath, SpriteDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        SaveAll(filePath, [definition]);
    }

    /// <summary>Clones and rebases authoring locations without changing the source document.</summary>
    /// <param name="definition">The persisted definition to process.</param>
    /// <param name="directory">The directory.</param>
    /// <returns>The resulting sprite definition.</returns>
    public SpriteDefinition Rebase(SpriteDefinition definition, string directory)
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

        foreach (var source in clone.AnimationSources)
        {
            source.GaniPath = RebasePath(source.GaniPath);
            source.AssetsFilePath = RebasePath(source.AssetsFilePath);
        }

        return clone;
    }

    private static readonly HashSet<string> ObsoletePlacementFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "Sprites", "SceneSources", "SceneId", "SceneLayerId", "Id", "Nickname", "Position"
    };

    /// <summary>Saves a registered template as a native definition document.</summary>
    public void Save(string filePath, SpriteTemplate template, bool includeAuthoringReferences = true) =>
        Save(filePath, FromTemplate(template, includeAuthoringReferences));

    /// <summary>Saves one document containing all supplied templates.</summary>
    public void SaveAll(string filePath, IEnumerable<SpriteTemplate> templates, bool includeAuthoringReferences = true) =>
        SaveAll(filePath, FromTemplates(templates, includeAuthoringReferences).Definitions);

    /// <summary>Captures a document of reusable definitions in enumeration order.</summary>
    public SpriteDefinitionDocument FromTemplates(IEnumerable<SpriteTemplate> templates, bool includeAuthoringReferences = true)
    {
        ArgumentNullException.ThrowIfNull(templates);
        var definitions = templates.Select(template => FromTemplate(template, includeAuthoringReferences)).ToList();
        DefinitionDocumentJson.Check(definitions, member => member.Key, identityComparer: StringComparer.OrdinalIgnoreCase);
        return new() { Definitions = definitions };
    }

    /// <summary>Captures reusable initial values, optionally locating unchanged artwork and animations.</summary>
    public SpriteDefinition FromTemplate(SpriteTemplate template, bool includeAuthoringReferences = true)
    {
        ArgumentNullException.ThrowIfNull(template);

        var definition = new SpriteDefinition
        {
            Key = template.Key,
            Source = SpriteDefinitionSource.Generated(),
            Frame = SpriteFrameDefinition.Capture(template.Frame),
            RenderSize = template.RenderSize,
            Visible = template.Visible,
            ZOrder = template.ZOrder,
            Rotation = template.Rotation,
            HorizAlign = template.HorizAlign,
            VertAlign = template.VertAlign,
            NudgeX = template.NudgeX,
            NudgeY = template.NudgeY,
            EnableFog = template.EnableFog,
            AnimationKey = template.AnimationKey,
            AnimationStateMachineKey = template.AnimationStateMachineKey,
            ValidStates = [.. template.ValidStates ?? []],
            CurrentState = template.CurrentState,
            StartAnimation = template.StartAnimation,
            CollisionProfileName = template.CollisionProfileName,
            NavigationProfileName = template.NavigationProfileName,
            AdjustCollisionArea = template.AdjustCollisionArea,
            AdjustCollisionAreaByFrame = template.AdjustCollisionAreaByFrame,
            CollisionType = template.CollisionType,
            CollisionTypeByFrame = template.CollisionTypeByFrame,
            CollisionsEnabled = template.CollisionsEnabled
        };

        if (!includeAuthoringReferences)
            return definition;

        var sheet = template.Frame.Tilesheet;
        var source = DefinitionDependencyProvenance.ForTilesheet(sheet);

        if (source?.FilePath is { } file)
            definition.TilesheetSources.Add(SpriteTilesheetSourceDefinition.Loose(sheet!.Name, file));
        else if (source?.AssetsFilePath is { } archive && source.AssetEntryName is { } entry)
            definition.TilesheetSources.Add(SpriteTilesheetSourceDefinition.Packed(sheet!.Name, archive, entry));

        if (template.AnimationStateMachineKey is { } machineKey &&
            AnimationManager.Instance.FindStateMachine(machineKey)?.DefinitionProvenance is { } machineSource)
        {
            var reference = machineSource.FilePath is { } path
                ? SpriteAnimationSourceDefinition.Loose(machineKey, path)
                : SpriteAnimationSourceDefinition.Packed(machineKey, machineSource.AssetsFilePath!, machineSource.AssetEntryName!);
            reference.IsStateMachine = true;
            definition.AnimationSources.Add(reference);
        }

        if (template.AnimationKey is { } key && DefinitionDependencyProvenance.ForAnimation(key) is { } animation)
        {
            if (animation.FilePath is { } loose)
                definition.AnimationSources.Add(SpriteAnimationSourceDefinition.Loose(key, loose));
            else if (animation.AssetsFilePath is { } package && animation.AssetEntryName is { } member)
                definition.AnimationSources.Add(SpriteAnimationSourceDefinition.Packed(key, package, member));
        }

        return definition;
    }

    /// <summary>Registers a scene-independent template. Artwork and cycles must already be available.</summary>
    public SpriteTemplate ToTemplate(SpriteDefinition definition, bool trackProvenance = true)
    {
        var errors = SpriteDefinitionValidator.ValidateRuntime(definition);

        if (errors.Count != 0)
            throw new InvalidDataException(string.Join(Environment.NewLine, errors));

        var frame = definition.Frame?.Resolve() ?? default;

        if (definition.AnimationKey is { } key)
        {
            if (!AnimationManager.Instance.TryGetRegisteredCycle(key, out var cycle))
                throw new InvalidDataException($"GSPR template '{definition.Key}' references unregistered animation '{key}'.");

            if (definition.StartAnimation && cycle.Sequence.FrameCount == 0)
                throw new InvalidDataException($"GSPR template '{definition.Key}' cannot start empty animation '{key}'.");
        }

        SpriteManager.ResolveStateMachine(definition, $"GSPR template '{definition.Key}'");
        var manager = SpriteManager.Instance;
        var template = manager.CreateTemplate(definition.Key);

        try
        {
            template.Frame = frame;
            template.RenderSize = definition.RenderSize;
            template.Visible = definition.Visible;
            template.ZOrder = definition.ZOrder;
            template.Rotation = definition.Rotation;
            template.HorizAlign = definition.HorizAlign;
            template.VertAlign = definition.VertAlign;
            template.NudgeX = definition.NudgeX;
            template.NudgeY = definition.NudgeY;
            template.EnableFog = definition.EnableFog;
            template.AnimationKey = definition.AnimationKey;
            template.AnimationStateMachineKey = definition.AnimationStateMachineKey;
            template.ValidStates = [.. definition.ValidStates ?? []];
            template.CurrentState = definition.CurrentState;
            template.StartAnimation = definition.StartAnimation;
            template.CollisionProfileName = definition.CollisionProfileName;
            template.NavigationProfileName = definition.NavigationProfileName;
            template.AdjustCollisionArea = definition.AdjustCollisionArea;
            template.AdjustCollisionAreaByFrame = definition.AdjustCollisionAreaByFrame;
            template.CollisionType = definition.CollisionType;
            template.CollisionTypeByFrame = definition.CollisionTypeByFrame;
            template.CollisionsEnabled = definition.CollisionsEnabled;

            if (trackProvenance)
                template.DefinitionProvenance = definition.LoadStamp?.Materialized(definition, () => FromTemplate(template));

            return template;
        }
        catch
        {
            manager.RemoveTemplate(template);
            throw;
        }
    }
}
