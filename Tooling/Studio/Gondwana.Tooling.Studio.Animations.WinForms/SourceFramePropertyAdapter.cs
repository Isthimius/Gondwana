using System.ComponentModel;
using Gondwana.Drawing;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Physics.Collisions;
using Gondwana.Tooling.Animations.Editing;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

/// <summary>Read-only values from the selected GTS frame, including independent collision overrides.</summary>
internal sealed class SourceFramePropertyAdapter
{
    private readonly TilesheetDefinition _sheet;
    private readonly TilesheetRegionDefinition _region;
    private readonly TilesheetFrameDefinition? _frame;
    private readonly Rectangle _bounds;

    public SourceFramePropertyAdapter(TilesheetDefinition sheet, TilesheetRegionDefinition region, int x, int y)
    {
        _sheet = sheet;
        _region = region;
        _frame = region.Frames.FirstOrDefault(frame => frame.XTile == x && frame.YTile == y);
        _bounds = TilesheetSource.FrameBounds(region, x, y);
        Column = x;
        Row = y;
        Index = y * TilesheetDefinitionValidator.GridSize(region).Columns + x;
    }

    [Category("Frame"), Description("Zero-based frame index, reading left to right and then top to bottom within the GTS region.")]
    public long Index { get; }

    [Category("Frame"), Description("Logical name of the source tilesheet. Edit source values in the GTS editor.")]
    public string Tilesheet => _sheet.Name;

    [Category("Frame"), Description("GTS region supplying the frame's geometry and default collision settings.")]
    public string Region => _region.Name;

    [Category("Frame"), Description("Zero-based frame column within the region.")]
    public int Column { get; }

    [Category("Frame"), Description("Zero-based frame row within the region.")]
    public int Row { get; }

    [Category("Frame"), Description("Frame origin in source-image pixels, including the region offset, margin and padding.")]
    public string Position => $"{_bounds.X}, {_bounds.Y}";

    [Category("Frame"), Description("Frame width and height inherited from the GTS region, in source-image pixels.")]
    public string Size => $"{_bounds.Width} × {_bounds.Height}";

    [Category("Region geometry"), DisplayName("Region bounds"), Description("Region X, Y, width and height in source-image pixels.")]
    public string RegionBounds => $"{_region.Area.X}, {_region.Area.Y}, {_region.Area.Width}, {_region.Area.Height}";

    [Category("Region geometry"), DisplayName("Region margin"), Description("Unused border around the region's frame grid, in pixels.")]
    public string RegionMargin => Edges(_region.RegionMargin);

    [Category("Region geometry"), DisplayName("Tile padding"), Description("Unused space surrounding each frame in source-image pixels.")]
    public string TilePadding => Edges(_region.TilePadding);

    [Category("Region geometry"), Description("Artwork extending beyond the logical tile footprint, inherited from the GTS region.")]
    public string Overhang => Edges(_region.Overhang);

    [Category("Collision"), DisplayName("Collision type"), Description("Effective GTS collision type; an explicit frame value of None overrides the region default.")]
    public TileCollisionType CollisionType => _frame?.CollisionType ?? _region.CollisionType;

    [Category("Collision"), DisplayName("Type source"), Description("Whether collision type comes from the region default or an explicit GTS frame override.")]
    public string CollisionTypeSource => _frame?.CollisionType is null ? "Region default" : "Frame override";

    [Category("Collision"), DisplayName("Collision adjust"), Description("Effective edge insets in pixels. Positive values shrink the collision box; negative values expand it.")]
    public string CollisionAdjust
    {
        get
        {
            var adjust = _frame?.CollisionAdjust ?? _region.CollisionAdjust;
            return $"L {adjust.Left}, T {adjust.Top}, R {adjust.Right}, B {adjust.Bottom}";
        }
    }

    [Category("Collision"), DisplayName("Adjust source"), Description("Collision adjustment inherits independently of collision type.")]
    public string CollisionAdjustSource => _frame?.CollisionAdjust is null ? "Region default" : "Frame override";

    [Category("Image"), DisplayName("Color mask"), Description("RGBA mask color and tolerance inherited from the GTS image configuration and applied to previews.")]
    public string ColorMask => _sheet.Mask is { } mask
        ? $"RGBA {mask.Red}, {mask.Green}, {mask.Blue}, {mask.Alpha}; tolerance {mask.Tolerance}"
        : "None";

    [Category("Image"), DisplayName("Premultiply alpha"), Description("Whether the GTS requests premultiplied alpha when loading the image.")]
    public bool PremultiplyAlpha => _sheet.PremultiplyAlpha;

    private static string Edges(Spacing spacing) =>
        $"L {spacing.Left}, T {spacing.Top}, R {spacing.Right}, B {spacing.Bottom}";
}
