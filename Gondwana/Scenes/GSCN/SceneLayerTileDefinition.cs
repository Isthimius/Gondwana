using System.ComponentModel;
using Gondwana.Navigation;
using Gondwana.Physics.Collisions;

namespace Gondwana.Scenes.GSCN;

/// <summary>
/// Defines persistent state for one tile cell in a GSCN scene layer.
/// </summary>
public sealed class SceneLayerTileDefinition
{
    /// <summary>
    /// Gets or sets the zero-based tile column.
    /// </summary>
    [Category("Cell")]
    [Description("Zero-based column of this tile in the layer.")]
    public int X { get; set; }

    /// <summary>
    /// Gets or sets the zero-based tile row.
    /// </summary>
    [Category("Cell")]
    [Description("Zero-based row of this tile in the layer.")]
    public int Y { get; set; }

    /// <summary>
    /// Gets or sets the persistent tile identifier. New tiles receive an ID when created.
    /// </summary>
    [Category("Identity")]
    [Description("Persistent ID of this tile placement.")]
    public Guid Id
    {
        get => field;
        set => field = value == Guid.Empty ? Guid.NewGuid() : value;
    } = Guid.NewGuid();

    /// <summary>
    /// Gets or sets an optional logical nickname.
    /// </summary>
    [Category("Identity")]
    [Description("Optional name for looking up this tile placement.")]
    public string? Nickname { get; set; }

    /// <summary>
    /// Gets or sets whether the tile is visible.
    /// </summary>
    [Category("Appearance")]
    [Description("Whether this tile is drawn.")]
    public bool Visible { get; set; } = true;

    /// <summary>Gets or sets the placement orientation; omitted values preserve original artwork.</summary>
    [Category("Appearance")]
    [Description("Orientation of the artwork and its frame geometry at this cell.")]
    public Gondwana.Drawing.TileTransform Transform { get; set; } = Gondwana.Drawing.TileTransform.Identity;

    /// <summary>
    /// Gets or sets the lightweight tilesheet frame reference, or null for an unassigned frame.
    /// </summary>
    [Category("Appearance")]
    [Description("Tilesheet, region and frame coordinates used by this tile.")]
    public SceneFrameDefinition? Frame { get; set; }

    /// <summary>
    /// Gets or sets whether an animator should exist for this tile even when no animation is assigned.
    /// An <see cref="AnimationKey"/> also causes an animator to be materialized.
    /// </summary>
    [Category("Animation")]
    [Description("Create an animator even when the tile has no assigned cycle.")]
    public bool EnableAnimator { get; set; }

    /// <summary>
    /// Gets or sets the logical GANI/cycle key assigned to this tile, or null when no animation is assigned.
    /// </summary>
    [Category("Animation")]
    [Description("Logical GANI cycle key assigned to this tile. A blank value leaves the cycle unassigned.")]
    public string? AnimationKey { get; set; }

    /// <summary>
    /// Gets or sets whether the assigned animation should begin playing when the scene is materialized.
    /// </summary>
    [Category("Animation")]
    [Description("Start the assigned cycle when the scene is materialized.")]
    public bool StartAnimation { get; set; }

    /// <summary>
    /// Gets or sets whether fog affects the tile.
    /// </summary>
    [Category("Appearance")]
    [Description("Apply scene-layer fog to this tile.")]
    public bool EnableFog { get; set; }

    /// <summary>Optional cell-specific navigation overrides. Unset values follow the current frame.</summary>
    [Browsable(false)]
    [Description("Movement costs, terrain and allowed directions for this placement.")]
    public NavigationSettings? Navigation { get; set; }

    /// <summary>
    /// Gets or sets whether frame changes update collision adjustment.
    /// </summary>
    [Category("Collision")]
    [Description("Use the current frame's collision-box insets.")]
    public bool AdjustCollisionAreaByFrame { get; set; }

    /// <summary>
    /// Gets or sets the tile collision adjustment.
    /// </summary>
    [Category("Collision")]
    [Description("Instance collision-box insets applied when AdjustCollisionAreaByFrame is off.")]
    public CollisionAdjust AdjustCollisionArea { get; set; } = CollisionAdjust.None;

    /// <summary>
    /// Gets or sets the tile collision behavior.
    /// </summary>
    [Category("Collision")]
    [Description("Collision behavior used when CollisionTypeByFrame is off.")]
    public TileCollisionType CollisionType { get; set; } = TileCollisionType.None;

    /// <summary>
    /// Gets or sets whether frame changes update collision type.
    /// </summary>
    [Category("Collision")]
    [Description("Use the collision behavior of the current frame.")]
    public bool CollisionTypeByFrame { get; set; }

    /// <summary>
    /// Gets or sets the named scene collision profile assigned to the tile.
    /// </summary>
    [Category("Collision")]
    [Description("Optional named collision profile for this tile.")]
    public string? CollisionProfileName { get; set; }
}
