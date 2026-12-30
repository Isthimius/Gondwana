using System.Drawing;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Physics.Collisions;
using Newtonsoft.Json;

namespace Gondwana.Scenes.GSCN;

/// <summary>Explicitly authored changes to template defaults. Reset a nullable resource by clearing its Specified flag.</summary>
public sealed class SpriteOverrideDefinition
{
    private SpriteFrameDefinition? _frame;

    /// <summary>Overrides Frame, including an explicit null.</summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Include)]
    public SpriteFrameDefinition? Frame
    {
        get => FrameSpecified ? _frame : null;
        set
        {
            _frame = value;
            FrameSpecified = true;
        }
    }

    /// <summary>Whether the placement explicitly supplies Frame.</summary>
    [JsonIgnore, System.ComponentModel.Browsable(false)]
    public bool FrameSpecified { get; set; }

    /// <summary>Overrides RenderSize when supplied.</summary>
    public Size? RenderSize { get; set; }

    /// <summary>Overrides Visible when supplied.</summary>
    public bool? Visible { get; set; }

    /// <summary>Overrides ZOrder when supplied.</summary>
    public int? ZOrder { get; set; }

    /// <summary>Overrides Rotation when supplied.</summary>
    public float? Rotation { get; set; }

    /// <summary>Overrides HorizAlign when supplied.</summary>
    public HorizontalAlignment? HorizAlign { get; set; }

    /// <summary>Overrides VertAlign when supplied.</summary>
    public VerticalAlignment? VertAlign { get; set; }

    /// <summary>Overrides NudgeX when supplied.</summary>
    public int? NudgeX { get; set; }

    /// <summary>Overrides NudgeY when supplied.</summary>
    public int? NudgeY { get; set; }

    /// <summary>Overrides EnableFog when supplied.</summary>
    public bool? EnableFog { get; set; }

    private string? _animationKey;

    /// <summary>Overrides AnimationKey, including an explicit null.</summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Include)]
    public string? AnimationKey
    {
        get => AnimationKeySpecified ? _animationKey : null;
        set
        {
            _animationKey = value;
            AnimationKeySpecified = true;
        }
    }

    /// <summary>Whether the placement explicitly supplies AnimationKey.</summary>
    [JsonIgnore, System.ComponentModel.Browsable(false)]
    public bool AnimationKeySpecified { get; set; }

    private string? _animationStateMachineKey;

    /// <summary>Overrides the machine key, including an explicit null.</summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Include)]
    public string? AnimationStateMachineKey
    {
        get => AnimationStateMachineKeySpecified ? _animationStateMachineKey : null;
        set
        {
            _animationStateMachineKey = value;
            AnimationStateMachineKeySpecified = true;
        }
    }

    /// <summary>Whether this placement explicitly supplies AnimationStateMachineKey.</summary>
    [JsonIgnore, System.ComponentModel.Browsable(false)]
    public bool AnimationStateMachineKeySpecified { get; set; }

    private string? _currentState;

    /// <summary>Overrides the initial state, including an explicit null.</summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Include)]
    public string? CurrentState
    {
        get => CurrentStateSpecified ? _currentState : null;
        set
        {
            _currentState = value;
            CurrentStateSpecified = true;
        }
    }

    /// <summary>Whether this placement explicitly supplies CurrentState.</summary>
    [JsonIgnore, System.ComponentModel.Browsable(false)]
    public bool CurrentStateSpecified { get; set; }

    /// <summary>Replaces local state names. An omitted list inherits, and an empty list clears them.</summary>
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public List<string>? ValidStates { get; set; }

    /// <summary>Overrides StartAnimation when supplied.</summary>
    public bool? StartAnimation { get; set; }

    private string? _collisionProfileName;

    /// <summary>Overrides CollisionProfileName, including an explicit null.</summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Include)]
    public string? CollisionProfileName
    {
        get => CollisionProfileNameSpecified ? _collisionProfileName : null;
        set
        {
            _collisionProfileName = value;
            CollisionProfileNameSpecified = true;
        }
    }

    /// <summary>Whether the placement explicitly supplies CollisionProfileName.</summary>
    [JsonIgnore, System.ComponentModel.Browsable(false)]
    public bool CollisionProfileNameSpecified { get; set; }

    private string? _navigationProfileName;

    /// <summary>Overrides the template's navigation profile. An explicit null selects the grid's own rules.</summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Include)]
    public string? NavigationProfileName
    {
        get => NavigationProfileNameSpecified ? _navigationProfileName : null;
        set
        {
            _navigationProfileName = value;
            NavigationProfileNameSpecified = true;
        }
    }

    /// <summary>Clear this flag to inherit the template's navigation profile again.</summary>
    [JsonIgnore, System.ComponentModel.Browsable(false)]
    public bool NavigationProfileNameSpecified { get; set; }

