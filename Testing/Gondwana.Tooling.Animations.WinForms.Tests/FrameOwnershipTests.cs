using System.Globalization;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Tilesheets.Sources;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

public sealed partial class AnimationEditorTests
{
    [Theory]
    [InlineData(false, "editor")]
    [InlineData(true, "editor")]
    [InlineData(false, "selector")]
    [InlineData(true, "tree")]
    [InlineData(false, "model")]
    public void SharedSheetNavigationReleasesThePreviousFrameBeforeTheNextEdit(bool packed, string route) =>
        WithAnimationSources(packed, (editor, document) =>
        {
            var walk = document.Definitions.Single(cycle => cycle.Key == "actor.walk");
            var jump = document.Definitions.Single(cycle => cycle.Key == "actor.jump");
            editor.SelectDefinition(walk);
            var rows = Field<ListView>(editor, "_frames");
            var grid = Field<PropertyGrid>(editor, "_sourceProperties");
            var preview = Field<AnimationPreviewControl>(editor, "_preview");
            var sheet = Field<TreeView>(editor, "_sourceTree").Nodes[0];
            rows.Items[0].Selected = true;
            Application.DoEvents();
            var old = Assert.IsType<AnimationFramePropertyAdapter>(grid.SelectedObject);
            Assert.True(preview.IsShowingSourceFrame);

            switch (route)
            {
                case "selector":
                    var bar = Assert.Single(editor.Controls.OfType<DefinitionSelectionBar<AnimationDefinition>>());
                    Assert.Single(bar.Items.OfType<ToolStripComboBox>()).SelectedItem = jump.Key;
                    break;
                case "tree":
                    Field<TreeView>(editor, "_animationSourceTree").SelectedNode =
                        Field<TreeView>(editor, "_animationSourceTree").Nodes["self"]!.Nodes[jump.Key];
                    break;
                case "model":
                    document.SelectDefinition(jump);
                    break;
                default:
                    editor.SelectDefinition(jump);
                    break;
            }

            // Even during the posted refresh window the old adapter cannot edit the other cycle.
            Assert.Same(jump, document.Definition);
            Assert.NotSame(old, grid.SelectedObject);
            Assert.Throws<InvalidOperationException>(() => old.DurationSeconds = .5);
            Assert.False(preview.IsShowingSourceFrame);
            Application.DoEvents();
            preview.Pause();
            Assert.Same(sheet, Field<TreeView>(editor, "_sourceTree").Nodes[0]);
            Assert.Same(jump, preview.DisplayedAnimation);
            Assert.Same(jump.Frames[0], rows.Items[0].Tag);
            rows.SelectedIndices.Clear();
            rows.Items[0].Selected = true;
            var current = Assert.IsType<AnimationFramePropertyAdapter>(grid.SelectedObject);
            current.DurationSeconds = .375;
            Application.DoEvents();
            Assert.Null(walk.Frames[0].DurationSeconds);
            Assert.Equal(.375, jump.Frames[0].DurationSeconds);
            document.History.Undo();
            Application.DoEvents();
            Assert.Null(jump.Frames[0].DurationSeconds);
            document.History.Redo();
            Application.DoEvents();
            Assert.Equal(.375, Assert.IsType<AnimationFramePropertyAdapter>(grid.SelectedObject).DurationSeconds);
            string path = document.FilePath ?? Path.Combine(document.BaseDirectory, "export.gani");
            document.Save(path, allowInvalid: true);
            using var reopened = AnimationDocument.Open(path);
            Assert.Null(reopened.Definitions.Single(cycle => cycle.Key == walk.Key).Frames[0].DurationSeconds);
            Assert.Equal(.375, reopened.Definitions.Single(cycle => cycle.Key == jump.Key).Frames[0].DurationSeconds);
        });

    [Fact]
    public void SwitchingCyclesCommitsPendingDurationToItsOriginalFrame() =>
        WithAnimationSources(false, (editor, document) =>
        {
            var walk = document.Definitions.Single(cycle => cycle.Key == "actor.walk");
            var jump = document.Definitions.Single(cycle => cycle.Key == "actor.jump");
            editor.SelectDefinition(walk);
            Assert.True(editor.ShowPane("Frame"));
            Field<ListView>(editor, "_frames").Items[0].Selected = true;
            Application.DoEvents();
            var input = FocusDuration(editor);
            input.SelectAll();
            input.SelectedText = .25.ToString(CultureInfo.CurrentCulture);
            Assert.Null(walk.Frames[0].DurationSeconds);
            editor.SelectDefinition(jump);
            Application.DoEvents();
            Assert.Same(jump, document.Definition);
            Assert.Equal(.25, walk.Frames[0].DurationSeconds);
            Assert.Null(jump.Frames[0].DurationSeconds);
            document.History.Undo();
            Assert.Null(walk.Frames[0].DurationSeconds);
        });

