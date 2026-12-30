using System.ComponentModel;
using System.Drawing.Design;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Physics.Collisions;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Newtonsoft.Json;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>
/// One categorized view of a scene-owned sprite placement. Inherited values are
/// displayed alongside explicit overrides; Reset restores template inheritance.
/// The live view commits through scene history. Collection members participate in their collection edit.
/// </summary>
internal class SpritePlacementProperties : IThumbnailPropertySource, IAnimationKeySource
{
    private readonly SceneDocument _document;
    private readonly SpritePlacementDefinition _placement;
    private readonly bool _staged;
    private SceneLayerDefinition _layer;
    private SpriteDefinition? _template;
    private ResourceAddress? _templateAddress;
    internal SceneDefinition Scene => _document.Definition;
    internal SpriteDefinition? TemplateDefinition => _template;
    internal ResourceAddress? TemplateAddress => _templateAddress;
    internal ISpritePlacementVisualSource? Visuals { get; set; }

    bool IThumbnailPropertySource.ThumbnailContextIsCurrent => Visuals?.IsCurrent(this) == true;

    ThumbnailChoices IThumbnailPropertySource.GetThumbnailChoices(string propertyName, object? current) =>
        propertyName == nameof(Frame)
            ? Visuals!.Frames(this, current as SpriteFrameDefinition)
            : throw new ArgumentOutOfRangeException(nameof(propertyName));

    FramePreview? IThumbnailPropertySource.GetThumbnailPreview(string propertyName, object? value) =>
        propertyName == nameof(Frame) ? Visuals?.FramePreview(this, value as SpriteFrameDefinition) : null;

    internal SpritePlacementProperties(
        SceneDocument document,
        SceneLayerDefinition layer,
        SpritePlacementDefinition placement,
        SpriteDefinition? template,
        bool staged = false,
        ResourceAddress? templateAddress = null)
    {
        _document = document;
        _layer = layer;
        _placement = placement;
        _template = template;
        _templateAddress = templateAddress;
        _staged = staged;
    }

    internal SceneLayerDefinition LayerDefinition => _layer;
    internal SpritePlacementDefinition PlacementDefinition => _placement;

    internal bool IsFor(SpritePlacementDefinition placement) => ReferenceEquals(_placement, placement);

    internal void RefreshTemplate(SpriteDefinition? template, ResourceAddress? address)
    {
        _effective = null;
        _template = template;
        _templateAddress = address;
    }

    IEnumerable<string> IAnimationKeySource.AnimationKeys =>
        (_template?.AnimationSources.Where(source => !source.IsStateMachine).Select(source => source.AnimationKey) ?? [])
            .Concat(_document.Definition.AnimationSources.Where(source => !source.IsStateMachine).Select(source => source.AnimationKey))
            .Concat(_template?.AnimationKey is { } key ? [key] : []);

    [Category("Animation")]
    [Description("GANI machine controlling this sprite. Open Placement states in the Sprites pane to change or inherit it.")]
    public string? AnimationStateMachineKey => Effective.AnimationStateMachineKey;
    public void ResetAnimationStateMachineKey() => Inherit(nameof(AnimationStateMachineKey));
    public bool ShouldSerializeAnimationStateMachineKey() => IsOverridden(nameof(AnimationStateMachineKey));

    [Category("Animation")]
    [Description("Starting state of this placement. A blank value uses the machine default or the first local state.")]
    public string? CurrentState => Effective.CurrentState;
    public void ResetCurrentState() => Inherit(nameof(CurrentState));
    public bool ShouldSerializeCurrentState() => IsOverridden(nameof(CurrentState));

    internal void ApplyStates(SpriteStateSelection selection) => SetOverride(o =>
    {
        var previous = Effective;
        o.AnimationStateMachineKey = selection.MachineKey;
        o.AnimationStateMachineKeySpecified = !selection.InheritMachine;
        o.CurrentState = selection.Initial;
        o.CurrentStateSpecified = !selection.InheritInitial;
        o.ValidStates = selection.LocalNames;
        if (selection.MachineKey is not null || selection.InheritMachine && _template?.AnimationStateMachineKey is not null)
            o.AnimationKeySpecified = false;
        var effective = o.Apply(_template ?? new SpriteConfigurationDefinition());
        if (previous.AnimationStateMachineKey is not null && effective.AnimationStateMachineKey is null && effective.AnimationKey is null && effective.StartAnimation)
            o.StartAnimation = false;
    });

