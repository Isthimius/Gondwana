using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace Gondwana.Drawing.Animation.GANI;

/// <summary>Storage form of an optional GANI authoring dependency.</summary>
[JsonConverter(typeof(StringEnumConverter))]
public enum AnimationCycleSourceKind
{
    /// <summary>A loose .gani definition file.</summary>
    LooseDefinitionFile,

    /// <summary>A typed GANI entry inside a GAF.</summary>
    PackedDefinitionFile
}

/// <summary>
/// Identifies where authoring tools can find an animation referenced by its logical key.
/// A state or transition identifies the registered cycle by key at runtime.
/// </summary>
public sealed class AnimationCycleSourceDefinition
{
    /// <summary>The logical animation/Cycle key.</summary>
    public string AnimationKey { get; set; } = string.Empty;

    /// <summary>The form of the source.</summary>
    public AnimationCycleSourceKind Kind { get; set; } = AnimationCycleSourceKind.LooseDefinitionFile;

    /// <summary>Loose GANI file path relative to the referring GANI, when applicable.</summary>
    public string? GaniPath { get; set; }

    /// <summary>GAF path relative to the referring GANI, when applicable.</summary>
    public string? AssetsFilePath { get; set; }

    /// <summary>Typed GANI entry name within the GAF.</summary>
    public string? AssetEntryName { get; set; }

    /// <summary>Creates a loose GANI source reference.</summary>
    public static AnimationCycleSourceDefinition Loose(string animationKey, string ganiPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(animationKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(ganiPath);
        return new() { AnimationKey = animationKey, GaniPath = ganiPath };
    }

    /// <summary>Creates a packed GANI source reference.</summary>
    public static AnimationCycleSourceDefinition Packed(
        string animationKey,
        string assetsFilePath,
        string assetEntryName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(animationKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(assetsFilePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(assetEntryName);

        return new()
        {
            AnimationKey = animationKey,
            Kind = AnimationCycleSourceKind.PackedDefinitionFile,
            AssetsFilePath = assetsFilePath,
            AssetEntryName = assetEntryName
        };
    }
}
