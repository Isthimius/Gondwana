using System.Reflection;
using Gondwana.Scenes.GSCN;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Fact]
    public void NestedRenameAndMoveKeepThePlacementBindingThroughReplayAndMemberSwitch() =>
        WithResourceDropEditor((editor, preview, root) =>
        {
            var document = editor.Document;
            var scene = document.Definition;
            var layer = scene.Layers[0];
            PreparePlacementSource(editor, root);
            var placement = new SpritePlacementDefinition { Id = Guid.NewGuid(), TemplateKey = "guard", Position = new(1, 2) };
            layer.Sprites.Add(placement);
            document.History.ResetSaved();
            Application.DoEvents();
            var tree = SpriteStructureTree(editor);
            var node = SpriteStructureNode(editor, placement);
            tree.SelectedNode = node;
            Application.DoEvents();
            var grid = Descendants(editor).OfType<PropertyGrid>().Single(g => g.SelectedObject is SpritePlacementProperties);
            var properties = Assert.IsType<SpritePlacementProperties>(grid.SelectedObject);
            var field = typeof(ScenePreviewControl).GetField("_sprites", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var visuals = field.GetValue(preview);

            using (var group = document.History.BeginTransaction("Name and move"))
            {
                properties.Nickname = "Lookout";
                properties.Position = new(3, 4);
                group.Commit();
            }

            Check("Lookout");
            document.History.Undo();
            Check("(1, 2)");
            document.History.Redo();
            Check("Lookout");
            var other = document.AddDefinition();
            editor.SelectDefinition(scene);
            var current = SpriteStructureNode(editor, placement);
            Application.DoEvents();
            Assert.NotSame(other, document.Definition);
            Assert.Same(current, SpriteStructureNode(editor, placement));

            void Check(string label)
            {
                Application.DoEvents();
                Assert.Same(node, tree.SelectedNode);
                Assert.Contains(label, node.Text);
                Assert.Same(properties, grid.SelectedObject);
                Assert.Same(visuals, field.GetValue(preview));
            }
        });

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    [InlineData(1000)]
    public void PaintMoveAndReplayKeepPlacementNodesAndUnchangedVisuals(int count) =>
        WithResourceDropEditor((editor, preview, root) =>
        {
            var document = editor.Document;
            var layer = document.Definition.Layers[0];
            PreparePlacementSource(editor, root);

            for (int i = 0; i < count; i++)
            {
                layer.Sprites.Add(new()
                {
                    Id = Guid.NewGuid(),
                    TemplateKey = "guard",
                    Position = new(2, 2)
                });
            }

            document.History.ResetSaved();
            Application.DoEvents();
            var placement = layer.Sprites[^1];
            var tree = SpriteStructureTree(editor);
            var selected = SpriteStructureNode(editor, placement);
            tree.SelectedNode = selected;
            preview.SetZoom(3);
            preview.AutoScrollPosition = new Point(30, 30);
            Application.DoEvents();
            var offset = preview.AutoScrollPosition;
            var field = typeof(ScenePreviewControl).GetField("_sprites", BindingFlags.NonPublic | BindingFlags.Instance)!;
            IReadOnlyList<SceneSpriteVisual> Visuals() => Assert.IsAssignableFrom<IReadOnlyList<SceneSpriteVisual>>(field.GetValue(preview));
            var visuals = Visuals().ToArray();
            Assert.Equal(count, visuals.Length);
            var sources = Descendants(editor).OfType<TreeView>().Single(t => t.Name == "SpriteSources");
            var source = sources.Nodes[0];
            var revision = document.SourceReferenceSignature();

            void Check(int unchanged)
            {
                Application.DoEvents();
                Assert.Same(selected, tree.SelectedNode);
                Assert.Same(source, sources.Nodes[0]);
                Assert.Equal(offset, preview.AutoScrollPosition);
                Assert.Equal(revision, document.SourceReferenceSignature());
                var current = Visuals();

                for (int i = 0; i < unchanged; i++)
                    Assert.Same(visuals[i], current[i]);
            }

            tree.SelectedNode = selected.Parent;
            Application.DoEvents();
            Assert.Same(tree, selected.TreeView);
            tree.SelectedNode = selected;
            Check(count);
            document.EditTile(layer, 0, 0, "Change tile", tile => tile.Visible = !tile.Visible);
            Check(count);
            document.History.Undo();
            Check(count);
            document.History.Redo();
            Check(count);
            document.Edit(placement, "Move", () => placement.Position = new(3, 4));
            Check(count);
            Assert.Contains("(3, 4)", selected.Text);
            document.History.Undo();
            Check(count);
            Assert.Contains("(2, 2)", selected.Text);
            document.History.Redo();
            Check(count);
            var grid = Descendants(editor).OfType<PropertyGrid>().Single(g => g.SelectedObject is SpritePlacementProperties);
            var properties = Assert.IsType<SpritePlacementProperties>(grid.SelectedObject);
            properties.NudgeX = 7;
            Check(count - 1);
            Assert.Equal(7, Visuals()[^1].Sprite.NudgeX);
            document.History.Undo();
            Check(count - 1);
            Assert.NotEqual(7, Visuals()[^1].Sprite.NudgeX);
            document.History.Redo();
            Check(count - 1);
            Assert.Equal(7, Visuals()[^1].Sprite.NudgeX);

            // A property-grid move should retain the visual even when overrides already exist.
            visuals = Visuals().ToArray();
            properties.Position = new(5, 6);
            Check(count);
            Assert.Contains("(5, 6)", selected.Text);
            document.History.Undo();
            Check(count);
            Assert.Contains("(3, 4)", selected.Text);
            document.History.Redo();
            Check(count);
            Assert.Equal(new PointF(5, 6), properties.Position);
            Assert.Equal(7, properties.NudgeX);
        });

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
