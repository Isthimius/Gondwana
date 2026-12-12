using Gondwana.Drawing;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Newtonsoft.Json;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Theory]
    [InlineData("Paint", 2)]
    [InlineData("Rectangle Paint", 2)]
    [InlineData("Fill", 2)]
    [InlineData("GscnPaintSourcePreviewToolbar", 1)]
    [InlineData("GscnPaintSourcePreviewToolbar", 2)]
    [InlineData("GscnTileToolbar", 1)]
    [InlineData("GscnTileToolbar", 2)]
    [InlineData("Assign", 1)]
    [InlineData("Assign", 2)]
    [InlineData("Enter", 2)]
    public void PaintAndAssignmentCommandsReplaceStaticAndAnimatedContent(string command, int cellCount) =>
        WithPaintingEditor((editor, scene, source, root) =>
        {
            AddPaintPreviewAnimation(editor, root);
            var layer = editor.Definition.Layers[0];
            var cells = new Rectangle(1, 1, cellCount, 1);

            for (int x = cells.Left; x < cells.Right; x++)
                editor.Document.EditTile(layer, x, 1, "Seed static tile", tile =>
                {
                    tile.Frame = new() { Tilesheet = "terrain", RegionName = "detail", XTile = 1, YTile = 1 };
                    tile.Nickname = "authored";
                    tile.Transform = TileTransform.Rotate90;
                    tile.EnableFog = true;
                });

            Application.DoEvents();
            editor.Document.History.ResetSaved();
            string original = JsonConvert.SerializeObject(layer.Tiles);

            void Apply(bool animation)
            {
                SelectPreviewCells(editor, scene, layer, cells);

                if (animation)
                    AnimationSourceTree(editor).Focus();
                else
                    SelectPaintFrame(source, 1, 1);

                if (command is "GscnPaintSourcePreviewToolbar" or "GscnTileToolbar")
                    Tool(editor, "Apply to selection", command).PerformClick();
                else if (command is "Assign" or "Enter")
                {
                    if (animation && command == "Enter")
                    {
                        var enter = new KeyEventArgs(Keys.Enter);
                        typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                            .Invoke(AnimationSourceTree(editor), [enter]);
                        Assert.True(enter.Handled);
                    }
                    else if (animation)
                        Tool(editor, "Assign", "GscnAnimationToolbar").PerformClick();
                    else
                    {
                        var frames = Assert.IsType<TilesheetSourceBrowser>(source.Parent).Frames;
                        typeof(ListView).GetMethod("OnItemActivate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                            .Invoke(frames, [EventArgs.Empty]);
                    }
                }
                else
                {
                    Tool(editor, command).PerformClick();
                    var start = PreviewCellPoint(scene, layer, cells.Left, cells.Top);
                    var end = command == "Fill" ? start : PreviewCellPoint(scene, layer, cells.Right - 1, cells.Top);
                    Pointer(scene, "OnMouseDown", start);
                    Pointer(scene, "OnMouseMove", end);
                    Pointer(scene, "OnMouseUp", end);
                }

                Application.DoEvents();
            }

            Apply(animation: true);
            Assert.Equal(cells.Width, layer.Tiles.Count);

            Assert.All(layer.Tiles, tile =>
            {
                Assert.Equal("paint.cycle", tile.AnimationKey);
                Assert.Equal(("terrain", "detail", 0, 0), FrameValues(tile));
                Assert.True(tile.EnableAnimator);
                Assert.True(tile.StartAnimation);
            });

            string animated = JsonConvert.SerializeObject(layer.Tiles);
            editor.Document.History.Undo();
            Application.DoEvents();
            Assert.Equal(original, JsonConvert.SerializeObject(layer.Tiles));
            Assert.False(editor.Document.IsDirty);
            editor.Document.History.Redo();
            Application.DoEvents();
            Assert.Equal(animated, JsonConvert.SerializeObject(layer.Tiles));
            editor.Document.History.ResetSaved();
            Apply(animation: false);
            Apply(animation: false); // Reapplying the same static source must be a no-op.

            Assert.All(layer.Tiles, tile =>
            {
                Assert.Null(tile.AnimationKey);
                Assert.Equal(("terrain", "detail", 1, 1), FrameValues(tile));
                Assert.Equal("authored", tile.Nickname);
                Assert.Equal(TileTransform.Rotate90, tile.Transform);
                Assert.True(tile.EnableFog);
            });

            string painted = JsonConvert.SerializeObject(layer.Tiles);
            editor.Document.History.Undo();
            Application.DoEvents();
            Assert.Equal(animated, JsonConvert.SerializeObject(layer.Tiles));
            Assert.False(editor.Document.History.CanUndo);
            Assert.False(editor.Document.IsDirty);
            editor.Document.History.Redo();
            Application.DoEvents();
            Assert.Equal(painted, JsonConvert.SerializeObject(layer.Tiles));
        });

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ResourceDropsReplaceAnimationEvenWhenTheStaticFrameAlreadyMatches(bool packed, bool selection) =>
        WithResourceDropEditor((editor, scene, root) =>
        {
            var (frame, cycle) = CreateDropResources(root, packed);
            var layer = editor.Definition.Layers[0];
            var cells = new Rectangle(1, 1, selection ? 2 : 1, 1);
            SelectDropLayer(editor, layer);
            SelectPreviewCells(editor, scene, layer, cells);
            Control target = selection ? SelectionPreview(editor) : scene;

            void Drop(ResourceDragData data)
            {
                var args = selection
                    ? SelectionDragAt(target, data)
                    : SceneDragAt(scene, data, PreviewCellPoint(scene, layer, 1, 1));
                RaiseSceneDrag(target, "Enter", args);
                Assert.Equal(DragDropEffects.Copy, args.Effect);
                RaiseSceneDrag(target, "Drop", args);
                Application.DoEvents();
            }

            Drop(new ResourceDragData<TilesheetFrameDrag>(frame));
            Assert.Equal(cells.Width, layer.Tiles.Count);
            string original = JsonConvert.SerializeObject(layer.Tiles);
            editor.Document.History.ResetSaved();
            Drop(new ResourceDragData<AnimationDrag>(cycle));

            Assert.All(layer.Tiles, tile =>
            {
                Assert.Equal("water.flow", tile.AnimationKey);
                Assert.Equal(("terrain", "detail", 1, 1), FrameValues(tile));
            });

            editor.Document.History.Undo();
            Application.DoEvents();
            Assert.Equal(original, JsonConvert.SerializeObject(layer.Tiles));
            editor.Document.History.Redo();
            Application.DoEvents();
            string animated = JsonConvert.SerializeObject(layer.Tiles);
            editor.Document.History.ResetSaved();
            Drop(new ResourceDragData<TilesheetFrameDrag>(frame));
            Drop(new ResourceDragData<TilesheetFrameDrag>(frame));

            Assert.All(layer.Tiles, tile =>
            {
                Assert.Null(tile.AnimationKey);
                Assert.Equal(("terrain", "detail", 1, 1), FrameValues(tile));
            });

            editor.Document.History.Undo();
            Application.DoEvents();
            Assert.Equal(animated, JsonConvert.SerializeObject(layer.Tiles));
            Assert.False(editor.Document.History.CanUndo);
            Assert.False(editor.Document.IsDirty);
            editor.Document.History.Redo();
            Application.DoEvents();
            Assert.All(layer.Tiles, tile => Assert.Null(tile.AnimationKey));
        });

    [Fact]
    public void BulkUpdateAndActiveCellNoticeFollowMultiCellSelection() => WithPaintingEditor((editor, scene, _, _) =>
    {
        var layer = editor.Definition.Layers[0];
        var bar = Descendants(editor).OfType<ToolStrip>().Single(strip => strip.Name == "GscnTileToolbar");
        var bulk = Tool(editor, "Bulk Update");
        Assert.Equal(bar, bulk.Owner);
        var apply = Tool(editor, "Apply to selection", "GscnTileToolbar");
        Assert.Equal(bulk.Owner, apply.Owner);
        Assert.Equal(apply.ToolTipText, Tool(editor, "Apply to selection", "GscnPaintSourcePreviewToolbar").ToolTipText);
        Assert.Equal(bulk.Owner, Tool(editor, "Erase selection", "GscnTileToolbar").Owner);
        var notice = bar.Items.OfType<ToolStripControlHost>().Single(host => host.Control is Label);
        Assert.False(bulk.Enabled);
        Assert.False(notice.Available);
        SelectPreviewCells(editor, scene, layer, new Rectangle(1, 1, 2, 1));
        Assert.False(bulk.Enabled); // Empty cells have no authored properties to update.
        Assert.True(notice.Available);
        Assert.Contains("2 cells selected", notice.Control.Text);
        editor.Document.EditTile(layer, 1, 1, "Author tile", tile => tile.EnableFog = true);
        Application.DoEvents();
        Assert.True(bulk.Enabled);
        SelectPreviewCells(editor, scene, layer, new Rectangle(1, 1, 1, 1));
        Assert.False(bulk.Enabled);
        Assert.False(notice.Available);
        Assert.Empty(notice.Control.Text);
        SelectPreviewCells(editor, scene, layer, new Rectangle(1, 1, 2, 1));
        Assert.True(bulk.Enabled);
        editor.SelectDefinition(editor.Document.AddDefinition());
        Application.DoEvents();
        Assert.False(bulk.Enabled);
        Assert.False(notice.Available);
    });

    [Fact]
    public void AnimationKeyPropertyAndBulkUpdateSynchronizeFirstFrameInOneUndo() => WithPaintingEditor((editor, scene, _, root) =>
    {
        AddPaintPreviewAnimation(editor, root);
        var layer = editor.Definition.Layers[0];

        for (int x = 1; x <= 2; x++)
            editor.Document.EditTile(layer, x, 1, "Seed static tile", tile =>
            {
                tile.Frame = new() { Tilesheet = "terrain", RegionName = "detail", XTile = 1, YTile = 1 };
                tile.Transform = TileTransform.Rotate90;
            });

        Application.DoEvents();
        SelectPreviewCells(editor, scene, layer, new Rectangle(1, 1, 2, 1));
        var adapter = Descendants(editor).OfType<PropertyGrid>().Select(grid => grid.SelectedObject)
            .OfType<TilePropertyAdapter>().Single();
        string original = JsonConvert.SerializeObject(layer.Tiles);
        editor.Document.History.ResetSaved();
        adapter.AnimationKey = "paint.cycle";
        var active = layer.Tiles.Single(tile => tile.X == 2);
        Assert.Equal(("terrain", "detail", 0, 0), FrameValues(active));
        Assert.Equal("paint.cycle", active.AnimationKey);
        editor.Document.History.Undo();
        Application.DoEvents();
        Assert.Equal(original, JsonConvert.SerializeObject(layer.Tiles));
        Assert.False(editor.Document.IsDirty);
        editor.ApplyBulkProperties(layer, layer.Tiles.ToArray(),
            new Dictionary<string, object?> { [nameof(TilePropertyAdapter.AnimationKey)] = "paint.cycle" });

        Assert.All(layer.Tiles, tile =>
        {
            Assert.Equal(("terrain", "detail", 0, 0), FrameValues(tile));
            Assert.Equal("paint.cycle", tile.AnimationKey);
            Assert.False(tile.EnableAnimator);
            Assert.False(tile.StartAnimation);
            Assert.Equal(TileTransform.Rotate90, tile.Transform);
        });

        Assert.NotSame(layer.Tiles[0].Frame, layer.Tiles[1].Frame);
        editor.Document.History.Undo();
        Application.DoEvents();
        Assert.Equal(original, JsonConvert.SerializeObject(layer.Tiles));
        Assert.False(editor.Document.History.CanUndo);
        Assert.False(editor.Document.IsDirty);
    });
}
