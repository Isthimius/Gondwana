using Gondwana.Drawing;
using Newtonsoft.Json;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Fact]
    public void AssignmentToolbarsFollowTheActiveSourceWithoutRequiringASceneTarget() =>
        WithPaintingEditor((editor, _, sources, root) =>
        {
            var frameAssign = Tool(editor, "Assign", "GscnGtsToolbar");
            var animationAssign = Tool(editor, "Assign", "GscnAnimationToolbar");
            var previewApply = Tool(editor, "Apply to selection", "GscnPaintSourcePreviewToolbar");
            var selectionTools = Descendants(editor).OfType<ToolStrip>()
                .Single(bar => bar.Name == "GscnSelectionPreviewToolbar");
            Assert.Equal(ToolStripItemDisplayStyle.ImageAndText, frameAssign.DisplayStyle);
            Assert.Equal(frameAssign.DisplayStyle, animationAssign.DisplayStyle);
            Assert.Equal(frameAssign.TextImageRelation, animationAssign.TextImageRelation);
            Assert.NotNull(frameAssign.Image);
            Assert.NotNull(animationAssign.Image);
            Assert.Equal(ToolStripItemDisplayStyle.Image, previewApply.DisplayStyle);
            Assert.NotNull(previewApply.Image);
            Assert.DoesNotContain(selectionTools.Items.OfType<ToolStripButton>(), button => button.Text == "Apply to selection");
            Assert.Same(selectionTools, Tool(editor, "Erase selection", "GscnSelectionPreviewToolbar").Owner);
            Assert.DoesNotContain(animationAssign.Owner!.Items.OfType<ToolStripButton>(), button => button.Text == "Clear");

            sources.SelectedNode = sources.Nodes[0];
            sources.Focus();
            AssertAvailable(frame: false, animation: false);
            SelectPaintFrame(sources);
            AssertAvailable(frame: true, animation: false);
            AddPaintPreviewAnimation(editor, root);
            var animations = AnimationSourceTree(editor);
            AssertAvailable(frame: false, animation: true);

            // Both panes retain a selected payload; only the active pane supplies the brush.
            SelectPaintFrame(sources);
            Assert.NotNull(animations.SelectedNode?.Parent);
            AssertAvailable(frame: true, animation: false);
            animations.Focus();
            AssertAvailable(frame: false, animation: true);
            SelectPaintFrame(sources);
            AssertAvailable(frame: true, animation: false);
            animations.SelectedNode = animations.Nodes[0];
            AssertAvailable(frame: false, animation: false);
            animations.Focus();
            sources.Focus();
            AssertAvailable(frame: true, animation: false);
            sources.SelectedNode = sources.Nodes[0];
            AssertAvailable(frame: false, animation: false);

            var layer = Assert.Single(editor.Definition.Layers);
            Assert.True(editor.Document.RemoveLayer(layer));
            Application.DoEvents();
            editor.Document.History.ResetSaved();
            Assert.Equal(Rectangle.Empty, editor.SelectedCells);
            SelectPaintFrame(sources);
            AssertAvailable(frame: true, animation: false);
            frameAssign.PerformClick();
            previewApply.PerformClick();
            animations.SelectedNode = animations.Nodes[0].Nodes[0];
            animations.Focus();
            AssertAvailable(frame: false, animation: true);
            animationAssign.PerformClick();
            previewApply.PerformClick();
            Application.DoEvents();
            Assert.Empty(editor.Definition.Layers);
            Assert.False(editor.Document.IsDirty);
            Assert.False(editor.Document.History.CanUndo);

            void AssertAvailable(bool frame, bool animation)
            {
                Assert.Equal(frame, frameAssign.Enabled);
                Assert.Equal(animation, animationAssign.Enabled);
                Assert.Equal(frame || animation, previewApply.Enabled);
            }
        });

    [Theory]
    [InlineData("GscnGtsToolbar", false, false)]
    [InlineData("GscnAnimationToolbar", true, false)]
    [InlineData("GscnPaintSourcePreviewToolbar", false, false)]
    [InlineData("GscnPaintSourcePreviewToolbar", true, false)]
    [InlineData("GscnSelectionPreviewToolbar", false, true)]
    [InlineData("GscnTileToolbar", false, true)]
    public void AssignmentAndEraseCommandsEditTheWholeMixedSelectionInOneUndo(
        string toolbar,
        bool animation,
        bool erase) => WithPaintingEditor((editor, scene, sources, root) =>
    {
        AddPaintPreviewAnimation(editor, root);
        var document = editor.Document;
        var layer = editor.Definition.Layers[0];
        var cells = new Rectangle(1, 1, 2, 2);
        document.EditTile(layer, 1, 1, "Seed static placement", tile =>
        {
            tile.Frame = new() { Tilesheet = "terrain", RegionName = "detail", XTile = 0, YTile = 1 };
            tile.Nickname = "static";
            tile.Transform = TileTransform.Rotate90;
            tile.EnableFog = true;
        });
        document.EditTile(layer, 2, 1, "Seed animated placement", tile =>
        {
            tile.Frame = new() { Tilesheet = "terrain", RegionName = "detail", XTile = 1, YTile = 1 };
            tile.AnimationKey = "paint.cycle";
            tile.EnableAnimator = true;
            tile.StartAnimation = true;
            tile.Nickname = "animated";
            tile.Transform = TileTransform.FlipVertical;
        });
        document.EditTile(layer, 1, 2, "Seed metadata-only placement", tile =>
        {
            tile.Nickname = "metadata";
            tile.EnableFog = true;
            tile.Visible = false;
        });
        document.EditTile(layer, 7, 7, "Seed outside placement", tile =>
        {
            tile.Frame = new() { Tilesheet = "terrain", RegionName = "detail" };
            tile.Nickname = "outside";
        });
        Application.DoEvents();
        document.History.ResetSaved();
        string before = JsonConvert.SerializeObject(layer.Tiles);
        var outside = layer.Tiles.Single(tile => tile.Nickname == "outside");
        string outsideBefore = JsonConvert.SerializeObject(outside);
        var metadata = layer.Tiles.Where(tile => cells.Contains(tile.X, tile.Y)).ToDictionary(
            tile => new Point(tile.X, tile.Y),
            tile => (tile.Id, tile.Nickname, tile.Transform, tile.EnableFog, tile.Visible));
        SelectPreviewCells(editor, scene, layer, cells);

        if (erase)
        {
            sources.SelectedNode = sources.Nodes[0];
            sources.Focus();
        }
        else if (animation)
            AnimationSourceTree(editor).Focus();
        else
            SelectPaintFrame(sources, 1, 1);

        Assert.True(editor.CommitEdits());
        Application.DoEvents();
        Assert.Equal(cells, editor.SelectedCells);
        string commandName = erase
            ? "Erase selection"
            : toolbar is "GscnGtsToolbar" or "GscnAnimationToolbar" ? "Assign" : "Apply to selection";
        var command = Tool(editor, commandName, toolbar);
        Assert.True(command.Enabled);
        command.PerformClick();
        Assert.Equal(cells, editor.SelectedCells);
        Application.DoEvents();
        Assert.Equal(cells, editor.SelectedCells);

        if (erase)
            Assert.Same(outside, Assert.Single(layer.Tiles));
        else
        {
            var assigned = layer.Tiles.Where(tile => cells.Contains(tile.X, tile.Y)).ToArray();
            Assert.Equal(4, assigned.Length);
            Assert.All(assigned, tile =>
            {
                Assert.Equal(animation ? "paint.cycle" : null, tile.AnimationKey);
                Assert.Equal(("terrain", "detail", animation ? 0 : 1, animation ? 0 : 1), FrameValues(tile));
                Assert.Equal(animation, tile.StartAnimation);

                if (animation)
                    Assert.True(tile.EnableAnimator);

                if (metadata.TryGetValue(new Point(tile.X, tile.Y), out var original))
                    Assert.Equal(original, (tile.Id, tile.Nickname, tile.Transform, tile.EnableFog, tile.Visible));
            });
            Assert.Equal(4, assigned.Select(tile => tile.Frame).Distinct(ReferenceEqualityComparer.Instance).Count());
        }

        Assert.Equal(outsideBefore, JsonConvert.SerializeObject(outside));
        string after = JsonConvert.SerializeObject(layer.Tiles);
        command.PerformClick(); // Repeating the same assignment or erase must not create another action.
        Application.DoEvents();
        Assert.Equal(after, JsonConvert.SerializeObject(layer.Tiles));
        Assert.Equal(cells, editor.SelectedCells);
        document.History.Undo();
        Application.DoEvents();
        Assert.Equal(before, JsonConvert.SerializeObject(layer.Tiles));
        Assert.Equal(cells, editor.SelectedCells);
        Assert.False(document.History.CanUndo);
        Assert.False(document.IsDirty);
        document.History.Redo();
        Application.DoEvents();
        Assert.Equal(after, JsonConvert.SerializeObject(layer.Tiles));
        Assert.Equal(cells, editor.SelectedCells);
        Assert.Equal(outsideBefore, JsonConvert.SerializeObject(outside));

        if (!erase)
        {
            Tool(editor, "Erase selection", "GscnSelectionPreviewToolbar").PerformClick();
            Application.DoEvents();
            Assert.Same(outside, Assert.Single(layer.Tiles));
            Assert.Equal(cells, editor.SelectedCells);
            document.History.Undo();
            Application.DoEvents();
            Assert.Equal(after, JsonConvert.SerializeObject(layer.Tiles));
            Assert.Equal(cells, editor.SelectedCells);
        }
    });
}
