using System.Reflection;
using Gondwana.Assets;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Animations.WinForms;
using Gondwana.Tooling.Studio.Sprites.WinForms;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

public sealed partial class SceneEditorTests
{
    [Fact]
    public void SpritesPanePersistsUnusedSourcesWithoutDiscoveringUnrelatedRowsOrDirtyingOnSelection() =>
        WithResourceDropEditor((editor, _, root) =>
        {
            var document = editor.Document;
            var scene = document.Definition;
            string path = Path.Combine(root, "actors.gspr");
            SpriteDefinitionSerializer.Instance.Save(path, new SpriteDefinition { Key = "guard" });
            SpriteDefinitionSerializer.Instance.Save(Path.Combine(root, "ambient.gspr"), new SpriteDefinition { Key = "ambient" });
            document.Save(Path.Combine(root, "scene.gscn"));

            editor.AddSpriteSources([path]);
            var source = Assert.Single(scene.SpriteSources);
            Assert.Equal("guard", source.TemplateKey);
            Assert.Empty(scene.Layers.SelectMany(layer => layer.Sprites));
            var tree = SpriteSourceTree(editor);
            var row = Assert.Single(SpriteSourceNodes(tree));
            Assert.StartsWith("guard", row.Text);
            Assert.Contains("0 placements", row.Text);
            Assert.Empty(row.Nodes);
            Assert.True(document.IsDirty);

            document.History.Undo();
            Application.DoEvents();
            Assert.Empty(scene.SpriteSources);
            Assert.Empty(SpriteSourceNodes(tree));
            Assert.False(document.IsDirty);
            document.History.Redo();
            Application.DoEvents();
            Assert.Equal("guard", Assert.Single(scene.SpriteSources).TemplateKey);
            document.Save(document.FilePath!);

            ResourceAddress? opened = null;
            editor.OpenSourceRequested += address => opened = address;
            tree.SelectedNode = Assert.Single(SpriteSourceNodes(tree));
            tree.ContextMenuStrip!.Items.Cast<ToolStripItem>().Single(item => item.Text == "Open source").PerformClick();
            Assert.Equal(new ResourceAddress(new AssetLocation(AssetTypes.SpriteDefinition, path), "guard"), opened);
            Assert.False(document.IsDirty);
            Assert.Empty(scene.Layers.SelectMany(layer => layer.Sprites));

            var other = document.AddDefinition();
            Application.DoEvents();
            Assert.Same(other, document.Definition);
            Assert.Empty(SpriteSourceNodes(tree));
            editor.SelectDefinition(scene);
            Application.DoEvents();
            Assert.StartsWith("guard", Assert.Single(SpriteSourceNodes(tree)).Text);
        });

