using System.ComponentModel;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Physics.Collisions;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Sprites.WinForms;

internal sealed class SpriteProperties(
    SpriteDefinition entry,
    SpriteDocument? document = null,
    Func<IEnumerable<string>>? animationKeys = null) : IAnimationKeySource
{
    IEnumerable<string> IAnimationKeySource.AnimationKeys => animationKeys?.Invoke() ?? [];

    /// <summary>Registered template key.</summary>
    [Category("Identity")]
    [Description("Logical key used by scene placements to select this registered template.")]
    public string Key => entry.Key;

    /// <summary>Gets the assigned tilesheet, region, and grid coordinates as display text, or <c>Unassigned</c>.</summary>
    [Category("Source")]
    [Description(
        "Current source tilesheet, region, and frame coordinates; assign a frame using the editor's source picker.")]
    public string Frame => entry.Frame is { } frame
        ? $"{frame.Tilesheet} / {frame.RegionName} ({frame.XTile}, {frame.YTile})"
        : "Unassigned";

    /// <summary>Logical key of the assigned animation cycle (GANI).</summary>
    [Category("Animation")]
    [Description("Optional GANI cycle key used to animate this sprite; clear the value to use its static frame.")]
    [TypeConverter(typeof(AnimationKeyConverter))]
    public string? AnimationKey
    {
        get => entry.AnimationKey;
        set
        {
            string? key = string.IsNullOrWhiteSpace(value) ? null : value;

            if (document is not null)
                document.AssignAnimation(entry, key);
            else
            {
                entry.AnimationKey = key;

                if (key is null)
                    entry.StartAnimation = false;
            }
        }
    }

    /// <summary>Starts the selected animation when the sprite is instantiated.</summary>
    [Category("Animation")]
    [Description("Start the assigned animation automatically when the sprite instance is created.")]
    public bool StartAnimation
    {
        get => entry.StartAnimation;
        set => Edit("Change sprite StartAnimation", () => entry.StartAnimation = value);
    }

    /// <summary>
    /// Gets or sets whether this drawable is visible.
    /// </summary>
    [Category("Rendering")]
    [Description("Whether this sprite is rendered. False hides it without removing its saved definition.")]
    public bool Visible { get => entry.Visible; set => Edit("Change sprite Visible", () => entry.Visible = value); }

    /// <summary>
    /// Gets or sets the drawing order within the layer.
    /// </summary>
    [Category("Rendering")]
    [Description("Drawing order among sprites on the same scene layer; higher values appear in front.")]
    public int ZOrder { get => entry.ZOrder; set => Edit("Change sprite ZOrder", () => entry.ZOrder = value); }

    /// <summary>Gets or sets the sprite rotation in degrees about its rendered center.</summary>
    [Category("Rendering")]
    [Description("Rotation in degrees around the sprite's rendered center.")]
    public float Rotation
    {
        get => entry.Rotation;
        set => Edit("Change sprite Rotation", () => entry.Rotation = value);
    }

    /// <summary>Gets or sets the sprite alignment within the width of its scene-layer tile.</summary>
    [Category("Alignment")]
    [Description("Horizontal alignment of the sprite artwork within its scene-layer tile footprint.")]
    public Gondwana.Drawing.Sprites.HorizontalAlignment HorizAlign
    {
        get => entry.HorizAlign;
        set => Edit("Change sprite HorizAlign", () => entry.HorizAlign = value);
    }

    /// <summary>Gets or sets the sprite alignment within the height of its scene-layer tile.</summary>
    [Category("Alignment")]
    [Description("Vertical alignment of the sprite artwork within its scene-layer tile footprint.")]
    public VerticalAlignment VertAlign
    {
        get => entry.VertAlign;
        set => Edit("Change sprite VertAlign", () => entry.VertAlign = value);
    }

    /// <summary>Gets or sets the horizontal pixel offset applied after positioning and alignment.</summary>
    [Category("Alignment")]
    [Description("Additional horizontal offset in pixels after grid positioning and alignment; positive moves right.")]
    public int NudgeX { get => entry.NudgeX; set => Edit("Change sprite NudgeX", () => entry.NudgeX = value); }

    /// <summary>Gets or sets the vertical pixel offset applied after positioning and alignment.</summary>
    [Category("Alignment")]
    [Description("Additional vertical offset in pixels after grid positioning and alignment; positive moves down.")]
    public int NudgeY { get => entry.NudgeY; set => Edit("Change sprite NudgeY", () => entry.NudgeY = value); }

    /// <summary>Gets or sets the explicit rendering dimensions in pixels; an empty size uses the normal sprite-sizing policy.</summary>
    [Category("Rendering")]
    [Description("Explicit width and height for drawing the sprite in pixels; an empty size uses its normal size.")]
    public System.Drawing.Size RenderSize
    {
        get => entry.RenderSize;
        set => Edit("Change sprite RenderSize", () => entry.RenderSize = value);
    }

    /// <summary>
    /// Gets or sets whether scene-layer fog applies to this tile.
    /// </summary>
    [Category("Rendering")]
    [Description("Whether the owning scene layer's fog treatment affects this sprite.")]
    public bool EnableFog
    {
        get => entry.EnableFog;
        set => Edit("Change sprite EnableFog", () => entry.EnableFog = value);
    }

    /// <summary>Gets or sets whether the current frame supplies collision-area adjustments.</summary>
    [Category("Collision")]
    [Description(
        "Use collision-box adjustments authored on the active tilesheet frame instead of this sprite's instance insets.")]
    public bool AdjustCollisionAreaByFrame
    {
        get => entry.AdjustCollisionAreaByFrame;
        set => Edit("Change sprite AdjustCollisionAreaByFrame", () => entry.AdjustCollisionAreaByFrame = value);
    }

    /// <summary>Gets or sets the instance collision behavior used when frame collision types are disabled.</summary>
    [Category("Collision")]
    [Description("Instance collision behavior when CollisionTypeByFrame is false; None disables this collider type.")]
    public TileCollisionType? CollisionType
    {
        get => entry.CollisionType;
        set => Edit("Change sprite CollisionType", () => entry.CollisionType = value);
    }

    /// <summary>Gets or sets whether the current frame supplies the collision type.</summary>
    [Category("Collision")]
    [Description(
        "Use the collision behavior from the currently displayed tilesheet frame instead of the instance CollisionType.")]
    public bool CollisionTypeByFrame
    {
        get => entry.CollisionTypeByFrame;
        set => Edit("Change sprite CollisionTypeByFrame", () => entry.CollisionTypeByFrame = value);
    }

    /// <summary>Gets or sets the optional name used to resolve the sprite collision profile.</summary>
    [Category("Collision")]
    [Description("Optional collision profile name that supplies the collision rules for this sprite.")]
    public string? CollisionProfileName
    {
        get => entry.CollisionProfileName;
        set => Edit("Change sprite CollisionProfileName", () => entry.CollisionProfileName = value);
    }

    /// <summary>
    /// Gets or sets whether this tile participates in collision detection.
    /// </summary>
    [Category("Collision")]
    [Description("Whether this sprite participates in collision detection; rendering visibility is independent.")]
    public bool? CollisionsEnabled
    {
        get => entry.CollisionsEnabled;
        set => Edit("Change sprite CollisionsEnabled", () => entry.CollisionsEnabled = value);
    }

    /// <summary>Gets or sets the top collision inset in pixels; negative values expand the collision area.</summary>
    [Category("Collision")]
    [Description("Optional collision insets. Clear to use the frame's initial adjustment.")]
#if WINDOWS
    [Editor(typeof(Gondwana.Tooling.Studio.Shared.WinForms.CollisionInsetsEditor), typeof(System.Drawing.Design.UITypeEditor))]
#endif
    [DefaultValue(null)]
    public CollisionAdjust? AdjustCollisionArea
    {
        get => entry.AdjustCollisionArea;
        set => Edit("Change sprite collision insets", () => entry.AdjustCollisionArea = value);
    }

    private void Edit(string description, Action change)
    {
        if (document is null)
            change();
        else
            document.Edit(entry, description, change);
    }
}
