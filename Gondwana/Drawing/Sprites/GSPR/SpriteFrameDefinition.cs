using Gondwana.Drawing.Tilesheets;

namespace Gondwana.Drawing.Sprites.GSPR;

/// <summary>
/// Stores a lightweight reference to one frame in a registered tilesheet.
/// </summary>
[Newtonsoft.Json.JsonObject]
[System.ComponentModel.TypeConverter(typeof(System.ComponentModel.ExpandableObjectConverter))]
public sealed record SpriteFrameDefinition
{
    /// <summary>
    /// Gets or sets the logical tilesheet name.
    /// </summary>
    public string Tilesheet { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the tilesheet region name.
    /// </summary>
    public string RegionName { get; set; } = TilesheetRegion.DefaultRegionName;

    /// <summary>
    /// Gets or sets the zero-based frame column.
    /// </summary>
    public int XTile { get; set; }

    /// <summary>
    /// Gets or sets the zero-based frame row.
    /// </summary>
    public int YTile { get; set; }

    internal static SpriteFrameDefinition? Capture(Frame frame) => frame.Tilesheet is null
        ? null
        : new()
        {
            Tilesheet = frame.Tilesheet.Name,
            RegionName = frame.RegionName,
            XTile = frame.XTile,
            YTile = frame.YTile
        };

    internal Frame Resolve()
    {
        var sheet = TilesheetRegistry.Instance.GetOrNull(Tilesheet)
                    ?? throw new InvalidDataException($"Sprite tilesheet '{Tilesheet}' is not registered.");

        var region = sheet.GetRegion(RegionName)
                     ?? throw new InvalidDataException($"Sprite region '{RegionName}' is missing on '{Tilesheet}'.");

        if (XTile < 0 || YTile < 0 || XTile >= region.Columns || YTile >= region.Rows)
            throw new InvalidDataException($"Sprite frame ({XTile}, {YTile}) is outside region '{RegionName}' on '{Tilesheet}'.");

        return sheet.GetFrame(RegionName, XTile, YTile);
    }
}
