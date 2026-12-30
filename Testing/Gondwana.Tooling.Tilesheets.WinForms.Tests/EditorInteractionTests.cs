using System.ComponentModel;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Gondwana.Assets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Physics.Collisions;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Tilesheets.WinForms.Editing;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.Tilesheets.WinForms.Tests;

/// <summary>Exercise real Windows controls; descriptor-only tests cannot verify editing or focus.</summary>
[Collection("WinForms interaction")]
public sealed partial class EditorInteractionTests
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>
    /// Verifies ctrl wheel uses one point two five zoom steps and preserves ordinary scrolling.
    /// </summary>
    [Fact]
    public void CtrlWheel_UsesOnePointTwoFiveZoomStepsAndPreservesOrdinaryScrolling() => RunSta(() =>
    {
        using var bitmap = new Bitmap(1000, 1000);
        using var viewport = new ImageViewport { Image = bitmap, Size = new Size(300, 300) };
        viewport.CreateControl();
        var point = new Point(100, 100);
        Assert.False(viewport.ZoomWithMouseWheel(point, 120, false));
        Assert.Equal(1f, viewport.Zoom);
        Assert.True(viewport.ZoomWithMouseWheel(point, 120, true));
        Assert.Equal(1.25f, viewport.Zoom, 3);
        Assert.True(viewport.ZoomWithMouseWheel(point, -120, true));
        Assert.Equal(1f, viewport.Zoom);
        viewport.ZoomWithMouseWheel(point, 60, true);
        Assert.Equal(1f, viewport.Zoom);
        viewport.ZoomWithMouseWheel(point, 60, true);
        Assert.Equal(1.25f, viewport.Zoom, 3);
        viewport.ZoomWithMouseWheel(point, -240, true);
        Assert.Equal(.8f, viewport.Zoom, 3);
        Assert.False(viewport.ZoomWithMouseWheel(new Point(-1, -1), 120, true));
        Assert.Equal(.8f, viewport.Zoom, 3);
        viewport.SetZoom(16);
        viewport.ZoomWithMouseWheel(point, 120, true);
        Assert.Equal(16f, viewport.Zoom);
    });

    [Fact]
    public void PaneToolbarsUseCompactDpiScaledCommandsAndDescriptiveTooltips() => RunSta(() =>
    {
        using var editor = Show(TilesheetDocument.Create(Path.GetTempPath()));
        var strips = Descendants(editor).OfType<DpiToolStrip>()
            .Where(strip => strip.Name is "GtsImageToolbar" or "GtsPreviewToolbar" or "GtsRegionToolbar").ToArray();
        Assert.Equal(3, strips.Length);

        foreach (var strip in strips)
        {
            int button = ToolbarSizing.Pixels(28, strip.DeviceDpi);
            int image = ToolbarSizing.Pixels(16, strip.DeviceDpi);
            int padding = ToolbarSizing.Pixels(3, strip.DeviceDpi);
            Assert.Equal(new Size(image, image), strip.ImageScalingSize);
            Assert.True(strip.ShowItemToolTips);
            var expected = strip.Name == "GtsImageToolbar"
                ? new[] { "Image", "GafImage", "Overlays" }
                : strip.Name == "GtsPreviewToolbar" ? new[] { "Overlays" } : Array.Empty<string>();
            var commands = strip.Items.Cast<ToolStripItem>()
                .Where(item => item is ToolStripButton or ToolStripDropDownButton).ToArray();
            Assert.Equal(strip.Name == "GtsImageToolbar" ? 6 : 3, commands.Length);

            if (strip.Name == "GtsRegionToolbar")
            {
                Assert.IsType<ToolStripControlHost>(strip.Items[0]);
                Assert.Equal(new[] { "Add", "Remove", "Prune" }, commands.Select(command => command.Name).ToArray());
            }

            foreach (var command in commands)
            {
                Assert.Equal(new Size(image, image), Assert.IsType<Bitmap>(command.Image).Size);
                Assert.Equal(button, command.Height);
                Assert.False(command.AutoToolTip);
                Assert.False(string.IsNullOrWhiteSpace(command.ToolTipText));
                Assert.False(string.IsNullOrWhiteSpace(command.AccessibleName));
                bool labeled = expected.Contains(command.Name);
                Assert.Equal(labeled ? ToolStripItemDisplayStyle.ImageAndText : ToolStripItemDisplayStyle.Image, command.DisplayStyle);

                if (labeled)
                {
                    Assert.Equal(new Padding(padding, 0, padding, 0), command.Padding);
                    Assert.Equal(Math.Max(button, command.GetPreferredSize(Size.Empty).Width), command.Width);
                }
                else
                    Assert.Equal(button, command.Width);
            }

            if (strip.Name == "GtsPreviewToolbar")
            {
                var drag = strip.Items.OfType<ToolStripControlHost>().Single(item => item.Name == "DragTilesheet");
                var label = Assert.IsType<Label>(drag.Control);
                Assert.Equal("Drag tilesheet", label.Text);
                Assert.Equal(new Size(image, image), Assert.IsType<Bitmap>(label.Image).Size);
                Assert.Equal(ContentAlignment.MiddleLeft, label.ImageAlign);
                Assert.Equal(ContentAlignment.MiddleRight, label.TextAlign);
                Assert.Equal(ContentAlignment.MiddleCenter, drag.ControlAlign);
            }
        }
    });

    /// <summary>
    /// Verifies toolbar zoom buttons use one point two five zoom steps.
    /// </summary>
    [Fact]
    public void ToolbarZoomButtons_UseOnePointTwoFiveZoomSteps() => RunSta(() =>
    {
        var document = TilesheetDocument.Create(Path.Combine(AppContext.BaseDirectory, "assets"));
        using var editor = Show(document);
        var viewport = Field<ImageViewport>(editor.Editor, "_viewport");

        var buttons = Descendants(editor).OfType<ToolStrip>()
            .Where(strip => strip.Name == "GtsImageToolbar")
            .SelectMany(strip => strip.Items.Cast<ToolStripItem>()).ToArray();

        var zoomOut = buttons.Single(item => item.Name == "ZoomOut");
        var zoomIn = buttons.Single(item => item.Name == "ZoomIn");

        Assert.Equal(1f, viewport.Zoom);
        zoomIn.PerformClick();
        Assert.Equal(1.25f, viewport.Zoom, 3);
        zoomOut.PerformClick();
        Assert.Equal(1f, viewport.Zoom, 3);
        zoomOut.PerformClick();
        Assert.Equal(.8f, viewport.Zoom, 3);
    });

    /// <summary>Wheel, toolbar, and Fit actions stay synchronized with the zoom selector.</summary>
    [Fact]
    public void ZoomSelector_TracksWheelToolbarAndFit() => RunSta(() =>
    {
        var document = TilesheetDocument.Create(Path.Combine(AppContext.BaseDirectory, "assets"));
        using var editor = Show(document);
        using var bitmap = new Bitmap(1000, 1000);
        var viewport = Field<ImageViewport>(editor.Editor, "_viewport");
        viewport.Image = bitmap;
        viewport.UpdateExtent();

        var zoom = Descendants(editor).OfType<ToolStrip>().Where(strip => strip.Name == "GtsImageToolbar")
            .SelectMany(strip => strip.Items.OfType<ToolStripComboBox>())
            .Single(combo => combo.Items.Contains("Fit"));

        var buttons = Descendants(editor).OfType<ToolStrip>().Where(strip => strip.Name == "GtsImageToolbar")
            .SelectMany(strip => strip.Items.Cast<ToolStripItem>()).ToArray();

        var point = new Point(20, 20);

        Assert.Equal("100%", zoom.Text);
        Assert.True(viewport.ZoomWithMouseWheel(point, 120, true));
        Assert.Equal("125%", zoom.Text);
        Assert.Equal(1.25f, viewport.Zoom, 3);
        Assert.True(viewport.ZoomWithMouseWheel(point, -120, true));
        Assert.Equal("100%", zoom.Text);
        buttons.Single(item => item.Name == "ZoomOut").PerformClick();
        Assert.Equal("80%", zoom.Text);
        Assert.Equal(.8f, viewport.Zoom, 3);
        Assert.False(viewport.ZoomWithMouseWheel(point, 120, false));
        Assert.Equal("80%", zoom.Text);

        zoom.SelectedItem = "Fit";
        Assert.Equal("Fit", zoom.Text);
        Assert.True(viewport.ZoomWithMouseWheel(point, 120, true));
        Assert.NotEqual("Fit", zoom.Text);
        Assert.EndsWith("%", zoom.Text);
        zoom.SelectedItem = "200%";
        Assert.Equal(2f, viewport.Zoom);
        Assert.Equal("200%", zoom.Text);
        Assert.Equal(6, zoom.Items.Count);
    });

    /// <summary>Help panes and nonempty descriptions are available in all three GTS inspectors.</summary>
    [Fact]
    public void PropertyInspectors_DisplayDescriptionHelp() => RunSta(() =>
    {
        var document = TilesheetDocument.Open(Path.Combine(AppContext.BaseDirectory, "assets", "forest.gts"));
        using var editor = Show(document);

        var grids = new[]
        {
            Field<PropertyGrid>(editor.Editor, "_definitionProperties"),
            Field<PropertyGrid>(editor.Editor, "_regionProperties"),
            Field<PropertyGrid>(editor.Editor, "_frameProperties")
        };

        foreach (var grid in grids)
        {
            Assert.True(grid.HelpVisible, "A property grid with hidden help cannot display its descriptions.");
            Assert.NotNull(grid.SelectedObject);

            Assert.Contains(
                Items(grid),
                item =>
                    item.PropertyDescriptor is { } descriptor &&
                    !string.IsNullOrWhiteSpace(descriptor.Description));
        }
    });

    /// <summary>Both region selectors share one selection and refresh their labels after a rename.</summary>
    [Fact]
    public void ToolbarRegionSelector_TracksPaneSelectionAndRenameInBothDirections() => RunSta(() =>
    {
        var document = TilesheetDocument.Open(Path.Combine(AppContext.BaseDirectory, "assets", "forest.gts"));
        using var editor = Show(document);
        var pane = Field<ComboBox>(editor.Editor, "_regions");
        var toolbar = Field<ToolStripComboBox>(editor.Editor, "_toolbarRegions");

        var definitionBar = Descendants(editor).OfType<ToolStrip>()
            .Single(strip => strip.GetType().Name.StartsWith("DefinitionSelectionBar", StringComparison.Ordinal));

        Assert.Empty(definitionBar.Items.OfType<ToolStripTextBox>());
        Assert.Equal("Definition", definitionBar.Items[0].Text);
        Assert.IsType<ToolStripComboBox>(definitionBar.Items[1]);
        Assert.Equal("RenameDefinition", definitionBar.Items[2].Name);
        Assert.Equal("Region", definitionBar.Items[3].Text);
        Assert.Same(toolbar, definitionBar.Items[4]);
        Assert.Equal("RenameRegion", definitionBar.Items[5].Name);

        var regionTools = Descendants(editor).OfType<ToolStrip>()
            .Single(strip => strip.Items.Cast<ToolStripItem>().Any(item => item.Name == "Add"));

        Assert.Contains(regionTools.Items.OfType<ToolStripControlHost>(), host => ReferenceEquals(host.Control, pane));
        Assert.Same(pane.SelectedItem, toolbar.SelectedItem);

        editor.AddRegion();
        Application.DoEvents();
        var newRegion = document.Definition.Regions.Last();
        Assert.Same(newRegion, pane.SelectedItem);
        Assert.Same(newRegion, toolbar.SelectedItem);

        var first = document.Definition.Regions.First();
        toolbar.SelectedItem = first;
        Application.DoEvents();
        Assert.Same(first, pane.SelectedItem);
        Assert.Same(first, Field<ImageViewport>(editor.Editor, "_viewport").SelectedRegion);

        pane.SelectedItem = newRegion;
        Application.DoEvents();
        Assert.Same(newRegion, toolbar.SelectedItem);

        var grid = Field<PropertyGrid>(editor.Editor, "_regionProperties");
        Edit(grid, "Name", "renamed-region");
        Application.DoEvents();
        Assert.Equal("renamed-region", newRegion.Name);
        Assert.Equal("renamed-region", pane.Text);
        Assert.Equal("renamed-region", toolbar.Text);
        Assert.Same(newRegion, toolbar.SelectedItem);

        var inspector = Field<PropertyGrid>(editor.Editor, "_definitionProperties");
        var dimensions = TypeDescriptor.GetProperties(inspector.SelectedObject!)["Image Size"]!;
        Assert.True(dimensions.IsReadOnly);
        Assert.Equal(editor.ImageSize ?? Size.Empty, dimensions.GetValue(inspector.SelectedObject));
    });

    /// <summary>Definition and region rename buttons open modal editors and preserve history semantics.</summary>
    [Fact]
    public void ToolbarRenameButtons_UseModalsAndPreserveHistory() => RunSta(() =>
    {
        using var editor = Show(TilesheetDocument.Open(Path.Combine(AppContext.BaseDirectory, "assets", "forest.gts")));
        var document = editor.Document;

        var bar = Descendants(editor).OfType<ToolStrip>()
            .Single(strip => strip.GetType().Name.StartsWith("DefinitionSelectionBar", StringComparison.Ordinal));

        var renameDefinition = bar.Items.Find("RenameDefinition", false).Single();
        var renameRegion = bar.Items.Find("RenameRegion", false).Single();
        var members = bar.Items.OfType<ToolStripComboBox>().First();
        var regions = Field<ToolStripComboBox>(editor.Editor, "_toolbarRegions");

        Assert.Empty(bar.Items.OfType<ToolStripTextBox>());
        string originalName = document.Definition.Name;

        InteractWithRenameDialog(
            "Rename definition",
            "ignored-cancelled",
            accept: false,
            renameDefinition.PerformClick);

        Assert.Equal(originalName, document.Definition.Name);
        Assert.False(document.IsDirty);

        InteractWithRenameDialog(
            "Rename definition",
            "renamed-definition",
            accept: true,
            renameDefinition.PerformClick);

        Assert.Equal("renamed-definition", document.Definition.Name);
        Assert.Equal("renamed-definition", members.SelectedItem);
        Assert.True(document.History.CanUndo);
        document.History.Undo();
        Application.DoEvents();
        Assert.Equal(originalName, document.Definition.Name);
        Assert.Equal(originalName, members.SelectedItem);

        var region = Assert.IsType<TilesheetRegionDefinition>(regions.SelectedItem);
        string originalRegionName = region.Name;

        InteractWithRenameDialog(
            "Rename region",
            "ignored-region",
            accept: false,
            renameRegion.PerformClick);

        Assert.Equal(originalRegionName, region.Name);

        InteractWithRenameDialog(
            "Rename region",
            "renamed-region",
            accept: true,
            renameRegion.PerformClick);

        Assert.Equal("renamed-region", region.Name);
        Assert.Same(region, regions.SelectedItem);
        Assert.Equal("renamed-region", regions.Text);
        document.History.Undo();
        Application.DoEvents();
        Assert.Equal(originalRegionName, region.Name);
        Assert.Same(region, regions.SelectedItem);
    });

    private static void InteractWithRenameDialog(
        string title,
        string requested,
        bool accept,
        Action launch)
    {
        using var pump = new System.Windows.Forms.Timer { Interval = 10 };
        bool handled = false;

        pump.Tick += (_, _) =>
        {
            var dialog = Application.OpenForms.Cast<Form>()
                .FirstOrDefault(form => form.Modal && form.Text == title);

            if (dialog is null)
                return;

            pump.Stop();
            handled = true;
            var layout = Assert.Single(dialog.Controls.OfType<TableLayoutPanel>());
            var input = Assert.Single(layout.Controls.OfType<TextBox>());
            var save = Assert.Single(layout.Controls.OfType<Button>(), button => button.Name == "ConfirmRename");
            var cancel = Assert.Single(layout.Controls.OfType<Button>(), button => button.Text == "Cancel");
            int scale(int logical) => (int)Math.Round(logical * dialog.DeviceDpi / 96d);

            // Dialog controls remain legible and unclipped at the host monitor's DPI.
            Assert.True(dialog.ClientSize.Width >= scale(460));
            Assert.True(dialog.ClientSize.Height >= scale(168));
            Assert.True(input.Font.SizeInPoints >= 11f);
            Assert.True(input.Width >= scale(390));
            Assert.True(save.Width >= scale(100));
            Assert.True(cancel.Width >= scale(100));
            Assert.True(save.Height >= scale(36));
            Assert.True(cancel.Height >= scale(36));
            Assert.True(input.Bottom < save.Top);
            Assert.True(save.Right < cancel.Left);
            Assert.True(cancel.Right <= layout.ClientSize.Width);
            Assert.True(cancel.Bottom <= layout.ClientSize.Height);

            Assert.Equal("DefinitionRenameName", input.Name);
            input.Text = requested;
            var action = accept ? dialog.AcceptButton : dialog.CancelButton;
            Assert.NotNull(action);
            action!.PerformClick();
        };

        pump.Start();

        try
        {
            launch();
            Assert.True(handled, $"The {title} dialog did not open.");
        }
        finally
        {
            pump.Stop();
        }
    }

    [Fact]
    public void DefinitionAndFramePaneSelectors_OmitRedundantLabels() => RunSta(() =>
    {
        using var editor = Show(TilesheetDocument.Create(Path.GetTempPath()));
        var pane = Field<ComboBox>(editor.Editor, "_paneDefinitions");
        var definitionTools = Descendants(editor).OfType<ToolStrip>()
            .Single(strip => strip.Items.OfType<ToolStripControlHost>().Any(item => ReferenceEquals(item.Control, pane)));
        var host = Assert.IsType<ToolStripControlHost>(Assert.Single(definitionTools.Items.Cast<ToolStripItem>()));
        Assert.Same(pane, host.Control);
        Assert.Equal("Definition", pane.AccessibleName);

        var column = Field<NumericUpDown>(editor.Editor, "_column");
        var row = Field<NumericUpDown>(editor.Editor, "_row");
        var gridSize = Field<Label>(editor.Editor, "_gridSize");
        var navigator = Assert.IsType<FlowLayoutPanel>(column.Parent);
        Assert.Collection(navigator.Controls.Cast<Control>(),
            control => Assert.Equal("X", Assert.IsType<Label>(control).Text),
            control => Assert.Same(column, control),
            control => Assert.Equal("Y", Assert.IsType<Label>(control).Text),
            control => Assert.Same(row, control),
            control => Assert.Same(gridSize, control));
        Assert.All(navigator.Controls.OfType<Label>(), label => Assert.Equal(AnchorStyles.Left, label.Anchor));
    });

    /// <summary>Definition selection is shared by the toolbar and pane without causing edits.</summary>
    [Fact]
    public void DefinitionPaneSelector_SynchronizesWithToolbarAndPreservesCollapsibleSections() => RunSta(() =>
    {
        var document = TilesheetDocument.Create(Path.GetTempPath());
        using var editor = Show(document);
        var pane = Field<ComboBox>(editor.Editor, "_paneDefinitions");

        var selector = Descendants(editor).OfType<ToolStrip>()
            .Single(strip => strip.GetType().Name.StartsWith("DefinitionSelectionBar", StringComparison.Ordinal));

        var toolbar = selector.Items.OfType<ToolStripComboBox>().First();
        var details = Field<PropertyGrid>(editor.Editor, "_definitionProperties");
        var regionDetails = Field<PropertyGrid>(editor.Editor, "_regionProperties");

        Assert.Equal(PropertySort.Categorized, details.PropertySort);
        Assert.Equal(PropertySort.Categorized, regionDetails.PropertySort);

        Assert.Equal(
            new[] { "Name", "Image Size", "PremultiplyAlpha" },
            TypeDescriptor.GetProperties(details.SelectedObject!).Cast<PropertyDescriptor>()
                .Where(property => property.Category == "Definition").Select(property => property.Name));

        Assert.NotNull(TypeDescriptor.GetProperties(details.SelectedObject!)["Mask enabled"]);
        Assert.Same(document.SelectedDefinition, pane.SelectedItem);
        Assert.Equal(document.SelectedDefinition.Name, toolbar.SelectedItem);

        var first = document.SelectedDefinition;
        document.AddDefinition();
        Application.DoEvents();
        var second = document.SelectedDefinition;
        Assert.NotSame(first, second);
        Assert.Same(second, pane.SelectedItem);
        Assert.Equal(second.Name, toolbar.SelectedItem);

        pane.SelectedItem = first;
        Application.DoEvents();
        Assert.Same(first, document.SelectedDefinition);
        Assert.Equal(first.Name, toolbar.SelectedItem);

        toolbar.SelectedItem = second.Name;
        Application.DoEvents();
        Assert.Same(second, document.SelectedDefinition);
        Assert.Same(second, pane.SelectedItem);
    });

    /// <summary>PropertyGrid renders the declared category and field order instead of alphabetizing it.</summary>
    [Fact]
    public void GtsPropertyGrids_RenderRequestedCategoryAndFieldOrder() => RunSta(() =>
    {
        var document = TilesheetDocument.Open(Path.Combine(AppContext.BaseDirectory, "assets", "forest.gts"));
        document.Definition.Mask = new TilesheetMaskDefinition { Red = 5, Green = 10, Blue = 15 };
        using var editor = Show(document);
        var details = Field<PropertyGrid>(editor.Editor, "_definitionProperties");
        var region = Field<PropertyGrid>(editor.Editor, "_regionProperties");
        var frame = Field<PropertyGrid>(editor.Editor, "_frameProperties");

        GridItem Category(PropertyGrid grid, string label) => Items(grid)
            .Single(item => item.GridItemType == GridItemType.Category && Assert.IsType<string>(item.Label).TrimStart() == label);

        string[] Categories(PropertyGrid grid) => Items(grid)
            .Where(item => item.GridItemType == GridItemType.Category)
            .Select(item => Assert.IsType<string>(item.Label).TrimStart()).ToArray();

        string[] Children(GridItem item) => item.GridItems.Cast<GridItem>()
            .Select(child => child.PropertyDescriptor?.Name).Where(name => name is not null).Select(name => name!)
            .ToArray();

        Assert.Equal(
            new[] { "Name", "Image Size", "PremultiplyAlpha" },
            Children(Category(details, "Definition")));

        Assert.Equal(new[] { "Region", "Collision", "Geometry", "Navigation" }, Categories(region));
        Assert.Equal(new[] { "Name" }, Children(Category(region, "Region")));

        Assert.Equal(
            new[] { "Mask enabled", "Color", "Tolerance" },
            Children(Category(details, "Mask")));

        var maskColor = Category(details, "Mask").GridItems.Cast<GridItem>()
            .Single(item => item.PropertyDescriptor?.Name == "Color");

        maskColor.Expanded = true;
        Assert.Equal(new[] { "Red", "Green", "Blue", "Alpha" }, Children(maskColor));

        Assert.Equal(
            new[] { "CollisionType", "CollisionAdjust" },
            Children(Category(region, "Collision")));

        var collision = Category(region, "Collision").GridItems.Cast<GridItem>()
            .Single(item => item.PropertyDescriptor?.Name == "CollisionAdjust");

        collision.Expanded = true;
        Assert.Equal(new[] { "Top", "Right", "Bottom", "Left" }, Children(collision));

        var geometry = Category(region, "Geometry").GridItems.Cast<GridItem>()
            .Single(item => item.PropertyDescriptor?.Name == "Area");

        geometry.Expanded = true;
        Assert.Equal(new[] { "X", "Y", "Width", "Height" }, Children(geometry));
        Assert.Equal(new[] { "Coordinates (read only)", "Collision", "Navigation" }, Categories(frame));
        Assert.Equal(new[] { "XTile", "YTile" }, Children(Category(frame, "Coordinates (read only)")));

        Assert.Equal(
            new[] { "CollisionAdjust mode", "CollisionType", "Top", "Right", "Bottom", "Left" },
            Children(Category(frame, "Collision")));

        var navigationFields = new[] { "Terrain", "Walkable", "TraversalCost", "Entry", "Exit" };
        Assert.Equal(navigationFields, Children(Category(region, "Navigation")));
        Assert.Equal(navigationFields, Children(Category(frame, "Navigation")));
    });

    /// <summary>
    /// Verifies loaded zelda definition click selects frames in other regions.
    /// </summary>
    /// <param name="name">The name value for this test case.</param>
    [Theory]
    [InlineData("forest")]
    [InlineData("ganon")]
    [InlineData("link")]
    [InlineData("lightworld_enemies")]
    [InlineData("npcs")]
    public void LoadedZeldaDefinition_ClickSelectsFramesInOtherRegions(string name) => RunSta(() =>
    {
        var document = TilesheetDocument.Open(Path.Combine(AppContext.BaseDirectory, "assets", name + ".gts"));
        string before = TilesheetDefinitionSerializer.Instance.ToJson(document.Definition);
        using var editor = Show(document);
        var definitionGrid = Field<PropertyGrid>(editor.Editor, "_definitionProperties");
        var regionGrid = Field<PropertyGrid>(editor.Editor, "_regionProperties");
        var frameGrid = Field<PropertyGrid>(editor.Editor, "_frameProperties");
        Assert.True(definitionGrid.Visible && regionGrid.Visible && frameGrid.Visible);
        Assert.True(definitionGrid.PointToScreen(Point.Empty).Y < regionGrid.PointToScreen(Point.Empty).Y);
        Assert.True(regionGrid.PointToScreen(Point.Empty).Y < frameGrid.PointToScreen(Point.Empty).Y);
        var viewport = Field<ImageViewport>(editor.Editor, "_viewport");
        viewport.Fit();
        var region = document.Definition.Regions.Last();
        var bounds = FrameGeometry.Bounds(region, 0, 0);
        Click(viewport, new PointF(bounds.X + bounds.Width / 2f, bounds.Y + bounds.Height / 2f));
        Assert.Same(region, viewport.SelectedRegion);
        Assert.Equal(Point.Empty, viewport.SelectedFrame);
        var grid = Field<PropertyGrid>(editor.Editor, "_frameProperties");
        Assert.Contains(Items(grid), item => item.PropertyDescriptor?.Name == "XTile");
        Assert.Equal(before, TilesheetDefinitionSerializer.Instance.ToJson(document.Definition));
        Assert.False(document.IsDirty);
    });

    [Fact]
    public void FrameDragHonorsWindowsThresholdAndKeepsClickSelection() => RunSta(() =>
    {
        using var document = TilesheetDocument.Open(Path.Combine(AppContext.BaseDirectory, "assets", "forest.gts"));
        using var host = Show(document);
        var viewport = Field<ImageViewport>(host.Editor, "_viewport");
        viewport.Fit();
        var region = document.Definition.Regions.Last();
        var bounds = FrameGeometry.Bounds(region, 0, 0);
        var imagePoint = new PointF(bounds.X + bounds.Width / 2f, bounds.Y + bounds.Height / 2f);

        var pointer = new Point(
            (int)(imagePoint.X * viewport.Zoom) + viewport.AutoScrollPosition.X,
            (int)(imagePoint.Y * viewport.Zoom) + viewport.AutoScrollPosition.Y);

        Click(viewport, imagePoint);
        Assert.Same(region, viewport.SelectedRegion);
        Assert.Equal(Point.Empty, viewport.SelectedFrame);
        Assert.Null(viewport.TakeFrameDrag(pointer));

        typeof(ImageViewport).GetMethod("OnMouseUp", PrivateInstance)!.Invoke(
            viewport,
            [
                new MouseEventArgs(
                    MouseButtons.Left,
                    1,
                    pointer.X,
                    pointer.Y,
                    0)
            ]);

        var beyondThreshold = pointer + SystemInformation.DragSize;
        Assert.Null(viewport.TakeFrameDrag(beyondThreshold));

        Click(viewport, imagePoint);
        var drag = viewport.TakeFrameDrag(beyondThreshold);
        Assert.NotNull(drag);
        Assert.Equal(AssetTypes.TilesheetDefinition, drag.Address.Location.AssetType);
        Assert.Equal(document.FilePath, drag.Address.Location.Path);
        Assert.Equal(document.Definition.Name, drag.Address.Member);
        Assert.Equal((region.Name, 0, 0), (drag.RegionName, drag.X, drag.Y));
        Assert.Null(viewport.TakeFrameDrag(beyondThreshold));
        Assert.False(document.IsDirty);

        document.MarkChanged();
        Click(viewport, imagePoint);
        Assert.Null(viewport.TakeFrameDrag(beyondThreshold));
        Assert.Equal(Point.Empty, viewport.SelectedFrame);
    });

    /// <summary>
    /// Verifies inspector commits text numbers and collision overrides and keeps selected property.
    /// </summary>
    /// <param name="fromImage">The from image value for this test case.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Inspector_CommitsTextNumbersAndCollisionOverrides_AndKeepsSelectedProperty(bool fromImage) =>
        RunSta(() =>
        {
            var assets = Path.Combine(AppContext.BaseDirectory, "assets");

            var document = fromImage
                ? TilesheetDocument.Create(assets)
                : TilesheetDocument.Open(Path.Combine(assets, "forest.gts"));

            using var editor = Show(document);

            if (fromImage)
            {
                editor.ChooseImage(Path.Combine(assets, "forest.png"));
                editor.AddRegion();
            }

            var grid = Field<PropertyGrid>(editor.Editor, "_frameProperties");
            grid = Field<PropertyGrid>(editor.Editor, "_definitionProperties");
            Edit(grid, "Name", "Edited in the inspector");
            Assert.Equal("Edited in the inspector", document.Definition.Name);
            Edit(grid, "PremultiplyAlpha", "True");
            Assert.True(document.Definition.PremultiplyAlpha);

            grid = Field<PropertyGrid>(editor.Editor, "_regionProperties");
            var region = document.Definition.Regions[0];
            Edit(grid, "CollisionAdjust.Left", "-3");
            Assert.Equal(-3, region.CollisionAdjust.Left);
            Assert.Equal("Left", grid.SelectedGridItem?.PropertyDescriptor?.Name);

            Edit(
                grid,
                "CollisionAdjust.Left",
                "-4",
                enter: false);

            Assert.Equal(-4, region.CollisionAdjust.Left);
            document.History.Undo();
            Application.DoEvents();
            Assert.Equal(-3, region.CollisionAdjust.Left);

            Assert.Equal(
                -3,
                Items(grid).Single(item =>
                    item.PropertyDescriptor?.Name == "Left" &&
                    item.Parent?.PropertyDescriptor?.Name == "CollisionAdjust").Value);

            document.History.Redo();
            Application.DoEvents();
            Assert.Equal(-4, region.CollisionAdjust.Left);
            Edit(grid, "Overhang.Top", "2");
            Assert.Equal(2, region.Overhang.Top);

            var viewport = Field<ImageViewport>(editor.Editor, "_viewport");
            viewport.Fit();
            var bounds = FrameGeometry.Bounds(region, 0, 0);
            Click(viewport, new PointF(bounds.X + bounds.Width / 2f, bounds.Y + bounds.Height / 2f));
            grid = Field<PropertyGrid>(editor.Editor, "_frameProperties");
            Assert.True(Items(grid).Single(i => i.PropertyDescriptor?.Name == "Left").PropertyDescriptor!.IsReadOnly);
            Edit(grid, "CollisionAdjust mode", "Override");
            Edit(grid, "Left", "-7");
            Edit(grid, "CollisionType", "Blocking");
            var frame = document.FindFrame(region, 0, 0)!;
            Assert.Equal(-7, frame.CollisionAdjust!.Value.Left);
            Assert.Equal(TileCollisionType.Blocking, frame.CollisionType);
            Assert.True(document.IsDirty);

            string output = Path.Combine(Path.GetTempPath(), "GtsInspector_" + Guid.NewGuid().ToString("N") + ".gts");

            try
            {
                document.Save(output, editor.ImageSize);
                var loaded = TilesheetDefinitionSerializer.Instance.Load(output);
                Assert.Equal("Edited in the inspector", loaded.Name);
                Assert.Equal(-7, loaded.Regions[0].Frames[0].CollisionAdjust!.Value.Left);
                Assert.Equal(TileCollisionType.Blocking, loaded.Regions[0].Frames[0].CollisionType);
            }
            finally
            {
                File.Delete(output);
            }
        });

    /// <summary>
    /// Verifies packed gaf image can be previewed and saved as reference.
    /// </summary>
    [Fact]
    public void PackedGafImage_CanBePreviewedAndSavedAsReference() => RunSta(() =>
    {
        var sourceImage = Path.Combine(AppContext.BaseDirectory, "assets", "forest.png");
        var directory = Path.Combine(Path.GetTempPath(), "GtsGaf_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            var gaf = Path.Combine(directory, "images.gaf");

            using (var package = Gondwana.Assets.AssetsFile.LoadOrCreate(gaf))
            {
                package.Add(Gondwana.Assets.AssetTypes.Image, sourceImage, "forest-packed.png");
                package.Save();
            }

            var document = TilesheetDocument.Create(directory);
            using var catalog = new AssetPackageCatalog();
            using var form = new Form { Opacity = 0, ShowInTaskbar = false, Size = new Size(1200, 800) };
            using var editor = new TilesheetEditorControl(document, catalog);
            form.Controls.Add(editor);
            form.Show();
            Application.DoEvents();

            editor.ChoosePackedImage(new PackedImageSource(gaf, "forest-packed.png"));
            Assert.NotNull(editor.ImageSize);
            Assert.True(editor.ImageSize!.Value.Width > 0);
            Assert.Empty(editor.UpdateValidation());

            var output = Path.Combine(directory, "packed.gts");
            document.Save(output, editor.ImageSize);
            var loaded = TilesheetDefinitionSerializer.Instance.Load(output);

            Assert.Null(loaded.Image.FilePath);
            Assert.Equal("images.gaf", loaded.Image.AssetsFilePath);
            Assert.Equal("forest-packed.png", loaded.Image.AssetEntryName);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    });

    /// <summary>
    /// Verifies asset package catalog requires exact packed image name.
    /// </summary>
    [Fact]
    public void AssetPackageCatalog_RequiresExactPackedImageName()
    {
        var sourceImage = Path.Combine(AppContext.BaseDirectory, "assets", "forest.png");

        var directory = Path.Combine(
            Path.GetTempPath(),
            "GtsGafExact_" + Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(directory);

        try
        {
            var gaf = Path.Combine(directory, "images.gaf");

            using (var package = Gondwana.Assets.AssetsFile.LoadOrCreate(gaf))
            {
                package.Add(
                    Gondwana.Assets.AssetTypes.Image,
                    sourceImage,
                    "forest.jpg");

                package.Save();
            }

            using var catalog =
                new AssetPackageCatalog();

            var staleReference =
                new PackedImageSource(
                    gaf,
                    "forest.png");

            Assert.False(catalog.ContainsImage(staleReference));

            var exception = Assert.Throws<InvalidDataException>(() => catalog.OpenImage(staleReference));

            Assert.Contains(
                "forest.png",
                exception.Message,
                StringComparison.OrdinalIgnoreCase);

            var exactReference =
                new PackedImageSource(
                    gaf,
                    "FOREST.JPG");

            Assert.True(catalog.ContainsImage(exactReference));
            using var stream = catalog.OpenImage(exactReference);
            Assert.True(stream.Length > 0);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Verifies overlay colors update open documents and legend without dirtying gts.
    /// </summary>
    [Fact]
    public void OverlayColors_UpdateOpenDocumentsAndLegendWithoutDirtyingGts() => RunSta(() =>
    {
        string path = Path.Combine(Path.GetTempPath(), "GtsColors_" + Guid.NewGuid().ToString("N") + ".json");

        try
        {
            var settings = OverlaySettings.Load(path);
            var source = Path.Combine(AppContext.BaseDirectory, "assets", "forest.gts");
            using var first = Show(TilesheetDocument.Open(source), settings);
            using var second = Show(TilesheetDocument.Open(source), settings);

            var menu = Descendants(first).OfType<ToolStrip>()
                .Where(strip => strip.Name == "GtsImageToolbar")
                .SelectMany(strip => strip.Items.Cast<ToolStripItem>())
                .OfType<ToolStripDropDownButton>().Single(item => item.Name == "Overlays");

            Assert.Equal(8, menu.DropDownItems.Count); // Origin and anchor belong only to sprite authoring.

            foreach (ToolStripControlHost item in menu.DropDownItems)
            {
                Assert.Single(Descendants(item.Control).OfType<Button>(), button => button.Text == "...");
                Assert.Single(Descendants(item.Control).OfType<CheckBox>());
                var layout = Descendants(item.Control).OfType<TableLayoutPanel>().Single();
                layout.PerformLayout();

                foreach (Control control in layout.Controls)
                    Assert.True(control.Bottom <= layout.Height, "Legend controls must fit inside their row.");
            }

            settings.SetColor(OverlayKind.Collision, Color.Lime);
            Application.DoEvents();

            Assert.Equal(
                Color.Lime.ToArgb(),
                Field<ImageViewport>(first.Editor, "_viewport").Colors[OverlayKind.Collision].ToArgb());

            Assert.Equal(
                Color.Lime.ToArgb(),
                Field<ImageViewport>(second.Editor, "_viewport").Colors[OverlayKind.Collision].ToArgb());

            Assert.False(first.Document.IsDirty);
            Assert.False(second.Document.IsDirty);
        }
        finally
        {
            File.Delete(path);
        }
    });

    private static EditorDocument Show(TilesheetDocument document, OverlaySettings? settings = null)
    {
        var editor = new EditorDocument(document, (_, _) => false, settings)
        {
            Opacity = 0,
            ShowInTaskbar = false,
            Size = new Size(1200, 800),
            CloseApproved = true
        };

        editor.Show();
        Application.DoEvents();
        return editor;
    }

    private static void Click(ImageViewport viewport, PointF sourcePoint)
    {
        var position = new Point(
            (int)(sourcePoint.X * viewport.Zoom) + viewport.AutoScrollPosition.X,
            (int)(sourcePoint.Y * viewport.Zoom) + viewport.AutoScrollPosition.Y);

        typeof(ImageViewport).GetMethod("OnMouseDown", PrivateInstance)!.Invoke(
            viewport,
            [
                new MouseEventArgs(
                    MouseButtons.Left,
                    1,
                    position.X,
                    position.Y,
                    0)
            ]);

        Application.DoEvents();
    }

    private static void Edit(
        PropertyGrid grid,
        string property,
        string text,
        bool enter = true)
    {
        var item = Items(grid).SingleOrDefault(i => i.PropertyDescriptor?.Name == property);

        if (item is null)
        {
            // Composite geometry fields expose leaf editors beneath their parent, not
            // flattened properties with a dotted descriptor name.
            var parts = property.Split('.');
            Assert.Equal(2, parts.Length);
            var parent = Items(grid).Single(i => i.PropertyDescriptor?.Name == parts[0]);
            parent.Expanded = true;
            Application.DoEvents();
            item = parent.GridItems.Cast<GridItem>().Single(i => i.PropertyDescriptor?.Name == parts[1]);
        }

        Assert.False(item.PropertyDescriptor!.IsReadOnly);
        grid.SelectedGridItem = item;
        grid.Focus();
        Application.DoEvents();
        var textbox = Descendants(grid).OfType<TextBox>().Single(t => t.Visible);

        if (textbox.ReadOnly)
        {
            // Booleans and enums use an exclusive drop-down, not a writable textbox.
            var view = Descendants(grid).Single(control => control.GetType().Name == "PropertyGridView");
            Exception? failure = null;

            view.BeginInvoke(() =>
            {
                try
                {
                    var list = (ListBox)view.GetType().GetProperty("DropDownListBox", PrivateInstance)!.GetValue(view)!;

                    int index = list.Items.Cast<object>().Select((value, i) => (value, i))
                        .Single(pair => pair.value.ToString() == text).i;

                    list.SelectedIndex = index;
                    view.GetType().GetMethod("OnListClick", PrivateInstance)!.Invoke(view, [list, EventArgs.Empty]);
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    view.GetType().GetMethod("CloseDropDown", PrivateInstance)!.Invoke(view, null);
                }
            });

            view.GetType().GetMethod("F4Selection", PrivateInstance)!.Invoke(view, [false]);

            if (failure is not null)
                ExceptionDispatchInfo.Capture(failure).Throw();

            Application.DoEvents();
            return;
        }

        textbox.Focus();
        textbox.Text = text;

        if (enter)
        {
            // Follow the textbox's actual Enter/commit routing, including type conversion.
            Assert.True(
                (bool)textbox.GetType().GetMethod("ProcessDialogKey", PrivateInstance)!.Invoke(textbox, [Keys.Enter])!);
        }
        else
        {
            using var focusTarget = new TextBox();
            grid.FindForm()!.Controls.Add(focusTarget);
            focusTarget.BringToFront();
            focusTarget.Focus();
        }

        Application.DoEvents();
    }

    private static IEnumerable<GridItem> Items(PropertyGrid grid)
    {
        var root = grid.SelectedGridItem!;

        while (root.Parent is not null)
            root = root.Parent;

        return Walk(root);

        static IEnumerable<GridItem> Walk(GridItem item)
        {
            yield return item;

            foreach (GridItem child in item.GridItems)
                foreach (var descendant in Walk(child))
                    yield return descendant;
        }
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            yield return control;

            foreach (var descendant in Descendants(control))
                yield return descendant;
        }
    }

    private static T Field<T>(object instance, string name) =>
        (T)instance.GetType().GetField(name, PrivateInstance)!.GetValue(instance)!;

    private static void RunSta(Action test)
    {
        Exception? error = null;

        var thread = new Thread(() =>
            {
                try
                {
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException, threadScope: true);
                    test();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            })
        { IsBackground = true };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Windows interaction test timed out.");

        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }
}
