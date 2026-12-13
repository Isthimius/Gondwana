using System.ComponentModel;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace Gondwana.Scenes.GSCN;

/// <summary>
/// Identifies how a GSCN definition can locate one of its logical GSPR dependencies
/// for authoring and tooling purposes.
/// </summary>
[JsonConverter(typeof(StringEnumConverter))]
public enum SceneSpriteSourceKind
{
    /// <summary>
    /// The definition is stored in a loose file.
    /// </summary>
    LooseDefinitionFile,

    /// <summary>
    /// The definition is stored in an assets file.
    /// </summary>
    PackedDefinitionFile
}

/// <summary>
/// Describes an authoring-time source for a logical template key referenced by a GSCN definition.
/// Runtime scene materialization continues to resolve sprites through SpriteManager.
/// </summary>
public sealed class SceneSpriteSourceDefinition
{
    /// <summary>
    /// Gets or sets the lookup key of the referenced sprite.
    /// </summary>
    [Category("Identity")]
    [Description("Key of the sprite template that placements in this scene use.")]
    public string TemplateKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the kind.
    /// </summary>
    [Category("Source")]
    [Description("Choose a loose definition file or an entry inside a GAF archive.")]
    public SceneSpriteSourceKind Kind { get; set; } = SceneSpriteSourceKind.LooseDefinitionFile;

    /// <summary>
    /// Gets or sets the path to the loose GSPR sprite definition.
    /// </summary>
    [Category("Source")]
    [Description("Path to the loose .gspr file. Relative paths start in the scene's folder.")]
    public string? GsprPath { get; set; }

    /// <summary>
    /// Gets or sets the path to the containing assets file.
    /// </summary>
    [Category("Source")]
    [Description("Path to the GAF archive containing the packed .gspr file.")]
    public string? AssetsFilePath { get; set; }

    /// <summary>
    /// Gets or sets the entry name inside the assets file.
    /// </summary>
    [Category("Source")]
    [Description("Name of the .gspr entry inside the GAF archive, including any folders.")]
    public string? AssetEntryName { get; set; }

    /// <summary>
    /// Creates a reference to a definition stored in a loose file.
    /// </summary>
    /// <param name="templateKey">The lookup key of the sprite.</param>
    /// <param name="gsprPath">The path to the loose GSPR sprite definition.</param>
    /// <returns>A reference to the loose definition file.</returns>
    public static SceneSpriteSourceDefinition Loose(string templateKey, string gsprPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(gsprPath);

        return new()
        {
            TemplateKey = templateKey,
            Kind = SceneSpriteSourceKind.LooseDefinitionFile,
            GsprPath = gsprPath
        };
    }

    /// <summary>
    /// Creates a reference to a definition stored inside an assets file.
    /// </summary>
    /// <param name="templateKey">The lookup key of the sprite.</param>
    /// <param name="assetsFilePath">The path to the assets file.</param>
    /// <param name="assetEntryName">The entry name inside the assets file.</param>
    /// <returns>A reference to the packed definition entry.</returns>
    public static SceneSpriteSourceDefinition Packed(
        string templateKey,
        string assetsFilePath,
        string assetEntryName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(assetsFilePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(assetEntryName);

        return new()
        {
            TemplateKey = templateKey,
            Kind = SceneSpriteSourceKind.PackedDefinitionFile,
            AssetsFilePath = assetsFilePath,
            AssetEntryName = assetEntryName
        };
    }
}
