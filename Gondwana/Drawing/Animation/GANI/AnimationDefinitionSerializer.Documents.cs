using Gondwana.Assets;
using Gondwana.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Gondwana.Drawing.Animation.GANI;

public sealed partial class AnimationDefinitionSerializer
{
    // Keep provenance on the collection as well as its members: a machine-only GANI has no cycles to stamp.
    private sealed class MachineDocumentCycles(IEnumerable<AnimationDefinition> members) : List<AnimationDefinition>(members)
    {
    }

    /// <summary>Reads a complete document, accepting historical singleton JSON.</summary>
    /// <param name="json">The JSON text.</param>
    /// <param name="sourceIdentity">Optional physical filename or entry name for legacy identity inference.</param>
    /// <returns>The complete definition document.</returns>
    public AnimationDefinitionDocument FromDocumentJson(string json, string? sourceIdentity = null) =>
        ParseDocument(json, sourceIdentity, runtimeOnly: false);

    private static AnimationDefinitionDocument ParseDocument(string json, string? sourceIdentity, bool runtimeOnly)
    {
        // GANI is the only native definition format with shared authoring sources.
        // Interpret them at the envelope level; retain the historical singleton shape for standalone cycles.
        JObject root;

        try
        {
            root = JToken.Parse(json, new JsonLoadSettings
            {
                DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
            }) as JObject ?? throw new InvalidDataException("GANI document must be a JSON object.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Failed to deserialize GANI document.", ex);
        }

        var definitions = root.Properties()
            .Where(property => string.Equals(property.Name, "Definitions", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (definitions.Length == 0)
        {
            if (root.GetValue("StateMachines", StringComparison.OrdinalIgnoreCase) is not null)
                throw new InvalidDataException("GANI StateMachines must be declared alongside a Definitions array.");

            CheckRetiredCycleLink(root);
            return new()
            {
                Definitions = DefinitionDocumentJson.Read<AnimationDefinition>(
                    json, member => ParseDefinition(member, null, runtimeOnly),
                    definition => definition.Key, identityComparer: StringComparer.OrdinalIgnoreCase)
            };
        }

        var sources = root.Properties()
            .Where(property => string.Equals(property.Name, "AnimationSources", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        var machines = root.Properties()
            .Where(property => string.Equals(property.Name, "StateMachines", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (definitions.Length != 1 || sources.Length > 1 || machines.Length > 1 ||
            root.Properties().Count() != 1 + sources.Length + machines.Length)
            throw new InvalidDataException("GANI document may only contain Definitions, AnimationSources and StateMachines.");

        List<AnimationStateMachineDefinition> stateMachines = [];

        if (machines.Length != 0)
        {
            if (machines[0].Value is not JArray array)
                throw new InvalidDataException("GANI StateMachines must be an array.");

            try
            {
                stateMachines = array.ToObject<List<AnimationStateMachineDefinition>>(JsonSerializer.Create(Settings))!;
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("Failed to deserialize GANI StateMachines.", ex);
            }

            DefinitionDocumentJson.Check(stateMachines, machine => machine.Key, identityComparer: StringComparer.OrdinalIgnoreCase);
        }

        if (definitions[0].Value is JArray cycles)
        {
            foreach (var cycle in cycles.OfType<JObject>())
                CheckRetiredCycleLink(cycle);
        }

        var membersOnly = new JObject(new JProperty("Definitions", definitions[0].Value.DeepClone()));
        var members = DefinitionDocumentJson.Read<AnimationDefinition>(
            membersOnly.ToString(), member => ParseDefinition(member, null, runtimeOnly),
            definition => definition.Key, identityComparer: StringComparer.OrdinalIgnoreCase);

        if (stateMachines.Count != 0)
        {
            members = new MachineDocumentCycles(members);

            foreach (var member in members)
                member.FromDocumentWithStateMachines = true;
        }

        List<AnimationCycleSourceDefinition> shared = [];

        if (sources.Length == 1)
        {
            try
            {
                if (sources[0].Value is not JArray array)
                    throw new InvalidDataException("GANI AnimationSources must be an array.");

                shared = array.ToObject<List<AnimationCycleSourceDefinition>>(JsonSerializer.Create(Settings))
                    ?? throw new InvalidDataException("GANI AnimationSources must not be null.");

                if (shared.Any(source => source is null))
                    throw new InvalidDataException("GANI AnimationSources cannot contain null entries.");
            }
            catch (Exception ex) when (runtimeOnly && ex is JsonException or InvalidDataException)
            {
                // Optional authoring references are not needed for runtime materialization.
                shared = [];
            }
        }

        return new() { Definitions = members, AnimationSources = shared, StateMachines = stateMachines };
    }

    private static void CheckRetiredCycleLink(JObject cycle)
    {
        var next = cycle.GetValue("NextCycleKey", StringComparison.OrdinalIgnoreCase);
        if (next is null || next.Type == JTokenType.Null)
            return;

        var key = (string?)cycle.GetValue("Key", StringComparison.OrdinalIgnoreCase);
        if (next.Type == JTokenType.String && (string.IsNullOrWhiteSpace((string?)next) ||
            string.Equals((string?)next, key, StringComparison.OrdinalIgnoreCase)))
            return;

        throw new InvalidDataException(
            $"GANI cycle '{key}' uses the retired NextCycleKey '{next}'. " +
            "Remove the link and use an OnCycleEnd sprite state transition or handle Animator.Stopped in code.");
    }

    /// <summary>Serializes a complete document, omitting redundant physical self-origin paths.</summary>
    /// <param name="document">The complete document.</param>
    /// <returns>Canonical document JSON.</returns>
    public string ToDocumentJson(AnimationDefinitionDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        DefinitionDocumentJson.Check(
            document.Definitions,
            definition => definition.Key,
            identityComparer: StringComparer.OrdinalIgnoreCase);

        DefinitionDocumentJson.Check(document.StateMachines, machine => machine.Key, identityComparer: StringComparer.OrdinalIgnoreCase);
        return DefinitionDocumentPersistence.Serialize(document, Settings);
    }

    /// <summary>Loads every logical definition from a physical file.</summary>
    /// <param name="filePath">The physical document path.</param>
    /// <returns>The complete document with member-specific load stamps.</returns>
    public AnimationDefinitionDocument LoadDocument(string filePath) =>
        LoadDocumentCore(filePath, runtimeOnly: false);

    private static AnimationDefinitionDocument LoadDocumentCore(string filePath, bool runtimeOnly, bool trackProvenance = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        var path = Path.GetFullPath(filePath);
        var document = ParseDocument(File.ReadAllText(path), path, runtimeOnly);
        document.ReferenceBaseDirectory = Path.GetDirectoryName(path);

        foreach (var machine in document.StateMachines)
            machine.LoadStamp = new(machine, filePath: path, definitionIdentity: machine.Key, captureBaseline: trackProvenance);

        foreach (var definition in document.Definitions)
        {
            definition.Source = AnimationDefinitionSource.LooseDefinitionFile(path);
            definition.LoadStamp = new(
                definition,
                filePath: path,
                definitionIdentity: definition.Key,
                captureBaseline: trackProvenance);
        }

        return document;
    }

    /// <summary>Loads a complete document from a stream without claiming physical provenance.</summary>
    /// <param name="stream">A readable stream, left open.</param>
    /// <returns>The complete document.</returns>
    public AnimationDefinitionDocument LoadDocument(Stream stream) =>
        LoadDocumentCore(stream, runtimeOnly: false);

    private static AnimationDefinitionDocument LoadDocumentCore(Stream stream, bool runtimeOnly)
    {
        ArgumentNullException.ThrowIfNull(stream);

        if (!stream.CanRead)
            throw new ArgumentException("Stream must be readable.", nameof(stream));

        using var reader = new StreamReader(stream, leaveOpen: true);
        return ParseDocument(reader.ReadToEnd(), null, runtimeOnly);
    }

    /// <summary>Loads a complete document from a typed GAF entry.</summary>
    /// <param name="assetsFile">The containing archive.</param>
    /// <param name="entryName">The physical document entry name.</param>
    /// <returns>The complete document with shared physical and distinct logical provenance.</returns>
    public AnimationDefinitionDocument LoadDocument(AssetsFile assetsFile, string entryName) =>
        LoadDocumentCore(assetsFile, entryName, runtimeOnly: false);

    private static AnimationDefinitionDocument LoadDocumentCore(
        AssetsFile assetsFile,
        string entryName,
        bool runtimeOnly,
        bool trackProvenance = true)
    {
        ArgumentNullException.ThrowIfNull(assetsFile);
        ArgumentException.ThrowIfNullOrWhiteSpace(entryName);

        using var stream = assetsFile.Get(AssetTypes.AnimationDefinition, entryName)
                           ?? throw new FileNotFoundException($"GANI asset entry not found: {entryName}", entryName);

        using var reader = new StreamReader(stream);
        var document = ParseDocument(reader.ReadToEnd(), entryName, runtimeOnly);
        if (!string.IsNullOrWhiteSpace(assetsFile.SourcePath))
            document.ReferenceBaseDirectory = Path.GetDirectoryName(Path.GetFullPath(assetsFile.SourcePath));

        foreach (var machine in document.StateMachines)
            machine.LoadStamp = new(machine, assetsFilePath: assetsFile.SourcePath, entryName: entryName,
                definitionIdentity: machine.Key, captureBaseline: trackProvenance);

        foreach (var definition in document.Definitions)
        {
            definition.Source = string.IsNullOrWhiteSpace(assetsFile.SourcePath)
                ? AnimationDefinitionSource.None()
                : AnimationDefinitionSource.PackedDefinitionFile(assetsFile.SourcePath, entryName);

            definition.LoadStamp = new(
                definition,
                assetsFilePath: assetsFile.SourcePath,
                entryName: entryName,
                definitionIdentity: definition.Key,
                captureBaseline: trackProvenance);
        }

        return document;
    }

    /// <summary>Validates the document identities and every member's format-specific data.</summary>
    /// <param name="document">The document to inspect.</param>
    /// <returns>Member-qualified diagnostics.</returns>
    public IReadOnlyList<string> ValidateDocument(AnimationDefinitionDocument document) =>
        ValidateDocument(document, runtimeOnly: false);

    private static IReadOnlyList<string> ValidateDocument(AnimationDefinitionDocument document, bool runtimeOnly)
    {
        ArgumentNullException.ThrowIfNull(document);
        var errors = DefinitionDocumentJson.Validate(
            document.Definitions,
            definition => definition.Key,
            definition => runtimeOnly
                ? AnimationDefinitionValidator.ValidateRuntime(definition)
                : AnimationDefinitionValidator.Validate(definition),
            "Animation",
            StringComparer.OrdinalIgnoreCase).ToList();

        if (document.StateMachines is not { Count: 0 })
        {
            var localCycles = new Dictionary<string, CycleType>(StringComparer.OrdinalIgnoreCase);

            foreach (var definition in document.Definitions ?? [])
            {
                if (!string.IsNullOrWhiteSpace(definition?.Key))
                    localCycles.TryAdd(definition.Key, definition.CycleType);
            }

            errors.AddRange(DefinitionDocumentJson.Validate(document.StateMachines, machine => machine.Key,
                machine => AnimationStateMachineValidator.Validate(machine, localCycles).ToList(),
                "State machine", StringComparer.OrdinalIgnoreCase));
        }

        if (!runtimeOnly)
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var source in document.AnimationSources ?? [])
            {
                if (source is null)
                {
                    errors.Add("GANI AnimationSources contains a null entry.");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(source.AnimationKey) || !keys.Add(source.AnimationKey))
                    errors.Add($"GANI document: invalid or duplicate AnimationSources key '{source.AnimationKey}'.");

                errors.AddRange(AuthoringSourceValidation.LocationErrors(
                    (int)source.Kind, source.GaniPath, source.AssetsFilePath, source.AssetEntryName,
                    $"GANI document animation source '{source.AnimationKey}'", "GANI"));
            }
        }

        return errors;
    }

    /// <summary>Saves all definitions, rebasing each member without changing the input objects.</summary>
    /// <param name="filePath">The destination physical path.</param>
    /// <param name="document">The entire document to save.</param>
    public void SaveDocument(string filePath, AnimationDefinitionDocument document) =>
        SaveDocument(filePath, document, beforeInstall: null);

    /// <summary>Saves the complete document with shared authoring references and atomic pre-install validation.</summary>
    public void SaveDocument(string filePath, AnimationDefinitionDocument document, Action<string>? beforeInstall)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        var path = Path.GetFullPath(filePath);
        DefinitionDocumentJson.Check(
            document.Definitions, definition => definition.Key,
            allowUnnamedSingleton: true, identityComparer: StringComparer.OrdinalIgnoreCase);

        var definitions = document.Definitions.Select(definition => PrepareDocumentMember(definition, path)).ToList();
        var origin = document.Definitions.FirstOrDefault();
        var sourceFile = origin?.Source.GaniFilePath ?? origin?.Source.AssetsFilePath;
        var oldDirectory = document.ReferenceBaseDirectory ?? origin?.LoadStamp?.ReferenceBaseDirectory ??
                           (string.IsNullOrWhiteSpace(sourceFile) || !Path.IsPathFullyQualified(sourceFile)
                               ? null : Path.GetDirectoryName(sourceFile));
        var destinationDirectory = Path.GetDirectoryName(path)!;

        string? Rebase(string? value) =>
            string.IsNullOrWhiteSpace(value) || (oldDirectory is null && !Path.IsPathRooted(value))
                ? value
                : Path.GetRelativePath(destinationDirectory,
                    oldDirectory is null ? Path.GetFullPath(value) : Path.GetFullPath(value, oldDirectory));

        var shared = (document.AnimationSources ?? []).Select(source => new AnimationCycleSourceDefinition
        {
            AnimationKey = source.AnimationKey,
            Kind = source.Kind,
            GaniPath = Rebase(source.GaniPath),
            AssetsFilePath = Rebase(source.AssetsFilePath),
            AssetEntryName = source.AssetEntryName
        }).ToList();

        DefinitionDocumentPersistence.WriteAtomic(path,
            ToDocumentJson(new() { Definitions = definitions, AnimationSources = shared, StateMachines = document.StateMachines }), beforeInstall);
    }

    /// <summary>Atomically saves all definitions, using the final destination for portable dependency paths.</summary>
    /// <param name="filePath">The destination physical path.</param>
    /// <param name="definitions">All logical definitions to persist.</param>
    /// <remarks>Cycle-only saves reject machine documents. Use LoadDocument and SaveDocument to retain their mappings.</remarks>
    public void SaveAll(string filePath, IEnumerable<AnimationDefinition> definitions) =>
        SaveAll(filePath, definitions, null);

    /// <summary>Saves with a pre-install check after preparation and staging. Throw to abort; the callback must not alter the staging file.</summary>
    /// <param name="filePath">Final destination used for reference rebasing.</param>
    /// <param name="definitions">All members to persist.</param>
    /// <param name="beforeInstall">Receives the sibling staging path immediately before atomic installation.</param>
    public void SaveAll(
        string filePath,
        IEnumerable<AnimationDefinition> definitions,
        Action<string>? beforeInstall)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(definitions);
        var path = Path.GetFullPath(filePath);
        var members = definitions.ToList();

        DefinitionDocumentJson.Check(
            members,
            definition => definition.Key,
            allowUnnamedSingleton: true,
            identityComparer: StringComparer.OrdinalIgnoreCase);

        // A list of cycles cannot represent a machine document, even when saving under a new name.
        if (definitions is MachineDocumentCycles || members.Any(member => member.FromDocumentWithStateMachines) ||
            ContainsStateMachines(path))
            throw new InvalidOperationException("Use LoadDocument and SaveDocument to save a GANI containing state machines.");

        SaveDocument(path, new() { Definitions = members }, beforeInstall);
    }

    private static bool ContainsStateMachines(string path)
    {
        if (!File.Exists(path))
            return false;

        using var stream = File.OpenText(path);
        using var reader = new JsonTextReader(stream);

        try
        {
            while (reader.Read())
            {
                if (reader.TokenType != JsonToken.PropertyName || reader.Depth != 1)
                    continue;

                if (string.Equals((string?)reader.Value, "StateMachines", StringComparison.OrdinalIgnoreCase))
                    return true;

                reader.Skip();
            }
        }
        catch (JsonReaderException)
        {
            // A cycle-only save can still replace a malformed destination, as before.
        }

        return false;
    }

    private AnimationDefinition PrepareDocumentMember(AnimationDefinition definition, string path)
    {
        var clone = ParseDefinition(ToJson(definition), null);
        var origin = definition.Source.GaniFilePath ?? definition.Source.AssetsFilePath;

        var oldDirectory = definition.LoadStamp?.ReferenceBaseDirectory ??
                           (string.IsNullOrWhiteSpace(origin) || !Path.IsPathFullyQualified(origin)
                               ? null
                               : Path.GetDirectoryName(origin));

        var newDirectory = Path.GetDirectoryName(path)!;

        string? RebasePath(string? value) =>
            string.IsNullOrWhiteSpace(value) || (oldDirectory is null && !Path.IsPathRooted(value))
                ? value
                : Path.GetRelativePath(
                    newDirectory,
                    oldDirectory is null ? Path.GetFullPath(value) : Path.GetFullPath(value, oldDirectory));

        foreach (var source in clone.TilesheetSources)
        {
            source.GtsPath = RebasePath(source.GtsPath);
            source.AssetsFilePath = RebasePath(source.AssetsFilePath);
        }

        clone.Source = AnimationDefinitionSource.LooseDefinitionFile(path);
        return clone;
    }

    /// <summary>Loads all logical definitions in document order.</summary>
    /// <param name="filePath">The document path.</param>
    /// <returns>All definitions.</returns>
    public IReadOnlyList<AnimationDefinition> LoadAll(string filePath) => LoadDocument(filePath).Definitions;

    /// <summary>Loads a logical member by its case-insensitive Key.</summary>
    /// <param name="filePath">The document path.</param>
    /// <param name="key">The logical member identity; null requires a singleton.</param>
    /// <returns>The selected definition.</returns>
    public AnimationDefinition Load(string filePath, string? key) =>
        DefinitionDocumentJson.Select(
            LoadAll(filePath),
            definition => definition.Key,
            key,
            StringComparer.OrdinalIgnoreCase);

    /// <summary>Loads all logical definitions in document order.</summary>
    /// <param name="stream">The readable stream, left open.</param>
    /// <returns>All definitions.</returns>
    public IReadOnlyList<AnimationDefinition> LoadAll(Stream stream) => LoadDocument(stream).Definitions;

    /// <summary>Loads a logical member by its case-insensitive Key.</summary>
    /// <param name="stream">The readable stream, left open.</param>
    /// <param name="key">The logical member identity; null requires a singleton.</param>
    /// <returns>The selected definition.</returns>
    public AnimationDefinition Load(Stream stream, string? key) =>
        DefinitionDocumentJson.Select(
            LoadAll(stream),
            definition => definition.Key,
            key,
            StringComparer.OrdinalIgnoreCase);

    /// <summary>Loads all logical definitions in document order.</summary>
    /// <param name="assetsFile">The archive.</param>
    /// <param name="entryName">The document entry name.</param>
    /// <returns>All definitions.</returns>
    public IReadOnlyList<AnimationDefinition> LoadAll(AssetsFile assetsFile, string entryName) =>
        LoadDocument(assetsFile, entryName).Definitions;

    /// <summary>Loads a logical member by its case-insensitive Key.</summary>
    /// <param name="assetsFile">The archive.</param>
    /// <param name="entryName">The document entry name.</param>
    /// <param name="key">The logical member identity; null requires a singleton.</param>
    /// <returns>The selected definition.</returns>
    public AnimationDefinition Load(AssetsFile assetsFile, string entryName, string? key) =>
        DefinitionDocumentJson.Select(
            LoadAll(assetsFile, entryName),
            definition => definition.Key,
            key,
            StringComparer.OrdinalIgnoreCase);

    /// <summary>Materializes the selected logical definition using registered dependencies.</summary>
    /// <param name="filePath">The document path.</param>
    /// <param name="identity">The logical identity; null requires a singleton.</param>
    /// <returns>The materialized runtime content.</returns>
    public Cycle LoadCycle(string filePath, string? identity) =>
        LoadCycle(filePath, identity, trackProvenance: true);

    /// <summary>Materializes runtime content with optional source-fidelity tracking. Required dependencies are always resolved.</summary>
    /// <param name="filePath">The physical definition document path.</param>
    /// <param name="identity">The logical member identity; null requires a singleton document.</param>
    /// <param name="trackProvenance">Whether to retain optional source-fidelity baselines. Required media resolution is unaffected.</param>
    /// <returns>The materialized runtime content.</returns>
    public Cycle LoadCycle(string filePath, string? identity, bool trackProvenance) =>
        ToCycle(
            LoadRuntimeDefinition(filePath, identity, trackProvenance: trackProvenance),
            trackProvenance: trackProvenance);

    /// <summary>Materializes all document members, rolling back newly created content on failure.</summary>
    /// <param name="filePath">The document path.</param>
    /// <returns>The materialized members in document order.</returns>
    public IReadOnlyList<Cycle> LoadAllCycles(string filePath) =>
        LoadAllCycles(filePath, trackProvenance: true);

    /// <summary>Materializes runtime content with optional source-fidelity tracking. Required dependencies are always resolved.</summary>
    /// <param name="filePath">The physical definition document path.</param>
    /// <param name="trackProvenance">Whether to retain optional source-fidelity baselines. Required media resolution is unaffected.</param>
    /// <returns>The materialized runtime content.</returns>
    public IReadOnlyList<Cycle> LoadAllCycles(string filePath, bool trackProvenance) =>
        ToAllCycles(
            LoadDocumentCore(filePath, runtimeOnly: true, trackProvenance: trackProvenance),
            trackProvenance: trackProvenance);

    /// <summary>Materializes the selected logical definition using registered dependencies.</summary>
    /// <param name="assetsFile">The archive.</param>
    /// <param name="entryName">The document entry.</param>
    /// <param name="identity">The logical identity; null requires a singleton.</param>
    /// <returns>The materialized runtime content.</returns>
    public Cycle LoadCycle(AssetsFile assetsFile, string entryName, string? identity) =>
        LoadCycle(assetsFile, entryName, identity, trackProvenance: true);

    /// <summary>Materializes runtime content with optional source-fidelity tracking. Required dependencies are always resolved.</summary>
    /// <param name="assetsFile">The containing asset archive.</param>
    /// <param name="entryName">The typed definition document entry name.</param>
    /// <param name="identity">The logical member identity; null requires a singleton document.</param>
    /// <param name="trackProvenance">Whether to retain optional source-fidelity baselines. Required media resolution is unaffected.</param>
    /// <returns>The materialized runtime content.</returns>
    public Cycle LoadCycle(
        AssetsFile assetsFile,
        string entryName,
        string? identity,
        bool trackProvenance) =>
        ToCycle(
            LoadRuntimeDefinition(assetsFile, entryName, identity, trackProvenance: trackProvenance),
            trackProvenance: trackProvenance);

    /// <summary>Materializes all document members, rolling back newly created content on failure.</summary>
    /// <param name="assetsFile">The archive.</param>
    /// <param name="entryName">The document entry.</param>
    /// <returns>The materialized members in document order.</returns>
    public IReadOnlyList<Cycle> LoadAllCycles(AssetsFile assetsFile, string entryName) =>
        LoadAllCycles(assetsFile, entryName, trackProvenance: true);

    /// <summary>Materializes runtime content with optional source-fidelity tracking. Required dependencies are always resolved.</summary>
    /// <param name="assetsFile">The containing asset archive.</param>
    /// <param name="entryName">The typed definition document entry name.</param>
    /// <param name="trackProvenance">Whether to retain optional source-fidelity baselines. Required media resolution is unaffected.</param>
    /// <returns>The materialized runtime content.</returns>
    public IReadOnlyList<Cycle> LoadAllCycles(AssetsFile assetsFile, string entryName, bool trackProvenance) =>
        ToAllCycles(
            LoadDocumentCore(assetsFile, entryName, runtimeOnly: true, trackProvenance: trackProvenance),
            trackProvenance: trackProvenance);

    /// <summary>Materializes all members and rolls back new runtime content on failure.</summary>
    /// <param name="document">The document to materialize.</param>
    /// <returns>Runtime content in member order.</returns>
    public IReadOnlyList<Cycle> ToAllCycles(AnimationDefinitionDocument document) =>
        ToAllCycles(document, trackProvenance: true);

    /// <summary>Materializes runtime content with optional source-fidelity tracking. Required dependencies are always resolved.</summary>
    /// <param name="document">The complete definition document to materialize.</param>
    /// <param name="trackProvenance">Whether to retain optional source-fidelity baselines. Required media resolution is unaffected.</param>
    /// <returns>The materialized runtime content.</returns>
    public IReadOnlyList<Cycle> ToAllCycles(AnimationDefinitionDocument document, bool trackProvenance)
    {
        var errors = ValidateDocument(document, runtimeOnly: true);

        if (errors.Count != 0)
            throw new InvalidDataException(string.Join(Environment.NewLine, errors));

        var created = new List<Cycle>();
        var previous = AnimationManager.Instance.GetRegisteredCyclesSnapshot();

        try
        {
            foreach (var definition in document.Definitions)
            {
                var cycle = MaterializeCycle(definition);
                created.Add(cycle);

                if (trackProvenance)
                    CaptureProvenance(cycle, definition);
            }

            // Resolve all local and previously registered external cycles before publishing any machine.
            var machines = document.StateMachines.Select(definition => new AnimationStateMachine(definition)
            {
                DefinitionProvenance = trackProvenance ? definition.LoadStamp?.Materialized(definition, () => definition) : null
            }).ToArray();

            foreach (var machine in machines)
                AnimationManager.Instance.RegisterStateMachine(machine);

            return created;
        }
        catch
        {
            AnimationManager.Instance.RollbackRegistrations(created, previous);
            throw;
        }
    }

    private static AnimationDefinition LoadRuntimeDefinition(
        string filePath,
        string? identity = null,
        bool trackProvenance = true) =>
        DefinitionDocumentJson.Select(
            LoadDocumentCore(filePath, runtimeOnly: true, trackProvenance: trackProvenance).Definitions,
            definition => definition.Key,
            identity, StringComparer.OrdinalIgnoreCase);

    private static AnimationDefinition LoadRuntimeDefinition(Stream stream, string? identity = null) =>
        DefinitionDocumentJson.Select(
            LoadDocumentCore(stream, runtimeOnly: true).Definitions,
            definition => definition.Key,
            identity, StringComparer.OrdinalIgnoreCase);

    private static AnimationDefinition LoadRuntimeDefinition(
        AssetsFile assetsFile,
        string entryName,
        string? identity = null,
        bool trackProvenance = true) =>
        DefinitionDocumentJson.Select(
            LoadDocumentCore(assetsFile, entryName, runtimeOnly: true, trackProvenance: trackProvenance).Definitions,
            definition => definition.Key,
            identity, StringComparer.OrdinalIgnoreCase);

    /// <summary>Loads a runtime member from a stream, ignoring optional authoring semantics. The stream remains open.</summary>
    /// <param name="stream">The definition document stream.</param>
    /// <param name="identity">The logical member identity; null requires a singleton.</param>
    /// <returns>The materialized runtime content, using already registered dependencies.</returns>
    public Cycle LoadCycle(Stream stream, string? identity = null) =>
        LoadCycle(stream, identity, trackProvenance: true);

    /// <summary>Materializes runtime content with optional source-fidelity tracking. Required dependencies are always resolved.</summary>
    /// <param name="stream">A readable stream, left open after loading.</param>
    /// <param name="identity">The logical member identity; null requires a singleton document.</param>
    /// <param name="trackProvenance">Whether to retain optional source-fidelity baselines. Required media resolution is unaffected.</param>
    /// <returns>The materialized runtime content.</returns>
    public Cycle LoadCycle(Stream stream, string? identity, bool trackProvenance) =>
        ToCycle(
            LoadRuntimeDefinition(stream, identity),
            trackProvenance: trackProvenance);

    /// <summary>Materializes all stream members using runtime validation and the existing rollback policy.</summary>
    /// <param name="stream">The definition document stream, left open.</param>
    /// <returns>The materialized members in document order.</returns>
    public IReadOnlyList<Cycle> LoadAllCycles(Stream stream) =>
        LoadAllCycles(stream, trackProvenance: true);

    /// <summary>Materializes runtime content with optional source-fidelity tracking. Required dependencies are always resolved.</summary>
    /// <param name="stream">A readable stream, left open after loading.</param>
    /// <param name="trackProvenance">Whether to retain optional source-fidelity baselines. Required media resolution is unaffected.</param>
    /// <returns>The materialized runtime content.</returns>
    public IReadOnlyList<Cycle> LoadAllCycles(Stream stream, bool trackProvenance) =>
        ToAllCycles(
            LoadDocumentCore(stream, runtimeOnly: true),
            trackProvenance: trackProvenance);
}
