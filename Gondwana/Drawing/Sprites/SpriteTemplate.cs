using System.Drawing;
using Gondwana.Physics.Collisions;
using Gondwana.Serialization;

namespace Gondwana.Drawing.Sprites;

/// <summary>
/// Describes reusable initial configuration for a sprite, independently of any scene or placement.
/// </summary>
/// <remarks>
/// Templates are created and registered through <see cref="SpriteManager"/>. Creating a sprite
/// copies the template configuration; the resulting sprite owns its own mutable state, movement,
/// collider and animation playback. Referenced artwork remains shared. Template changes affect
/// future creations only. Templates do not participate in scene rendering or simulation.
/// </remarks>
public sealed class SpriteTemplate : ISpriteSettings
{
    internal DefinitionProvenance? DefinitionProvenance { get; set; }

    /// <summary>Creates a scene-independent template with a logical key.</summary>
    /// <param name="key">A nonempty logical name for the reusable configuration.</param>
    internal SpriteTemplate(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        Key = key;
    }

    /// <summary>Gets the logical template name, not a live sprite identifier.</summary>
    public string Key { get; }

    /// <summary>Gets or sets the initial frame. An unassigned frame is allowed.</summary>
    public Frame Frame { get; set; }

    /// <summary>
    /// Gets or sets the initial render size in world pixels. An empty size retains the
    /// destination manager's normal sprite-sizing policy.
    /// </summary>
    public Size RenderSize { get; set; }

    /// <summary>Gets or sets the initial visibility. New sprites are hidden by default.</summary>
    public bool Visible { get; set; }

    /// <summary>Gets or sets the initial draw order.</summary>
    public int ZOrder { get; set; } = 1;

    /// <summary>Gets or sets the initial rotation in degrees.</summary>
    public float Rotation { get; set; }

    /// <summary>Gets or sets the initial horizontal alignment.</summary>
    public HorizontalAlignment HorizAlign { get; set; } = HorizontalAlignment.Center;

    /// <summary>Gets or sets the initial vertical alignment.</summary>
    public VerticalAlignment VertAlign { get; set; } = VerticalAlignment.Bottom;

    /// <summary>Gets or sets the initial horizontal pixel offset.</summary>
    public int NudgeX { get; set; }

    /// <summary>Gets or sets the initial vertical pixel offset.</summary>
    public int NudgeY { get; set; }

    /// <summary>Gets or sets an optional registered animation cycle key.</summary>
    public string? AnimationKey { get; set; }

    /// <summary>Optional key of the registered state machine supplying the valid states.</summary>
    public string? AnimationStateMachineKey { get; set; }

    /// <summary>Ordered state names when the sprite has no machine binding.</summary>
    public List<string> ValidStates { get; set; } = [];

    /// <summary>Initial logical state. An omitted value uses the machine default or first local state.</summary>
    public string? CurrentState { get; set; }

    /// <summary>Gets or sets whether the assigned animation should start at creation.</summary>
    public bool StartAnimation { get; set; }

    /// <summary>Gets or sets whether fog is enabled initially.</summary>
    public bool EnableFog { get; set; }

    /// <summary>
    /// Gets or sets an optional collision profile name resolved in the destination scene.
    /// Null or whitespace uses the manager's default profile.
    /// </summary>
    public string? CollisionProfileName { get; set; }

    /// <summary>
    /// Optional navigation profile name resolved in the destination scene.
    /// Null or whitespace uses the grid's own terrain rules.
    /// </summary>
    public string? NavigationProfileName { get; set; }

    /// <summary>
    /// Gets or sets an explicit initial collision adjustment. Null preserves frame-derived defaults.
    /// </summary>
    public CollisionAdjust? AdjustCollisionArea { get; set; }

    /// <summary>Gets or sets whether collision adjustment follows the current frame.</summary>
    public bool AdjustCollisionAreaByFrame { get; set; }

    /// <summary>
    /// Gets or sets an explicit initial collision type. Null preserves frame-derived defaults.
    /// </summary>
    public TileCollisionType? CollisionType { get; set; }

    /// <summary>Gets or sets whether collision type follows the current frame.</summary>
    public bool CollisionTypeByFrame { get; set; }

    /// <summary>
    /// Gets or sets an optional initial collision-enabled override, applied after collision type
    /// and frame-following settings. Null retains the enabled state implied by those settings.
    /// </summary>
    public bool? CollisionsEnabled { get; set; }
}