    private CollisionAdjust? _adjustCollisionArea;

    /// <summary>Overrides AdjustCollisionArea, including an explicit null.</summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Include)]
    public CollisionAdjust? AdjustCollisionArea
    {
        get => AdjustCollisionAreaSpecified ? _adjustCollisionArea : null;
        set
        {
            _adjustCollisionArea = value;
            AdjustCollisionAreaSpecified = true;
        }
    }

    /// <summary>Whether the placement explicitly supplies AdjustCollisionArea.</summary>
    [JsonIgnore, System.ComponentModel.Browsable(false)]
    public bool AdjustCollisionAreaSpecified { get; set; }

    /// <summary>Overrides AdjustCollisionAreaByFrame when supplied.</summary>
    public bool? AdjustCollisionAreaByFrame { get; set; }

    private TileCollisionType? _collisionType;

    /// <summary>Overrides CollisionType, including an explicit null.</summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Include)]
    public TileCollisionType? CollisionType
    {
        get => CollisionTypeSpecified ? _collisionType : null;
        set
        {
            _collisionType = value;
            CollisionTypeSpecified = true;
        }
    }

    /// <summary>Whether the placement explicitly supplies CollisionType.</summary>
    [JsonIgnore, System.ComponentModel.Browsable(false)]
    public bool CollisionTypeSpecified { get; set; }

    /// <summary>Overrides CollisionTypeByFrame when supplied.</summary>
    public bool? CollisionTypeByFrame { get; set; }

    private bool? _collisionsEnabled;

    /// <summary>Overrides CollisionsEnabled, including an explicit null.</summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Include)]
    public bool? CollisionsEnabled
    {
        get => CollisionsEnabledSpecified ? _collisionsEnabled : null;
        set
        {
            _collisionsEnabled = value;
            CollisionsEnabledSpecified = true;
        }
    }

    /// <summary>Whether the placement explicitly supplies CollisionsEnabled.</summary>
    [JsonIgnore, System.ComponentModel.Browsable(false)]
    public bool CollisionsEnabledSpecified { get; set; }

    /// <summary>Combines authored overrides and template defaults without changing either document.</summary>
    public SpriteConfigurationDefinition Apply(SpriteConfigurationDefinition defaults)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        var machine = AnimationStateMachineKeySpecified ? AnimationStateMachineKey :
            AnimationKey is not null ? null : defaults.AnimationStateMachineKey;
        var cycle = AnimationKeySpecified ? AnimationKey :
            AnimationStateMachineKey is not null ? null : defaults.AnimationKey;
        bool changedMachine = !StringComparer.OrdinalIgnoreCase.Equals(machine, defaults.AnimationStateMachineKey);
        var localStates = ValidStates ?? (changedMachine ? [] : defaults.ValidStates) ?? [];

        return new()
        {
            Frame = FrameSpecified ? Frame : defaults.Frame,
            RenderSize = RenderSize ?? defaults.RenderSize,
            Visible = Visible ?? defaults.Visible,
            ZOrder = ZOrder ?? defaults.ZOrder,
            Rotation = Rotation ?? defaults.Rotation,
            HorizAlign = HorizAlign ?? defaults.HorizAlign,
            VertAlign = VertAlign ?? defaults.VertAlign,
            NudgeX = NudgeX ?? defaults.NudgeX,
            NudgeY = NudgeY ?? defaults.NudgeY,
            EnableFog = EnableFog ?? defaults.EnableFog,
            AnimationKey = cycle,
            AnimationStateMachineKey = machine,
            ValidStates = [.. localStates],
            CurrentState = CurrentStateSpecified ? CurrentState :
                changedMachine || ValidStates is not null ? null : defaults.CurrentState,
            StartAnimation = StartAnimation ?? (defaults.StartAnimation && !(changedMachine && machine is null && cycle is null)),
            CollisionProfileName = CollisionProfileNameSpecified ? CollisionProfileName : defaults.CollisionProfileName,
            NavigationProfileName = NavigationProfileNameSpecified ? NavigationProfileName : defaults.NavigationProfileName,
            AdjustCollisionArea = AdjustCollisionAreaSpecified ? AdjustCollisionArea : defaults.AdjustCollisionArea,
            AdjustCollisionAreaByFrame = AdjustCollisionAreaByFrame ?? defaults.AdjustCollisionAreaByFrame,
            CollisionType = CollisionTypeSpecified ? CollisionType : defaults.CollisionType,
            CollisionTypeByFrame = CollisionTypeByFrame ?? defaults.CollisionTypeByFrame,
            CollisionsEnabled = CollisionsEnabledSpecified ? CollisionsEnabled : defaults.CollisionsEnabled
        };
    }
}