    private SpriteConfigurationDefinition? _effective;
    private SpriteOverrideDefinition? _effectiveOverrides;

    internal SpriteConfigurationDefinition Effective
    {
        get
        {
            // Scene-wide renames edit each explicit profile name in place, including on undo.
            bool profileRenamed = _placement.Overrides is { NavigationProfileNameSpecified: true } settings &&
                                  settings.NavigationProfileName != _effective?.NavigationProfileName;

            if (_effective is null || !ReferenceEquals(_placement.Overrides, _effectiveOverrides) || profileRenamed)
            {
                _effectiveOverrides = _placement.Overrides;
                _effective = _effectiveOverrides?.Apply(_template ?? new SpriteConfigurationDefinition())
                    ?? _template ?? new SpriteConfigurationDefinition();
            }

            return _effective;
        }
    }

    [Category("Identity")]
    [ReadOnly(true)]
    [Description("Unique instance ID. A template may have any number of independent placements.")]
    public Guid Id => _placement.Id;

    [Category("Identity")]
    [ReadOnly(true)]
    [Description("GSPR SpriteTemplate key associated with this instance.")]
    public string? TemplateKey => _placement.TemplateKey;

    [Category("Identity")]
    [Description("Optional nickname for this scene-owned instance.")]
    public string? Nickname
    {
        get => _placement.Nickname;
        set => Mutate(next => next.Nickname = value);
    }

    [Category("Placement")]
    [Description("Owning scene layer. The list contains only layers in this scene.")]
    [TypeConverter(typeof(SceneLayerChoiceConverter))]
    public string Layer
    {
        get => _layer.ID;
        set
        {
            var destination = _document.Definition.Layers.SingleOrDefault(layer =>
                string.Equals(layer.ID, value, StringComparison.Ordinal));

            if (destination is null)
                throw new ArgumentException("Choose a layer belonging to this scene.", nameof(value));

            Mutate(_ => { }, destination);
        }
    }

    [Category("Placement")]
    [Description("Fractional grid position on the owning layer.")]
    [TypeConverter(typeof(PlacementPositionConverter))]
    public PointF Position
    {
        get => _placement.Position;
        set
        {
            if (!float.IsFinite(value.X) || !float.IsFinite(value.Y))
                throw new ArgumentOutOfRangeException(nameof(value), "Sprite position must be finite.");

            Mutate(next =>
            {
                next.Position = value;
                // Preserve the override instance so history reports a position-only move, just like a drag.
                next.Overrides = _placement.Overrides;
            });
        }
    }

    [Category("Source")]
    [Description("Tilesheet frame used for the sprite's static artwork.")]
    [TypeConverter(typeof(SpritePlacementFrameConverter))]
    [Editor(typeof(ThumbnailPropertyEditor), typeof(UITypeEditor))]
    [RefreshProperties(RefreshProperties.All)]
    public SpriteFrameDefinition? Frame
    {
        get => Effective.Frame;
        set
        {
            // Selecting the already inherited frame is a no-op, not a new override.
            if (!ShouldSerializeFrame() && Equals(value, Effective.Frame))
                return;

            SetOverride(overrides => overrides.Frame = value is null ? null : value with { });
        }
    }

    public void ResetFrame() => Inherit(nameof(Frame));
    public bool ShouldSerializeFrame() => IsOverridden(nameof(Frame));

    [Category("Rendering")]
    [Description("Width and height for drawing the sprite in pixels. An empty size uses its normal size.")]
    [TypeConverter(typeof(SpritePlacementRenderSizeConverter))]
    [RefreshProperties(RefreshProperties.All)]
    public Size RenderSize
    {
        get => Effective.RenderSize;
        set
        {
            SetOverride(o => o.RenderSize = value);
        }
    }

    public void ResetRenderSize() => Inherit(nameof(RenderSize));
    public bool ShouldSerializeRenderSize() => IsOverridden(nameof(RenderSize));

