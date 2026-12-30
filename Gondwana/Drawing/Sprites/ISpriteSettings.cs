using System.Drawing;
using Gondwana.Physics.Collisions;

namespace Gondwana.Drawing.Sprites;

/// <summary>Initial values consumed by the sprite creation path after artwork has been resolved.</summary>
internal interface ISpriteSettings
{
    Size RenderSize { get; }
    bool Visible { get; }
    int ZOrder { get; }
    float Rotation { get; }
    HorizontalAlignment HorizAlign { get; }
    VerticalAlignment VertAlign { get; }
    int NudgeX { get; }
    int NudgeY { get; }
    bool EnableFog { get; }
    string? AnimationKey { get; }
    string? AnimationStateMachineKey { get; }
    List<string> ValidStates { get; }
    string? CurrentState { get; }
    bool StartAnimation { get; }
    string? CollisionProfileName { get; }
    string? NavigationProfileName { get; }
    CollisionAdjust? AdjustCollisionArea { get; }
    bool AdjustCollisionAreaByFrame { get; }
    TileCollisionType? CollisionType { get; }
    bool CollisionTypeByFrame { get; }
    bool? CollisionsEnabled { get; }
}
