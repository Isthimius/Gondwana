using System.Collections;
using System.ComponentModel;
using System.Globalization;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Physics.Collisions;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>Supplies frame choices from the selected placement's exact GSPR template sources.</summary>
internal interface ISpritePlacementVisualSource
{
    bool IsCurrent(SpritePlacementProperties properties);
    ThumbnailChoices Frames(SpritePlacementProperties properties, SpriteFrameDefinition? current);
    FramePreview? FramePreview(SpritePlacementProperties properties, SpriteFrameDefinition? frame);
    CollisionAdjust? FrameInsets(SpritePlacementProperties properties);
}

/// <summary>Renders a frame's logical address while making every expanded field read-only.</summary>
internal sealed class SpritePlacementFrameConverter : ExpandableObjectConverter
{
    internal static string FrameText(SpriteFrameDefinition? frame) => frame is null
        ? "(none)"
        : $"{frame.Tilesheet}:{frame.RegionName} ({frame.XTile},{frame.YTile})";

    public override bool GetPropertiesSupported(ITypeDescriptorContext? context) => true;

    public override PropertyDescriptorCollection GetProperties(
        ITypeDescriptorContext? context,
        object? value,
        Attribute[]? attributes) =>
        new(
            TypeDescriptor.GetProperties(typeof(SpriteFrameDefinition))
                .Cast<PropertyDescriptor>()
                .Select(property => TypeDescriptor.CreateProperty(
                    typeof(SpriteFrameDefinition),
                    property,
                    ReadOnlyAttribute.Yes,
                    new DescriptionAttribute(property.Name switch
                    {
                        nameof(SpriteFrameDefinition.Tilesheet) =>
                            "Logical GTS tilesheet name supplying the selected frame. Read-only; use the Frame dropdown to choose another.",
                        nameof(SpriteFrameDefinition.RegionName) =>
                            "Named GTS region containing the selected frame. Read-only; choose a different frame through the Frame dropdown.",
                        nameof(SpriteFrameDefinition.XTile) =>
                            "Zero-based column of the selected frame within its GTS region. Read-only; use the Frame dropdown to change it.",
                        nameof(SpriteFrameDefinition.YTile) =>
                            "Zero-based row of the selected frame within its GTS region. Read-only; use the Frame dropdown to change it.",
                        _ => property.Description
                    })))
                .ToArray(),
            readOnly: true);

    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
        destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

    public override object? ConvertTo(
        ITypeDescriptorContext? context,
        CultureInfo? culture,
        object? value,
        Type destinationType) =>
        destinationType == typeof(string)
            ? FrameText(value as SpriteFrameDefinition)
            : base.ConvertTo(context, culture, value, destinationType);
}

/// <summary>Preserves the native Size editor while describing its expanded dimensions.</summary>
internal sealed class SpritePlacementRenderSizeConverter : SizeConverter
{
    public override PropertyDescriptorCollection GetProperties(
        ITypeDescriptorContext? context,
        object? value,
        Attribute[]? attributes)
    {
        var properties = TypeDescriptor.GetProperties(typeof(Size), attributes);

        return new PropertyDescriptorCollection(
        [
            TypeDescriptor.CreateProperty(
                typeof(Size),
                properties[nameof(Size.Width)]!,
                new DescriptionAttribute(
                    "Rendered sprite width in pixels. When both width and height are zero, the engine uses automatic sprite sizing."),
                NotifyParentPropertyAttribute.Yes),
            TypeDescriptor.CreateProperty(
                typeof(Size),
                properties[nameof(Size.Height)]!,
                new DescriptionAttribute(
                    "Rendered sprite height in pixels. When both height and width are zero, the engine uses automatic sprite sizing."),
                NotifyParentPropertyAttribute.Yes)
        ], readOnly: true);
    }
}

/// <summary>A thumbnail grid indexed without allocating a model object per frame.</summary>
internal sealed class SpritePlacementFrameChoices : ThumbnailChoices
{
    private sealed record Group(SpriteTilesheetSource Source, TilesheetRegionDefinition Region);

    private readonly ThumbnailGridIndex<Group> _grid;
    private readonly SpriteFrameDefinition? _unavailable;

    internal override int Count => _grid.Count + 1 + (_unavailable is null ? 0 : 1) +
                                  (_grid.Truncated ? 1 : 0);

    internal SpritePlacementFrameChoices(
        IEnumerable<SpriteTilesheetSource> sources,
        SpriteFrameDefinition? current)
    {
        _grid = new ThumbnailGridIndex<Group>(Grids(sources));

        if (current is not null && FindFrame(current) < 0)
            _unavailable = current with { };
    }