    [Fact]
    public void SpritesPaneListsInstancesAcrossLayersAndSelectsTheExactPlacement() =>
        WithResourceDropEditor((editor, _, root) =>
        {
            var document = editor.Document;
            var path = Path.Combine(root, "actors.gspr");
            SpriteDefinitionSerializer.Instance.SaveAll(path, [new() { Key = "guard" }, new() { Key = "scout" }]);
            var location = new AssetLocation(AssetTypes.SpriteDefinition, path);
            var address = new ResourceAddress(location, "guard");
            var firstLayer = document.Definition.Layers[0];
            var secondLayer = document.AddLayer();
            var first = document.PlaceTemplate(firstLayer, address, new PointF(3, 4));
            var second = document.PlaceTemplate(secondLayer, address, first.Position);
            var scout = document.PlaceTemplate(firstLayer, new ResourceAddress(location, "scout"), first.Position);
            Assert.True(editor.ShowPane("Sprites"));
            editor.InvalidateSpriteOwners(reloadSaved: true);
            Application.DoEvents();
            document.History.ResetSaved();

            var tree = SpriteSourceTree(editor);
            TreeNode GuardTemplate() => SpriteSourceNodes(tree).Single(node => node.Text.StartsWith("guard", StringComparison.Ordinal));
            var file = Assert.Single(tree.Nodes.Cast<TreeNode>());
            Assert.Equal("actors.gspr", file.Text);
            Assert.Equal(2, file.Nodes.Count);
            var scoutTemplate = file.Nodes.Cast<TreeNode>().Single(node => node.Text.StartsWith("scout", StringComparison.Ordinal));
            Assert.Equal(SpriteStructureNode(editor, scout).Text, Assert.Single(scoutTemplate.Nodes.Cast<TreeNode>()).Text);
            var template = GuardTemplate();
            Assert.Contains("2 placements", template.Text);
            Assert.Equal(2, template.Nodes.Count);
            Assert.Equal(SpriteStructureNode(editor, first).Text, template.Nodes[0].Text);
            Assert.Equal(SpriteStructureNode(editor, second).Text, template.Nodes[1].Text);

            tree.SelectedNode = template.Nodes[1];
            Application.DoEvents();
            Assert.Same(SpriteStructureNode(editor, second), SpriteStructureTree(editor).SelectedNode);
            Assert.False(document.IsDirty);

            document.RemovePlacement(firstLayer, first);
            Application.DoEvents();
            template = GuardTemplate();
            Assert.Same(Assert.Single(template.Nodes.Cast<TreeNode>()), tree.SelectedNode);
            Assert.Contains("1 placement", template.Text);

            document.History.Undo();
            Application.DoEvents();
            template = GuardTemplate();
            Assert.Equal(2, template.Nodes.Count);
            Assert.Same(template.Nodes[1], tree.SelectedNode);
        });

    [Fact]
    public void MissingSourceRemainsVisibleAndHiddenLayerPlacementPreventsRemoval() =>
        WithResourceDropEditor((editor, _, root) =>
        {
            var document = editor.Document;
            var layer = document.Definition.Layers[0];
            layer.Visible = false;
            var address = new ResourceAddress(new AssetLocation(AssetTypes.SpriteDefinition,
                Path.Combine(root, "missing.gspr")), "lost.guard");
            var placement = document.PlaceTemplate(layer, address, new PointF(3, 4));
            editor.InvalidateSpriteOwners(reloadSaved: true);
            Application.DoEvents();
            var tree = SpriteSourceTree(editor);
            tree.SelectedNode = Assert.Single(SpriteSourceNodes(tree));
            var remove = SpriteSourceCommand(editor, "RemoveSpriteSource");
            Assert.Contains("1 placement", tree.SelectedNode.Text);
            Assert.Contains("lost.guard", tree.SelectedNode.ToolTipText);
            Assert.Equal(SpriteStructureNode(editor, placement).Text, Assert.Single(tree.SelectedNode.Nodes.Cast<TreeNode>()).Text);
            Assert.False(remove.Enabled);
            Assert.Equal("Used by 1 sprite placements.", remove.ToolTipText);
            Assert.True(SpriteSourceCommand(editor, "ChangeSpriteSource").Enabled);
            Assert.False(SpriteSourceCommand(editor, "PlaceSpriteTemplate").Enabled);
            Assert.Contains("missing", Descendants(editor).OfType<TextBox>().Single(box => box.Name == "SpriteSourceDetails").Text,
                StringComparison.OrdinalIgnoreCase);

            document.RemovePlacement(layer, placement);
            Application.DoEvents();
            Assert.True(remove.Enabled);
            remove.PerformClick();
            Application.DoEvents();
            Assert.Empty(document.Definition.SpriteSources);
            Assert.Empty(layer.Sprites);
            document.History.Undo();
            Application.DoEvents();
            Assert.Single(document.Definition.SpriteSources);
            Assert.Empty(layer.Sprites);
        });

