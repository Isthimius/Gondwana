using System.Drawing;
using Gondwana.Physics.Collisions;

namespace Gondwana.Drawing.Sprites.GSPR;

/// <summary>Initial values supplied by GSPR templates and GSCN placement overrides.</summary>
public class SpriteConfigurationDefinition : ISpriteSettings
{
    /// <summary>
    /// Gets or sets the frame.
    /// </summary>
    public SpriteFrameDefinition? Frame { get; set; }

    /// <summary>The logical key of the registered animation cycle assigned to this sprite, if any.</summary>
    public string? AnimationKey { get; set; }

    /// <summary>Optional key of the registered state machine supplying the valid states.</summary>
    public string? AnimationStateMachineKey { get; set; }

    /// <summary>Ordered state names when the sprite has no machine binding.</summary>
    public List<string> ValidStates { get; set; } = [];

    /// <summary>Initial logical state. An omitted value uses the machine default or first local state.</summary>
    public string? CurrentState { get; set; }

    /// <summary>Omits unused local state names when persisting a template.</summary>
    public bool ShouldSerializeValidStates() => ValidStates is { Count: > 0 };

    /// <summary>Whether the assigned animation should begin playing when materialized.</summary>
    public bool StartAnimation { get; set; }

    /// <summary>
    /// Gets or sets whether this drawable is visible.
    /// </summary>
    public bool Visible { get; set; }

    /// <summary>
    /// Gets or sets the drawing order within the layer.
    /// </summary>
    public int ZOrder { get; set; } = 1;

    /// <summary>
    /// Gets or sets the rotation.
    /// </summary>
    public float Rotation { get; set; }

    /// <summary>
    /// Gets or sets the horiz align.
    /// </summary>
    public HorizontalAlignment HorizAlign { get; set; } = HorizontalAlignment.Center;

    /// <summary>
    /// Gets or sets the vert align.
    /// </summary>
    public VerticalAlignment VertAlign { get; set; } = VerticalAlignment.Bottom;

    /// <summary>
    /// Gets or sets the nudge x.
    /// </summary>
    public int NudgeX { get; set; }

    /// <summary>
    /// Gets or sets the nudge y.
    /// </summary>
    public int NudgeY { get; set; }

    /// <summary>
    /// Gets or sets the render size.
    /// </summary>
    public Size RenderSize { get; set; }

    /// <summary>
    /// Gets or sets whether scene-layer fog applies to this tile.
    /// </summary>
    public bool EnableFog { get; set; }

    /// <summary>
    /// Gets or sets the adjust collision area.
    /// </summary>
    public CollisionAdjust? AdjustCollisionArea { get; set; }

    /// <summary>
    /// Gets or sets whether adjust collision area by frame is enabled.
    /// </summary>
    public bool AdjustCollisionAreaByFrame { get; set; }

    /// <summary>
    /// Gets or sets the collision type.
    /// </summary>
    public TileCollisionType? CollisionType { get; set; }

    /// <summary>
    /// Gets or sets whether collision type by frame is enabled.
    /// </summary>
    public bool CollisionTypeByFrame { get; set; }

    /// <summary>
    /// Gets or sets the collision profile name.
    /// </summary>
    public string? CollisionProfileName { get; set; }

    /// <summary>
    /// Optional navigation profile name resolved in the destination scene.
    /// Null or whitespace uses the grid's own terrain rules.
    /// </summary>
    public string? NavigationProfileName { get; set; }

    /// <summary>
    /// Gets or sets whether this tile participates in collision detection.
    /// </summary>
    public bool? CollisionsEnabled { get; set; }
}