    private static IEnumerable<(Group Group, long Columns, long Rows)> Grids(
        IEnumerable<SpriteTilesheetSource> sources)
    {
        foreach (var source in sources)
        {
            foreach (var region in source.Definition.Regions)
            {
                if (string.IsNullOrWhiteSpace(source.Definition.Name) || string.IsNullOrWhiteSpace(region.Name) ||
                    !ReferenceEquals(region, source.Definition.Regions.FirstOrDefault(candidate =>
                        string.Equals(candidate.Name, region.Name, StringComparison.OrdinalIgnoreCase))))
                    continue;

                var (columns, rows) = TilesheetDefinitionValidator.GridSize(region);
                yield return (new Group(source, region), columns, rows);
            }
        }
    }

    internal override ThumbnailChoice this[int index]
    {
        get
        {
            if (index == 0)
                return new(null, "(none)", null);

            if (index == _grid.Count + 1 && _unavailable is not null)
                return new(_unavailable, SpritePlacementFrameConverter.FrameText(_unavailable) + " (unavailable)",
                    null, CanSelect: false);

            if (_grid.Truncated && index == Count - 1)
                return new(null, "Additional frames exceed the dropdown limit.", null, CanSelect: false);

            var (group, x, y) = _grid[index - 1];
            var frame = group.Source.CreateFrame(group.Region, x, y);
            var source = group.Source.Resource;
            string name = source.EntryName is { } entry
                ? $"{Path.GetFileName(source.Path)}/{entry}"
                : Path.GetFileName(source.Path);

            return new(frame, SpritePlacementFrameConverter.FrameText(frame) + " — " + name,
                Preview(group.Source, frame));
        }
    }

    internal override int IndexOf(object? value) => value switch
    {
        null => 0,
        SpriteFrameDefinition frame when _unavailable is not null && Same(frame, _unavailable) => _grid.Count + 1,
        SpriteFrameDefinition frame => FindFrame(frame),
        _ => -1
    };

    private static bool Same(SpriteFrameDefinition left, SpriteFrameDefinition right) =>
        string.Equals(left.Tilesheet, right.Tilesheet, StringComparison.Ordinal) &&
        string.Equals(left.RegionName, right.RegionName, StringComparison.OrdinalIgnoreCase) &&
        left.XTile == right.XTile && left.YTile == right.YTile;

    private int FindFrame(SpriteFrameDefinition frame)
    {
        int index = _grid.FindIndex(group =>
                string.Equals(group.Source.Definition.Name, frame.Tilesheet, StringComparison.Ordinal) &&
                string.Equals(group.Region.Name, frame.RegionName, StringComparison.OrdinalIgnoreCase),
            frame.XTile, frame.YTile);

        return index < 0 ? -1 : index + 1;
    }

    internal static FramePreview? Preview(SpriteTilesheetSource? source, SpriteFrameDefinition? frame)
    {
        try
        {
            return source?.Image is { } image && frame is not null &&
                   source.TryResolve(frame, out _, out var bounds) && bounds.Width > 0 && bounds.Height > 0 &&
                   new Rectangle(Point.Empty, image.Size).Contains(bounds)
                ? new FramePreview(image, bounds)
                : null;
        }
        catch (OverflowException)
        {
            return null;
        }
    }
}

/// <summary>Expands collision insets into editable edges, locking them when frame-driven.</summary>
internal sealed class SpritePlacementCollisionInsetsConverter : ExpandableObjectConverter
{
    private static readonly string[] Edges = ["Top", "Right", "Bottom", "Left"];

    private static bool IsLocked(ITypeDescriptorContext? context) =>
        context?.PropertyDescriptor?.IsReadOnly == true ||
        context?.Instance is SpritePlacementProperties { AdjustCollisionAreaByFrame: true };

    public override bool GetPropertiesSupported(ITypeDescriptorContext? context) => true;

    public override PropertyDescriptorCollection GetProperties(
        ITypeDescriptorContext? context,
        object? value,
        Attribute[]? attributes)
    {
        bool locked = IsLocked(context);
        var properties = TypeDescriptor.GetProperties(typeof(CollisionAdjust));

        return new PropertyDescriptorCollection(
            Edges.Select(edge => TypeDescriptor.CreateProperty(
                typeof(CollisionAdjust),
                properties[edge]!,
                new DescriptionAttribute(
                    $"Collision-box inset on the {edge.ToLowerInvariant()} edge in pixels; positive shrinks, negative expands."),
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

            if (context?.Instance is SpritePlacementProperties { AdjustCollisionAreaByFrame: true })
                return $"Follow frame ({edges})";

            // Plain numbers remain directly editable; inheritance is indicated by
            // PropertyGrid styling and Reset to template, not text in the value.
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

        string[] parts = text.Split(',', StringSplitOptions.TrimEntries);

        if (parts.Length != 4)
            throw new FormatException("Specify Top, Right, Bottom, Left as four comma-separated integers.");

        var edges = new int[4];

        for (int index = 0; index < edges.Length; index++)
        {
            if (!int.TryParse(parts[index], NumberStyles.Integer, culture ?? CultureInfo.CurrentCulture,
                    out edges[index]))
                throw new FormatException("Specify Top, Right, Bottom, Left as four comma-separated integers.");
        }

        return new CollisionAdjust(edges[0], edges[2], edges[3], edges[1]);
    }
}
