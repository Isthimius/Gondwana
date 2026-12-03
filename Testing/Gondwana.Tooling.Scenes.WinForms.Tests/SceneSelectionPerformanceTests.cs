using System.Reflection;
using Gondwana.Scenes.GSCN;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Fact]
    public void SelectionDropMatchingRequiresEveryCellAndUsesFirstAuthoredEntry()
    {
        var cells = new Rectangle(1, 1, 2, 1);
        var first = new SceneLayerTileDefinition { X = 1, Y = 1, AnimationKey = "water" };
        var duplicate = new SceneLayerTileDefinition { X = 1, Y = 1 };
        var second = new SceneLayerTileDefinition { X = 2, Y = 1, AnimationKey = "water" };
        var outside = new SceneLayerTileDefinition { X = 0, Y = 0 };
        static bool Matches(SceneLayerTileDefinition tile) => tile.AnimationKey == "water";

        Assert.True(SceneEditorControl.SelectionMatchesDrop([outside, first, duplicate, second], cells, Matches));
        Assert.False(SceneEditorControl.SelectionMatchesDrop([outside, first, duplicate], cells, Matches));
        Assert.False(SceneEditorControl.SelectionMatchesDrop([duplicate, first, second], cells, Matches));
        Assert.False(SceneEditorControl.SelectionMatchesDrop([first, second], new Rectangle(0, 0, 100000, 100000), Matches));
    }

    [Fact]
    public void MatchingSelectionDropScansAuthoredTilesOnlyOnce()
    {
        var cells = new Rectangle(0, 0, 50, 40);
        var authored = Enumerable.Range(0, cells.Width * cells.Height)
            .Select(index => new SceneLayerTileDefinition { X = index % cells.Width, Y = index / cells.Width })
            .ToArray();
        int scans = 0;
        int visits = 0;

        IEnumerable<SceneLayerTileDefinition> Tiles()
        {
            scans++;

            foreach (var tile in authored)
            {
                visits++;
                yield return tile;
            }
        }

        Assert.True(SceneEditorControl.SelectionMatchesDrop(Tiles(), cells, tile => tile is not null));
        Assert.Equal(1, scans);
        Assert.Equal(cells.Width * cells.Height, visits);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SmallSelectionDoesNotAllocateAnotherFullLayer(bool hidden) => WithResourceDropEditor((editor, scene, _) =>
    {
        var layer = editor.Definition.Layers[0];
        editor.Document.Edit(layer, "Resize layer", () =>
        {
            layer.Columns = 200;
            layer.Rows = 200;
        });
        Application.DoEvents();
        SelectDropLayer(editor, layer);
        var preview = SelectionPreview(editor);
        var pane = Assert.IsAssignableFrom<DockContent>(preview.Parent);

        if (hidden)
            pane.Hide();

        Tool(editor, "Select").PerformClick();
        var start = PreviewCellPoint(scene, layer, 1, 1);
        var end = PreviewCellPoint(scene, layer, 2, 1);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Pointer(scene, "OnMouseDown", start);
        Pointer(scene, "OnMouseMove", end);
        Pointer(scene, "OnMouseUp", end);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(new Rectangle(1, 1, 2, 1), editor.SelectedCells);
        Assert.True(allocated < 8_000_000, $"Selecting two cells allocated {allocated:N0} managed bytes.");

        var imageField = typeof(SceneEditorControl).GetField("_selectionImage", BindingFlags.Instance | BindingFlags.NonPublic)!;

        if (hidden)
        {
            Assert.Null(imageField.GetValue(editor));
            editor.ShowPane("Selection preview");
            Application.DoEvents();
        }

        var image = Assert.IsType<Bitmap>(imageField.GetValue(editor));
        Assert.Equal(new Size(layer.TileWidth * 2, layer.TileHeight), image.Size);
        Assert.True(preview.IsShowingSourceFrame);
        Assert.False(preview.IsPlaying);

        editor.Document.Edit(layer, "Resize cells", () =>
        {
            layer.TileWidth *= 2;
            layer.OriginPx = new Point(-40, 32);
        });
        Application.DoEvents();
        image = Assert.IsType<Bitmap>(imageField.GetValue(editor));
        Assert.Equal(new Size(layer.TileWidth * 2, layer.TileHeight), image.Size);
    });

    [Fact]
    public void SelectionPreviewRefreshesHiddenChangesAndRetainsPlaybackChoice() => WithPaintingEditor((editor, scene, _, root) =>
    {
        AddPaintPreviewAnimation(editor, root);
        var layer = editor.Definition.Layers[0];
        SelectPreviewCells(editor, scene, layer, new Rectangle(0, 0, 1, 1));
        editor.Document.EditTile(layer, 0, 0, "Assign animation", tile => tile.AnimationKey = "paint.cycle");
        Application.DoEvents();
        var preview = SelectionPreview(editor);
        var pane = Assert.IsAssignableFrom<DockContent>(preview.Parent);
        var play = Descendants(editor).OfType<ToolStrip>().Single(bar => bar.Name == "GscnSelectionPreviewToolbar")
            .Items.OfType<ToolStripButton>().Single(button => button.Text is "Play" or "Pause");

        foreach (bool playing in new[] { true, false })
        {
            Assert.Equal(playing, preview.IsPlaying);
            pane.Hide();
            Assert.False(preview.IsPlaying);
            editor.Document.EditTile(layer, 0, 0, "Edit while hidden", tile => tile.EnableFog = !tile.EnableFog);
            Application.DoEvents();
            editor.Document.History.ResetSaved();
            editor.ShowPane("Selection preview");
            Application.DoEvents();
            Assert.Equal(playing, preview.IsPlaying);
            Assert.False(editor.Document.IsDirty);

            if (playing)
                play.PerformClick();
        }
    });
}
