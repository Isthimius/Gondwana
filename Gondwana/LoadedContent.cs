using Gondwana.Audio;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Scenes;
using Gondwana.Video.GVID;

namespace Gondwana;

/// <summary>Results of one archive load. Runtime objects remain owned by their existing managers.</summary>
public sealed class LoadedContent
{
    internal LoadedContent() { }

    /// <summary>Gets the containing directory for relative media references, or null for an unnamed stream.</summary>
    public string? BaseDirectory { get; internal init; }

    /// <summary>Gets the live scenes by case-sensitive scene ID, independent of GSCN filenames.</summary>
    public IReadOnlyDictionary<string, Scene> Scenes { get; internal init; } = new Dictionary<string, Scene>();

    /// <summary>Gets the newly registered tilesheets.</summary>
    public IReadOnlyList<Tilesheet> Tilesheets { get; internal init; } = [];

    /// <summary>Gets the canonical animation cycles used by tiles and sprites.</summary>
    public IReadOnlyList<Cycle> Cycles { get; internal init; } = [];

    /// <summary>Gets machines resolved after all archive cycles were registered.</summary>
    public IReadOnlyList<AnimationStateMachine> StateMachines { get; internal init; } = [];

    /// <summary>Gets the reusable sprite templates, including those without any placements.</summary>
    public IReadOnlyList<SpriteTemplate> SpriteTemplates { get; internal init; } = [];

    /// <summary>Gets all audio definitions, even on hosts without an audio backend.</summary>
    public IReadOnlyList<AudioDefinition> AudioDefinitions { get; internal init; } = [];

    /// <summary>Gets audio resources loaded when the host has configured an audio backend.</summary>
    public IReadOnlyList<AudioResource> AudioResources { get; internal init; } = [];

    /// <summary>Gets video definitions without starting playback or requiring a decoder.</summary>
    public IReadOnlyList<VideoDefinition> Videos { get; internal init; } = [];
}