    [Category("Rendering")]
    [Description("Whether this sprite is rendered.")]
    [RefreshProperties(RefreshProperties.All)]
    public bool Visible
    {
        get => Effective.Visible;
        set
        {
            SetOverride(o => o.Visible = value);
        }
    }

    public void ResetVisible() => Inherit(nameof(Visible));
    public bool ShouldSerializeVisible() => IsOverridden(nameof(Visible));

    [Category("Rendering")]
    [Description("Drawing order among sprites on the same scene layer. Higher values appear in front.")]
    [RefreshProperties(RefreshProperties.All)]
    [TypeConverter(typeof(PlacementNumberConverter))]
    public int? ZOrder
    {
        get => Effective.ZOrder;
        set
        {
            SetOverride(o => o.ZOrder = value);
        }
    }

    public void ResetZOrder() => Inherit(nameof(ZOrder));
    public bool ShouldSerializeZOrder() => IsOverridden(nameof(ZOrder));

    [Category("Rendering")]
    [Description("Rotation in degrees around the sprite's rendered center.")]
    [RefreshProperties(RefreshProperties.All)]
    [TypeConverter(typeof(PlacementRotationConverter))]
    public float? Rotation
    {
        get => Effective.Rotation;
        set
        {
            if (value is float degrees && (!float.IsFinite(degrees) || degrees != MathF.Truncate(degrees)))
                throw new ArgumentException("Enter a whole number of degrees.", nameof(value));

            SetOverride(o => o.Rotation = value);
        }
    }

    public void ResetRotation() => Inherit(nameof(Rotation));
    public bool ShouldSerializeRotation() => IsOverridden(nameof(Rotation));

    [Category("Alignment")]
    [Description("Horizontal alignment of the sprite artwork within its scene-layer tile footprint.")]
    [RefreshProperties(RefreshProperties.All)]
    public Gondwana.Drawing.Sprites.HorizontalAlignment HorizAlign
    {
        get => Effective.HorizAlign;
        set
        {
            SetOverride(o => o.HorizAlign = value);
        }
    }

    public void ResetHorizAlign() => Inherit(nameof(HorizAlign));
    public bool ShouldSerializeHorizAlign() => IsOverridden(nameof(HorizAlign));

    [Category("Alignment")]
    [Description("Vertical alignment of the sprite artwork within its scene-layer tile footprint.")]
    [RefreshProperties(RefreshProperties.All)]
    public VerticalAlignment VertAlign
    {
        get => Effective.VertAlign;
        set
        {
            SetOverride(o => o.VertAlign = value);
        }
    }

    public void ResetVertAlign() => Inherit(nameof(VertAlign));
    public bool ShouldSerializeVertAlign() => IsOverridden(nameof(VertAlign));

    [Category("Alignment")]
    [Description("Additional horizontal offset in pixels after grid positioning and alignment. Positive moves right.")]
    [RefreshProperties(RefreshProperties.All)]
    [TypeConverter(typeof(PlacementNumberConverter))]
    public int? NudgeX
    {
        get => Effective.NudgeX;
        set
        {
            SetOverride(o => o.NudgeX = value);
        }
    }

    public void ResetNudgeX() => Inherit(nameof(NudgeX));
    public bool ShouldSerializeNudgeX() => IsOverridden(nameof(NudgeX));

    [Category("Alignment")]
    [Description("Additional vertical offset in pixels after grid positioning and alignment. Positive moves down.")]
    [RefreshProperties(RefreshProperties.All)]
    [TypeConverter(typeof(PlacementNumberConverter))]
    public int? NudgeY
    {
        get => Effective.NudgeY;
        set
        {
            SetOverride(o => o.NudgeY = value);
        }
    }

    public void ResetNudgeY() => Inherit(nameof(NudgeY));
    public bool ShouldSerializeNudgeY() => IsOverridden(nameof(NudgeY));

    [Category("Rendering")]
    [Description("Whether the owning scene layer's fog treatment affects this sprite.")]
    [RefreshProperties(RefreshProperties.All)]
    public bool EnableFog
    {
        get => Effective.EnableFog;
        set
        {
            SetOverride(o => o.EnableFog = value);
        }
    }

    public void ResetEnableFog() => Inherit(nameof(EnableFog));
    public bool ShouldSerializeEnableFog() => IsOverridden(nameof(EnableFog));

