namespace Gondwana.Tooling.Studio.Shared.WinForms;

internal enum OverlayKind
{
    /// <summary>Outlines of all tilesheet regions.</summary>
    Regions,

    /// <summary>Outline of the selected tilesheet region.</summary>
    SelectedRegion,

    /// <summary>Frame grid outlines.</summary>
    Frames,

    /// <summary>Outline of the selected frame.</summary>
    SelectedFrame,

    /// <summary>Region margins around the frame grid.</summary>
    Margin,

    /// <summary>Padding between frame cells.</summary>
    Padding,

    /// <summary>Logical tile footprint inside the frame, excluding overhanging artwork.</summary>
    Overhang,

    /// <summary>Effective collision-area outlines.</summary>
    Collision,

    /// <summary>Projected layer origin.</summary>
    Origin,

    /// <summary>Sprite placement anchor.</summary>
    Anchor
}
