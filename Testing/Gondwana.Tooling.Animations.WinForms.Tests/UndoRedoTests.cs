using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Editing;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

public sealed partial class AnimationEditorTests
{
    [Fact]
    public void UndoCommitsTheFocusedPropertyGridWhenValidationIsHidden() =>
        WithAnimationSources(false, (editor, document) =>
        {
            var dock = Assert.Single(Descendants<DockPanel>(editor));
            var validation = Assert.Single(dock.Contents.OfType<DockContent>(), pane => pane.Text == "Validation");
            validation.Hide();
            Assert.True(editor.ShowPane("Animation"));
            var original = document.Definition.Frames.ToArray();
            document.AddFrame(new() { Tilesheet = "test-sheet", RegionName = "walk" });
            Application.DoEvents();
            var properties = Field<PropertyGrid>(editor, "_properties");
            properties.Focus();
            Assert.True(properties.ContainsFocus);
            Assert.True(UndoRedoMenu.TryShortcut(editor, Keys.Control | Keys.Z, document.History, editor.CommitEdits));
            Application.DoEvents();
            Assert.Equal(original, document.Definition.Frames);
            Assert.True(document.History.CanRedo);
            Assert.True(validation.IsHidden);
        });

    [Fact]
    public void ReplayRefreshesFramesSourcesPropertiesAndPlayback() => RunSta(() =>
    {
        string directory = CreateTempDirectory();

        try
        {
            using var document = AnimationDocument.Create(directory);
            using var host = new Form { Opacity = 0, ShowInTaskbar = false, Size = new Size(1200, 800) };
            using var editor = new AnimationEditorControl(document);
            host.Controls.Add(editor);
            host.Show();
            Application.DoEvents();
            editor.AddTilesheetSource(CreateGts(directory));
            Application.DoEvents();
            var tree = Field<TreeView>(editor, "_sourceTree");
            Assert.Single(tree.Nodes);
            document.History.Undo();
            Application.DoEvents();
            Assert.Empty(tree.Nodes);
            document.History.Redo();
            Application.DoEvents();
            Assert.Single(tree.Nodes);
            document.History.Clear();

            var first = new AnimationFrameDefinition
            { Tilesheet = "test-sheet", RegionName = "walk", XTile = 0, YTile = 0 };

            var second = new AnimationFrameDefinition
            { Tilesheet = "test-sheet", RegionName = "walk", XTile = 1, YTile = 0, DurationSeconds = .25 };

            document.AddFrame(first);
            document.AddFrame(second);
            Application.DoEvents();
            var frames = Field<ListView>(editor, "_frames");
            var preview = Field<AnimationPreviewControl>(editor, "_preview");
            Assert.Equal(2, frames.Items.Count);
            preview.Step();
            preview.Play();
            document.History.Undo();
            Application.DoEvents();
            Assert.Single(frames.Items);
            Assert.InRange(preview.CurrentFrameIndex, 0, 0);
            document.History.Redo();
            Application.DoEvents();
            Assert.Same(second, frames.Items[1].Tag);
            frames.Items[1].Selected = true;
            Application.DoEvents();
            Assert.Equal(.25, Assert.IsType<AnimationFramePropertyAdapter>(
                Field<PropertyGrid>(editor, "_sourceProperties").SelectedObject).DurationSeconds);
            document.History.Undo();
            document.History.Undo();
            Application.DoEvents();
            Assert.Empty(frames.Items);
            Assert.False(preview.IsPlaying);
            Assert.False(preview.IsShowingSourceFrame);
            document.History.Redo();
            Application.DoEvents();
            Assert.Same(first, frames.Items[0].Tag);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MemberRefreshDoesNotRecoverRemovedSourceOrDiscardHistory(bool rename) => RunSta(() =>
    {
        string directory = CreateTempDirectory();

        try
        {
            string gtsPath = CreateGts(directory);
            using var document = AnimationDocument.Create(directory);
            var original = document.Definition;
            original.TilesheetSources.Add(new() { Tilesheet = "test-sheet", GtsPath = Path.GetFileName(gtsPath) });
            string originalName = original.Key;
            document.AddFrame(new() { Tilesheet = "test-sheet", RegionName = "walk" });
            document.AddDefinition();
            document.SelectDefinition(original);
            document.History.Clear();
            using var host = new Form { Opacity = 0, ShowInTaskbar = false, Size = new Size(1200, 800) };
            using var editor = new AnimationEditorControl(document);
            host.Controls.Add(editor);
            host.Show();
            Application.DoEvents();
            var source = Assert.Single(original.TilesheetSources);
            Assert.False(document.History.CanUndo);
            document.History.MarkSaved();
            Assert.True(document.RemoveTilesheetSource("test-sheet"));
            Application.DoEvents();

            var bar = editor.Controls.OfType<ToolStrip>()
                .Single(strip => strip.Items.Find("RenameDefinition", false).Length != 0);

            var members = bar.Items.OfType<ToolStripComboBox>().Single();
            var renameButton = bar.Items.Find("RenameDefinition", false).Single();
            Assert.Empty(bar.Items.OfType<ToolStripTextBox>());
            Assert.Same(members, bar.Items[1]);
            Assert.Same(renameButton, bar.Items[2]);

            if (rename)
            {
                RenameUsingDialog(renameButton, originalName, "cancelled-name", accept: false);
                Assert.Equal(originalName, original.Key);
                Assert.Equal(originalName, members.SelectedItem);
                RenameUsingDialog(renameButton, originalName, "renamed", accept: true);
                Assert.Equal("renamed", original.Key);
                Assert.Equal("renamed", members.SelectedItem);
            }
            else
            {
                members.SelectedIndex = 1;
                members.SelectedIndex = 0;
            }

            Application.DoEvents();
            Assert.Same(original, document.Definition);
            Assert.Empty(original.TilesheetSources);
            Assert.True(document.History.CanUndo);
            Assert.True(document.IsDirty);

            if (rename)
            {
                document.History.Undo();
                Application.DoEvents();
                Assert.Equal(originalName, original.Key);
                Assert.Equal(originalName, members.SelectedItem);
            }

            document.History.Undo();
            Application.DoEvents();
            Assert.Same(source, Assert.Single(original.TilesheetSources));
            Assert.False(document.IsDirty);
            document.History.Redo();
            Application.DoEvents();
            Assert.Empty(original.TilesheetSources);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    });

    private static void RenameUsingDialog(ToolStripItem button, string currentName, string requested, bool accept)
    {
        using var pump = new System.Windows.Forms.Timer { Interval = 10 };
        bool handled = false;

        pump.Tick += (_, _) =>
        {
            var dialog = Application.OpenForms.Cast<Form>()
                .FirstOrDefault(form => form.Modal && form.Text == "Rename definition");

            if (dialog is null)
                return;

            pump.Stop();
            handled = true;
            var layout = Assert.Single(dialog.Controls.OfType<TableLayoutPanel>());
            var input = Assert.Single(layout.Controls.OfType<TextBox>());
            Assert.Equal(currentName, input.Text);
            input.Text = requested;
            var action = accept ? dialog.AcceptButton : dialog.CancelButton;
            Assert.NotNull(action);
            action.PerformClick();
        };

        pump.Start();

        try
        {
            button.PerformClick();
            Assert.True(handled, "The definition rename dialog did not open.");
        }
        finally
        {
            pump.Stop();
        }
    }
}