    [Fact]
    public void SpriteTemplatePreviewUsesExactAnimationSourceAndReloadsArtworkWithoutChangingPlaybackPreference() =>
        WithResourceDropEditor((editor, _, root) =>
        {
            string authored = Path.Combine(root, "authored");
            string ambient = Path.Combine(root, "ambient");
            Directory.CreateDirectory(authored);
            Directory.CreateDirectory(ambient);
            WriteSpritePreviewAnimation(authored, Color.Red);
            WriteSpritePreviewAnimation(ambient, Color.Blue);
            string templatePath = Path.Combine(root, "actors.gspr");
            var template = new SpriteDefinition
            {
                Key = "guard",
                AnimationKey = "walk",
                StartAnimation = true,
                Rotation = 25f,
                RenderSize = new Size(40, 24),
                AnimationSources = [SpriteAnimationSourceDefinition.Loose("walk", "authored/walk.gani")]
            };
            SpriteDefinitionSerializer.Instance.Save(templatePath, template);
            var document = editor.Document;
            document.SetLooseAnimationSource("walk", Path.Combine(ambient, "walk.gani"));
            editor.ReloadSources();
            editor.AddSpriteSources([templatePath]);
            document.Save(Path.Combine(root, "scene.gscn"));
            Application.DoEvents();
            Assert.Equal(Color.Red.ToArgb(), SpritePreviewSheets(editor).Single().Image!.GetPixel(0, 0).ToArgb());
            var playback = SpriteSourceField<AnimationPreviewPlayback>(editor, "_spriteSourcePlayback");
            var play = SpriteSourceField<ToolStripButton>(editor, "_spriteSourcePlay");

            if (!playback.IsPlaying)
                play.PerformClick();

            play.PerformClick();
            Assert.False(playback.IsPlaying);
            Assert.False(SpriteSourceField<bool>(editor, "_spriteSourcePlaybackRequested"));
            playback.Step();
            Assert.Equal(1, playback.CurrentFrameIndex);
            Assert.False(document.IsDirty);

            WriteSpritePreviewAnimation(authored, Color.Lime);
            editor.ReloadSources();
            Application.DoEvents();
            Assert.Equal(Color.Lime.ToArgb(), SpritePreviewSheets(editor).Single().Image!.GetPixel(0, 0).ToArgb());
            Assert.False(playback.IsPlaying);
            Assert.False(SpriteSourceField<bool>(editor, "_spriteSourcePlaybackRequested"));
            Assert.False(document.IsDirty);
            var saved = SpriteDefinitionSerializer.Instance.Load(templatePath);
            Assert.Equal(25f, saved.Rotation);
            Assert.Equal(new Size(40, 24), saved.RenderSize);
            Assert.Empty(document.Definition.Layers.SelectMany(layer => layer.Sprites));
        });

