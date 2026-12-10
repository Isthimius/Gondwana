using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

public sealed partial class AnimationEditorTests
{
    [Fact]
    public void FrameDurationColumnShowsInheritedSecondsAndRefreshesWithThrottle() =>
        RunSta(() =>
        {
            string directory = CreateTempDirectory();

            try
            {
                using var document = AnimationDocument.Create(directory);
                var definition = document.Definition;
                definition.ThrottleTime = 0.125;
                definition.Frames.Add(new AnimationFrameDefinition { Tilesheet = "test-sheet", XTile = 0 });
                definition.Frames.Add(new AnimationFrameDefinition { Tilesheet = "test-sheet", XTile = 1, DurationSeconds = 0.75 });
                definition.Frames.Add(new AnimationFrameDefinition { Tilesheet = "test-sheet", XTile = 2, DurationSeconds = 0.125 });

                using var form = new Form
                {
                    ShowInTaskbar = false,
                    Opacity = 0,
                    Size = new Size(1200, 800)
                };

                using var editor = new AnimationEditorControl(document) { Dock = DockStyle.Fill };
                form.Controls.Add(editor);
                form.Show();
                Application.DoEvents();

                var frames = Field<ListView>(editor, "_frames");
                AssertDurations("0.125 (default)", "0.75", "0.125");

                // Changing the animation's default refreshes inherited labels without
                // converting inherited frame durations into stored overrides.
                var adapter = Field<object>(editor, "_propertyAdapter");
                adapter.GetType().GetProperty("ThrottleTime")!.SetValue(adapter, 0.25);
                Application.DoEvents();

                AssertDurations("0.25 (default)", "0.75", "0.125");
                Assert.Null(definition.Frames[0].DurationSeconds);
                Assert.Equal(0.75, definition.Frames[1].DurationSeconds);

                document.History.Undo();
                Application.DoEvents();
                AssertDurations("0.125 (default)", "0.75", "0.125");

                void AssertDurations(params string[] expected)
                {
                    Assert.Equal(
                        expected,
                        frames.Items.Cast<ListViewItem>()
                            .Select(item => item.SubItems[6].Text)
                            .ToArray());
                }
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        });
}
