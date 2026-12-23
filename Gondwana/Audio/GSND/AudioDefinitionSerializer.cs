using Gondwana.Assets;
using Gondwana.Serialization;
using Newtonsoft.Json;

namespace Gondwana.Audio.GSND;

/// <summary>
/// Provides loading, saving, conversion, and materialization helpers for Gondwana audio (.gsnd) files.
/// </summary>
public sealed partial class AudioDefinitionSerializer
{
    /// <summary>Gets the stateless serializer shared by runtime and authoring workflows.</summary>
    public static AudioDefinitionSerializer Instance { get; } = new();

    private AudioDefinitionSerializer() { }

    private static readonly JsonSerializerSettings Settings = new()
    {
        Formatting = Formatting.Indented,
        NullValueHandling = NullValueHandling.Ignore,
        DefaultValueHandling = DefaultValueHandling.Include,
        MissingMemberHandling = MissingMemberHandling.Ignore
    };

    /// <summary>
    /// Loads an audio definition from a loose definition file.
    /// </summary>
    /// <param name="filePath">The path of the definition file.</param>
    /// <returns>The resulting audio definition.</returns>
    public AudioDefinition Load(string filePath)
    {
        return DefinitionDocumentJson.Select(LoadAll(filePath), definition => definition.Key);
    }

    /// <summary>
    /// Loads an audio definition from a readable stream.
    /// </summary>
    /// <param name="stream">The stream supplying the serialized content. The stream remains open.</param>
    /// <returns>The resulting audio definition.</returns>
    public AudioDefinition Load(Stream stream)
    {
        return DefinitionDocumentJson.Select(LoadAll(stream), definition => definition.Key);
    }

    /// <summary>
    /// Loads an audio definition from an assets-file entry.
    /// </summary>
    /// <param name="assetsFile">The assets file containing the requested entry.</param>
    /// <param name="entryName">The entry name inside the assets file.</param>
    /// <returns>The resulting audio definition.</returns>
    public AudioDefinition Load(AssetsFile assetsFile, string entryName)
    {
        return DefinitionDocumentJson.Select(LoadAll(assetsFile, entryName), definition => definition.Key);
    }

    /// <summary>
    /// Saves the supplied definition or runtime content to a definition file.
    /// </summary>
    /// <param name="filePath">The path of the definition file.</param>
    /// <param name="definition">The persisted definition to process.</param>
    public void Save(string filePath, AudioDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        SaveAll(filePath, [definition]);
    }

    /// <summary>
    /// Saves the supplied definition or runtime content to a definition file.
    /// </summary>
    /// <param name="filePath">The path of the definition file.</param>
    /// <param name="manager">The manager.</param>
    /// <remarks>
    /// Audio from anonymous stream-backed archives is copied into a media directory beside
    /// the GSND file using new filenames that preserve existing media. The runtime resources
    /// and archive identities remain unchanged.
    /// </remarks>
    public void Save(string filePath, AudioResourceManager manager)
    {
        ArgumentNullException.ThrowIfNull(manager);
        var fullPath = Path.GetFullPath(filePath);
        var definition = FromManager(manager);
        var anonymousAudio = definition.Resources.Where(resource =>
            resource.SourceKind == AudioResourceSourceKind.PackedAsset &&
            string.IsNullOrWhiteSpace(resource.AssetsFilePath)).ToList();

        if (anonymousAudio.Count != 0)
        {
            var directory = Path.ChangeExtension(fullPath, ".audio");
            Directory.CreateDirectory(directory);

            foreach (var resource in anonymousAudio)
            {
                var runtime = manager.Get(resource.Key)
                    ?? throw new InvalidOperationException($"Audio resource '{resource.Key}' is no longer loaded.");
                var extension = Path.GetExtension(runtime.SourceExtension ?? ".wav");
                var mediaPath = Path.Combine(directory, $"{Guid.NewGuid():N}{extension}");

                using (var source = runtime.AssetIdentifier?.Data
                    ?? throw new InvalidDataException($"Packed audio data for '{resource.Key}' is unavailable."))
                using (var output = new FileStream(mediaPath, FileMode.CreateNew, FileAccess.Write))
                    source.CopyTo(output);

                resource.SourceKind = AudioResourceSourceKind.LooseFile;
                resource.FilePath = mediaPath;
                resource.AssetsFilePath = null;
                resource.AssetEntryName = null;
            }
        }

        Save(fullPath, definition);
    }

