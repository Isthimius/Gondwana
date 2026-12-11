using System.Reflection;
using Gondwana.Assets;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Animations.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Fact]
    public void PaintSourcePreviewShowsTheBrushIndependentlyOfSelectedCells() => WithPaintingEditor((editor, scene, tree, root) =>
    {
        WritePaintPreviewAtlas(root);
        editor.ReloadSources();
        Application.DoEvents();
        var layer = editor.Definition.Layers[0];
        SelectDropLayer(editor, layer);
        editor.Document.EditTile(layer, 0, 0, "Set frame", tile =>
            tile.Frame = new() { Tilesheet = "terrain", RegionName = "detail", XTile = 0, YTile = 0 });
        Application.DoEvents();
        SelectPaintFrame(tree, 1, 1);
        SelectPreviewCells(editor, scene, layer, new Rectangle(0, 0, 1, 1));
        var selection = SelectionPreview(editor);
        var paint = PaintSourcePreview(editor);
        editor.Document.History.ResetSaved();
        AssertPreviewColor(selection, Color.SteelBlue);
        AssertPreviewColor(paint, Color.Coral);

        SelectPreviewCells(editor, scene, layer, new Rectangle(0, 0, 2, 2));
        Assert.True(selection.IsShowingSourceFrame);
        AssertPreviewColor(paint, Color.Coral);
        SelectPaintFrame(tree, 1, 0);
        AssertPreviewColor(paint, Color.Goldenrod);
        Assert.Equal(new Rectangle(0, 0, 2, 2), editor.SelectedCells);
        Assert.False(editor.Document.IsDirty);
        Assert.False(editor.Document.History.CanUndo);
        Assert.False(PaintPreviewPlay(editor).Enabled);

        var roles = Descendants(editor).OfType<Label>()
            .Where(label => label.AccessibleName?.EndsWith("preview role", StringComparison.Ordinal) == true).ToArray();
        Assert.Equal(new[] { "Paint source", "Scene selection" }, roles.Select(label => label.Text).Order());
        Assert.NotEqual(roles[0].BackColor, roles[1].BackColor);
        Assert.True(editor.ShowPane("Preview")); // Preserve the old public name as an alias.
        Assert.True(editor.IsPaneVisible("Selection preview"));
    });

    [Fact]
    public void PaintSourcePreviewPlaybackAndZoomDoNotChangeTheSelectionOrDocument() => WithPaintingEditor((editor, scene, _, root) =>
    {
        WritePaintPreviewAtlas(root);
        editor.ReloadSources();
        AddPaintPreviewAnimation(editor, root);
        var layer = editor.Definition.Layers[0];
        SelectDropLayer(editor, layer);
        SelectPreviewCells(editor, scene, layer, new Rectangle(0, 0, 1, 1));
        editor.Document.EditTile(layer, 0, 0, "Assign animation", tile => tile.AnimationKey = "paint.cycle");
        Application.DoEvents();
        var selection = SelectionPreview(editor);
        var paint = PaintSourcePreview(editor);
        var play = PaintPreviewPlay(editor);
        editor.Document.History.ResetSaved();
        Assert.True(paint.IsPlaying);
        Assert.True(selection.IsPlaying);
        play.PerformClick();
        Assert.False(paint.IsPlaying);
        Assert.True(selection.IsPlaying);
        paint.Step();
        Assert.Equal(1, paint.CurrentFrameIndex);
        AssertPreviewColor(paint, Color.Goldenrod);

        SelectPreviewCells(editor, scene, layer, new Rectangle(1, 1, 1, 1));
        Assert.False(paint.IsPlaying);
        Assert.Equal(1, paint.CurrentFrameIndex);
        var toolbar = Descendants(editor).OfType<ToolStrip>().Single(bar => bar.Name == "GscnPaintSourcePreviewToolbar");
        toolbar.Items.OfType<ToolStripComboBox>().Single().SelectedIndex = 2;
        AssertPreviewColor(paint, Color.Goldenrod);

        var pane = Descendants(editor).OfType<DockPanel>().Single().Contents.OfType<DockContent>()
            .Single(content => content.Text == "Paint source preview");
        pane.Hide();
        editor.ShowPane("Paint source preview");
        Assert.False(paint.IsPlaying);
        play.PerformClick();
        Assert.True(paint.IsPlaying);
        pane.Hide();
        Application.DoEvents();
        Assert.False(paint.IsPlaying);
        editor.ShowPane("Paint source preview");
        Application.DoEvents();
        Assert.True(paint.IsPlaying);
        Assert.Equal(new Rectangle(1, 1, 1, 1), editor.SelectedCells);
        Assert.False(editor.Document.IsDirty);
        Assert.False(editor.Document.History.CanUndo);
    });

    [Fact]
    public void PaintSourcePreviewFollowsTheActiveSourcePaneAndClearsRemovedSources() => WithPaintingEditor((editor, _, tree, root) =>
    {
        WritePaintPreviewAtlas(root);
        editor.ReloadSources();
        AddPaintPreviewAnimation(editor, root);
        var paint = PaintSourcePreview(editor);
        Assert.False(paint.IsShowingSourceFrame);
        SelectPaintFrame(tree, 1, 1);
        Assert.True(paint.IsShowingSourceFrame);
        AssertPreviewColor(paint, Color.Coral);
        AnimationSourceTree(editor).Focus();
        Assert.False(paint.IsShowingSourceFrame);
        AssertPreviewColor(paint, Color.SteelBlue);
        Assert.IsType<TilesheetSourceBrowser>(tree.Parent).Frames.Focus();
        Assert.True(paint.IsShowingSourceFrame);
        AssertPreviewColor(paint, Color.Coral);

        editor.Document.RemoveTilesheetSource("terrain");
        Application.DoEvents();
        Assert.True(paint.IsShowingSourceFrame);
        Assert.False(paint.IsPlaying);
        Assert.Null(typeof(AnimationPreviewControl).GetField("_sourcePreview", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(paint));
        Assert.False(PaintPreviewPlay(editor).Enabled);
        editor.Document.History.Undo();
        Application.DoEvents();
        SelectPaintFrame(tree, 0, 0);
        AssertPreviewColor(paint, Color.SteelBlue);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PaintSourcePreviewResolvesExactLooseAndPackedAnimationMembers(bool packed) => WithResourceDropEditor((editor, _, root) =>
    {
        var (_, cycle) = CreateDropResources(root, packed);

        if (packed)
            editor.AddPackedAnimationSource(new(
                new(cycle.Address.Location.Path, AssetTypes.AnimationDefinition, cycle.Address.Location.AssetEntryName),
                cycle.Address.Member));
        else
            editor.AddAnimationSources([cycle.Address.Location.Path]);

        Application.DoEvents();
        var tree = AnimationSourceTree(editor);
        tree.SelectedNode = tree.Nodes[0].Nodes.Cast<TreeNode>().Single(node => node.Text == "water.flow");
        var preview = PaintSourcePreview(editor);
        Assert.False(preview.IsShowingSourceFrame);
        var definition = (AnimationDefinition)typeof(AnimationPreviewControl)
            .GetField("_definition", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(preview)!;
        Assert.Equal("water.flow", definition.Key);
        var resolver = (Func<AnimationFrameDefinition, FramePreview?>)typeof(AnimationPreviewControl)
            .GetField("_resolver", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(preview)!;
        var resolved = resolver(definition.Frames[0]);
        Assert.NotNull(resolved);
        Assert.Equal(new Rectangle(16, 16, 16, 16), resolved.Value.SourceBounds);
        editor.Document.RemoveAnimationSource("water.flow");
        Application.DoEvents();
        Assert.True(preview.IsShowingSourceFrame);
        Assert.False(preview.IsPlaying);
        Assert.False(PaintPreviewPlay(editor).Enabled);
    });

    private static AnimationPreviewControl PaintSourcePreview(SceneEditorControl editor)
    {
        Assert.True(editor.ShowPane("Paint source preview"));
        Application.DoEvents();
        return Descendants(editor).OfType<AnimationPreviewControl>().Single(control => control.AccessibleName == "Active paint source");
    }

    private static ToolStripButton PaintPreviewPlay(SceneEditorControl editor) =>
        Descendants(editor).OfType<ToolStrip>().Single(bar => bar.Name == "GscnPaintSourcePreviewToolbar")
            .Items.OfType<ToolStripButton>().Single(button => button.Text is "Play" or "Pause");

    private static void AssertPreviewColor(AnimationPreviewControl preview, Color expected)
    {
        using var image = new Bitmap(preview.Width, preview.Height);
        preview.DrawToBitmap(image, preview.ClientRectangle);
        Assert.Equal(expected.ToArgb(), image.GetPixel(image.Width / 2, image.Height / 2).ToArgb());
    }

    private static void WritePaintPreviewAtlas(string root)
    {
        using var atlas = new Bitmap(32, 32);
        using var graphics = Graphics.FromImage(atlas);
        graphics.FillRectangle(Brushes.SteelBlue, 0, 0, 16, 16);
        graphics.FillRectangle(Brushes.Goldenrod, 16, 0, 16, 16);
        graphics.FillRectangle(Brushes.ForestGreen, 0, 16, 16, 16);
        graphics.FillRectangle(Brushes.Coral, 16, 16, 16, 16);
        atlas.Save(Path.Combine(root, "atlas.png"));
    }

    private static void AddPaintPreviewAnimation(SceneEditorControl editor, string root)
    {
        string path = Path.Combine(root, "paint.gani");
        AnimationDefinitionSerializer.Instance.Save(path, new AnimationDefinition
        {
            Key = "paint.cycle",
            CycleType = CycleType.Repeating,
            ThrottleTime = 60,
            TilesheetSources = [AnimationTilesheetSourceDefinition.Loose("terrain", "terrain.gts")],
            Frames =
            [
                new() { Tilesheet = "terrain", RegionName = "detail", XTile = 0, YTile = 0 },
                new() { Tilesheet = "terrain", RegionName = "detail", XTile = 1, YTile = 0 }
            ]
        });
        editor.AddAnimationSources([path]);
        Application.DoEvents();
        var tree = AnimationSourceTree(editor);
        tree.SelectedNode = tree.Nodes[0].Nodes[0];
        tree.Focus();
    }
}
