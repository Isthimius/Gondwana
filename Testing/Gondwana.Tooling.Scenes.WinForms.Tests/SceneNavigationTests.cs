using Gondwana.Navigation;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Preview;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Fact]
    public void NavigationStrokeRecalculatesRouteAndReplaysAsOneEdit() =>
        WithPaintingEditor((editor, preview, _, root) =>
        {
            var layer = editor.Definition.Layers[0];
            var document = editor.Document;
            SaveGestureBaseline(editor, root);
            Assert.True(editor.ShowPane("Navigation"));
            Application.DoEvents();

            ClickCell(preview, layer, 1, 3);
            NavigationButton("Set start").PerformClick();
            ClickCell(preview, layer, 5, 3);
            NavigationButton("Set goal").PerformClick();
            Assert.Equal(4d, preview.Navigation!.Path!.TotalCost);
            Assert.Empty(layer.Tiles);
            Assert.False(document.IsDirty);

            // The default brush blocks the whole column. Every crossed cell belongs
            // to a single transaction, including cells without authored artwork.
            Tool(editor, "Navigation").PerformClick();
            preview.Fit();
            Application.DoEvents();
            var first = PreviewCellPoint(preview, layer, 3, 0);
            var last = PreviewCellPoint(preview, layer, 3, layer.Rows - 1);
            Pointer(preview, "OnMouseDown", first);
            Pointer(preview, "OnMouseMove", last);
            Pointer(preview, "OnMouseUp", last);
            Application.DoEvents();

            Assert.Equal(layer.Rows, layer.Tiles.Count);
            Assert.All(layer.Tiles, tile => Assert.False(tile.Navigation!.Walkable));
            Assert.False(preview.Navigation!.Path!.Found);
            Assert.DoesNotContain(new Point(5, 3), preview.Navigation.Reachable!.Keys);
            Assert.True(document.IsDirty);

            document.History.Undo();
            Application.DoEvents();
            Assert.Equal(4d, preview.Navigation!.Path!.TotalCost);
            Assert.Empty(layer.Tiles);
            Assert.False(document.IsDirty);
            document.History.Redo();
            Application.DoEvents();
            Assert.False(preview.Navigation!.Path!.Found);

            NavigationButton("Clear route").PerformClick();
            Assert.Null(preview.Navigation!.Start);
            Assert.Null(preview.Navigation.Goal);
            document.Save(Path.Combine(root, "route.gscn"));
            using var saved = SceneDocument.Open(document.FilePath!);
            Assert.Equal(layer.Rows, saved.Definition.Layers[0].Tiles.Count);
            Assert.All(saved.Definition.Layers[0].Tiles, tile => Assert.False(tile.Navigation!.Walkable));

            Button NavigationButton(string label) =>
                Descendants(editor).OfType<Button>().Single(button => button.Text == label);
        });

    [Fact]
    public void NavigationCostBrushPreservesArtworkAndOtherOverrides() =>
        WithPaintingEditor((editor, preview, _, root) =>
        {
            var layer = editor.Definition.Layers[0];
            editor.Document.EditTile(layer, 2, 3, "Seed tile", tile =>
            {
                tile.Frame = new() { Tilesheet = "terrain", RegionName = "detail", XTile = 1, YTile = 1 };
                tile.Navigation = new NavigationSettings { Terrain = "Stone", Walkable = true };
            });

            var original = Assert.Single(layer.Tiles);
            var frame = original.Frame;
            SaveGestureBaseline(editor, root);
            Tool(editor, "Navigation").PerformClick();
            Application.DoEvents();
            var brush = Descendants(editor).OfType<ComboBox>().Single(control => control.AccessibleName == "Navigation brush");
            brush.SelectedItem = "Set cost";
            Descendants(editor).OfType<NumericUpDown>().Single(control => control.AccessibleName == "Traversal cost").Value = 5;
            ClickCell(preview, layer, 2, 3);
            Application.DoEvents();
            Assert.Same(frame, original.Frame);
            Assert.Equal("Stone", original.Navigation!.Terrain);
            Assert.Equal(5d, preview.Navigation!.Cost(new Point(2, 3)));
            Assert.True(original.Navigation.Walkable);

            brush.SelectedItem = "Inherit defaults";
            ClickCell(preview, layer, 2, 3);
            Application.DoEvents();
            Assert.Null(original.Navigation);
            Assert.Same(frame, original.Frame);
            Assert.Equal(1d, preview.Navigation!.Cost(new Point(2, 3)));

            editor.Document.History.Undo();
            Application.DoEvents();
            Assert.Equal(5d, preview.Navigation!.Cost(new Point(2, 3)));
        });

    [Fact]
    public void NavigationPreviewUsesThePermittedSideOfATwoColumnRing() =>
        WithPaintingEditor((editor, _, _, _) =>
        {
            var layer = editor.Definition.Layers[0];
            layer.Rows = 1;
            layer.Columns = 2;
            layer.WrapHorizontally = true;
            layer.Tiles.Add(new() { X = 0, Navigation = new() { Exit = NavigationDirections.W } });
            layer.Tiles.Add(new() { X = 1, Navigation = new() { Entry = NavigationDirections.E } });
            using var renderer = new ScenePreviewRenderer();
            renderer.Configure(editor.Definition, _ => null, _ => null);
            var goal = new Point(1, 0);
            var west = new NavigationPreview(renderer, layer, Point.Empty, goal, false);
            Assert.True(NavigationPreview.CrossesSeam(west.Path!, 1));

            layer.Tiles[0].Navigation = new() { Exit = NavigationDirections.E };
            layer.Tiles[1].Navigation = new() { Entry = NavigationDirections.W };
            var east = new NavigationPreview(renderer, layer, Point.Empty, goal, false);
            Assert.False(NavigationPreview.CrossesSeam(east.Path!, 1));
        });

    [Fact]
    public void NavigationPreviewSkipsMalformedFramesAndRebuildsSharedDefaultsAfterEdits() =>
        WithPaintingEditor((editor, _, tree, _) =>
        {
            var source = Assert.IsType<SceneTilesheetSource>(tree.Nodes[0].Tag);
            var region = Assert.Single(source.Definition.Regions);
            region.Frames = [null!, new() { XTile = 1, Navigation = new() { TraversalCost = 3 } }];
            var layer = editor.Definition.Layers[0];
            layer.Tiles.Add(new() { X = 1, Frame = source.CreateFrame(region, 1, 0) });
            layer.Tiles.Add(new() { X = 2, Frame = source.CreateFrame(region, 1, 0) });
            using var renderer = new ScenePreviewRenderer();
            renderer.Configure(editor.Definition, _ => source, _ => null);
            var preview = new NavigationPreview(renderer, layer, null, null, false);
            Assert.Equal(3d, preview.Cost(new Point(1, 0)));
            Assert.Equal(3d, preview.Cost(new Point(2, 0)));

            region.Frames[1].Navigation = new() { TraversalCost = 7 };
            var refreshed = new NavigationPreview(renderer, layer, null, null, false);
            Assert.Equal(7d, refreshed.Cost(new Point(1, 0)));
            Assert.Equal(7d, refreshed.Cost(new Point(2, 0)));
        });

    [Fact]
    public void NavigationPreviewResolvesAuthoredDefaultsAndWrapsWithTheLayer() =>
        WithPaintingEditor((editor, _, tree, _) =>
        {
            var source = Assert.IsType<SceneTilesheetSource>(tree.Nodes[0].Tag);
            var region = Assert.Single(source.Definition.Regions);
            region.Navigation = new NavigationSettings { Walkable = false, TraversalCost = 8 };
            region.Frames.Add(new() { XTile = 1, YTile = 0, Navigation = new() { Walkable = true } });
            var layer = editor.Definition.Layers[0];
            layer.Rows = 1;
            layer.Columns = 4;
            layer.Tiles.Add(new() { X = 1, Frame = source.CreateFrame(region, 0, 0) });
            layer.Tiles.Add(new()
            {
                X = 2,
                Frame = source.CreateFrame(region, 1, 0),
                Navigation = new NavigationSettings { TraversalCost = 4 }
            });

            using var renderer = new ScenePreviewRenderer();
            renderer.Configure(editor.Definition, _ => source, _ => null);
            var target = new Point(3, 0);
            var blocked = new NavigationPreview(renderer, layer, Point.Empty, target, true);
            Assert.False(blocked.IsWalkable(new Point(1, 0)));
            Assert.True(blocked.IsWalkable(new Point(2, 0)));
            Assert.Equal(4d, blocked.Cost(new Point(2, 0)));
            Assert.False(blocked.Path!.Found);
            Assert.DoesNotContain(target, blocked.Reachable!.Keys);

            layer.WrapHorizontally = true;
            var wrapped = new NavigationPreview(renderer, layer, Point.Empty, target, true);
            Assert.Equal(1d, wrapped.Path!.TotalCost);
            Assert.Equal(5d, wrapped.Reachable![new Point(2, 0)]);
        });
}