    [Theory]
    [InlineData("tree")]
    [InlineData("selector")]
    [InlineData("editor")]
    public void InvalidFocusedDurationVetoesNavigationUntilCorrected(string route) =>
        WithAnimationSources(false, (editor, document) =>
        {
            var walk = document.Definitions.Single(cycle => cycle.Key == "actor.walk");
            var jump = document.Definitions.Single(cycle => cycle.Key == "actor.jump");
            var tree = Field<TreeView>(editor, "_animationSourceTree");
            var bar = Assert.Single(editor.Controls.OfType<DefinitionSelectionBar<AnimationDefinition>>());
            var selector = Assert.Single(bar.Items.OfType<ToolStripComboBox>());
            var dock = Assert.Single(Descendants<DockPanel>(editor));
            var validation = Assert.Single(dock.Contents.OfType<DockContent>(), pane => pane.Text == "Validation");
            validation.Hide();
            editor.SelectDefinition(jump);
            editor.SelectDefinition(walk);
            Assert.True(editor.ShowPane("Frame"));
            Field<ListView>(editor, "_frames").Items[0].Selected = true;
            Application.DoEvents();
            var input = FocusDuration(editor);
            input.SelectAll();
            input.SelectedText = "-1";
            int errors = 0;

            // Accept the real PropertyGrid conversion error on this STA. Cancel would discard the bad input.
            using var dismiss = new System.Windows.Forms.Timer { Interval = 20 };
            dismiss.Tick += (_, _) =>
            {
                var error = Application.OpenForms.OfType<Form>().FirstOrDefault(form => !form.InvokeRequired && form.Modal);

                if (error is not null)
                {
                    errors++;
                    Assert.IsAssignableFrom<IButtonControl>(error.AcceptButton).PerformClick();
                }
            };
            dismiss.Start();
            Navigate();
            Application.DoEvents();
            Assert.True(errors > 0);
            Assert.Same(walk, document.Definition);
            Assert.Null(walk.Frames[0].DurationSeconds);
            Assert.Null(jump.Frames[0].DurationSeconds);
            Assert.False(document.IsDirty);
            Assert.True(input.Focused);
            Assert.Equal("-1", input.Text);
            Assert.Equal(walk.Key, selector.SelectedItem);
            Assert.Same(walk, tree.SelectedNode!.Tag);
            input.SelectAll();
            input.SelectedText = .375.ToString(CultureInfo.CurrentCulture);
            Navigate();
            Application.DoEvents();
            Assert.Same(jump, document.Definition);
            Assert.Same(jump, tree.SelectedNode!.Tag);
            Assert.Equal(jump.Key, selector.SelectedItem);
            Assert.Equal(.375, walk.Frames[0].DurationSeconds);
            Assert.Null(jump.Frames[0].DurationSeconds);
            Assert.True(validation.IsHidden);

            void Navigate()
            {
                switch (route)
                {
                    case "tree":
                        tree.SelectedNode = tree.Nodes["self"]!.Nodes[jump.Key];
                        break;
                    case "selector":
                        selector.SelectedItem = jump.Key;
                        break;
                    default:
                        editor.SelectDefinition(jump);
                        break;
                }
            }
        });

    private static TextBox FocusDuration(AnimationEditorControl editor)
    {
        var grid = Field<PropertyGrid>(editor, "_sourceProperties");
        var root = grid.SelectedGridItem!;

        while (root.Parent is not null)
            root = root.Parent;

        grid.SelectedGridItem = root.GridItems.Cast<GridItem>()
            .SelectMany(category => category.GridItems.Cast<GridItem>())
            .Single(item => item.PropertyDescriptor?.Name == nameof(AnimationFramePropertyAdapter.DurationSeconds));
        grid.Focus();
        var input = Assert.Single(Descendants<TextBox>(grid), box => box.Visible);
        Assert.True(input.Focus());
        return input;
    }