    [Category("Animation")]
    [Description("Optional GANI cycle used to animate this sprite. Choose (none) to use its static frame.")]
    [RefreshProperties(RefreshProperties.All)]
    [TypeConverter(typeof(AnimationKeyConverter))]
    public string? AnimationKey
    {
        get => Effective.AnimationKey;
        set
        {
            bool bound = Effective.AnimationStateMachineKey is not null;
            bool stop = value is null && !bound && StartAnimation;
            SetOverride(o =>
            {
                o.AnimationKey = value;
                if (value is not null && bound)
                {
                    o.AnimationStateMachineKeySpecified = false;
                    o.CurrentStateSpecified = false;
                }
                if (stop)
                    o.StartAnimation = false;
            });
        }
    }

    public void ResetAnimationKey() => Inherit(nameof(AnimationKey));
    public bool ShouldSerializeAnimationKey() => IsOverridden(nameof(AnimationKey));

    [Category("Animation")]
    [Description("Start the assigned animation automatically when the sprite instance is created.")]
    [RefreshProperties(RefreshProperties.All)]
    public bool StartAnimation
    {
        get => Effective.StartAnimation;
        set
        {
            SetOverride(o => o.StartAnimation = value);
        }
    }

    public void ResetStartAnimation() => Inherit(nameof(StartAnimation));
    public bool ShouldSerializeStartAnimation() => IsOverridden(nameof(StartAnimation));

    [Category("Navigation")]
    [Description("Choose a scene profile for this sprite. Select (No profile) to use grid rules or reset to inherit the template.")]
    [TypeConverter(typeof(SceneNavigationProfileConverter))]
    [RefreshProperties(RefreshProperties.All)]
    public string? NavigationProfileName
    {
        get => Effective.NavigationProfileName;
        set => SetOverride(o => o.NavigationProfileName = string.IsNullOrWhiteSpace(value) ? null : value);
    }

    public void ResetNavigationProfileName() => Inherit(nameof(NavigationProfileName));
    public bool ShouldSerializeNavigationProfileName() => IsOverridden(nameof(NavigationProfileName));

    [Category("Collision")]
    [Description("Collision rules for this sprite. Select the sprite manager default or reset to inherit the template profile.")]
    [TypeConverter(typeof(SceneProfileConverter))]
    [RefreshProperties(RefreshProperties.All)]
    public string? CollisionProfileName
    {
        get => Effective.CollisionProfileName;
        set
        {
            SetOverride(o => o.CollisionProfileName = string.IsNullOrWhiteSpace(value) ? null : value);
        }
    }

    public void ResetCollisionProfileName() => Inherit(nameof(CollisionProfileName));
    public bool ShouldSerializeCollisionProfileName() => IsOverridden(nameof(CollisionProfileName));

    [Category("Collision")]
    [Description("Collision-box insets in pixels. Positive values shrink the box and negative values expand it.")]
    [TypeConverter(typeof(SpritePlacementCollisionInsetsConverter))]
    [RefreshProperties(RefreshProperties.All)]
    public CollisionAdjust? AdjustCollisionArea
    {
        get => Effective.AdjustCollisionAreaByFrame
            ? Visuals?.FrameCollision(this, followAnimation: true)?.Insets ?? Effective.AdjustCollisionArea ?? CollisionAdjust.None
            : Effective.AdjustCollisionArea ?? Visuals?.FrameCollision(this, followAnimation: false)?.Insets ?? CollisionAdjust.None;
        set
        {
            if (Effective.AdjustCollisionAreaByFrame)
                return;

            if (value is null || value.Value.Equals(InheritedInsets))
                ResetAdjustCollisionArea();
            else
                SetOverride(o => o.AdjustCollisionArea = value);
        }
    }

    internal CollisionAdjust InheritedInsets =>
        _template?.AdjustCollisionArea ?? Visuals?.FrameCollision(this, followAnimation: false)?.Insets ?? CollisionAdjust.None;

    public void ResetAdjustCollisionArea() => Inherit(nameof(AdjustCollisionArea));
    public bool ShouldSerializeAdjustCollisionArea() => IsOverridden(nameof(AdjustCollisionArea));

