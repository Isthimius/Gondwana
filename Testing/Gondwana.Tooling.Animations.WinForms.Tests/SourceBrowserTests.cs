using System.ComponentModel;
using Gondwana.Drawing;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Physics.Collisions;
using Gondwana.Tooling.Animations.Editing;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

public sealed partial class AnimationEditorTests
{
    [Theory]
    [InlineData(CycleType.Repeating)]
    [InlineData(CycleType.PingPong)]
    [InlineData(CycleType.Simple)]
    public void FrameInspectorShowsThePauseHintDuringPlaybackAndInspectsTheStoppedFrame(CycleType cycleType) => RunSta(() =>
    {
        string directory = CreateTempDirectory();

        try
        {
            string path = CreateGts(directory);
            var sheet = TilesheetDefinitionSerializer.Instance.Load(path);
            sheet.Regions[0].CollisionType = TileCollisionType.Blocking;
            sheet.Regions[0].Frames.Add(new TilesheetFrameDefinition
            {
                XTile = 1,
                CollisionType = TileCollisionType.Trigger
            });

            TilesheetDefinitionSerializer.Instance.Save(path, sheet);
            using var document = AnimationDocument.Create(directory);
            document.Definition.CycleType = cycleType;
            document.Definition.ThrottleTime = 10;
            document.Definition.Frames.Add(new AnimationFrameDefinition { Tilesheet = "test-sheet", RegionName = "walk" });
            document.Definition.Frames.Add(new AnimationFrameDefinition { Tilesheet = "test-sheet", RegionName = "walk", XTile = 1 });
            document.Definition.Frames.Add(new AnimationFrameDefinition { Tilesheet = "missing-sheet", RegionName = "walk" });
            using var form = new Form { Opacity = 0, ShowInTaskbar = false, Size = new Size(1200, 800) };
            using var editor = new AnimationEditorControl(document);
            form.Controls.Add(editor);
            form.Show();
            editor.AddTilesheetSource(path);
            Application.DoEvents();
            document.History.ResetSaved();
            editor.ShowPane("Frame");
            var properties = Field<PropertyGrid>(editor, "_sourceProperties");
            var hint = Field<Label>(editor, "_framePlaybackHint");
            var grid = Field<ListView>(editor, "_sourceFrames");
            var preview = Field<AnimationPreviewControl>(editor, "_preview");
            grid.Items[1].Selected = true;
            Assert.Equal(1, Assert.IsAssignableFrom<SourceFramePropertyAdapter>(properties.SelectedObject).Column);

            preview.Play();
            AssertPlaying(0);
            Advance();
            AssertPlaying(1);
            preview.Pause();
            AssertFrame(1, TileCollisionType.Trigger);
            preview.Play();
            Assert.False(preview.IsShowingSourceFrame);
            Advance();
            AssertPlaying(2);
            Advance();

            if (cycleType == CycleType.Simple)
            {
                Assert.False(preview.IsPlaying);
                Assert.False(hint.Visible);
                Assert.True(properties.Visible);
                Assert.Null(properties.SelectedObject);
            }
            else
            {
                int expected = cycleType == CycleType.Repeating ? 0 : 1;
                AssertPlaying(expected);
                preview.Pause();
                AssertFrame(expected, expected == 0 ? TileCollisionType.Blocking : TileCollisionType.Trigger);
            }

            preview.Restart();
            AssertFrame(0, TileCollisionType.Blocking);
            preview.Step();
            AssertFrame(1, TileCollisionType.Trigger);
            Assert.False(preview.IsPlaying);
            Assert.False(preview.IsShowingSourceFrame);
            Assert.False(document.IsDirty);

            void Advance() => typeof(AnimationPreviewControl).GetMethod("Advance", PrivateInstance)!.Invoke(preview, null);

            void AssertPlaying(int frame)
            {
                Assert.True(preview.IsPlaying);
                Assert.Equal(frame, preview.CurrentFrameIndex);
                Assert.True(hint.Visible);
                Assert.Equal("Pause to inspect the current frame", hint.Text);
                Assert.False(properties.Visible);
                Assert.Null(properties.SelectedObject);
            }

            void AssertFrame(int column, TileCollisionType collision)
            {
                Assert.False(hint.Visible);
                Assert.True(properties.Visible);
                var selected = Assert.IsAssignableFrom<SourceFramePropertyAdapter>(properties.SelectedObject);
                Assert.Equal(column, selected.Column);
                Assert.Equal(collision, selected.CollisionType);
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    });

    [Fact]
    public void SourcePropertiesResolveGeometryAndIndependentCollisionOverrides()
    {
        var region = new TilesheetRegionDefinition
        {
            Name = "terrain",
            Area = new Rectangle(10, 20, 100, 100),
            TileSize = new Size(16, 16),
            TilePadding = new Spacing(1, 2, 3, 2),
            RegionMargin = new Spacing(4, 6, 4, 6),
            Overhang = new Spacing(0, 4, 0, 0),
            CollisionType = TileCollisionType.Blocking,
            CollisionAdjust = new CollisionAdjust(1, 2, 3, 4),
            Frames =
            [
                new TilesheetFrameDefinition { XTile = 1, YTile = 1, CollisionType = TileCollisionType.None },
                new TilesheetFrameDefinition { XTile = 2, YTile = 1, CollisionAdjust = CollisionAdjust.None }
            ]
        };

        var sheet = new TilesheetDefinition { Name = "sheet", Regions = [region] };
        var inherited = new SourceFramePropertyAdapter(sheet, region, 0, 0);
        Assert.Equal(TileCollisionType.Blocking, inherited.CollisionType);
        Assert.Equal("Region default", inherited.CollisionTypeSource);
        Assert.Equal("Region default", inherited.CollisionAdjustSource);
        Assert.Equal("L 3, T 1, R 4, B 2", inherited.CollisionAdjust.ToString());
        Assert.Equal("L 0, T 4, R 0, B 0", inherited.Overhang.ToString());

        var typeOverride = new SourceFramePropertyAdapter(sheet, region, 1, 1);
        Assert.Equal(5, typeOverride.Index);
        Assert.Equal("35, 48", typeOverride.Position.ToString());
        Assert.Equal("16 × 16", typeOverride.Size.ToString());
        Assert.Equal(TileCollisionType.None, typeOverride.CollisionType);
        Assert.Equal("Frame override", typeOverride.CollisionTypeSource);
        Assert.Equal("Region default", typeOverride.CollisionAdjustSource);
        Assert.Equal(inherited.CollisionAdjust.ToString(), typeOverride.CollisionAdjust.ToString());

        var adjustOverride = new SourceFramePropertyAdapter(sheet, region, 2, 1);
        Assert.Equal(TileCollisionType.Blocking, adjustOverride.CollisionType);
        Assert.Equal("Region default", adjustOverride.CollisionTypeSource);
        Assert.Equal("Frame override", adjustOverride.CollisionAdjustSource);
        Assert.Equal("L 0, T 0, R 0, B 0", adjustOverride.CollisionAdjust.ToString());
        Assert.All(TypeDescriptor.GetProperties(typeOverride).Cast<PropertyDescriptor>(), property => Assert.True(property.IsReadOnly));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SourceGridSpansRowsAndClearsDetailsWhenRegionOrSourceChanges(bool missingImage) => RunSta(() =>
    {
        string directory = CreateTempDirectory();

        try
        {
            string path = CreateGts(directory);
            var sheet = TilesheetDefinitionSerializer.Instance.Load(path);

            if (missingImage)
                sheet.Image.FilePath = "missing.png";

            var region = sheet.Regions[0];
            region.TileSize = new Size(8, 8);
            region.CollisionType = TileCollisionType.Blocking;
            sheet.Regions.Add(new TilesheetRegionDefinition { Name = "empty" });
            TilesheetDefinitionSerializer.Instance.Save(path, sheet);
            using var document = AnimationDocument.Create(directory);
            using var form = new Form { Opacity = 0, ShowInTaskbar = false, Size = new Size(1200, 800) };
            using var editor = new AnimationEditorControl(document);
            form.Controls.Add(editor);
            form.Show();
            editor.AddTilesheetSource(path);
            Application.DoEvents();
            document.History.ResetSaved();
            var tree = Field<TreeView>(editor, "_sourceTree");
            var grid = Field<ListView>(editor, "_sourceFrames");
            var properties = Field<PropertyGrid>(editor, "_sourceProperties");
            var preview = Field<AnimationPreviewControl>(editor, "_preview");
            Assert.Equal(PropertySort.Categorized, properties.PropertySort);
            Assert.Equal(8, grid.VirtualListSize);
            Assert.Empty(tree.Nodes[0].Nodes[0].Nodes.Cast<TreeNode>());
            grid.Items[5].Selected = true;
            Application.DoEvents();
            var selected = Assert.IsAssignableFrom<SourceFramePropertyAdapter>(properties.SelectedObject);
            Assert.Equal((5L, 1, 1), (selected.Index, selected.Column, selected.Row));
            Assert.Equal("8, 8", selected.Position.ToString());
            Assert.Equal(TileCollisionType.Blocking, selected.CollisionType);
            Assert.True(preview.IsShowingSourceFrame);
            Assert.False(document.IsDirty);
            var drag = AnimationEditorControl.CreateSourceFrameDrag(grid.Items[5]);
            Assert.NotNull(drag);
            Assert.Equal((1, 1), (drag.X, drag.Y));

            grid.SelectedIndices.Clear();
            Assert.Null(properties.SelectedObject);
            Assert.False(preview.IsShowingSourceFrame);

            tree.SelectedNode = tree.Nodes[0].Nodes[1];
            Assert.Equal(0, grid.VirtualListSize);
            Assert.Null(properties.SelectedObject);
            Assert.False(preview.IsShowingSourceFrame);

            tree.SelectedNode = tree.Nodes[0].Nodes[0];
            grid.Items[5].Selected = true;
            editor.ReloadSources();
            Application.DoEvents();
            Assert.Null(properties.SelectedObject);
            Assert.False(preview.IsShowingSourceFrame);
            Assert.False(document.IsDirty);

            grid.Items[5].Selected = true;
            typeof(AnimationEditorControl).GetMethod("RemoveSelectedSource", PrivateInstance)!.Invoke(editor, null);
            Application.DoEvents();
            Assert.Empty(tree.Nodes.Cast<TreeNode>());
            Assert.Equal(0, grid.VirtualListSize);
            Assert.Null(properties.SelectedObject);
            Assert.False(preview.IsShowingSourceFrame);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    });
}
