using Gondwana.Assets;
using Gondwana.Serialization;
using Newtonsoft.Json;

namespace Gondwana.Video.GVID;

/// <summary>Reads and writes GVID metadata without loading native playback libraries.</summary>
public sealed class VideoDefinitionSerializer
{
    /// <summary>Shared stateless serializer.</summary>
    public static VideoDefinitionSerializer Instance { get; } = new();

    private VideoDefinitionSerializer() { }

    private static readonly JsonSerializerSettings Settings = new()
    {
        Formatting = Formatting.Indented,
        NullValueHandling = NullValueHandling.Ignore,
        DateParseHandling = DateParseHandling.None
    };

    /// <summary>Reads an envelope or a single named definition.</summary>
    public VideoDefinitionDocument FromDocumentJson(string json)
    {
        var definitions = DefinitionDocumentJson.Read<VideoDefinition>(json,
            value => JsonConvert.DeserializeObject<VideoDefinition>(value, Settings)
                ?? throw new InvalidDataException("Missing video definition."), item => item.Key);
        DefinitionDocumentJson.Check(definitions, item => item.Key);

        CheckResources(definitions);

        return new() { Definitions = definitions };
    }

    private static void CheckResources(IEnumerable<VideoDefinition> definitions)
    {
        if (definitions.Any(item => item.Resources is null || item.Resources.Any(resource => resource is null)))
            throw new InvalidDataException("A video resource list and its items must not be null.");
    }

    /// <summary>Produces canonical document JSON without the physical source directory.</summary>
    public string ToDocumentJson(VideoDefinitionDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        DefinitionDocumentJson.Check(document.Definitions, item => item.Key);
        CheckResources(document.Definitions);
        return DefinitionDocumentPersistence.Serialize(document, Settings);
    }

    /// <summary>Reads a document without closing the caller's stream.</summary>
    public VideoDefinitionDocument LoadDocument(Stream stream)
    {
        using var reader = new StreamReader(stream, leaveOpen: true);
        return FromDocumentJson(reader.ReadToEnd());
    }

    /// <summary>Reads a loose GVID document.</summary>
    public VideoDefinitionDocument LoadDocument(string filePath)
    {
        var path = Path.GetFullPath(filePath);
        using var input = File.OpenRead(path);
        var result = LoadDocument(input);
        result.BaseDirectory = Path.GetDirectoryName(path);
        return result;
    }

    /// <summary>Reads the metadata entry, distinct from the encoded Video entry.</summary>
    public VideoDefinitionDocument LoadDocument(AssetsFile archive, string entryName)
    {
        ArgumentNullException.ThrowIfNull(archive);
        using var input = archive.Get(AssetTypes.VideoDefinition, entryName)
                          ?? throw new FileNotFoundException($"Missing GVID entry '{entryName}'.", entryName);
        var result = LoadDocument(input);
        result.BaseDirectory = string.IsNullOrWhiteSpace(archive.SourcePath)
            ? null
            : Path.GetDirectoryName(Path.GetFullPath(archive.SourcePath));
        return result;
    }

    /// <summary>Returns all named collections from a file.</summary>
    public IReadOnlyList<VideoDefinition> LoadAll(string filePath) => LoadDocument(filePath).Definitions;

    /// <summary>Selects one collection by exact key. Omit the key only for a singleton.</summary>
    public VideoDefinition Load(string filePath, string? key = null) =>
        DefinitionDocumentJson.Select(LoadAll(filePath), item => item.Key, key);

    /// <summary>Checks identities, sources and playback defaults independently of media availability.</summary>
    public IReadOnlyList<string> ValidateDocument(VideoDefinitionDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return DefinitionDocumentJson.Validate(document.Definitions, item => item.Key,
            item => DefinitionDocumentJson.Validate(item.Resources, clip => clip.Key,
                clip => clip.Validate().ToArray(), "Resource"), "Video");
    }

    /// <summary>Atomically saves a document, retaining the physical targets of relative references.</summary>
    public void SaveDocument(string filePath, VideoDefinitionDocument document, Action<string>? beforeInstall = null)
    {
        string path = Path.GetFullPath(filePath);
        string destination = Path.GetDirectoryName(path)!;
        var json = ToDocumentJson(document);

        if (document.BaseDirectory is { } origin && origin != destination)
        {
            var copy = FromDocumentJson(json);

            foreach (var clip in copy.Definitions.SelectMany(item => item.Resources))
            {
                clip.FilePath = Rebase(clip.FilePath, origin, destination);
                clip.AssetsFilePath = Rebase(clip.AssetsFilePath, origin, destination);
            }

            json = ToDocumentJson(copy);
        }

        DefinitionDocumentPersistence.WriteAtomic(path, json, beforeInstall);
    }

    private static string? Rebase(string? path, string origin, string destination) =>
        string.IsNullOrWhiteSpace(path) || Path.IsPathFullyQualified(path)
            ? path
            : Path.GetRelativePath(destination, Path.GetFullPath(path, origin));
}