    [Category("Collision")]
    [Description("Follow the active tilesheet frame's collision insets throughout animation.")]
    [RefreshProperties(RefreshProperties.All)]
    public bool AdjustCollisionAreaByFrame
    {
        get => Effective.AdjustCollisionAreaByFrame;
        set
        {
            SetOverride(o => o.AdjustCollisionAreaByFrame = value);
        }
    }

    public void ResetAdjustCollisionAreaByFrame() => Inherit(nameof(AdjustCollisionAreaByFrame));
    public bool ShouldSerializeAdjustCollisionAreaByFrame() => IsOverridden(nameof(AdjustCollisionAreaByFrame));

    [Category("Collision")]
    [Description("Collision behavior when CollisionTypeByFrame is false. None disables the collider.")]
    [RefreshProperties(RefreshProperties.All)]
    public TileCollisionType? CollisionType
    {
        get => Effective.CollisionType;
        set
        {
            SetOverride(o => o.CollisionType = value);
        }
    }

    public void ResetCollisionType() => Inherit(nameof(CollisionType));
    public bool ShouldSerializeCollisionType() => IsOverridden(nameof(CollisionType));

    [Category("Collision")]
    [Description("Use the collision behavior of the currently displayed tilesheet frame.")]
    [RefreshProperties(RefreshProperties.All)]
    public bool CollisionTypeByFrame
    {
        get => Effective.CollisionTypeByFrame;
        set
        {
            SetOverride(o => o.CollisionTypeByFrame = value);
        }
    }

    public void ResetCollisionTypeByFrame() => Inherit(nameof(CollisionTypeByFrame));
    public bool ShouldSerializeCollisionTypeByFrame() => IsOverridden(nameof(CollisionTypeByFrame));

    [Category("Collision")]
    [Description("Whether this sprite participates in collision detection. Visibility is independent.")]
    [RefreshProperties(RefreshProperties.All)]
    public bool CollisionsEnabled
    {
        get
        {
            var settings = Effective;
            if (settings.CollisionsEnabled is bool enabled)
                return enabled;

            var type = settings.CollisionType;
            if (type is null || settings.CollisionTypeByFrame)
                type = Visuals?.FrameCollision(this, settings.CollisionTypeByFrame)?.Type ?? type;

            return (type ?? TileCollisionType.None) != TileCollisionType.None;
        }
        set
        {
            SetOverride(o => o.CollisionsEnabled = value);
        }
    }

    public void ResetCollisionsEnabled() => Inherit(nameof(CollisionsEnabled));
    public bool ShouldSerializeCollisionsEnabled() => IsOverridden(nameof(CollisionsEnabled));

    /// <summary>Restores one instance property to its GSPR template default.</summary>
    internal void Inherit(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || !IsOverridden(name))
            return;