    /// <summary>
    /// Serializes the supplied content as JSON.
    /// </summary>
    /// <param name="definition">The persisted definition to process.</param>
    /// <returns>The serialized JSON text.</returns>
    public string ToJson(AudioDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return JsonConvert.SerializeObject(definition, Settings);
    }

    /// <summary>
    /// Deserializes a definition from JSON.
    /// </summary>
    /// <param name="json">The JSON text to deserialize.</param>
    /// <returns>The deserialized definition.</returns>
    public AudioDefinition FromJson(string json) =>
        DefinitionDocumentJson.Select(FromDocumentJson(json).Definitions, definition => definition.Key);

    /// <summary>
    /// Captures the registered audio resources as a persistable audio definition.
    /// </summary>
    /// <param name="manager">The manager.</param>
    /// <param name="baseDirectory">The base directory used to resolve or rebase relative paths.</param>
    /// <param name="makePathsRelative">Whether to store resource paths relative to the base directory.</param>
    /// <returns>The resulting audio definition.</returns>
    public AudioDefinition FromManager(
        AudioResourceManager manager,
        string? baseDirectory = null,
        bool makePathsRelative = false)
    {
        ArgumentNullException.ThrowIfNull(manager);

        var definition = new AudioDefinition
        {
            Resources = manager.GetAll()
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => FromResource(pair.Value))
                .ToList(),
            Source = AudioDefinitionSource.Generated()
        };

        if (makePathsRelative && !string.IsNullOrWhiteSpace(baseDirectory))
            RebaseReferences(definition, null, baseDirectory);

