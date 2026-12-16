namespace Gondwana.Drawing.Animation.GANI;

/// <summary>A physical GANI document containing independently identified logical definitions.</summary>
public sealed class AnimationDefinitionDocument
{
    /// <summary>Directory used to resolve shared source paths when saving to another location, including documents containing only machines.</summary>
    [Newtonsoft.Json.JsonIgnore]
    public string? ReferenceBaseDirectory { get; set; }

    /// <summary>Gets or sets the definitions in document order.</summary>
    public List<AnimationDefinition> Definitions { get; set; } = [];

    /// <summary>Authoring-time external GANI members shared by every animation in this physical document.</summary>
    /// <remarks>These are editor/dependency locations; state machines resolve registered cycles by key at runtime.</remarks>
    public List<AnimationCycleSourceDefinition> AnimationSources { get; set; } = [];

    /// <summary>Optional state machines sharing this document's local and external cycles.</summary>
    public List<AnimationStateMachineDefinition> StateMachines { get; set; } = [];

    /// <summary>Omits the machine collection from cycle-only documents.</summary>
    public bool ShouldSerializeStateMachines() => StateMachines.Count != 0;

    /// <summary>Omits the optional shared source collection when it is empty.</summary>
    public bool ShouldSerializeAnimationSources() => AnimationSources.Count != 0;
}
