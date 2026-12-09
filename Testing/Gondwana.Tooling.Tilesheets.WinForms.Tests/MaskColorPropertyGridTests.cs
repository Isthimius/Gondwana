using System.Drawing.Design;
using Gondwana.Tooling.Studio.Tilesheets.WinForms.Editing;

namespace Gondwana.Tooling.Studio.Tilesheets.WinForms.Tests;

public sealed partial class EditorInteractionTests
{
    [Fact]
    public void MaskEyedropper_StaysInsideColorRowWithoutReplacingItsEditor() => RunSta(() =>
    {
        using var document = TilesheetDocument.Create(Path.GetTempPath());
        document.Definition.Mask = new();
        bool wasDirty = document.IsDirty;
        using var form = new Form { ClientSize = new Size(520, 650), ShowInTaskbar = false, Opacity = 0 };
        using var grid = new MaskColorPropertyGrid
        {
            SelectedObject = PropertyFields.Definition(document, document.MarkChanged),
            CanPickMaskColor = true
        };

        form.Controls.Add(grid);
        form.Show();
        Application.DoEvents();
        var color = Items(grid).Single(item => item.PropertyDescriptor?.Name == "Color");
        grid.SelectedGridItem = color;
        Application.DoEvents();
        grid.RefreshPickButton();
        Assert.NotNull(color.PropertyDescriptor!.GetEditor(typeof(UITypeEditor)));
        AssertEyedropperAligned(grid);
        Assert.NotNull(grid.PickButton.Image);
        Assert.Equal("PickMaskColor", grid.PickButton.Name);
        Assert.Contains("Preview", grid.PickButton.AccessibleName);

        int clicks = 0;
        grid.PickMaskColorRequested += (_, _) => clicks++;
        grid.PickButton.PerformClick();
        Assert.Equal(1, clicks);
        Assert.Equal(wasDirty, document.IsDirty);
        Assert.False(document.History.CanUndo);
        grid.CanPickMaskColor = false;
        grid.PickButton.PerformClick();
        Assert.Equal(1, clicks);
        grid.CanPickMaskColor = true;

        var mask = Items(grid).Single(item => item.GridItemType == GridItemType.Category && item.Label == "Mask");
        mask.Expanded = false;
        Application.DoEvents();
        grid.RefreshPickButton();
        Assert.False(grid.PickButton.Visible);
        mask.Expanded = true;
        grid.SelectedGridItem = color;
        form.ClientSize = new Size(360, 440);
        Application.DoEvents();
        grid.RefreshPickButton();
        AssertEyedropperAligned(grid);

        var table = grid.Controls.Cast<Control>().Single(control => control.AccessibilityObject.Role == AccessibleRole.Table);
        int tableWidth = table.Width;
        int previousButtonLeft = grid.PickButton.Left;
        int divider = (int)table.GetType().GetProperty("LabelWidth")!.GetValue(table)!;
        table.GetType().GetMethod("MoveSplitterTo", PrivateInstance)!.Invoke(table, [divider + 30]);
        Application.DoEvents();
        grid.RefreshPickButton();
        AssertEyedropperAligned(grid);
        Assert.True(grid.PickButton.Left > previousButtonLeft);
        Assert.Equal(tableWidth, table.Width);

        document.Definition.Mask = null;
        grid.SelectedObject = PropertyFields.Definition(document, document.MarkChanged);
        Application.DoEvents();
        grid.RefreshPickButton();
        Assert.False(grid.PickButton.Visible);
        Assert.Equal(tableWidth, table.Width);
    });

    [Fact]
    public void MaskEyedropper_HidesWhenColorScrollsOutOfViewAndReturnsWithTheRow() => RunSta(() =>
    {
        var fields = new PropertyFields();
        fields.Add("Color", "Mask", () => new PropertyFields.MaskRgba(255, 0, 0, 255), _ => { }, "Mask color.");

        for (int index = 0; index < 30; index++)
        {
            int value = index;
            fields.Add($"Value {index:D2}", "Other", () => value, description: "Scrollable property.");
        }

        using var form = new Form { ClientSize = new Size(400, 240), ShowInTaskbar = false, Opacity = 0 };
        using var grid = new MaskColorPropertyGrid { SelectedObject = fields, CanPickMaskColor = true };
        form.Controls.Add(grid);
        form.Show();
        Application.DoEvents();
        var color = Items(grid).Single(item => item.PropertyDescriptor?.Name == "Color");
        grid.SelectedGridItem = color;
        Application.DoEvents();
        grid.RefreshPickButton();
        AssertEyedropperAligned(grid);

        grid.SelectedGridItem = Items(grid).Single(item => item.PropertyDescriptor?.Name == "Value 29");
        Application.DoEvents();
        grid.RefreshPickButton();
        Assert.False(grid.PickButton.Visible);

        grid.SelectedGridItem = color;
        Application.DoEvents();
        grid.RefreshPickButton();
        AssertEyedropperAligned(grid);
    });

    private static void AssertEyedropperAligned(MaskColorPropertyGrid grid)
    {
        Assert.True(grid.PickButton.Visible);
        var table = grid.Controls.Cast<Control>().Single(control => control.AccessibilityObject.Role == AccessibleRole.Table);
        var accessibility = table.AccessibilityObject;
        var row = Enumerable.Range(0, accessibility.GetChildCount())
            .Select(accessibility.GetChild)
            .Single(item => item?.Role == AccessibleRole.Cell && item.Name == "Color")!;

        Rectangle bounds = grid.RectangleToClient(row.Bounds);
        Assert.Equal(bounds.Top, grid.PickButton.Top);
        Assert.Equal(bounds.Bottom, grid.PickButton.Bottom);
        Assert.True(bounds.Contains(grid.PickButton.Bounds));

        // Check against native geometry independently of the paint-origin bridge.
        int divider = (int)table.GetType().GetProperty("LabelWidth")!.GetValue(table)!;
        Assert.True(grid.PickButton.Right <= table.Left + divider - 4);
    }
}
