using System.ComponentModel;
using Gondwana.Drawing;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Physics.Collisions;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

public sealed partial class AnimationEditorTests
{
    /// <summary>Grouping retains every inherited field and keeps source and collision provenance explicit.</summary>
    [Fact]
    public void SourceFrameMetadataRetainsAllFieldsInGtsStyleCategories()
    {
        var sheet = FrameMetadataSheet();
        var adapter = new SourceFramePropertyAdapter(sheet, sheet.Regions[0], 1, 1);
        var properties = TypeDescriptor.GetProperties(adapter).Cast<PropertyDescriptor>().ToArray();
        var expected = new Dictionary<string, string>
        {
            ["Tilesheet"] = "Definition",
            ["PremultiplyAlpha"] = "Definition",
            ["Region"] = "Region",
            ["Index"] = "Coordinates (read only)",
            ["Column"] = "Coordinates (read only)",
            ["Row"] = "Coordinates (read only)",
            ["Position"] = "Geometry",
            ["Size"] = "Geometry",
            ["RegionBounds"] = "Geometry",
            ["RegionMargin"] = "Geometry",
            ["TilePadding"] = "Geometry",
            ["Overhang"] = "Geometry",
            ["CollisionType"] = "Collision",
            ["CollisionTypeSource"] = "Collision",
            ["CollisionAdjust"] = "Collision",
            ["CollisionAdjustSource"] = "Collision",
            ["ColorMask"] = "Mask"
        };

        Assert.Equal(expected.Keys.Order(), properties.Select(property => property.Name).Order());

        foreach (var property in properties)
        {
            Assert.Equal(expected[property.Name], property.Category.Trim());
            Assert.True(property.IsReadOnly);
            Assert.False(string.IsNullOrWhiteSpace(property.Description));
        }

        Assert.Equal("sheet", adapter.Tilesheet);
        Assert.Equal("terrain", adapter.Region);
        Assert.Equal((5L, 1, 1), (adapter.Index, adapter.Column, adapter.Row));
        Assert.True(adapter.PremultiplyAlpha);
        Assert.Equal(TileCollisionType.None, adapter.CollisionType);
        Assert.Equal("Frame override", adapter.CollisionTypeSource);
        Assert.Equal("Region default", adapter.CollisionAdjustSource);
        Assert.Equal("35, 48", adapter.Position.ToString());
        Assert.Equal("16 × 16", adapter.Size.ToString());
        Assert.Equal("10, 20, 100, 100", adapter.RegionBounds.ToString());
        Assert.Equal("L 4, T 6, R 4, B 6", adapter.RegionMargin.ToString());
        Assert.Equal("L 1, T 2, R 3, B 2", adapter.TilePadding.ToString());
        Assert.Equal("L 0, T 4, R 0, B 0", adapter.Overhang.ToString());
        Assert.Equal("L 3, T 1, R 4, B 2", adapter.CollisionAdjust.ToString());
        Assert.Equal("RGBA 9, 8, 7, 6; tolerance 5", adapter.ColorMask.ToString());
    }