        Mutate(next =>
        {
            var overrides = next.Overrides!;

            switch (name)
            {
                case nameof(Frame):
                    overrides.FrameSpecified = false;
                    break;
                case nameof(CurrentState):
                    overrides.CurrentStateSpecified = false;
                    break;
                case nameof(AnimationStateMachineKey):
                    overrides.AnimationStateMachineKeySpecified = false;
                    break;
                case nameof(AnimationKey):
                    overrides.AnimationKeySpecified = false;
                    break;
                case nameof(CollisionProfileName):
                    overrides.CollisionProfileNameSpecified = false;
                    break;
                case nameof(NavigationProfileName):
                    overrides.NavigationProfileNameSpecified = false;
                    break;
                case nameof(AdjustCollisionArea):
                    overrides.AdjustCollisionAreaSpecified = false;
                    break;
                case nameof(CollisionType):
                    overrides.CollisionTypeSpecified = false;
                    break;
                case nameof(CollisionsEnabled):
                    overrides.CollisionsEnabledSpecified = false;
                    break;
                case nameof(RenderSize):
                    overrides.RenderSize = null;
                    break;
                case nameof(Visible):
                    overrides.Visible = null;
                    break;
                case nameof(ZOrder):
                    overrides.ZOrder = null;
                    break;
                case nameof(Rotation):
                    overrides.Rotation = null;
                    break;
                case nameof(HorizAlign):
                    overrides.HorizAlign = null;
                    break;
                case nameof(VertAlign):
                    overrides.VertAlign = null;
                    break;
                case nameof(NudgeX):
                    overrides.NudgeX = null;
                    break;
                case nameof(NudgeY):
                    overrides.NudgeY = null;
                    break;
                case nameof(EnableFog):
                    overrides.EnableFog = null;
                    break;
                case nameof(StartAnimation):
                    overrides.StartAnimation = null;
                    break;
                case nameof(AdjustCollisionAreaByFrame):
                    overrides.AdjustCollisionAreaByFrame = null;
                    break;
                case nameof(CollisionTypeByFrame):
                    overrides.CollisionTypeByFrame = null;
                    break;
            }

            if (IsEmpty(overrides))
                next.Overrides = null;
        });
    }

    /// <summary>Whether a property supports an authored instance override and template reset.</summary>
    internal static bool CanResetToTemplate(string? name) => name is
        nameof(Frame) or
        nameof(RenderSize) or
        nameof(Visible) or
        nameof(ZOrder) or
        nameof(Rotation) or
        nameof(HorizAlign) or
        nameof(VertAlign) or
        nameof(NudgeX) or
        nameof(NudgeY) or
        nameof(EnableFog) or
        nameof(CurrentState) or
        nameof(AnimationStateMachineKey) or
        nameof(AnimationKey) or
        nameof(StartAnimation) or
        nameof(CollisionProfileName) or
        nameof(NavigationProfileName) or
        nameof(AdjustCollisionArea) or
        nameof(AdjustCollisionAreaByFrame) or
        nameof(CollisionType) or
        nameof(CollisionTypeByFrame) or
        nameof(CollisionsEnabled);

    internal bool CanInherit(string? name) =>
        !string.IsNullOrWhiteSpace(name) && IsOverridden(name);

    private bool IsOverridden(string name)
    {
        var overrides = _placement.Overrides;

        if (overrides is null)
            return false;

        return name switch
        {
            nameof(Frame) => overrides.FrameSpecified,
            nameof(CurrentState) => overrides.CurrentStateSpecified,
            nameof(AnimationStateMachineKey) => overrides.AnimationStateMachineKeySpecified,
            nameof(AnimationKey) => overrides.AnimationKeySpecified,
            nameof(CollisionProfileName) => overrides.CollisionProfileNameSpecified,
            nameof(NavigationProfileName) => overrides.NavigationProfileNameSpecified,
            nameof(AdjustCollisionArea) => overrides.AdjustCollisionAreaSpecified,
            nameof(CollisionType) => overrides.CollisionTypeSpecified,
            nameof(CollisionsEnabled) => overrides.CollisionsEnabledSpecified,
            nameof(RenderSize) => overrides.RenderSize is not null,
            nameof(Visible) => overrides.Visible is not null,
            nameof(ZOrder) => overrides.ZOrder is not null,
            nameof(Rotation) => overrides.Rotation is not null,
            nameof(HorizAlign) => overrides.HorizAlign is not null,
            nameof(VertAlign) => overrides.VertAlign is not null,
            nameof(NudgeX) => overrides.NudgeX is not null,
            nameof(NudgeY) => overrides.NudgeY is not null,
            nameof(EnableFog) => overrides.EnableFog is not null,
            nameof(StartAnimation) => overrides.StartAnimation is not null,
            nameof(AdjustCollisionAreaByFrame) => overrides.AdjustCollisionAreaByFrame is not null,
            nameof(CollisionTypeByFrame) => overrides.CollisionTypeByFrame is not null,
            _ => false
        };
    }

    private void SetOverride(Action<SpriteOverrideDefinition> setter) => Mutate(next =>
    {
        next.Overrides ??= new SpriteOverrideDefinition();
        setter(next.Overrides);

        if (IsEmpty(next.Overrides))
            next.Overrides = null;
    });

    private void Mutate(Action<SpritePlacementDefinition> mutation, SceneLayerDefinition? destination = null)
    {
        var copy = Clone(_placement);
        mutation(copy);
        var target = destination ?? _layer;

        if (ReferenceEquals(_layer, target) && Signature(copy) == Signature(_placement))
            return;

        if (_staged)
        {
            _placement.Nickname = copy.Nickname;
            _placement.Position = copy.Position;
            _placement.Overrides = copy.Overrides;
        }
        else
        {
            _document.UpdatePlacement(_layer, target, _placement, copy);
        }

        _layer = target;
    }

    internal static SpritePlacementDefinition Clone(SpritePlacementDefinition placement)
    {
        var source = placement.Overrides;
        SpriteOverrideDefinition? overrides = null;

        if (source is not null)
        {
            overrides = new SpriteOverrideDefinition
            {
                RenderSize = source.RenderSize,
                Visible = source.Visible,
                ZOrder = source.ZOrder,
                Rotation = source.Rotation,
                HorizAlign = source.HorizAlign,
                VertAlign = source.VertAlign,
                NudgeX = source.NudgeX,
                NudgeY = source.NudgeY,
                EnableFog = source.EnableFog,
                StartAnimation = source.StartAnimation,
                AdjustCollisionAreaByFrame = source.AdjustCollisionAreaByFrame,
                CollisionTypeByFrame = source.CollisionTypeByFrame,
            };

            if (source.FrameSpecified)
                overrides.Frame = source.Frame is { } frame ? frame with { } : null;

            overrides.ValidStates = source.ValidStates?.ToList();
            if (source.AnimationStateMachineKeySpecified)
                overrides.AnimationStateMachineKey = source.AnimationStateMachineKey;
            if (source.CurrentStateSpecified)
                overrides.CurrentState = source.CurrentState;
            if (source.AnimationKeySpecified)
                overrides.AnimationKey = source.AnimationKey;

            if (source.CollisionProfileNameSpecified)
                overrides.CollisionProfileName = source.CollisionProfileName;

            if (source.NavigationProfileNameSpecified)
                overrides.NavigationProfileName = source.NavigationProfileName;

            if (source.AdjustCollisionAreaSpecified)
                overrides.AdjustCollisionArea = source.AdjustCollisionArea;

            if (source.CollisionTypeSpecified)
                overrides.CollisionType = source.CollisionType;

            if (source.CollisionsEnabledSpecified)
                overrides.CollisionsEnabled = source.CollisionsEnabled;
        }

        return new SpritePlacementDefinition
        {
            Id = placement.Id,
            Nickname = placement.Nickname,
            Position = placement.Position,
            TemplateKey = placement.TemplateKey,
            Overrides = overrides
        };
    }

    private static string Signature(SpritePlacementDefinition value)
    {
        var overrides = value.Overrides;

        return JsonConvert.SerializeObject(new
        {
            value.Nickname,
            value.Position,
            value.Overrides,
            Flags = overrides is null ? null : new
            {
                overrides.FrameSpecified,
                overrides.AnimationKeySpecified,
                overrides.AnimationStateMachineKeySpecified,
                overrides.CurrentStateSpecified,
                overrides.CollisionProfileNameSpecified,
                overrides.NavigationProfileNameSpecified,
                overrides.AdjustCollisionAreaSpecified,
                overrides.CollisionTypeSpecified,
                overrides.CollisionsEnabledSpecified,
            }
        });
    }

    private static bool IsEmpty(SpriteOverrideDefinition overrides) =>
        !overrides.FrameSpecified &&
        !overrides.AnimationKeySpecified &&
        !overrides.AnimationStateMachineKeySpecified && !overrides.CurrentStateSpecified && overrides.ValidStates is null &&
        !overrides.CollisionProfileNameSpecified &&
        !overrides.NavigationProfileNameSpecified &&
        !overrides.AdjustCollisionAreaSpecified &&
        !overrides.CollisionTypeSpecified &&
        !overrides.CollisionsEnabledSpecified &&
        overrides.RenderSize is null &&
        overrides.Visible is null &&
        overrides.ZOrder is null &&
        overrides.Rotation is null &&
        overrides.HorizAlign is null &&
        overrides.VertAlign is null &&
        overrides.NudgeX is null &&
        overrides.NudgeY is null &&
        overrides.EnableFog is null &&
        overrides.StartAnimation is null &&
        overrides.AdjustCollisionAreaByFrame is null &&
        overrides.CollisionTypeByFrame is null;

    public sealed class SceneLayerChoiceConverter : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;
        public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context) => true;

        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context) =>
            new(context?.Instance is SpritePlacementProperties view
                ? view._document.Definition.Layers.Select(layer => layer.ID).ToArray()
                : Array.Empty<string>());
    }
}
