using Gondwana.Assets;
using Newtonsoft.Json;

namespace Gondwana.Video.GVID;

/// <summary>One GVID file, containing named collections of clips.</summary>
public sealed class VideoDefinitionDocument
{
    /// <summary>Definitions in authoring order.</summary>
    public List<VideoDefinition> Definitions { get; set; } = [];

    /// <summary>Directory of the source file or containing archive, when known.</summary>
    [JsonIgnore]
    public string? BaseDirectory { get; set; }
}

/// <summary>A named collection of independently playable resources.</summary>
public sealed class VideoDefinition
{
    /// <summary>Case-sensitive identity within this document.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Clips with distinct keys within this definition.</summary>
    public List<VideoResourceDefinition> Resources { get; set; } = [];
}

/// <summary>How to locate encoded media.</summary>
public enum VideoResourceSourceKind
{
    /// <summary>A video file on disk.</summary>
    LooseFile,
    /// <summary>A Video entry inside a GAF.</summary>
    PackedAsset,
    /// <summary>An absolute URI handled by the playback backend.</summary>
    Uri
}

/// <summary>Media location and initial playback settings. Placement belongs to the drawing.</summary>
public sealed class VideoResourceDefinition
{
    /// <summary>Case-sensitive resource name.</summary>
    public string Key { get; set; } = string.Empty;
    /// <summary>Selects the active source fields.</summary>
    [JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
    public VideoResourceSourceKind SourceKind { get; set; }
    /// <summary>Loose media path, relative to the document or absolute.</summary>
    public string? FilePath { get; set; }
    /// <summary>Archive path, relative to the document or absolute.</summary>
    public string? AssetsFilePath { get; set; }
    /// <summary>Name of the Video entry.</summary>
    public string? AssetEntryName { get; set; }
    /// <summary>Absolute playback URI.</summary>
    public string? SourceUri { get; set; }
    /// <summary>Audio gain from zero to one.</summary>
    public float Volume { get; set; } = 1;
    /// <summary>Finite positive speed multiplier.</summary>
    public float PlaybackSpeed { get; set; } = 1;
    /// <summary>Restart after the end of playback.</summary>
    public bool IsLooping { get; set; }

    /// <summary>Resolves a local preview input without opening it. URIs have no file watcher.</summary>
    public AssetLocation? ResolveLocation(string baseDirectory) => SourceKind switch
    {
        VideoResourceSourceKind.LooseFile when !string.IsNullOrWhiteSpace(FilePath) =>
            new(AssetTypes.Video, Path.GetFullPath(FilePath, baseDirectory)),
        VideoResourceSourceKind.PackedAsset when !string.IsNullOrWhiteSpace(AssetsFilePath) &&
                                               !string.IsNullOrWhiteSpace(AssetEntryName) =>
            new(AssetTypes.Video, Path.GetFullPath(AssetsFilePath, baseDirectory), AssetEntryName),
        VideoResourceSourceKind.Uri => null,
        _ => throw new InvalidDataException($"Video '{Key}' has an incomplete or unknown source.")
    };

    /// <summary>Checks the active fields without opening files or starting a decoder.</summary>
    public IEnumerable<string> Validate()
    {
        if (string.IsNullOrWhiteSpace(Key))
            yield return "A resource key is required.";

        if (!float.IsFinite(Volume) || Volume < 0 || Volume > 1)
            yield return "Volume must be between zero and one.";

        if (!float.IsFinite(PlaybackSpeed) || PlaybackSpeed <= 0)
            yield return "Playback speed must be finite and positive.";

        switch (SourceKind)
        {
            case VideoResourceSourceKind.LooseFile:
                if (string.IsNullOrWhiteSpace(FilePath))
                    yield return "A video file path is required.";

                break;
            case VideoResourceSourceKind.PackedAsset:
                if (string.IsNullOrWhiteSpace(AssetsFilePath) || string.IsNullOrWhiteSpace(AssetEntryName))
                    yield return "A GAF path and video entry name are required.";

                break;
            case VideoResourceSourceKind.Uri:
                if (!Uri.TryCreate(SourceUri, UriKind.Absolute, out _))
                    yield return "An absolute video URI is required.";

                break;
            default:
                yield return "Unknown video source kind.";
                break;
        }
    }
}
