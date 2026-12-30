using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Physics.Collisions;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Sprites.WinForms;

internal sealed partial class SpriteProperties(
    SpriteDefinition entry,
    SpriteDocument? document = null,
    Func<IEnumerable<string>>? animationKeys = null) : CustomTypeDescriptor, IAnimationKeySource
{
    [Category("Animation")]
    [Description("GANI machine that controls this sprite. Use Sprite states in the Animations pane to change the binding.")]
    public string? AnimationStateMachineKey => entry.AnimationStateMachineKey;

    [Category("Animation")]
    [Description("Initial sprite state. An empty value starts at the machine default or the first local state.")]
    public string? CurrentState => entry.CurrentState;

    private CollisionAdjust _initialInsets;
    private CollisionAdjust? _displayedInsets;

    IEnumerable<string> IAnimationKeySource.AnimationKeys => animationKeys?.Invoke() ?? [];

    internal bool IsFor(SpriteDefinition definition) => ReferenceEquals(entry, definition);

    internal void SetFrameInsets(CollisionAdjust initial, CollisionAdjust? displayed)
    {
        _initialInsets = initial;
        _displayedInsets = displayed;
    }

    // A new descriptor is required when the source-of-truth flag changes. Do not
    // modify the shared reflection descriptors for other SpriteProperties instances.
    public override PropertyDescriptorCollection GetProperties() => GetProperties(null);

    public override PropertyDescriptorCollection GetProperties(Attribute[]? attributes)
    {
        // Expose only the adapter's authored properties, not framework metadata
        // inherited from CustomTypeDescriptor (such as RequireRegisteredTypes).
        var properties = TypeDescriptor.GetProperties(this, attributes, noCustomTypeDesc: true)
            .Cast<PropertyDescriptor>()
            .Where(property => typeof(SpriteProperties).GetProperty(
                property.Name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly) is not null);

        return new PropertyDescriptorCollection(
            properties.Select(property =>
            {
                if (entry.AdjustCollisionAreaByFrame && property.Name == nameof(AdjustCollisionArea))
                    property = TypeDescriptor.CreateProperty(typeof(SpriteProperties), property, ReadOnlyAttribute.Yes);

                ConfigureVisualProperty(ref property);
                return property;
            }).ToArray(),
            readOnly: true);
    }

    public override object GetPropertyOwner(PropertyDescriptor? pd) => this;

    // The portable adapter is also source-linked into model tests. Windows supplies
    // optional property editors and local preview notifications in its own partial.
    partial void ConfigureVisualProperty(ref PropertyDescriptor property);
    partial void FrameAssigned();
    partial void AnimationAssigned();

    /// <summary>Registered template key.</summary>
    [Category("Identity")]
    [Description("Logical key used by scene placements to select this registered template.")]
    public string Key => entry.Key;

    /// <summary>Gets or sets a copied logical source frame without changing the authored animation startup preference.</summary>
    [Category("Source"), TypeConverter(typeof(SpriteFrameConverter))]
    [Description(
        "Choose a frame from this template's associated GTS sources; (none) clears its frame. AnimationKey and StartAnimation are preserved.")]
    public SpriteFrameDefinition? Frame
    {
        get => entry.Frame;
        set
        {
            var frame = CopyFrame(value);

            if (document is not null && frame is not null)
                document.AssignFrame(entry, frame);
            else
                Edit("Change sprite frame", () => entry.Frame = frame);

            FrameAssigned();
        }
    }

    internal static SpriteFrameDefinition? CopyFrame(SpriteFrameDefinition? frame) => frame is null
        ? null
        : new() { Tilesheet = frame.Tilesheet, RegionName = frame.RegionName, XTile = frame.XTile, YTile = frame.YTile };

    internal static string FrameText(SpriteFrameDefinition? frame) => frame is null
        ? "(none)"
        : $"{frame.Tilesheet}:{frame.RegionName} ({frame.XTile},{frame.YTile})";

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

            AnimationAssigned();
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
        "Follow the active GTS frame's collision insets throughout animation. When true, the template's collision inset editor is read-only.")]
    [RefreshProperties(RefreshProperties.All)]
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

    /// <summary>Names an optional navigation profile supplied by the destination scene.</summary>
    [Category("Navigation")]
    [Description("Type a name defined in the destination scene's Navigation Profiles pane. Leave blank to use the grid's own terrain rules.")]
    public string? NavigationProfileName
    {
        get => entry.NavigationProfileName;
        set => Edit(
            "Change sprite NavigationProfileName",
            () => entry.NavigationProfileName = string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    /// <summary>Gets or sets the optional name used to resolve the sprite collision profile.</summary>
    [Category("Collision")]
    [Description("Choose a built-in collision profile or type a profile name defined by the destination scene. Leave empty to use the sprite manager default.")]
    [TypeConverter(typeof(TemplateProfileConverter))]
    public string? CollisionProfileName
    {
        get => entry.CollisionProfileName;
        set => Edit("Change sprite CollisionProfileName", () => entry.CollisionProfileName = string.IsNullOrWhiteSpace(value) ? null : value.Trim());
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

    /// <summary>Displays effective collision insets and writes optional template overrides.</summary>
    [Category("Collision")]
    [Description("Expand to edit Top, Right, Bottom and Left in pixels. Editing creates a template override; enter Inherit frame or use Reset to clear it. Frame-driven values are read-only.")]
    [TypeConverter(typeof(SpriteCollisionAdjustConverter))]
    [RefreshProperties(RefreshProperties.All)]
    public CollisionAdjust? AdjustCollisionArea
    {
        get => entry.AdjustCollisionAreaByFrame && _displayedInsets is { } displayed
            ? displayed
            : entry.AdjustCollisionArea ?? _initialInsets;
        set
        {
            if (!entry.AdjustCollisionAreaByFrame)
                Edit("Change sprite collision insets", () => entry.AdjustCollisionArea = value);
        }
    }

    public bool ShouldSerializeAdjustCollisionArea() =>
        !entry.AdjustCollisionAreaByFrame && entry.AdjustCollisionArea.HasValue;

    public void ResetAdjustCollisionArea() => AdjustCollisionArea = null;

    private sealed class SpriteCollisionAdjustConverter : ExpandableObjectConverter
    {
        private static readonly string[] Edges = ["Top", "Right", "Bottom", "Left"];

        public SpriteCollisionAdjustConverter() { }

        private static bool IsLocked(ITypeDescriptorContext? context) =>
            context?.PropertyDescriptor?.IsReadOnly == true ||
            context?.Instance is SpriteProperties { AdjustCollisionAreaByFrame: true };

        public override bool GetPropertiesSupported(ITypeDescriptorContext? context) => true;

        public override PropertyDescriptorCollection GetProperties(
            ITypeDescriptorContext? context,
            object? value,
            Attribute[]? attributes)
        {
            var properties = TypeDescriptor.GetProperties(typeof(CollisionAdjust));
            bool locked = IsLocked(context);

            return new PropertyDescriptorCollection(
                Edges.Select(edge => TypeDescriptor.CreateProperty(
                    typeof(CollisionAdjust),
                    properties[edge]!,
                    new DescriptionAttribute(
                        $"Collision-box inset on the {edge.ToLowerInvariant()} edge, in pixels. Positive shrinks; negative expands." +
                        (locked ? " Read-only because AdjustCollisionAreaByFrame is true." : "")),
                    locked ? ReadOnlyAttribute.Yes : ReadOnlyAttribute.No,
                    NotifyParentPropertyAttribute.Yes)).ToArray(),
                readOnly: true);
        }

        public override bool GetCreateInstanceSupported(ITypeDescriptorContext? context) => !IsLocked(context);

        public override object CreateInstance(ITypeDescriptorContext? context, IDictionary values) =>
            new CollisionAdjust(
                (int)values["Top"]!,
                (int)values["Bottom"]!,
                (int)values["Left"]!,
                (int)values["Right"]!);

        public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
            destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

        public override object? ConvertTo(
            ITypeDescriptorContext? context,
            CultureInfo? culture,
            object? value,
            Type destinationType)
        {
            if (destinationType == typeof(string) && value is CollisionAdjust insets)
            {
                string edges = $"{insets.Top}, {insets.Right}, {insets.Bottom}, {insets.Left}";

                if (context?.Instance is SpriteProperties owner)
                {
                    if (owner.AdjustCollisionAreaByFrame)
                        return $"Follow frame ({edges})";

                    if (!owner.ShouldSerializeAdjustCollisionArea())
                        return $"Inherit frame ({edges})";
                }

                return edges;
            }

            return base.ConvertTo(context, culture, value, destinationType);
        }

        public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
            !IsLocked(context) && (sourceType == typeof(string) || base.CanConvertFrom(context, sourceType));

        public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
        {
            if (IsLocked(context) || value is not string text)
                return base.ConvertFrom(context, culture, value);

            text = text.Trim();

            if (text.Length == 0 || text.Equals("Inherit frame", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith("Inherit frame (", StringComparison.OrdinalIgnoreCase) && text.EndsWith(')'))
                return null;

            var components = text.Split(',', StringSplitOptions.TrimEntries);
            var edges = new int[4];

            if (components.Length != edges.Length)
                throw new FormatException("Specify Top, Right, Bottom, Left as four comma-separated integers, or Inherit frame.");

            for (int i = 0; i < edges.Length; i++)
            {
                if (!int.TryParse(components[i], NumberStyles.Integer, culture ?? CultureInfo.CurrentCulture, out edges[i]))
                    throw new FormatException("Specify Top, Right, Bottom, Left as four comma-separated integers, or Inherit frame.");
            }

            return new CollisionAdjust(edges[0], edges[2], edges[3], edges[1]);
        }
    }

    private void Edit(string description, Action change)
    {
        if (document is null)
            change();
        else
            document.Edit(entry, description, change);
    }
}

internal sealed class SpriteFrameConverter : TypeConverter
{
    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
        destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType) =>
        destinationType == typeof(string)
            ? SpriteProperties.FrameText(value as SpriteFrameDefinition)
            : base.ConvertTo(context, culture, value, destinationType);
}

/// <summary>Shared templates can name custom profiles supplied by a destination scene.</summary>
internal sealed class TemplateProfileConverter : StringConverter
{
    private static readonly StandardValuesCollection Suggestions = new(new CollisionProfileRegistry().GetProfileNames().ToArray());

    public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;
    public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context) => false;
    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context) => Suggestions;
}
