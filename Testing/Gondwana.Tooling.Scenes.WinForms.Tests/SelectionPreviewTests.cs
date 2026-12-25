using System.ComponentModel;
using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Coordinates;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Animations.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Preview;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(false, false, true, false)]
    [InlineData(false, true, false, false)]
    [InlineData(false, true, true, false)]
    [InlineData(true, false, false, false)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, false, false)]
    [InlineData(true, true, true, false)]
    [InlineData(false, false, true, true)]
    [InlineData(true, false, true, true)]
    [InlineData(false, true, true, true)]
    [InlineData(true, true, true, true)]
    public void SelectionPreviewDropAssignsSelectionAndSourcesInOneUndo(bool packed, bool animation, bool multiple, bool external) =>
        WithResourceDropEditor((editor, scenePreview, root) =>
        {
            var document = editor.Document;
            var layer = document.Definition.Layers[0];
            SelectDropLayer(editor, layer);
            SelectPreviewCells(editor, scenePreview, layer, multiple ? new Rectangle(1, 1, 2, 2) : new Rectangle(1, 1, 1, 1));
            var selection = editor.SelectedCells;
            document.History.ResetSaved();
            var (frame, cycle) = CreateDropResources(root, packed);
            var preview = SelectionPreview(editor);
            ResourceDragData data = animation ? new ResourceDragData<AnimationDrag>(cycle) : new ResourceDragData<TilesheetFrameDrag>(frame);
            string transferFormat = animation ? ResourceDragData.AnimationTransferFormat : ResourceDragData.ResourceTransferFormat;

            IDataObject Transfer()
            {
                if (!external)
                    return data;

                Assert.True(data.TryGetData<string>(transferFormat, out var json));
                return new DataObject(transferFormat, json);
            }

            var args = SelectionDragAt(preview, Transfer());
            RaiseSceneDrag(preview, "Enter", args);
            Assert.Equal(DragDropEffects.Copy, args.Effect);
            Assert.Empty(layer.Tiles);
            args = SelectionDragAt(preview, Transfer());
            RaiseSceneDrag(preview, "Over", args);
            Assert.Equal(DragDropEffects.Copy, args.Effect);
            RaiseSceneDrag(preview, "Drop", args);
            Application.DoEvents();
            Assert.Equal(DragDropEffects.Copy, args.Effect);
            Assert.Equal(selection, editor.SelectedCells);
            Assert.Equal(multiple ? 4 : 1, layer.Tiles.Count);

            Assert.All(layer.Tiles, tile =>
            {
                Assert.True(selection.Contains(tile.X, tile.Y));
                Assert.Equal(("terrain", "detail", 1, 1), FrameValues(tile));
                Assert.Equal(animation ? "water.flow" : null, tile.AnimationKey);
            });

            Assert.Equal(!animation || multiple, preview.IsShowingSourceFrame);
            if (!animation || multiple)
                Assert.False(preview.IsPlaying);

            document.History.Undo();
            Application.DoEvents();
            Assert.Empty(layer.Tiles);
            Assert.Empty(document.Definition.TilesheetSources);
            Assert.Empty(document.Definition.AnimationSources);
            Assert.False(document.History.CanUndo);
            Assert.False(document.IsDirty);
            document.History.Redo();
            Application.DoEvents();
            Assert.Equal(multiple ? 4 : 1, layer.Tiles.Count);
            Assert.Equal(selection, editor.SelectedCells);
        });

    [Fact]
    public void SelectionPreviewRejectsChangedSelectionDuringDrag() => WithResourceDropEditor((editor, scene, root) =>
    {
        var layer = editor.Definition.Layers[0];
        SelectDropLayer(editor, layer);
        SelectPreviewCells(editor, scene, layer, new Rectangle(0, 0, 2, 2));
        var (frame, _) = CreateDropResources(root, false);
        var preview = SelectionPreview(editor);
        var sourceOnly = ResourceDragData.CreateTilesheetSource(frame.Address);
        Assert.True(sourceOnly.TryGetData<string>(ResourceDragData.ResourceTransferFormat, out var sourceJson));

        foreach (IDataObject source in new IDataObject[]
                 { sourceOnly, new DataObject(ResourceDragData.ResourceTransferFormat, sourceJson) })
        {
            var importOnly = SelectionDragAt(preview, source);
            RaiseSceneDrag(preview, "Enter", importOnly);
            RaiseSceneDrag(preview, "Drop", importOnly);
            Assert.Equal(DragDropEffects.None, importOnly.Effect);
            Assert.Empty(layer.Tiles);
            Assert.Empty(editor.Definition.TilesheetSources);
        }

        var args = SelectionDragAt(preview, new ResourceDragData<TilesheetFrameDrag>(frame));
        RaiseSceneDrag(preview, "Enter", args);
        Assert.Equal(DragDropEffects.Copy, args.Effect);
        SelectPreviewCells(editor, scene, layer, new Rectangle(2, 2, 1, 1));
        RaiseSceneDrag(preview, "Drop", args);
        Assert.Equal(DragDropEffects.None, args.Effect);
        Assert.Empty(layer.Tiles);
        Assert.Empty(editor.Definition.TilesheetSources);
    });

    [Fact]
    public void AnimationKeysAreNullableExclusiveAndRefreshWithAssociatedSources() => WithResourceDropEditor((editor, scene, root) =>
    {
        var (_, cycle) = CreateDropResources(root, false);
        editor.AddAnimationSources([cycle.Address.Location.Path]);
        Application.DoEvents();
        var adapter = Descendants(editor).OfType<PropertyGrid>().Select(grid => grid.SelectedObject).OfType<TilePropertyAdapter>().Single();
        var property = TypeDescriptor.GetProperties(adapter)[nameof(TilePropertyAdapter.AnimationKey)]!;
        var context = new TilePropertyContext(adapter, property);
        Assert.True(property.Converter.GetStandardValuesSupported(context));
        Assert.True(property.Converter.GetStandardValuesExclusive(context));
        Assert.Equal(new string?[] { null, "water.flow" }, property.Converter.GetStandardValues(context)!.Cast<string?>());
        var bulkValues = new BulkTilePropertiesDialog.Values([new SceneLayerTileDefinition()], adapter.AnimationKeys);
        var bulkProperty = TypeDescriptor.GetProperties(bulkValues)[nameof(TilePropertyAdapter.AnimationKey)]!;
        var bulkContext = new TilePropertyContext(bulkValues, bulkProperty);
        Assert.True(bulkProperty.Converter.GetStandardValuesExclusive(bulkContext));
        Assert.Equal(new string?[] { null, "water.flow" }, bulkProperty.Converter.GetStandardValues(bulkContext)!.Cast<string?>());
        property.SetValue(adapter, "water.flow");
        Assert.Equal("water.flow", adapter.AnimationKey);
        property.SetValue(adapter, property.Converter.ConvertFrom(context, null, "(none)"));
        Assert.Null(adapter.AnimationKey);
        editor.Document.History.Undo();
        Application.DoEvents();
        Assert.Equal("water.flow", adapter.AnimationKey);
        editor.Document.RemoveAnimationSource("water.flow");
        Application.DoEvents();
        Assert.Equal(new string?[] { null, "water.flow" }, property.Converter.GetStandardValues(context)!.Cast<string?>());
        Assert.Equal("water.flow", adapter.AnimationKey); // An unresolved existing value remains visible for diagnosis.
    });

    [Fact]
    public void AnimationBrowserGroupsDocumentMembersAndPreviewPlaybackDoesNotEditScene() => WithResourceDropEditor((editor, scene, root) =>
    {
        var (_, cycle) = CreateDropResources(root, false);
        var definition = AnimationDefinitionSerializer.Instance.Load(cycle.Address.Location.Path, "water.flow");
        definition.Frames.Add(new() { Tilesheet = "terrain", RegionName = "detail", XTile = 0, YTile = 0 });
        definition.ThrottleTime = 60;
        definition.CycleType = Gondwana.Drawing.Animation.CycleType.Repeating;
        var second = AnimationDefinitionSerializer.Instance.FromJson(AnimationDefinitionSerializer.Instance.ToJson(definition));
        second.Key = "water.other";
        AnimationDefinitionSerializer.Instance.SaveDocument(cycle.Address.Location.Path, new() { Definitions = [definition, second] });
        editor.AddAnimationSources([cycle.Address.Location.Path]);
        Application.DoEvents();
        var tree = AnimationSourceTree(editor);
        var rootNode = Assert.Single(tree.Nodes.Cast<TreeNode>());
        Assert.Equal("motion.gani", rootNode.Text);
        Assert.Equal(new[] { "water.flow", "water.other" }, rootNode.Nodes.Cast<TreeNode>().Select(node => node.Text));
        tree.SelectedNode = rootNode.Nodes[0];
        var layer = editor.Definition.Layers[0];
        SelectDropLayer(editor, layer);
        SelectPreviewCells(editor, scene, layer, new Rectangle(0, 0, 1, 1));
        editor.Document.EditTile(layer, 0, 0, "Assign animation", tile => tile.AnimationKey = "water.flow");
        Application.DoEvents();
        var preview = SelectionPreview(editor);
        editor.Document.History.ResetSaved();
        Assert.True(preview.IsPlaying);
        var play = Descendants(editor).OfType<ToolStrip>().Single(bar => bar.Name == "GscnSelectionPreviewToolbar")
            .Items.OfType<ToolStripButton>().Single(button => button.Text is "Play" or "Pause");
        play.PerformClick();
        Assert.False(preview.IsPlaying);
        preview.Step();
        Assert.Equal(1, preview.CurrentFrameIndex);
        play.PerformClick();
        Assert.True(preview.IsPlaying);
        Assert.False(editor.Document.IsDirty);
        Assert.False(editor.Document.History.CanUndo);
        SelectPreviewCells(editor, scene, layer, new Rectangle(0, 0, 2, 2));
        Assert.True(preview.IsShowingSourceFrame);
        Assert.False(preview.IsPlaying);
        Assert.False(play.Enabled);
        using var bitmap = new Bitmap(preview.Width, preview.Height);
        preview.DrawToBitmap(bitmap, preview.ClientRectangle);
    });

    [Fact]
    public void SceneSourceLabelAndAnimationTreeRemainVisibleInDefaultLayout() => WithResourceDropEditor((editor, scene, root) =>
    {
        var (_, cycle) = CreateDropResources(root, false);
        using (var atlas = new Bitmap(32, 32))
        {
            using var graphics = Graphics.FromImage(atlas);
            graphics.FillRectangle(Brushes.SteelBlue, 0, 0, 16, 16);
            graphics.FillRectangle(Brushes.Goldenrod, 16, 0, 16, 16);
            graphics.FillRectangle(Brushes.ForestGreen, 0, 16, 16, 16);
            graphics.FillRectangle(Brushes.Coral, 16, 16, 16, 16);
            atlas.Save(Path.Combine(root, "atlas.png"));
        }

        var definition = AnimationDefinitionSerializer.Instance.Load(cycle.Address.Location.Path, "water.flow");
        definition.Key = "beach_tileset.default.water.animation.preview";
        definition.Frames =
        [
            new() { Tilesheet = "terrain", RegionName = "detail", XTile = 0, YTile = 0 },
            new() { Tilesheet = "terrain", RegionName = "detail", XTile = 1, YTile = 0 },
            new() { Tilesheet = "terrain", RegionName = "detail", XTile = 0, YTile = 1 },
            new() { Tilesheet = "terrain", RegionName = "detail", XTile = 1, YTile = 1 }
        ];
        AnimationDefinitionSerializer.Instance.Save(cycle.Address.Location.Path, definition);
        editor.AddAnimationSources([cycle.Address.Location.Path]);
        Application.DoEvents();
        var tree = AnimationSourceTree(editor);
        Assert.True(tree.Height >= tree.ItemHeight * 2, $"Tree height {tree.Height}, row {tree.ItemHeight}");
        var label = Descendants(editor).OfType<ToolStrip>().Single(bar => bar.Name == "GscnPreviewToolbar")
            .Items.OfType<ToolStripLabel>().Single(item => item.Text!.StartsWith("Paint:"));
        Assert.True(label.Width > 220);
        Assert.Equal(ToolStripItemPlacement.Main, label.Placement);
        Assert.True(label.Owner!.ClientRectangle.Contains(label.Bounds));
        var layer = editor.Definition.Layers[0];
        SelectDropLayer(editor, layer);
        editor.Document.EditTile(layer, 0, 0, "Preview animation", tile => tile.AnimationKey = definition.Key);
        Application.DoEvents();
        using var capture = new Bitmap(editor.Width, editor.Height);
        editor.DrawToBitmap(capture, editor.ClientRectangle);

        if (Environment.GetEnvironmentVariable("GONDWANA_GSCN_CAPTURE") is { Length: > 0 } path)
        {
            foreach (var pane in Descendants(editor).OfType<WeifenLuo.WinFormsUI.Docking.DockPanel>()
                         .Single().Contents.OfType<WeifenLuo.WinFormsUI.Docking.DockContent>())
            {
                using var paneImage = new Bitmap(pane.Width, pane.Height);
                pane.DrawToBitmap(paneImage, pane.ClientRectangle);
                paneImage.Save(Path.ChangeExtension(path, pane.Text + ".png"));
            }
        }
    });

    [Theory]
    [InlineData(CoordinateSystemTypes.Orthogonal, 0, 1, 0)]
    [InlineData(CoordinateSystemTypes.IsometricRhombic, 1, 0, 1)]
    [InlineData(CoordinateSystemTypes.IsometricRhombic, 2, 0, 1)]
    public void SceneAndSelectionDrawByProjectedFootprintThenColumn(
        CoordinateSystemTypes projection, int frontX, int frontY, int backY) => RunSta(() =>
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            WritePaintPreviewAtlas(root.FullName);
            var sheet = new TilesheetDefinition
            {
                Name = "terrain",
                Image = new() { FilePath = "atlas.png" },
                Regions =
                [
                    new() { Name = "back", Area = new(0, 0, 16, 16), TileSize = new(16, 16) },
                    new() { Name = "front", Area = new(16, 0, 16, 16), TileSize = new(16, 16), Overhang = new(8, 10, 0, 0) }
                ]
            };
            using var source = new SceneTilesheetSource(
                new AuthoringResource(Path.Combine(root.FullName, "terrain.gts"), AssetTypes.TilesheetDefinition), sheet);
            var layer = new SceneLayerDefinition
            {
                Columns = 3,
                Rows = 2,
                TileWidth = 64,
                TileHeight = 64,
                CoordinateSystemType = projection,
                Tiles =
                [
                    new() { X = frontX, Y = frontY, Frame = source.CreateFrame(sheet.Regions[1], 0, 0) },
                    new() { X = 0, Y = backY, Frame = source.CreateFrame(sheet.Regions[0], 0, 0) }
                ]
            };
            using var renderer = new ScenePreviewRenderer();
            renderer.Configure(new SceneDefinition { Layers = [layer] }, _ => source, _ => null);
            var back = ScenePreviewRenderer.TileBounds(renderer.GetProjection(layer), layer, 0, backY);

            // The front artwork reaches above the back cell, even when its grid row is smaller.
            Assert.Equal(Color.Goldenrod.ToArgb(), Sample(null));
            Assert.Equal(Color.Goldenrod.ToArgb(), Sample(new Rectangle(0, 0, 3, 2)));
            Assert.Equal(Color.SteelBlue.ToArgb(), Sample(new Rectangle(0, backY, 1, 1)));
            Assert.Equal("front", layer.Tiles[0].Frame!.RegionName);

            int Sample(Rectangle? selection)
            {
                using var image = new Bitmap(64, 64);

                using (var graphics = Graphics.FromImage(image))
                {
                    graphics.TranslateTransform(-back.Left, -back.Top);
                    renderer.DrawLayer(graphics, layer, bounds => bounds, selection);
                }

                return image.GetPixel(48, 32).ToArgb();
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    });

    [Theory]
    [MemberData(nameof(DropProjections))]
    public void StaticSelectionBoundsIncludeEveryCellAcrossGridProjections(CoordinateSystemTypes projection) => RunSta(() =>
    {
        var layer = new SceneLayerDefinition { ID = "grid", Columns = 8, Rows = 8, TileWidth = 24, TileHeight = 16, CoordinateSystemType = projection, OriginPx = new(30, -20) };
        using var renderer = new ScenePreviewRenderer();
        renderer.Configure(new SceneDefinition { ID = "scene", Layers = [layer] }, _ => null, _ => null);
        var cells = new Rectangle(1, 1, 5, 4);
        var bounds = renderer.CalculateSelectionBounds(layer, cells);
        var grid = renderer.GetProjection(layer);

        for (int y = cells.Top; y < cells.Bottom; y++)
        {
            for (int x = cells.Left; x < cells.Right; x++)
                Assert.True(bounds.Contains(ScenePreviewRenderer.TileBounds(grid, layer, x, y)));
        }
    });

    [Fact]
    public void SceneEditingToolbarsWrapCommandsWithinNarrowPanes() => WithResourceDropEditor((editor, _, _) =>
    {
        foreach (var bar in Descendants(editor).OfType<ToolStrip>()
                     .Where(strip => strip.Name is "GscnTileToolbar" or "GscnSelectionPreviewToolbar" or "GscnPaintSourcePreviewToolbar"))
        {
            Assert.Equal(ToolStripLayoutStyle.Flow, bar.LayoutStyle);
            Assert.False(bar.CanOverflow);
            bar.MaximumSize = new Size(140, 0);
            bar.Width = 140;
            bar.PerformLayout();
            var buttons = bar.Items.OfType<ToolStripButton>().ToArray();
            Assert.True(buttons.Select(button => button.Bounds.Top).Distinct().Count() > 1,
                $"{bar.Name}: {bar.Size}; {string.Join(", ", buttons.Select(button => $"{button.Text}: {button.Bounds}"))}");
            Assert.All(buttons, button => Assert.True(bar.ClientRectangle.Contains(button.Bounds), $"{button.Text}: {button.Bounds} outside {bar.ClientRectangle}"));
        }
    });

    private static AnimationPreviewControl SelectionPreview(SceneEditorControl editor)
    {
        editor.ShowPane("Selection preview");
        Application.DoEvents();
        return Descendants(editor).OfType<AnimationPreviewControl>().Single(control => control.AccessibleName == "Selected scene cells");
    }

    private static DragEventArgs SelectionDragAt(Control preview, IDataObject data)
    {
        var screen = preview.PointToScreen(new Point(preview.Width / 2, preview.Height / 2));
        return new(data, 0, screen.X, screen.Y, DragDropEffects.Copy, DragDropEffects.None);
    }

    private static void SelectPreviewCells(SceneEditorControl editor, ScenePreviewControl preview, SceneLayerDefinition layer, Rectangle cells)
    {
        Tool(editor, "Select").PerformClick();
        var start = PreviewCellPoint(preview, layer, cells.Left, cells.Top);
        var end = PreviewCellPoint(preview, layer, cells.Right - 1, cells.Bottom - 1);
        Pointer(preview, "OnMouseDown", start);
        Pointer(preview, "OnMouseMove", end);
        Pointer(preview, "OnMouseUp", end);
        Assert.Equal(cells, editor.SelectedCells);
    }

    private sealed class TilePropertyContext(object instance, PropertyDescriptor property) : ITypeDescriptorContext
    {
        public IContainer? Container => null;
        public object Instance => instance;
        public PropertyDescriptor PropertyDescriptor => property;
        public object? GetService(Type serviceType) => null;
        public bool OnComponentChanging() => true;
        public void OnComponentChanged() { }
    }
}
