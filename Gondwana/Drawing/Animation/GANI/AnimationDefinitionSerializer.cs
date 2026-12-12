using Gondwana.Assets;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Serialization;
using Newtonsoft.Json;

namespace Gondwana.Drawing.Animation.GANI;

/// <summary>
/// Provides loading, saving, conversion, and materialization helpers for Gondwana animation (.gani) files.
/// </summary>
public sealed partial class AnimationDefinitionSerializer
{
    /// <summary>Gets the stateless serializer shared by runtime and authoring workflows.</summary>
    public static AnimationDefinitionSerializer Instance { get; } = new();

    private AnimationDefinitionSerializer() { }

    private static readonly JsonSerializerSettings Settings = new()
    {
        Formatting = Formatting.Indented,
        NullValueHandling = NullValueHandling.Ignore,
        DefaultValueHandling = DefaultValueHandling.Include,
        MissingMemberHandling = MissingMemberHandling.Ignore
    };

    /// <summary>
    /// Loads an animation definition from a loose definition file.
    /// </summary>
    /// <param name="filePath">The path of the definition file.</param>
    /// <returns>The resulting animation definition.</returns>
    public AnimationDefinition Load(string filePath)
    {
        return DefinitionDocumentJson.Select(
            LoadAll(filePath),
            definition => definition.Key,
            identityComparer: StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Loads an animation definition from a readable stream.
    /// </summary>
    /// <param name="stream">The stream supplying the serialized content. The stream remains open.</param>
    /// <returns>The resulting animation definition.</returns>
    public AnimationDefinition Load(Stream stream)
    {
        return DefinitionDocumentJson.Select(
            LoadAll(stream),
            definition => definition.Key,
            identityComparer: StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Loads an animation definition from an assets-file entry.
    /// </summary>
    /// <param name="assetsFile">The assets file containing the requested entry.</param>
    /// <param name="entryName">The entry name inside the assets file.</param>
    /// <returns>The resulting animation definition.</returns>
    public AnimationDefinition Load(AssetsFile assetsFile, string entryName)
    {
        return DefinitionDocumentJson.Select(
            LoadAll(assetsFile, entryName),
            definition => definition.Key,
            identityComparer: StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Saves the supplied definition or runtime content to a definition file.
    /// </summary>
    /// <param name="filePath">The path of the definition file.</param>
    /// <param name="definition">The persisted definition to process.</param>
    public void Save(string filePath, AnimationDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        SaveAll(filePath, [definition]);
    }

    /// <summary>
    /// Saves the supplied definition or runtime content to a definition file.
    /// </summary>
    /// <param name="filePath">The path of the definition file.</param>
    /// <param name="cycle">The cycle.</param>
    public void Save(string filePath, Cycle cycle)
    {
        ArgumentNullException.ThrowIfNull(cycle);
        Save(filePath, FromCycle(cycle));
    }

    /// <summary>Saves captured runtime content, optionally reconstructing authoring references.</summary>
    /// <param name="filePath">The destination definition document.</param>
    /// <param name="cycle">The runtime content to capture.</param>
    /// <param name="includeAuthoringReferences">Whether to capture optional physical authoring dependencies.</param>
    public void Save(string filePath, Cycle cycle, bool includeAuthoringReferences) =>
        Save(filePath, FromCycle(cycle, includeAuthoringReferences));

    /// <summary>
    /// Deserializes a definition from JSON.
    /// </summary>
    /// <param name="json">The JSON text to deserialize.</param>
    /// <returns>The deserialized definition.</returns>
    public AnimationDefinition FromJson(string json) =>
        DefinitionDocumentJson.Select(
            FromDocumentJson(json).Definitions,
            definition => definition.Key,
            identityComparer: StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Serializes the supplied content as JSON.
    /// </summary>
    /// <param name="definition">The persisted definition to process.</param>
    /// <returns>The serialized JSON text.</returns>
    public string ToJson(AnimationDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return JsonConvert.SerializeObject(definition, Settings);
    }

    /// <summary>
    /// Captures an animation cycle as a persistable definition.
    /// </summary>
    /// <param name="cycle">The cycle.</param>
    /// <returns>The resulting animation definition.</returns>
    public AnimationDefinition FromCycle(Cycle cycle) =>
        FromCycle(cycle, includeAuthoringReferences: true);

    /// <summary>Captures runtime state, optionally reconstructing physical authoring references from source fidelity.</summary>
    /// <param name="cycle">The runtime content to capture, without modification.</param>
    /// <param name="includeAuthoringReferences">Whether to traverse dependency provenance for optional authoring sources.</param>
    /// <returns>A definition retaining all logical runtime dependencies.</returns>
    public AnimationDefinition FromCycle(Cycle cycle, bool includeAuthoringReferences)
    {
        ArgumentNullException.ThrowIfNull(cycle);

        var definition = new AnimationDefinition
        {
            Key = cycle.CycleKey,
            ThrottleTime = cycle.ThrottleTime,
            CycleType = cycle.Sequence.SequenceCycleType,
            HideTileOnCycleEnd = cycle.HideTileOnCycleEnd,
            NextCycleKey = cycle.NextCycle?.CycleKey,
            Frames = cycle.Sequence.FrameList
                .Select((frame, index) =>
                {
                    var definition = CreateFrameDefinition(frame);
                    definition.DurationSeconds = cycle.Sequence.GetDurationSeconds(index);
                    return definition;
                })
                .ToList(),
            Source = AnimationDefinitionSource.Generated()
        };

        if (!includeAuthoringReferences)
            return definition;

        foreach (var name in definition.Frames.Select(frame => frame.Tilesheet)
                     .Where(name => !string.IsNullOrWhiteSpace(name))
                     .Distinct(StringComparer.Ordinal))
        {
            var source = DefinitionDependencyProvenance.ForTilesheet(
                TilesheetRegistry.Instance.GetOrNull(name));

            if (source?.FilePath is { } loose)
                definition.TilesheetSources.Add(AnimationTilesheetSourceDefinition.Loose(name, loose));
            else if (source?.AssetsFilePath is { } archive && source.AssetEntryName is { } entry)
                definition.TilesheetSources.Add(AnimationTilesheetSourceDefinition.Packed(name, archive, entry));
        }

        return definition;
    }

    /// <summary>
    /// Serializes the supplied content as JSON.
    /// </summary>
    /// <param name="cycle">The cycle.</param>
    /// <returns>The serialized JSON text.</returns>
    public string ToJson(Cycle cycle) => ToJson(FromCycle(cycle));

    /// <summary>Serializes captured runtime content, optionally reconstructing authoring references.</summary>
    /// <param name="cycle">The runtime content to capture.</param>
    /// <param name="includeAuthoringReferences">Whether to capture optional physical authoring dependencies.</param>
    /// <returns>The runtime definition JSON.</returns>
    public string ToJson(Cycle cycle, bool includeAuthoringReferences) =>
        ToJson(FromCycle(cycle, includeAuthoringReferences));

    /// <summary>
    /// Materializes and registers a runtime cycle from a GANI definition.
    /// Referenced tilesheets must already be registered.
    /// Referenced next cycles must already be registered unless the definition
    /// transitions to itself.
    /// </summary>
    /// <param name="definition">The persisted definition to process.</param>
    /// <returns>The resulting cycle.</returns>
    public Cycle ToCycle(AnimationDefinition definition) =>
        ToCycle(definition, trackProvenance: true);

    /// <summary>Materializes runtime content with optional source-fidelity tracking. Required dependencies are always resolved.</summary>
    /// <param name="definition">The runtime definition to materialize.</param>
    /// <param name="trackProvenance">Whether to retain optional source-fidelity baselines. Required media resolution is unaffected.</param>
    /// <returns>The materialized runtime content.</returns>
    public Cycle ToCycle(AnimationDefinition definition, bool trackProvenance)
    {
        var previous = AnimationManager.Instance.TryGetRegisteredCycle(definition.Key, out var existing)
            ? existing
            : null;

        var cycle = MaterializeCycle(definition);

        try
        {
            ApplyNextCycle(cycle, definition, trackProvenance: trackProvenance);
            return cycle;
        }
        catch
        {
            AnimationManager.Instance.RollbackRegistration(cycle, previous);
            throw;
        }
    }

    /// <summary>
    /// Loads an animation definition and creates its runtime cycle.
    /// </summary>
    /// <param name="filePath">The path of the definition file.</param>
    /// <returns>The resulting cycle.</returns>
    public Cycle LoadCycle(string filePath) =>
        LoadCycle(filePath, trackProvenance: true);

    /// <summary>Materializes runtime content with optional source-fidelity tracking. Required dependencies are always resolved.</summary>
    /// <param name="filePath">The physical definition document path.</param>
    /// <param name="trackProvenance">Whether to retain optional source-fidelity baselines. Required media resolution is unaffected.</param>
    /// <returns>The materialized runtime content.</returns>
    public Cycle LoadCycle(string filePath, bool trackProvenance) =>
        ToCycle(
            LoadRuntimeDefinition(filePath, trackProvenance: trackProvenance),
            trackProvenance: trackProvenance);

    /// <summary>
    /// Loads an animation definition and creates its runtime cycle.
    /// </summary>
    /// <param name="assetsFile">The assets file containing the requested entry.</param>
    /// <param name="entryName">The entry name inside the assets file.</param>
    /// <returns>The resulting cycle.</returns>
    public Cycle LoadCycle(AssetsFile assetsFile, string entryName) =>
        LoadCycle(assetsFile, entryName, trackProvenance: true);

    /// <summary>Materializes runtime content with optional source-fidelity tracking. Required dependencies are always resolved.</summary>
    /// <param name="assetsFile">The containing asset archive.</param>
    /// <param name="entryName">The typed definition document entry name.</param>
    /// <param name="trackProvenance">Whether to retain optional source-fidelity baselines. Required media resolution is unaffected.</param>
    /// <returns>The materialized runtime content.</returns>
    public Cycle LoadCycle(AssetsFile assetsFile, string entryName, bool trackProvenance) =>
        ToCycle(
            LoadRuntimeDefinition(assetsFile, entryName, trackProvenance: trackProvenance),
            trackProvenance: trackProvenance);

    internal Cycle MaterializeCycle(AnimationDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var errors = AnimationDefinitionValidator.ValidateRuntime(definition);

        if (errors.Count != 0)
        {
            throw new InvalidDataException(
                "GANI definition is invalid:" + Environment.NewLine +
                string.Join(Environment.NewLine, errors.Select(error => "- " + error)));
        }

        var frames = definition.Frames
            .Select(ResolveFrame)
            .ToList();

        var sequence = new FrameSequence(frames)
        {
            SequenceCycleType = definition.CycleType
        };

        sequence.SetDurations(definition.Frames.Select(frame => frame.DurationSeconds));

        return new Cycle(
            sequence,
            definition.ThrottleTime,
            definition.Key,
            definition.HideTileOnCycleEnd);
    }

    internal void ApplyNextCycle(
        Cycle cycle,
        AnimationDefinition definition,
        bool trackProvenance = true)
    {
        ArgumentNullException.ThrowIfNull(cycle);
        ArgumentNullException.ThrowIfNull(definition);

        if (string.IsNullOrWhiteSpace(definition.NextCycleKey) ||
            string.Equals(
                definition.NextCycleKey,
                cycle.CycleKey,
                StringComparison.OrdinalIgnoreCase))
        {
            cycle.NextCycle = cycle;
            if (trackProvenance)
                CaptureProvenance(cycle, definition);
            return;
        }

        if (!AnimationManager.Instance.TryGetRegisteredCycle(definition.NextCycleKey, out var nextCycle))
        {
            throw new InvalidDataException(
                $"GANI animation '{definition.Key}' references next cycle '{definition.NextCycleKey}', but it is not registered.");
        }

        cycle.NextCycle = nextCycle;
        if (trackProvenance)
            CaptureProvenance(cycle, definition);
    }

    private void CaptureProvenance(Cycle cycle, AnimationDefinition definition) =>
        cycle.DefinitionProvenance = definition.LoadStamp?.Materialized(
            definition,
            () => FromCycle(cycle));

    private static AnimationDefinition ParseDefinition(
        string json,
        string? sourceDescription,
        bool runtimeOnly = false)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new ArgumentException("GANI JSON content must be a non-empty string.", nameof(json));

        try
        {
            var definition = JsonConvert.DeserializeObject<AnimationDefinition>(json, Settings);

            if (definition is null)
            {
                var source = string.IsNullOrWhiteSpace(sourceDescription)
                    ? "GANI JSON content"
                    : sourceDescription;

                throw new InvalidDataException($"Failed to deserialize {source}. Result was null.");
            }

            definition.TilesheetSources ??= [];
            definition.AnimationSources ??= [];

            if (!runtimeOnly)
            {
                if (definition.AnimationSources.Any(source => source is null))
                    throw new InvalidDataException("GANI AnimationSources cannot contain a null entry.");

                for (int i = 0; i < definition.TilesheetSources.Count; i++)
                {
                    if (definition.TilesheetSources[i] is null)
                    {
                        throw new InvalidDataException(
                            $"GANI TilesheetSources cannot contain a null entry at index {i}.");
                    }
                }
            }

            definition.Frames ??= [];

            for (int i = 0; i < definition.Frames.Count; i++)
            {
                if (definition.Frames[i] is null)
                    throw new InvalidDataException($"GANI Frames cannot contain a null entry at index {i}.");
            }

            return definition;
        }
        catch (JsonException ex)
        {
            var source = string.IsNullOrWhiteSpace(sourceDescription)
                ? "GANI JSON content"
                : sourceDescription;

            throw new InvalidDataException($"Failed to deserialize {source}.", ex);
        }
    }

    private static AnimationFrameDefinition CreateFrameDefinition(Frame frame)
    {
        if (frame.Tilesheet is null)
        {
            throw new InvalidOperationException(
                "A GANI animation frame cannot be created from an unassigned runtime Frame.");
        }

        return new AnimationFrameDefinition
        {
            Tilesheet = frame.Tilesheet.Name,
            RegionName = frame.RegionName,
            XTile = frame.XTile,
            YTile = frame.YTile
        };
    }

    private static Frame ResolveFrame(AnimationFrameDefinition definition)
    {
        var tilesheet = TilesheetRegistry.Instance.GetOrNull(definition.Tilesheet)
                        ?? throw new InvalidDataException(
                            $"GANI references tilesheet '{definition.Tilesheet}', but it is not registered.");

        var region = tilesheet.GetRegion(definition.RegionName)
                     ?? throw new InvalidDataException(
                         $"GANI references region '{definition.RegionName}' on tilesheet '{definition.Tilesheet}', but it does not exist.");

        if (definition.XTile < 0 ||
            definition.YTile < 0 ||
            definition.XTile >= region.Columns ||
            definition.YTile >= region.Rows)
        {
            throw new InvalidDataException(
                $"GANI frame ({definition.XTile}, {definition.YTile}) is outside region '{definition.RegionName}' on tilesheet '{definition.Tilesheet}'.");
        }

        return tilesheet.GetFrame(
            definition.RegionName,
            definition.XTile,
            definition.YTile);
    }
}