    [Fact]
    public void MachineReloadAndRestartUseDisplayedClipArtworkForRowsAndCanvas() =>
        WithAnimationSources(false, (editor, document) =>
        {
            var walk = document.Definitions.Single(cycle => cycle.Key == "actor.walk");
            var idle = document.Definitions.Single(cycle => cycle.Key == "actor.idle");
            walk.ThrottleTime = 10;
            idle.ThrottleTime = 10;
            document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "walk",
                States = [new() { Name = "walk", AnimationKey = walk.Key }, new() { Name = "idle", AnimationKey = idle.Key }]
            });
            Application.DoEvents();
            editor.ShowPane("State machines");
            var tree = Field<TreeView>(editor, "_machineTree");
            tree.SelectedNode = tree.Nodes["movement"]!.Nodes["States"]!.Nodes["walk"];
            var session = Field<MachinePreviewSession>(editor, "_previewSession");
            var canvas = Field<AnimationPreviewControl>(editor, "_preview");
            var rows = Field<ListView>(editor, "_frames");
            session.SelectState("idle");
            Assert.Same(walk, document.Definition);
            AssertArtwork(Color.Blue);
            editor.ReloadSources();
            AssertArtwork(Color.Blue);

            string path = Path.Combine(document.BaseDirectory, "second", "sheet.png");

            using (var image = new Bitmap(32, 16))
            {
                using (var graphics = Graphics.FromImage(image))
                    graphics.Clear(Color.Green);

                image.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }

            editor.SourcePackages.Invalidate(path);
            session.Restart();
            AssertArtwork(Color.Green);

            void AssertArtwork(Color expected)
            {
                Assert.Same(idle, canvas.DisplayedAnimation);
                var frame = Assert.Single(idle.Frames);
                var preview = canvas.ResolveAnimationFrame(frame);
                Assert.NotNull(preview);
                Assert.Equal(expected.ToArgb(), preview.Value.Image.GetPixel(8, 8).ToArgb());
                Assert.Same(frame, rows.Items[0].Tag);
                using var thumb = Assert.IsType<Bitmap>(rows.SmallImageList!.Images[rows.Items[0].ImageIndex]);
                Assert.Equal(expected.ToArgb(), thumb.GetPixel(thumb.Width / 2, thumb.Height / 2).ToArgb());
            }
        });

    [Fact]
    public void FrameChangesBeforeHostingAreBoundOnFirstDisplay() => RunSta(() =>
    {
        string directory = CreateTempDirectory();

        try
        {
            using var document = CreateAnimationSourceDocument(directory, false);
            using var editor = new AnimationEditorControl(document);
            Assert.False(editor.IsHandleCreated);
            var idle = document.Definitions.Single(cycle => cycle.Key == "actor.idle");
            document.SelectDefinition(idle);
            document.AddFrame(new() { Tilesheet = "test-sheet", RegionName = "walk" });
            using var host = new Form { Opacity = 0, ShowInTaskbar = false, Size = new(1200, 800) };
            host.Controls.Add(editor);
            host.Show();
            Application.DoEvents();
            var rows = Field<ListView>(editor, "_frames");
            Assert.Equal(idle.Frames, rows.Items.Cast<ListViewItem>().Select(row => row.Tag).Cast<AnimationFrameDefinition>());
            Assert.Same(idle, Field<AnimationPreviewControl>(editor, "_preview").DisplayedAnimation);
            var source = Assert.IsType<TilesheetSource>(Field<TreeView>(editor, "_sourceTree").Nodes[0].Tag);
            Assert.Equal(Color.Blue.ToArgb(), source.Image!.GetPixel(0, 0).ToArgb());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    });

    [Fact]
    public void ReloadRetriesAFailedBorrowedPackageEvenWhenTheFileStampIsUnchanged() => RunSta(() =>
    {
        string directory = CreateTempDirectory();

        try
        {
            using var document = CreateAnimationSourceDocument(directory, true);
            string path = Path.Combine(directory, "resources.gaf");
            var valid = File.ReadAllBytes(path);
            var stamp = File.GetLastWriteTimeUtc(path);
            File.WriteAllBytes(path, new byte[valid.Length]);
            File.SetLastWriteTimeUtc(path, stamp);
            using var packages = new AssetPackageCatalog();
            using var editor = new AnimationEditorControl(document, packages);
            Assert.False(editor.SourcesLoadedSuccessfully);
            File.WriteAllBytes(path, valid);
            File.SetLastWriteTimeUtc(path, stamp);
            editor.ReloadSources();
            Assert.True(editor.SourcesLoadedSuccessfully);
            var source = Assert.IsType<TilesheetSource>(Field<TreeView>(editor, "_sourceTree").Nodes[0].Tag);
            Assert.Equal(Color.Red.ToArgb(), source.Image!.GetPixel(0, 0).ToArgb());
            Assert.False(document.IsDirty);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    });
}
