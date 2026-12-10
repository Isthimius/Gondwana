using System.Reflection;
using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Fact]
    public void AnimationBrowserSplitterResizesTreeAndFrameStrip() =>
        RunSta(() =>
        {
            using var host = new Form
            {
                Size = new Size(600, 500),
                Opacity = 0,
                ShowInTaskbar = false
            };
            using var browser = new AnimationSourceBrowser<SceneAnimationSource>(source => source.Definition, source => source.Resource, (_, _) => null);
            host.Controls.Add(browser);
            host.Show();
            Application.DoEvents();

            var splitter = Assert.Single(browser.Controls.OfType<Splitter>());
            var strip = Assert.Single(browser.Controls.Cast<Control>()
                .Where(control => control.AccessibleName == "Animation frames in cycle order"));

            Assert.Equal(DockStyle.Top, splitter.Dock);
            Assert.Equal(DockStyle.Top, browser.SourceTree.Dock);
            Assert.Equal(DockStyle.Fill, strip.Dock);

            int originalTreeHeight = browser.SourceTree.Height;
            int originalStripHeight = strip.Height;
            splitter.SplitPosition = originalTreeHeight + 30;
            Application.DoEvents();

            Assert.True(browser.SourceTree.Height > originalTreeHeight);
            Assert.True(strip.Height < originalStripHeight);
            int adjustedTreeHeight = browser.SourceTree.Height;
            browser.RefreshSources([]);
            Assert.Equal(adjustedTreeHeight, browser.SourceTree.Height);
        });

    [Fact]
    public void AnimationFrameStripOnlyStartsDragsFromItsFrameRow() => RunSta(() =>
    {
        var animation = new AnimationDefinition
        {
            Key = "walk",
            Frames = [new() { Tilesheet = "terrain", RegionName = "detail" }]
        };

        using var host = new Form { Size = new Size(600, 500), Opacity = 0, ShowInTaskbar = false };
        using var browser = new AnimationSourceBrowser<AnimationDefinition>(
            definition => definition,
            _ => new AuthoringResource(Path.Combine(Path.GetTempPath(), "frames.gani"), AssetTypes.AnimationDefinition),
            (_, _) => null);
        host.Controls.Add(browser);
        host.Show();
        browser.RefreshSources([animation]);
        browser.Select(animation.Key);
        Application.DoEvents();

        var strip = Assert.Single(browser.Controls.Cast<Control>(),
            control => control.AccessibleName == "Animation frames in cycle order");
        int drags = 0;
        browser.FrameDragged += (_, frame) =>
        {
            Assert.Same(animation.Frames[0], frame);
            drags++;
        };

        void Mouse(string method, Point point) => strip.GetType()
            .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(strip, [new MouseEventArgs(MouseButtons.Left, 1, point.X, point.Y, 0)]);

        var empty = new Point(15, strip.ClientSize.Height - 20);
        Assert.True(empty.Y > Math.Max(40, strip.Font.Height * 3) + strip.Font.Height + 14);
        Mouse("OnMouseDown", empty);
        Mouse("OnMouseMove", new Point(15, empty.Y - 30));
        Assert.Equal(0, drags);
        Mouse("OnMouseDown", new Point(15, 10));
        Mouse("OnMouseMove", new Point(15, 40));
        Assert.Equal(1, drags);
    });

    [Fact]
    public void TilesheetsBrowserSelectsAssignsAndDragsFramesWithoutRowNodes() =>
        WithPaintingEditor((editor, preview, tree, root) =>
        {
            var document = editor.Document;
            var layer = Assert.Single(editor.Definition.Layers);
            document.History.ResetSaved();
            var browser = Assert.IsType<TilesheetSourceBrowser>(tree.Parent);
            var frames = browser.Frames;
            Assert.True(editor.IsPaneVisible("Tilesheets"));
            Assert.Equal("tilesheet", tree.Nodes[0].ImageKey);
            Assert.Equal("region", tree.SelectedNode!.ImageKey);
            Assert.Empty(tree.SelectedNode.Nodes.Cast<TreeNode>());
            Assert.Equal(4, frames.VirtualListSize);
            Assert.True(frames.VirtualMode && frames.OwnerDraw);
            Assert.NotNull(frames.LargeImageList);
            Assert.Contains(Descendants(browser).OfType<Label>(), label => label.Text == "detail · 4 frames · 16 × 16 px");

            var toolbar = Descendants(editor).OfType<ToolStrip>().Single(bar => bar.Name == "GscnGtsToolbar");

            Assert.Equal(
                ["Reload sources", "Add GTS…", "Add from GAF…", "Remove", "Assign"],
                toolbar.Items.OfType<ToolStripButton>().Select(button => button.Text));

            Assert.True(browser.SelectFrame(1, 1));
            Assert.Equal("3", frames.Items[3].Text);
            Assert.Contains("(1, 1)", frames.Items[3].ToolTipText);
            Assert.Empty(layer.Tiles);
            Assert.False(document.IsDirty);

            var drag = Assert.IsType<Gondwana.Tooling.Assets.TilesheetFrameDrag>(
                SceneEditorControl.CreateSourceFrameDrag(frames.Items[3]));

            Assert.Equal(Path.Combine(root, "terrain.gts"), drag.Address.Location.Path);
            Assert.Equal(("detail", 1, 1), (drag.RegionName, drag.X, drag.Y));

            typeof(ListView).GetMethod("OnItemActivate", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(frames, [EventArgs.Empty]);

            var tile = Assert.Single(layer.Tiles);
            Assert.Equal(("terrain", "detail", 1, 1), FrameValues(tile));
            document.History.Undo();
            Application.DoEvents();
            Assert.Empty(layer.Tiles);
            Assert.False(document.IsDirty);

            Tool(editor, "Apply to selection", "GscnTileToolbar").PerformClick();
            Assert.NotNull(Assert.Single(layer.Tiles).Frame);
            Tool(editor, "Erase selection", "GscnTileToolbar").PerformClick();
            Assert.Empty(layer.Tiles);

            tree.SelectedNode = tree.Nodes[0];
            Assert.Equal(0, frames.VirtualListSize);
            Assert.Null(browser.SelectedFrameTag);
            tree.SelectedNode = tree.Nodes[0].Nodes[0];
            Assert.Equal(4, frames.VirtualListSize);
            toolbar.Items.OfType<ToolStripButton>().Single(button => button.Text == "Remove").PerformClick();
            Application.DoEvents();
            Assert.Empty(tree.Nodes.Cast<TreeNode>());
            Assert.Equal(0, frames.VirtualListSize);
            Assert.Null(browser.SelectedFrameTag);
            document.History.Undo();
            Application.DoEvents();
            Assert.Single(tree.Nodes.Cast<TreeNode>());
            Assert.Equal(4, frames.VirtualListSize);
            Assert.Null(browser.SelectedFrameTag);
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TilesheetsBrowserReloadsLargeOrMissingArtworkAndClearsOnMemberChange(bool missingImage) =>
        WithPaintingEditor((editor, preview, tree, root) =>
        {
            var browser = Assert.IsType<TilesheetSourceBrowser>(tree.Parent);
            string path = Path.Combine(root, "terrain.gts");
            var definition = TilesheetDefinitionSerializer.Instance.Load(path);
            definition.Regions[0].Area = new Rectangle(0, 0, 576, 416);
            definition.Regions.Add(new() { Name = "empty" });

            using (var image = new Bitmap(576, 416))
                image.Save(Path.Combine(root, "atlas.png"));

            if (missingImage)
                definition.Image.FilePath = "missing.png";

            TilesheetDefinitionSerializer.Instance.Save(path, definition);
            editor.Document.History.ResetSaved();
            editor.ReloadSources();
            Application.DoEvents();
            Assert.Equal(936, browser.Frames.VirtualListSize);
            Assert.True(browser.Frames.LargeImageList!.Images.Count < 936);
            Assert.True(browser.SelectFrame(30, 25));
            var item = browser.Frames.Items[930];
            Assert.Equal("930", item.Text);
            var drag = SceneEditorControl.CreateSourceFrameDrag(item);
            Assert.NotNull(drag);
            Assert.Equal((30, 25), (drag.X, drag.Y));
            Assert.Equal(missingImage, item.ImageIndex < 0);
            Assert.False(editor.Document.IsDirty);

            tree.SelectedNode = tree.Nodes[0].Nodes[1];
            Assert.Equal(0, browser.Frames.VirtualListSize);
            Assert.Null(browser.SelectedFrameTag);
            Assert.False(browser.SelectFrame(0, 0));
            tree.SelectedNode = tree.Nodes[0].Nodes[0];
            Assert.True(browser.SelectFrame(0, 0));
            editor.SelectDefinition(editor.Document.AddDefinition());
            Application.DoEvents();
            Assert.Empty(tree.Nodes.Cast<TreeNode>());
            Assert.Equal(0, browser.Frames.VirtualListSize);
            Assert.Null(browser.SelectedFrameTag);
        });
}
