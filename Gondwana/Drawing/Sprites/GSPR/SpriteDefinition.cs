using Gondwana.Serialization;
using Newtonsoft.Json;

namespace Gondwana.Drawing.Sprites.GSPR;

/// <summary>A reusable sprite template and optional authoring locations for its dependencies.</summary>
public sealed class SpriteDefinition : SpriteConfigurationDefinition
{
    [Newtonsoft.Json.JsonIgnore] internal bool DiscardedAuthoringSources { get; set; }

    /// <summary>Gets or sets the stable, case-insensitive logical identity within the document.</summary>
    public string Key { get; set; } = string.Empty;

    [Newtonsoft.Json.JsonIgnore] internal DefinitionLoadStamp? LoadStamp { get; set; }

    /// <summary>
    /// Gets or sets the tilesheet sources.
    /// </summary>
    public List<SpriteTilesheetSourceDefinition> TilesheetSources { get; set; } = [];

    /// <summary>Optional authoring locations for GANI definitions referenced by sprite animation keys.</summary>
    public List<SpriteAnimationSourceDefinition> AnimationSources { get; set; } = [];

    /// <summary>Load provenance; never persisted as an absolute content dependency.</summary>
    [JsonIgnore]
    public SpriteDefinitionSource Source { get; set; } = SpriteDefinitionSource.None();
}
