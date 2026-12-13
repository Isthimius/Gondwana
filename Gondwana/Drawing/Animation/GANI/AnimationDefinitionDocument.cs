namespace Gondwana.Drawing.Animation.GANI;

/// <summary>A physical GANI document containing independently identified logical definitions.</summary>
public sealed class AnimationDefinitionDocument
{
    /// <summary>Gets or sets the definitions in document order.</summary>
    public List<AnimationDefinition> Definitions { get; set; } = [];

    /// <summary>Authoring-time external GANI members shared by every animation in this physical document.</summary>
    /// <remarks>These are editor/dependency locations; runtime next-cycle resolution remains key-based.</remarks>
    public List<AnimationCycleSourceDefinition> AnimationSources { get; set; } = [];

    /// <summary>Omits the optional shared source collection when it is empty.</summary>
    public bool ShouldSerializeAnimationSources() => AnimationSources.Count != 0;
}
