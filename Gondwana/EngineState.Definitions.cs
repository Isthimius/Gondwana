using Gondwana.Assets;
using Gondwana.Audio;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Serialization;
using Newtonsoft.Json;

namespace Gondwana;

public sealed partial class EngineState
{
    // Keep the historic archive property names, but never deserialize a live archive.
    private sealed class AssetsFileStateEntry
    {
        /// <summary>
        /// Gets or sets the file path.
        /// </summary>
        public string FilePath { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the password used to open the assets file.
        /// </summary>
        public string? Password { get; set; }

        /// <summary>
        /// Gets or sets whether the assets file uses encryption.
        /// </summary>
        public bool UseEncryption { get; set; }
    }

    private abstract class DefinitionStateEntry
    {
        /// <summary>Gets or sets the logical member identity; absent in legacy singleton references.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string? DefinitionIdentity { get; set; }

        /// <summary>
        /// Gets or sets the path to the containing assets file.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string? AssetsFilePath { get; set; }

        /// <summary>
        /// Gets or sets the entry name inside the assets file.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string? AssetEntryName { get; set; }

        internal void Validate(string? loosePath, object? definition, object? legacy = null)
        {
            bool hasArchive = AssetsFilePath is not null;
            bool hasEntry = AssetEntryName is not null;

            if (hasArchive != hasEntry ||
                (hasArchive && (string.IsNullOrWhiteSpace(AssetsFilePath) ||
                                string.IsNullOrWhiteSpace(AssetEntryName))))
                throw new InvalidDataException(
                    $"Packed definition requires both AssetsFilePath and AssetEntryName: '{AssetsFilePath}' / '{AssetEntryName}'.");

            int sources = (loosePath is not null ? 1 : 0) + (definition is not null ? 1 : 0) +
                          (hasArchive ? 1 : 0) + (legacy is not null ? 1 : 0);

            if (sources != 1 || (loosePath is not null && string.IsNullOrWhiteSpace(loosePath)))
                throw new InvalidDataException(
                    "Definition state entry requires exactly one source: inline Definition, loose path, or AssetsFilePath + AssetEntryName.");
        }
    }

    private static IEnumerable<DefinitionStateEntry> PackedEntries(EngineStateSnapshot snapshot, EngineStateParts parts)
    {
        if (parts.HasFlag(EngineStateParts.Audio) && snapshot.AudioGroups is not null)
            foreach (var entry in snapshot.AudioGroups)
                if (entry.AssetsFilePath is not null)
                    yield return entry;

        if (parts.HasFlag(EngineStateParts.Sprites) && snapshot.SpriteGroups is not null)
            foreach (var entry in snapshot.SpriteGroups)
                if (entry.AssetsFilePath is not null)
                    yield return entry;

        if (parts.HasFlag(EngineStateParts.Tilesheets) && snapshot.Tilesheets is not null)
            foreach (var entry in snapshot.Tilesheets.Values)
                if (entry?.AssetsFilePath is not null)
                    yield return entry;

        if (parts.HasFlag(EngineStateParts.Cycles) && snapshot.Cycles is not null)
            foreach (var entry in snapshot.Cycles.Values)
                if (entry?.AssetsFilePath is not null)
                    yield return entry;

        if (parts.HasFlag(EngineStateParts.Scenes) && snapshot.Scenes is not null)
            foreach (var entry in snapshot.Scenes)
                if (entry?.AssetsFilePath is not null)
                    yield return entry;

        if (parts.HasFlag(EngineStateParts.Audio) && snapshot.Audio?.AssetsFilePath is not null)
            yield return snapshot.Audio;

        if (parts.HasFlag(EngineStateParts.Sprites) && snapshot.Sprites?.AssetsFilePath is not null)
            yield return snapshot.Sprites;
    }

    private static void ValidateSelectedSources(EngineStateSnapshot snapshot, EngineStateParts parts)
    {
        if (parts.HasFlag(EngineStateParts.Audio) && snapshot.AudioGroups is not null)
        {
            if (snapshot.Audio is not null)
                throw new InvalidDataException("Audio and AudioGroups cannot both be present.");

            foreach (var entry in snapshot.AudioGroups)
                (entry ?? throw new InvalidDataException("AudioGroups contains null.")).Validate(
                    entry.GsndPath,
                    entry.Definition);
        }

        if (parts.HasFlag(EngineStateParts.Sprites) && snapshot.SpriteGroups is not null)
        {
            if (snapshot.Sprites is not null)
                throw new InvalidDataException("Sprites and SpriteGroups cannot both be present.");

            foreach (var entry in snapshot.SpriteGroups)
                (entry ?? throw new InvalidDataException("SpriteGroups contains null.")).Validate(
                    entry.GsprPath,
                    entry.Definition,
                    entry.LegacySprites);
        }

        if (parts.HasFlag(EngineStateParts.Tilesheets) && snapshot.Tilesheets is not null)
            foreach (var entry in snapshot.Tilesheets.Values)
                entry?.Validate(entry.GtsPath, entry.Definition);

        if (parts.HasFlag(EngineStateParts.Cycles) && snapshot.Cycles is not null)
            foreach (var entry in snapshot.Cycles.Values)
                entry?.Validate(entry.GaniPath, entry.Definition);

        if (parts.HasFlag(EngineStateParts.Scenes) && snapshot.Scenes is not null)
            foreach (var entry in snapshot.Scenes)
                entry?.Validate(entry.GscnPath, entry.Definition, entry.LegacyScene);

        if (parts.HasFlag(EngineStateParts.Audio) && snapshot.Audio is { } audio)
            audio.Validate(audio.GsndPath, audio.Definition);

        if (parts.HasFlag(EngineStateParts.Sprites) && snapshot.Sprites is { } sprites)
            sprites.Validate(sprites.GsprPath, sprites.Definition, sprites.LegacySprites);
    }