    /// <summary>All expanded geometry, edge, and RGBA values are immutable even when a descriptor is asked to write.</summary>
    [Fact]
    public void SourceFrameMetadataExpandsOnlyReadOnlyChildrenWithoutMutatingTheSource()
    {
        var sheet = FrameMetadataSheet();
        var adapter = new SourceFramePropertyAdapter(sheet, sheet.Regions[0], 1, 1);
        string before = TilesheetDefinitionSerializer.Instance.ToJson(sheet);
        AssertMetadataChildren(adapter.Position, ("X", 35), ("Y", 48));
        AssertMetadataChildren(adapter.Size, ("Width", 16), ("Height", 16));
        AssertMetadataChildren(adapter.RegionBounds, ("X", 10), ("Y", 20), ("Width", 100), ("Height", 100));
        AssertMetadataChildren(adapter.RegionMargin, ("Top", 6), ("Right", 4), ("Bottom", 6), ("Left", 4));
        AssertMetadataChildren(adapter.TilePadding, ("Top", 2), ("Right", 3), ("Bottom", 2), ("Left", 1));
        AssertMetadataChildren(adapter.Overhang, ("Top", 4), ("Right", 0), ("Bottom", 0), ("Left", 0));
        AssertMetadataChildren(adapter.CollisionAdjust, ("Top", 1), ("Right", 4), ("Bottom", 2), ("Left", 3));
        var mask = adapter.ColorMask;
        var maskProperties = TypeDescriptor.GetProperties(mask);
        Assert.Equal(new[] { "Color", "Tolerance" }, maskProperties.Cast<PropertyDescriptor>().Select(property => property.Name));
        Assert.Equal((byte)5, maskProperties["Tolerance"]!.GetValue(mask));
        var color = Assert.IsType<SourceFramePropertyValue>(maskProperties["Color"]!.GetValue(mask));
        AssertMetadataChildren(color, ("Red", (byte)9), ("Green", (byte)8), ("Blue", (byte)7), ("Alpha", (byte)6));

        foreach (var property in TypeDescriptor.GetProperties(adapter).Cast<PropertyDescriptor>())
        {
            if (property.GetValue(adapter) is SourceFramePropertyValue metadata)
                AssertReadOnlyMetadata(metadata);
        }

        Assert.Equal(before, TilesheetDefinitionSerializer.Instance.ToJson(sheet));
        var overrideAdapter = new SourceFramePropertyAdapter(sheet, sheet.Regions[0], 2, 1);
        AssertMetadataChildren(overrideAdapter.CollisionAdjust, ("Top", 0), ("Right", 0), ("Bottom", 0), ("Left", 0));
        Assert.Equal("Region default", overrideAdapter.CollisionTypeSource);
        Assert.Equal("Frame override", overrideAdapter.CollisionAdjustSource);

        sheet.Mask = null;
        var noMask = adapter.ColorMask;
        Assert.Equal("None", noMask.ToString());
        Assert.Empty(TypeDescriptor.GetProperties(noMask).Cast<PropertyDescriptor>());
    }

    private static TilesheetDefinition FrameMetadataSheet() => new()
    {
        Name = "sheet",
        PremultiplyAlpha = true,
        Mask = new() { Red = 9, Green = 8, Blue = 7, Alpha = 6, Tolerance = 5 },
        Regions =
        [
            new()
            {
                Name = "terrain",
                Area = new Rectangle(10, 20, 100, 100),
                TileSize = new Size(16, 16),
                TilePadding = new Spacing(1, 2, 3, 2),
                RegionMargin = new Spacing(4, 6, 4, 6),
                Overhang = new Spacing(0, 4, 0, 0),
                CollisionType = TileCollisionType.Blocking,
                CollisionAdjust = new CollisionAdjust(1, 2, 3, 4),
                Frames =
                [
                    new() { XTile = 1, YTile = 1, CollisionType = TileCollisionType.None },
                    new() { XTile = 2, YTile = 1, CollisionAdjust = CollisionAdjust.None }
                ]
            }
        ]
    };

    private static void AssertMetadataChildren(SourceFramePropertyValue value, params (string Name, object Value)[] expected)
    {
        var converter = TypeDescriptor.GetConverter(value);
        Assert.True(converter.GetPropertiesSupported());
        Assert.False(converter.GetCreateInstanceSupported());
        Assert.Equal(value.ToString(), converter.ConvertToString(value));
        var properties = Assert.IsType<PropertyDescriptorCollection>(converter.GetProperties(value));
        Assert.Equal(expected.Select(item => item.Name), properties.Cast<PropertyDescriptor>().Select(property => property.Name));

        foreach (var item in expected)
            Assert.Equal(item.Value, properties[item.Name]!.GetValue(value));
    }

    private static void AssertReadOnlyMetadata(SourceFramePropertyValue value)
    {
        foreach (PropertyDescriptor property in TypeDescriptor.GetProperties(value))
        {
            Assert.True(property.IsReadOnly);
            Assert.False(property.CanResetValue(value));
            Assert.False(property.ShouldSerializeValue(value));
            Assert.False(string.IsNullOrWhiteSpace(property.Description));
            object? original = property.GetValue(value);
            property.SetValue(value, null);
            property.ResetValue(value);
            Assert.Equal(original, property.GetValue(value));

            if (original is SourceFramePropertyValue child)
                AssertReadOnlyMetadata(child);
        }
    }
}