    [Fact]
    public void CompletedSimpleSpriteSourcePreviewRestartsOnlyWhenPlayIsClicked() =>
        WithResourceDropEditor((editor, unusedPreview, root) =>
        {
            WriteSpritePreviewAnimation(root, Color.Green);
            string animationPath = Path.Combine(root, "walk.gani");
            var animation = AnimationDefinitionSerializer.Instance.Load(animationPath);
            animation.CycleType = CycleType.Simple;
            AnimationDefinitionSerializer.Instance.Save(animationPath, animation);
            string templatePath = Path.Combine(root, "actor.gspr");
            SpriteDefinitionSerializer.Instance.Save(templatePath, new SpriteDefinition
            {
                Key = "guard",
                AnimationKey = "walk",
                StartAnimation = true,
                AnimationSources = [SpriteAnimationSourceDefinition.Loose("walk", "walk.gani")]
            });

            editor.AddSpriteSources([templatePath]);
            Application.DoEvents();
            editor.Document.History.ResetSaved();

            var playback = SpriteSourceField<AnimationPreviewPlayback>(editor, "_spriteSourcePlayback");
            var play = SpriteSourceField<ToolStripButton>(editor, "_spriteSourcePlay");

            if (!playback.IsPlaying)
                play.PerformClick();

            Assert.True(playback.IsPlaying);
            Assert.True(playback.Advance());
            Assert.Equal(1, playback.CurrentFrameIndex);

            play.PerformClick();
            Assert.False(playback.IsPlaying);
            play.PerformClick();
            Assert.True(playback.IsPlaying);
            Assert.Equal(1, playback.CurrentFrameIndex);

            Assert.False(playback.Advance());
            Assert.False(playback.IsPlaying);
            Assert.True(SpriteSourceField<bool>(editor, "_spriteSourcePlaybackEnded"));

            // Changing visibility must not resume a naturally completed cycle.
            typeof(SceneEditorControl).GetMethod("UpdateSpriteSourcePreviewVisibility",
                    BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(editor, null);
            Assert.False(playback.IsPlaying);

            play.PerformClick();
            Assert.True(playback.IsPlaying);
            Assert.Equal(0, playback.CurrentFrameIndex);
            Assert.False(SpriteSourceField<bool>(editor, "_spriteSourcePlaybackEnded"));
            Assert.False(editor.Document.IsDirty);
        });

    [Fact]
    public void SpriteSourceThumbnailsKeepBackingBitmapsAliveBeforeNativeHandlesExist() => RunSta(() =>
    {
        string root = Path.Combine(Path.GetTempPath(), "GscnSpriteSources-" + Guid.NewGuid());
        Directory.CreateDirectory(root);

        try
        {
            WriteSpritePreviewAnimation(root, Color.Orange);
            string path = Path.Combine(root, "actor.gspr");
            SpriteDefinitionSerializer.Instance.Save(path, new SpriteDefinition
            {
                Key = "guard",
                Frame = new() { Tilesheet = "atlas", RegionName = "body" },
                TilesheetSources = [SpriteTilesheetSourceDefinition.Loose("atlas", "atlas.gts")]
            });
            var document = SceneDocument.Create(root);
            document.AddLayer();
            document.AddSpriteSource(new ResourceAddress(new AssetLocation(AssetTypes.SpriteDefinition, path), "guard"));
            using var editor = new SceneEditorControl(document);
            typeof(SceneEditorControl).GetMethod("RefreshSpriteVisuals", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(editor, null);
            var tree = SpriteSourceTree(editor);
            Assert.Single(SpriteSourceNodes(tree));
            Assert.True(tree.ImageList!.Images.Count > 1);
            Assert.NotEqual(IntPtr.Zero, tree.ImageList.Handle);
            using var thumbnail = new Bitmap(tree.ImageList.Images[1]);
            Assert.Equal(Color.Orange.ToArgb(), thumbnail.GetPixel(thumbnail.Width / 2, thumbnail.Height / 2).ToArgb());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SpriteTemplateAnimationKeepsTheZoomSelectorStableWhileUpdatingFrames(bool fit) =>
        WithResourceDropEditor((editor, _, root) =>
        {
            WriteSpritePreviewAnimation(root, Color.Orange);
            string path = Path.Combine(root, "actor.gspr");
            SpriteDefinitionSerializer.Instance.Save(path, new SpriteDefinition
            {
                Key = "guard",
                AnimationKey = "walk",
                StartAnimation = true,
                RenderSize = new Size(40, 24),
                AnimationSources = [SpriteAnimationSourceDefinition.Loose("walk", "walk.gani")]
            });
            editor.AddSpriteSources([path]);
            Application.DoEvents();
            editor.Document.History.ResetSaved();
            var playback = SpriteSourceField<AnimationPreviewPlayback>(editor, "_spriteSourcePlayback");
            var play = SpriteSourceField<ToolStripButton>(editor, "_spriteSourcePlay");

            if (playback.IsPlaying)
                play.PerformClick();

            Assert.True(editor.ShowPane("Sprites"));
            Application.DoEvents();
            var preview = SpriteSourceField<SpritePreviewControl>(editor, "_spriteSourcePreview");
            var zoom = preview.Toolbar.Items.OfType<ToolStripComboBox>().Single();
            var canvas = preview.DropSurface;
            // Exercise Fit with stable viewport geometry, independent of the
            // offscreen test host's initial dock splitter dimensions.
            canvas.Dock = DockStyle.None;
            canvas.Size = new Size(480, 350);
            var setZoom = canvas.GetType().GetMethod("SetZoom")!;

            if (fit)
                zoom.SelectedItem = "Fit";
            else
                setZoom.Invoke(canvas, [3.8147f]);

            string label = fit ? "Fit" : "381.47%";
            Assert.Equal(label, zoom.Text);
            float initialZoom = preview.Zoom;
            int itemCount = zoom.Items.Count;
            int selectionChanges = 0;
            int zoomChanges = 0;
            zoom.SelectedIndexChanged += (_, _) => selectionChanges++;
            canvas.GetType().GetEvent("ZoomChanged")!.AddEventHandler(canvas, new Action(() => zoomChanges++));

            for (int index = 0; index < 5; index++)
            {
                playback.Step();
                Assert.Equal((index + 1) % 2, playback.CurrentFrameIndex);
                Assert.Equal(label, zoom.Text);
                Assert.Equal(itemCount, zoom.Items.Count);
            }

            Assert.Equal(0, selectionChanges);
            Assert.Equal(0, zoomChanges);
            Assert.Equal(initialZoom, preview.Zoom);

            // Geometry changes still update Fit without transient percentage/blank selections.
            preview.SetSelection(new SpriteDefinition { Key = "larger", RenderSize = new Size(512, 256) }, null, null);
            Assert.Equal(label, zoom.Text);
            Assert.Equal(0, selectionChanges);

            if (fit)
            {
                Assert.True(preview.Zoom < initialZoom);
                Assert.Equal(1, zoomChanges);
            }
            else
            {
                Assert.Equal(initialZoom, preview.Zoom);
                Assert.Equal(0, zoomChanges);
            }

            Assert.False(editor.Document.IsDirty);
        });

    private static TreeView SpriteSourceTree(SceneEditorControl editor) =>
        Descendants(editor).OfType<TreeView>().Single(tree => tree.Name == "SpriteSources");

    private static TreeNode[] SpriteSourceNodes(TreeView tree) =>
        tree.Nodes.Cast<TreeNode>().SelectMany(group => group.Nodes.Cast<TreeNode>()).ToArray();

    private static ToolStripItem SpriteSourceCommand(SceneEditorControl editor, string name) =>
        Descendants(editor).OfType<ToolStrip>().SelectMany(bar => bar.Items.Cast<ToolStripItem>())
            .Single(item => item.Name == name);

    private static T SpriteSourceField<T>(SceneEditorControl editor, string name) =>
        (T)typeof(SceneEditorControl).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(editor)!;

    private static SpriteTilesheetSource[] SpritePreviewSheets(SceneEditorControl editor) =>
        SpriteSourceField<Dictionary<ResourceAddress, SpriteTilesheetSource>>(editor, "_spriteSourcePreviewSheets")
            .Values.ToArray();

    private static void WriteSpritePreviewAnimation(string root, Color color)
    {
        using (var image = new Bitmap(8, 4))
        {
            using var graphics = Graphics.FromImage(image);
            graphics.Clear(color);
            image.Save(Path.Combine(root, "atlas.png"), System.Drawing.Imaging.ImageFormat.Png);
        }

        TilesheetDefinitionSerializer.Instance.Save(Path.Combine(root, "atlas.gts"), new TilesheetDefinition
        {
            Name = "atlas",
            Image = new() { FilePath = "atlas.png" },
            Regions = [new() { Name = "body", Area = new Rectangle(0, 0, 8, 4), TileSize = new Size(4, 4) }]
        });
        AnimationDefinitionSerializer.Instance.Save(Path.Combine(root, "walk.gani"), new AnimationDefinition
        {
            Key = "walk",
            ThrottleTime = 60,
            CycleType = CycleType.Repeating,
            Frames =
            [
                new() { Tilesheet = "atlas", RegionName = "body" },
                new() { Tilesheet = "atlas", RegionName = "body", XTile = 1 }
            ],
            TilesheetSources = [AnimationTilesheetSourceDefinition.Loose("atlas", "atlas.gts")]
        });
    }
}
