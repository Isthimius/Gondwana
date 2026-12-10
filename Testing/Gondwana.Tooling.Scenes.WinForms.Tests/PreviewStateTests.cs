using Gondwana.Drawing.Animation.GANI;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    /// <summary>Apply and source Assign commands follow the same validated paint source used by the scene editing tools.</summary>
    [Fact]
    public void ApplyCommandsRequireAValidSelectedPaintSource() => WithPaintingEditor((editor, _, sources, root) =>
    {
        var commands = new[]
        {
            Tool(editor, "Apply to selection", "GscnPaintSourcePreviewToolbar"),
            Tool(editor, "Apply to selection", "GscnTileToolbar")
        };

        var frameAssign = Tool(editor, "Assign", "GscnGtsToolbar");
        var animationAssign = Tool(editor, "Assign", "GscnAnimationToolbar");

        void AssertAvailable(bool enabled, bool animation = false)
        {
            Assert.All(commands, command => Assert.Equal(enabled, command.Enabled));
            Assert.Equal(enabled && !animation, frameAssign.Enabled);
            Assert.Equal(enabled && animation, animationAssign.Enabled);
        }

        sources.SelectedNode = sources.Nodes[0];
        sources.Focus();
        editor.Document.History.ResetSaved();
        AssertAvailable(false);

        foreach (var command in commands)
            command.PerformClick();

        Assert.Empty(editor.Definition.Layers[0].Tiles);
        Assert.False(editor.Document.IsDirty);
        Assert.False(editor.Document.History.CanUndo);
        SelectPaintFrame(sources);
        AssertAvailable(true);
        sources.SelectedNode = sources.Nodes[0];
        AssertAvailable(false);
        SelectPaintFrame(sources);
        AssertAvailable(true);
        editor.Document.RemoveTilesheetSource("terrain");
        Application.DoEvents();
        AssertAvailable(false);
        editor.Document.History.Undo();
        Application.DoEvents();
        SelectPaintFrame(sources);
        AssertAvailable(true);

        AddPaintPreviewAnimation(editor, root);
        var animations = AnimationSourceTree(editor);
        AssertAvailable(true, animation: true);
        animations.SelectedNode = animations.Nodes[0];
        AssertAvailable(false);
        animations.SelectedNode = animations.Nodes[0].Nodes[0];
        AssertAvailable(true, animation: true);
        editor.Document.History.ResetSaved();

        string path = Path.Combine(root, "paint.gani");
        var invalid = AnimationDefinitionSerializer.Instance.Load(path);
        invalid.Frames.Clear();
        AnimationDefinitionSerializer.Instance.Save(path, invalid);
        editor.ReloadSources();
        Application.DoEvents();
        animations.SelectedNode = animations.Nodes[0].Nodes[0];
        animations.Focus();
        AssertAvailable(false);
        Assert.False(editor.Document.IsDirty);
        Assert.False(editor.Document.History.CanUndo);
    });

    /// <summary>Static, empty, hidden, and different-definition selections cannot overwrite the chosen playback preference.</summary>
    /// <param name="playing">Whether the user leaves playback running or explicitly pauses it.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SelectionPreviewRetainsPlaybackPreferenceAcrossSelectionChanges(bool playing) =>
        WithPaintingEditor((editor, scene, _, root) =>
        {
            AddPaintPreviewAnimation(editor, root);
            var original = editor.Definition;
            var layer = original.Layers[0];
            editor.Document.EditTile(layer, 0, 0, "First animation", tile => tile.AnimationKey = "paint.cycle");
            editor.Document.EditTile(layer, 1, 0, "Second animation", tile => tile.AnimationKey = "paint.cycle");
            editor.Document.EditTile(layer, 2, 0, "Static frame", tile =>
                tile.Frame = new() { Tilesheet = "terrain", RegionName = "detail", XTile = 0, YTile = 0 });
            var empty = editor.Document.AddDefinition();
            editor.SelectDefinition(original);
            SelectDropLayer(editor, layer);
            SelectPreviewCells(editor, scene, layer, new Rectangle(0, 0, 1, 1));
            var preview = SelectionPreview(editor);
            var play = SelectionPreviewPlay(editor);
            editor.Document.History.ResetSaved();
            Assert.True(preview.IsPlaying);

            if (!playing)
                play.PerformClick();

            Assert.Equal(playing, preview.IsPlaying);
            SelectPreviewCells(editor, scene, layer, new Rectangle(1, 0, 1, 1));
            Assert.Equal(playing, preview.IsPlaying);
            Assert.Equal(0, preview.CurrentFrameIndex);
            SelectPreviewCells(editor, scene, layer, new Rectangle(2, 0, 1, 1));
            Assert.True(preview.IsShowingSourceFrame);
            Assert.False(preview.IsPlaying);
            Assert.False(play.Enabled);
            SelectPreviewCells(editor, scene, layer, new Rectangle(1, 0, 1, 1));
            Assert.Equal(playing, preview.IsPlaying);
            SelectPreviewCells(editor, scene, layer, new Rectangle(3, 0, 1, 1));
            Assert.True(preview.IsShowingSourceFrame);
            Assert.False(preview.IsPlaying);
            Assert.False(play.Enabled);
            SelectPreviewCells(editor, scene, layer, new Rectangle(0, 0, 2, 1));
            Assert.True(preview.IsShowingSourceFrame);
            Assert.False(preview.IsPlaying);
            Assert.False(play.Enabled);

            editor.SelectDefinition(empty);
            Application.DoEvents();
            Assert.Equal(Rectangle.Empty, editor.SelectedCells);
            Assert.True(preview.IsShowingSourceFrame);
            Assert.False(preview.IsPlaying);
            Assert.False(play.Enabled);
            editor.SelectDefinition(original);
            SelectDropLayer(editor, layer);
            SelectPreviewCells(editor, scene, layer, new Rectangle(0, 0, 1, 1));
            Assert.Equal(playing, preview.IsPlaying);
            Assert.True(play.Enabled);

            var pane = PreviewPane(editor, "Selection preview");
            pane.Hide();
            Application.DoEvents();
            Assert.False(preview.IsPlaying);
            SelectPreviewCells(editor, scene, layer, new Rectangle(1, 0, 1, 1));
            Assert.False(preview.IsPlaying);
            Assert.True(editor.ShowPane("Selection preview"));
            Application.DoEvents();
            Assert.Equal(playing, preview.IsPlaying);
            Assert.Equal(playing ? "Pause" : "Play", play.Text);
            Assert.False(editor.Document.IsDirty);
            Assert.False(editor.Document.History.CanUndo);
        });

    /// <summary>The independent paint-source preview retains its own preference through source changes and automatic pauses.</summary>
    /// <param name="playing">Whether the user leaves playback running or explicitly pauses it.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PaintSourcePreviewRetainsPlaybackPreferenceAcrossSourceChanges(bool playing) =>
        WithPaintingEditor((editor, _, sources, root) =>
        {
            AddPaintPreviewAnimation(editor, root);
            string secondPath = Path.Combine(root, "other.gani");
            var second = AnimationDefinitionSerializer.Instance.Load(Path.Combine(root, "paint.gani"));
            second.Key = "paint.other";
            AnimationDefinitionSerializer.Instance.Save(secondPath, second);
            editor.AddAnimationSources([secondPath]);
            Application.DoEvents();
            var animations = AnimationSourceTree(editor);
            var nodes = animations.Nodes.Cast<TreeNode>().SelectMany(node => node.Nodes.Cast<TreeNode>()).ToArray();
            var firstNode = nodes.Single(node => node.Text == "paint.cycle");
            var secondNode = nodes.Single(node => node.Text == "paint.other");
            animations.SelectedNode = firstNode;
            animations.Focus();
            var preview = PaintSourcePreview(editor);
            var play = PaintPreviewPlay(editor);
            editor.Document.History.ResetSaved();
            Assert.True(preview.IsPlaying);

            if (!playing)
                play.PerformClick();

            animations.SelectedNode = secondNode;
            Assert.Equal(playing, preview.IsPlaying);
            SelectPaintFrame(sources);
            Assert.True(preview.IsShowingSourceFrame);
            Assert.False(preview.IsPlaying);
            Assert.False(play.Enabled);
            animations.SelectedNode = firstNode;
            Assert.Equal(playing, preview.IsPlaying);
            animations.SelectedNode = firstNode.Parent;
            Assert.True(preview.IsShowingSourceFrame);
            Assert.False(preview.IsPlaying);
            Assert.False(play.Enabled);
            animations.SelectedNode = secondNode;
            Assert.Equal(playing, preview.IsPlaying);

            var pane = PreviewPane(editor, "Paint source preview");
            pane.Hide();
            Application.DoEvents();
            Assert.False(preview.IsPlaying);
            animations.SelectedNode = firstNode;
            Assert.False(preview.IsPlaying);
            Assert.True(editor.ShowPane("Paint source preview"));
            Application.DoEvents();
            Assert.Equal(playing, preview.IsPlaying);
            Assert.Equal(playing ? "Pause" : "Play", play.Text);
            Assert.False(editor.Document.IsDirty);
            Assert.False(editor.Document.History.CanUndo);
        });

    private static ToolStripButton SelectionPreviewPlay(SceneEditorControl editor) =>
        Descendants(editor).OfType<ToolStrip>().Single(bar => bar.Name == "GscnSelectionPreviewToolbar")
            .Items.OfType<ToolStripButton>().Single(button => button.Text is "Play" or "Pause");

    private static DockContent PreviewPane(SceneEditorControl editor, string name) =>
        Descendants(editor).OfType<DockPanel>().Single().Contents.OfType<DockContent>()
            .Single(content => content.Text == name);
}
