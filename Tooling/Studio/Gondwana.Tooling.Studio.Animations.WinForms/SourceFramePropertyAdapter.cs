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

    [Category("Coordinates (read only)"), Description("Zero-based frame index, reading left to right and then top to bottom within the GTS region.")]
    public long Index { get; }

    [Category(" Definition"), Description("Logical name of the source tilesheet. Edit source values in the GTS editor.")]
    public string Tilesheet => _sheet.Name;

    [Category(" Region"), Description("GTS region supplying the frame's geometry and default collision settings.")]
    public string Region => _region.Name;

    [Category("Coordinates (read only)"), Description("Zero-based frame column within the region.")]
    public int Column { get; }

    [Category("Coordinates (read only)"), Description("Zero-based frame row within the region.")]
    public int Row { get; }

    [Category("Geometry"), Description("Frame origin in source-image pixels, including the region offset, margin and padding.")]
    public SourceFramePropertyValue Position => new(
        $"{_bounds.X}, {_bounds.Y}",
        ("X", _bounds.X, "Horizontal frame origin in source-image pixels."),
        ("Y", _bounds.Y, "Vertical frame origin in source-image pixels."));

    [Category("Geometry"), Description("Frame width and height inherited from the GTS region, in source-image pixels.")]
    public SourceFramePropertyValue Size => new(
        $"{_bounds.Width} × {_bounds.Height}",
        ("Width", _bounds.Width, "Frame width in source-image pixels."),
        ("Height", _bounds.Height, "Frame height in source-image pixels."));

    [Category("Geometry"), DisplayName("Region bounds"), Description("Region X, Y, width and height in source-image pixels.")]
    public SourceFramePropertyValue RegionBounds => new(
        $"{_region.Area.X}, {_region.Area.Y}, {_region.Area.Width}, {_region.Area.Height}",
        ("X", _region.Area.X, "Horizontal region origin in source-image pixels."),
        ("Y", _region.Area.Y, "Vertical region origin in source-image pixels."),
        ("Width", _region.Area.Width, "Region width in source-image pixels."),
        ("Height", _region.Area.Height, "Region height in source-image pixels."));

    [Category("Geometry"), DisplayName("Region margin"), Description("Unused border around the region's frame grid, in pixels.")]
    public SourceFramePropertyValue RegionMargin => Edges(_region.RegionMargin);

    [Category("Geometry"), DisplayName("Tile padding"), Description("Unused space surrounding each frame in source-image pixels.")]
    public SourceFramePropertyValue TilePadding => Edges(_region.TilePadding);

    [Category("Geometry"), Description("Artwork extending beyond the logical tile footprint, inherited from the GTS region.")]
    public SourceFramePropertyValue Overhang => Edges(_region.Overhang);

    [Category("Collision"), DisplayName("Collision type"), Description("Effective GTS collision type; an explicit frame value of None overrides the region default.")]
    public TileCollisionType CollisionType => _frame?.CollisionType ?? _region.CollisionType;

    [Category("Collision"), DisplayName("Type source"), Description("Whether collision type comes from the region default or an explicit GTS frame override.")]
    public string CollisionTypeSource => _frame?.CollisionType is null ? "Region default" : "Frame override";

    [Category("Collision"), DisplayName("Collision adjust"), Description("Effective edge insets in pixels. Positive values shrink the collision box; negative values expand it.")]
    public SourceFramePropertyValue CollisionAdjust
    {
        get
        {
            var adjust = _frame?.CollisionAdjust ?? _region.CollisionAdjust;
            return new(
                $"L {adjust.Left}, T {adjust.Top}, R {adjust.Right}, B {adjust.Bottom}",
                ("Top", adjust.Top, "Top collision inset in pixels; positive shrinks and negative expands the bounds."),
                ("Right", adjust.Right, "Right collision inset in pixels; positive shrinks and negative expands the bounds."),
                ("Bottom", adjust.Bottom, "Bottom collision inset in pixels; positive shrinks and negative expands the bounds."),
                ("Left", adjust.Left, "Left collision inset in pixels; positive shrinks and negative expands the bounds."));
        }
    }

    [Category("Collision"), DisplayName("Adjust source"), Description("Collision adjustment inherits independently of collision type.")]
    public string CollisionAdjustSource => _frame?.CollisionAdjust is null ? "Region default" : "Frame override";

    [Category("Mask"), DisplayName("Color mask"), Description("RGBA mask color and tolerance inherited from the GTS image configuration and applied to previews.")]
    public SourceFramePropertyValue ColorMask => _sheet.Mask is { } mask
        ? new(
            $"RGBA {mask.Red}, {mask.Green}, {mask.Blue}, {mask.Alpha}; tolerance {mask.Tolerance}",
            ("Color", new SourceFramePropertyValue(
                $"{mask.Red}, {mask.Green}, {mask.Blue}, {mask.Alpha}",
                ("Red", mask.Red, "Red mask component (0 to 255)."),
                ("Green", mask.Green, "Green mask component (0 to 255)."),
                ("Blue", mask.Blue, "Blue mask component (0 to 255)."),
                ("Alpha", mask.Alpha, "Stored alpha mask component (0 to 255); runtime matching uses RGB.")),
                "RGBA color inherited from the GTS mask settings."),
            ("Tolerance", mask.Tolerance, "Maximum difference per RGB component allowed when matching the mask color."))
        : new("None");

    [Category(" Definition"), DisplayName("Premultiply alpha"), Description("Whether the GTS requests premultiplied alpha when loading the image.")]
    public bool PremultiplyAlpha => _sheet.PremultiplyAlpha;

    private static SourceFramePropertyValue Edges(Spacing spacing) => new(
        $"L {spacing.Left}, T {spacing.Top}, R {spacing.Right}, B {spacing.Bottom}",
        ("Top", spacing.Top, "Top edge in source-image pixels."),
        ("Right", spacing.Right, "Right edge in source-image pixels."),
        ("Bottom", spacing.Bottom, "Bottom edge in source-image pixels."),
        ("Left", spacing.Left, "Left edge in source-image pixels."));
}
