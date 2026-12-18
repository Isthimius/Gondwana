namespace Gondwana.Assets;

/// <summary>
/// Defines the types of assets that can be stored and managed by the engine.
/// </summary>
/// <remarks>This enumeration is used to categorize assets in <see cref="AssetsFile"/> and related asset management components.</remarks>
public enum AssetTypes
{
    /// <summary>
    /// Represents an image file type
    /// </summary>
    Image = 0,

    /// <summary>
    /// Represents the audio media type for <see cref="Gondwana.Audio.AudioResourceManager"/>
    /// </summary>
    Audio = 1,

    /// <summary>
    /// Video; supported via platform-specific media players
    /// </summary>
    Video = 2,

    // Value 3 was used by the retired Cursor type and must remain unassigned.

    /// <summary>
    /// Specifies that the content type is a font.
    /// </summary>
    Font = 4,

    /// <summary>
    /// not currently supported
    /// </summary>
    Misc = 5,

    /// <summary>
    /// Represents a scalable vector graphic (SVG) asset.
    /// </summary>
    Svg = 6,

    /// <summary>
    /// Represents a tilesheet definition file (.gts) for <see cref="Gondwana.Drawing.Tilesheets.GTS.TilesheetDefinition"/>.
    /// </summary>
    TilesheetDefinition = 7,

    /// <summary>
    /// Represents a scene definition file (.gscn) for <see cref="Gondwana.Scenes.GSCN.SceneDefinition"/>.
    /// </summary>
    SceneDefinition = 8,

    /// <summary>
    /// Represents an animation definition file (.gani) for <see cref="Gondwana.Drawing.Animation.GANI.AnimationDefinition"/>.
    /// </summary>
    AnimationDefinition = 9,

    /// <summary>
    /// Represents an audio definition file (.gsnd) for <see cref="Gondwana.Audio.GSND.AudioDefinition"/>.
    /// </summary>
    AudioDefinition = 10,

    /// <summary>Gondwana sprite collection definition (.gspr).</summary>
    SpriteDefinition = 11,

    /// <summary>Video definitions (.gvid). Encoded media uses <see cref="Video"/>.</summary>
    VideoDefinition = 12
}