        return definition;
    }

    /// <summary>
    /// Captures an audio resource and its source as a persistable definition.
    /// </summary>
    /// <param name="resource">The resource.</param>
    /// <returns>The resulting audio resource definition.</returns>
    public AudioResourceDefinition FromResource(AudioResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);

        var definition = new AudioResourceDefinition
        {
            Key = resource.Key,
            Volume = resource.Volume,
            Pan = resource.Pan,
            PlaybackSpeed = resource.PlaybackSpeed,
            IsLooping = resource.IsLooping,
            SourceExtension = resource.SourceExtension
        };

        if (resource.AssetIdentifier is { } asset)
        {
            definition.SourceKind = AudioResourceSourceKind.PackedAsset;
            definition.AssetsFilePath = asset.AssetsFile.SourcePath;
            definition.AssetEntryName = asset.AssetName;
        }
        else if (!string.IsNullOrWhiteSpace(resource.SourceFilePath))
        {
            definition.SourceKind = AudioResourceSourceKind.LooseFile;
            definition.FilePath = resource.SourceFilePath;
        }
        else if (!string.IsNullOrWhiteSpace(resource.SourceUri))
        {
            definition.SourceKind = AudioResourceSourceKind.Uri;
            definition.SourceUri = resource.SourceUri;
        }
        else
        {
            throw new InvalidOperationException(
                $"AudioResource '{resource.Key}' does not have a persistable file, packed-asset, or URI source.");
        }

        return definition;
    }

    /// <summary>
    /// Loads the audio definition into the shared audio resource manager.
    /// </summary>
    /// <param name="definition">The persisted definition to process.</param>
    /// <param name="overwriteExisting">Whether to replace resources already registered under the same keys.</param>
    /// <param name="baseDirectory">An explicit dependency base, or null to use the actual load location followed by authoring source metadata.</param>
    /// <returns>The audio resources loaded or reused by the definition.</returns>
    public IReadOnlyList<AudioResource> LoadIntoManager(
        AudioDefinition definition,
        bool overwriteExisting = true,
        string? baseDirectory = null) =>
        LoadIntoManager(definition, overwriteExisting, baseDirectory, trackProvenance: true);

    /// <summary>Loads runtime content with optional source-fidelity tracking; required media resolution is unchanged.</summary>
    /// <param name="definition">The audio definition to materialize.</param>
    /// <param name="overwriteExisting">Whether to replace resources that have matching keys.</param>
    /// <param name="baseDirectory">An explicit media directory, or null to use the actual load location followed by source metadata.</param>
    /// <param name="trackProvenance">Whether to retain optional provenance baselines.</param>
    /// <returns>The loaded runtime content.</returns>
    public IReadOnlyList<AudioResource> LoadIntoManager(
        AudioDefinition definition,
        bool overwriteExisting,
        string? baseDirectory,
        bool trackProvenance)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var errors = AudioDefinitionValidator.Validate(definition);

        if (errors.Count != 0)
        {
            throw new InvalidDataException(
                "GSND definition is invalid:" + Environment.NewLine +
                string.Join(Environment.NewLine, errors.Select(error => "- " + error)));
        }

        baseDirectory ??= definition.LoadStamp?.ReferenceBaseDirectory ?? GetReferenceBaseDirectory(definition.Source);
        var manager = AudioResourceManager.Instance;
        var loaded = new List<AudioResource>();
        bool skippedExisting = false;

        foreach (var resourceDefinition in definition.Resources)
        {
            if (manager.TryGet(resourceDefinition.Key, out var existing) && existing is not null)
            {
                if (!overwriteExisting)
                {
                    skippedExisting = true;
                    ApplySettings(existing, resourceDefinition);
                    loaded.Add(existing);
                    continue;
                }

                manager.Unload(resourceDefinition.Key);
            }

            AudioResource resource = resourceDefinition.SourceKind switch
            {
                AudioResourceSourceKind.LooseFile =>
                    manager.LoadFromFile(
                        resourceDefinition.Key,
                        ResolveReferencePath(resourceDefinition.FilePath!, baseDirectory),
                        resourceDefinition.SourceExtension,
                        resourceDefinition.Volume,
                        resourceDefinition.Pan,
                        resourceDefinition.PlaybackSpeed),

                AudioResourceSourceKind.Uri =>
                    manager.LoadFromUri(
                        resourceDefinition.Key,
                        resourceDefinition.SourceUri!,
                        resourceDefinition.Volume,
                        resourceDefinition.Pan,
                        resourceDefinition.PlaybackSpeed),

                AudioResourceSourceKind.PackedAsset =>
                    LoadPackedResource(resourceDefinition, baseDirectory, manager),

                _ => throw new InvalidDataException(
                    $"Unknown GSND source kind '{resourceDefinition.SourceKind}'.")
            };

            resource.IsLooping = resourceDefinition.IsLooping;
            loaded.Add(resource);
        }

        var groupProvenance = trackProvenance && !skippedExisting
            ? definition.LoadStamp?.Materialized(definition, () => FromResources(loaded))
            : null;

        if (!skippedExisting)
            foreach (var resource in loaded)
                resource.DefinitionProvenance = groupProvenance;

        manager.DefinitionProvenance = manager.GetAll().Count == loaded.Count ? groupProvenance : null;

        return loaded;
    }

    /// <summary>
    /// Loads the audio definition into the shared audio resource manager.
    /// </summary>
    /// <param name="filePath">The path of the definition file.</param>
    /// <param name="overwriteExisting">Whether to replace resources already registered under the same keys.</param>
    /// <returns>The audio resources loaded or reused by the definition.</returns>
    public IReadOnlyList<AudioResource> LoadIntoManager(
        string filePath,
        bool overwriteExisting = true) =>
        LoadIntoManager(filePath, overwriteExisting, trackProvenance: true);

    /// <summary>Loads runtime content with optional source-fidelity tracking; required media resolution is unchanged.</summary>
    /// <param name="filePath">The physical definition document path.</param>
    /// <param name="overwriteExisting">Whether to replace resources that have matching keys.</param>
    /// <param name="trackProvenance">Whether to retain optional provenance baselines.</param>
    /// <returns>The loaded runtime content.</returns>
    public IReadOnlyList<AudioResource> LoadIntoManager(string filePath, bool overwriteExisting, bool trackProvenance) =>
        LoadIntoManager(
            LoadRuntimeDefinition(filePath, trackProvenance: trackProvenance),
            overwriteExisting,
            Path.GetDirectoryName(Path.GetFullPath(filePath)),
            trackProvenance: trackProvenance);

    private static AudioResource LoadPackedResource(
        AudioResourceDefinition definition,
        string? baseDirectory,
        AudioResourceManager manager)
    {
        var assetsPath = ResolveReferencePath(definition.AssetsFilePath!, baseDirectory);

        var assetsFile = AssetManager.Instance.GetAll().FirstOrDefault(file => !string.IsNullOrWhiteSpace(file.SourcePath) &&
                                                                          string.Equals(
                                                                              Path.GetFullPath(file.SourcePath),
                                                                              Path.GetFullPath(assetsPath),
                                                                              StringComparison.OrdinalIgnoreCase))
                         ?? throw new InvalidDataException(
                             $"GSND resource '{definition.Key}' references assets file '{assetsPath}', but it is not loaded.");

        using var stream = assetsFile.Get(AssetTypes.Audio, definition.AssetEntryName!)
                           ?? throw new InvalidDataException(
                               $"GSND resource '{definition.Key}' references missing audio entry '{definition.AssetEntryName}' in '{assetsPath}'.");

        var extension = !string.IsNullOrWhiteSpace(definition.SourceExtension)
            ? definition.SourceExtension!
            : Path.GetExtension(definition.AssetEntryName!);

        var resource = manager.LoadFromStream(
            definition.Key,
            stream,
            extension,
            definition.Volume,
            definition.Pan,
            definition.PlaybackSpeed);

        resource.SetAssetIdentifier(
            new AssetsFileIdentifier(
                assetsFile,
                AssetTypes.Audio,
                definition.AssetEntryName!));

        return resource;
    }

    private static void ApplySettings(
        AudioResource resource,
        AudioResourceDefinition definition)
    {
        resource.Volume = definition.Volume;
        resource.Pan = definition.Pan;
        resource.PlaybackSpeed = definition.PlaybackSpeed;
        resource.IsLooping = definition.IsLooping;
    }

    private static AudioDefinition ParseDefinition(
        string json,
        string? sourceDescription)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new ArgumentException("GSND JSON content must be a non-empty string.", nameof(json));

        try
        {
            var definition = JsonConvert.DeserializeObject<AudioDefinition>(json, Settings);

            if (definition is null)
            {
                var source = string.IsNullOrWhiteSpace(sourceDescription)
                    ? "GSND JSON content"
                    : sourceDescription;

                throw new InvalidDataException($"Failed to deserialize {source}. Result was null.");
            }

            definition.Resources ??= [];

            for (int i = 0; i < definition.Resources.Count; i++)
            {
                if (definition.Resources[i] is null)
                    throw new InvalidDataException($"GSND Resources cannot contain a null entry at index {i}.");
            }

            return definition;
        }
        catch (JsonException ex)
        {
            var source = string.IsNullOrWhiteSpace(sourceDescription)
                ? "GSND JSON content"
                : sourceDescription;

            throw new InvalidDataException($"Failed to deserialize {source}.", ex);
        }
    }

    private static string? GetReferenceBaseDirectory(AudioDefinitionSource source)
    {
        return source.Kind switch
        {
            AudioDefinitionSourceKind.LooseDefinitionFile
                when !string.IsNullOrWhiteSpace(source.GsndFilePath) =>
                Path.GetDirectoryName(Path.GetFullPath(source.GsndFilePath)),

            AudioDefinitionSourceKind.PackedDefinitionFile
                when !string.IsNullOrWhiteSpace(source.AssetsFilePath) =>
                Path.GetDirectoryName(Path.GetFullPath(source.AssetsFilePath)),

            _ => null
        };
    }

    private static void RebaseReferences(
        AudioDefinition definition,
        string? oldBaseDirectory,
        string newBaseDirectory)
    {
        foreach (var resource in definition.Resources)
        {
            switch (resource.SourceKind)
            {
                case AudioResourceSourceKind.LooseFile
                    when !string.IsNullOrWhiteSpace(resource.FilePath):
                    resource.FilePath = MakeReferencePath(
                        ResolveReferencePath(resource.FilePath, oldBaseDirectory),
                        newBaseDirectory);

                    break;

                case AudioResourceSourceKind.PackedAsset
                    when !string.IsNullOrWhiteSpace(resource.AssetsFilePath):
                    resource.AssetsFilePath = MakeReferencePath(
                        ResolveReferencePath(resource.AssetsFilePath, oldBaseDirectory),
                        newBaseDirectory);

                    break;
            }
        }
    }

    private static string ResolveReferencePath(
        string path,
        string? baseDirectory)
    {
        if (Path.IsPathRooted(path))
            return Path.GetFullPath(path);

        return string.IsNullOrWhiteSpace(baseDirectory)
            ? Path.GetFullPath(path)
            : Path.GetFullPath(path, baseDirectory);
    }

    private static string MakeReferencePath(
        string path,
        string baseDirectory)
    {
        var fullPath = Path.GetFullPath(path);
        var fullBase = Path.GetFullPath(baseDirectory);

        if (!string.Equals(
                Path.GetPathRoot(fullPath),
                Path.GetPathRoot(fullBase),
                StringComparison.OrdinalIgnoreCase))
        {
            return fullPath;
        }

        return Path.GetRelativePath(fullBase, fullPath);
    }
}