    private static bool TryPreserve(
        DefinitionStateEntry entry,
        DefinitionProvenance? provenance,
        object definition,
        DefinitionPersistence persistence,
        string? baseDirectory,
        out string? loosePath)
    {
        loosePath = null;

        if (persistence != DefinitionPersistence.PreserveSource || provenance is null ||
            !provenance.MatchesSource(definition))
            return false;

        entry.DefinitionIdentity = provenance.DefinitionIdentity;

        if (provenance.AssetsFilePath is { } archivePath)
        {
            entry.AssetsFilePath = MakeRelativePath(archivePath, baseDirectory);
            entry.AssetEntryName = provenance.AssetEntryName;
            return true;
        }

        if (provenance.FilePath is { } filePath)
        {
            loosePath = MakeRelativePath(filePath, baseDirectory);
            return true;
        }

        return false;
    }

    private static AssetsFile? FindAssetsFile(string path) => AssetsFile.AllAssetsFiles.FirstOrDefault(file =>
        !string.IsNullOrWhiteSpace(file.SourcePath) && string.Equals(
            Path.GetFullPath(file.SourcePath),
            Path.GetFullPath(path),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));

    private static Exception DefinitionError(DefinitionStateEntry entry, string? baseDirectory, Exception error) =>
        entry.AssetsFilePath is null
            ? error
            : new InvalidDataException(
                $"Cannot load packed definition '{entry.AssetEntryName}' from GAF '{ResolvePath(entry.AssetsFilePath, baseDirectory)}'.",
                error);

    private static T WithDefinitionContext<T>(DefinitionStateEntry entry, string? baseDirectory, Func<T> materialize)
    {
        try
        {
            return materialize();
        }
        catch (Exception ex) when (entry.AssetsFilePath is not null && ex is not OutOfMemoryException)
        {
            throw DefinitionError(entry, baseDirectory, ex);
        }
    }

    private static T LoadPacked<T>(
        DefinitionStateEntry entry,
        string? baseDirectory,
        AssetTypes expectedType,
        Func<AssetsFile, string, T> load)
    {
        var path = ResolvePath(entry.AssetsFilePath!, baseDirectory);

        try
        {
            var archive = FindAssetsFile(path);

            if (archive is null)
            {
                if (!File.Exists(path))
                    throw new FileNotFoundException("Archive not found.", path);

                archive = AssetsFile.LoadOrCreate(path);
            }

            // EngineState references are exact identities, not the convenience basename
            // aliases accepted by AssetsFile.Get for interactive runtime lookup.
            if (!archive.GetAllEntries().Any(candidate => candidate.AssetType == expectedType &&
                                                          string.Equals(
                                                              candidate.AssetName,
                                                              entry.AssetEntryName,
                                                              StringComparison.Ordinal)))
                throw new InvalidDataException($"Entry does not exist with expected type '{expectedType}'.");

            return load(archive, entry.AssetEntryName!);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new InvalidDataException(
                $"Cannot load packed definition '{entry.AssetEntryName}' from GAF '{path}'.",
                ex);
        }
    }

    private static List<AudioStateEntry>? CaptureAudioGroups(string? baseDirectory)
    {
        var groups = AudioResourceManager.Instance.GetAll().Values.GroupBy(resource => resource.DefinitionProvenance)
            .ToList();

        if (groups.Count <= 1)
            return null;

        return groups.Select(group =>
        {
            var definition = AudioDefinitionSerializer.FromResources(group);
            var entry = new AudioStateEntry();

            if (TryPreserve(
                    entry,
                    group.Key,
                    definition,
                    DefinitionPersistence.PreserveSource,
                    baseDirectory,
                    out var path))
                entry.GsndPath = path;
            else
                entry.Definition = definition;

            return entry;
        }).ToList();
    }

    private static List<SpriteStateEntry>? CaptureSpriteGroups(string? baseDirectory)
    {
        var groups = SpriteManager.Instance.AllSprites.GroupBy(sprite => sprite.DefinitionProvenance).ToList();

        if (groups.Count <= 1)
            return null;

        return groups.Select(group =>
        {
            var definition = SpriteDefinitionSerializer.FromSprites(group);
            var entry = new SpriteStateEntry();

            if (TryPreserve(
                    entry,
                    group.Key,
                    definition,
                    DefinitionPersistence.PreserveSource,
                    baseDirectory,
                    out var path))
                entry.GsprPath = path;
            else
                entry.Definition = definition;

            return entry;
        }).ToList();
    }
}
