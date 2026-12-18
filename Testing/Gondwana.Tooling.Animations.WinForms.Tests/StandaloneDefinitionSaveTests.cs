using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

public sealed partial class AnimationEditorTests
{
    [Fact]
    public void StandaloneSaveAsRevealsInvalidMachineAndRetainsTheRejectedDraft() => RunSta(() =>
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            var source = Path.Combine(root.FullName, "adventurer.gani");
            var copy = Path.Combine(root.FullName, "copy.gani");
            AnimationDefinitionSerializer.Instance.SaveDocument(source, new()
            {
                StateMachines = [new()
                {
                    Key = "movement",
                    DefaultState = "idle",
                    States = [new() { Name = "idle" }, new() { Name = "hurt" }, new() { Name = "die" }],
                    Transitions = [new() { From = "idle", To = "hurt" }, new() { From = "idle", To = "die" }]
                }]
            });
            var original = File.ReadAllBytes(source);
            using var host = new MainForm();
            var tabs = Field<StandaloneWorkspace<AnimationEditorDocument>>(host, "_tabs");
            using var tab = new AnimationEditorDocument(AnimationDocument.Open(source), (_, _) => false)
            {
                CloseApproved = true,
                Opacity = 0,
                ShowInTaskbar = false,
                Size = new Size(1200, 800)
            };
            tab.Show();
            Assert.True(tab.ShowPane("State machines"));
            Application.DoEvents();
            var to = Assert.Single(Descendants<ComboBox>(tab.Editor), box => box.AccessibleName == "To state");
            to.SelectedItem = "die";
            var errors = new List<Exception>();
            bool saved = tabs.SaveDefinition(tab, tab.Document, tab.Editor, true, new("GANI|*.gani", () => "animation.gani"),
                () => Assert.Fail("A rejected save must not refresh the directory."), _ => { }, errors.Add, destination: copy);
            Assert.False(saved);
            var error = Assert.IsType<InvalidDataException>(Assert.Single(errors));
            Assert.Contains("adventurer.gani", error.Message);
            Assert.Contains("'idle' to 'die' is duplicated", error.Message);
            Assert.Contains("State machines", error.Message);
            Assert.Contains("Apply", error.Message);
            Assert.True(tab.IsPaneVisible("State machines"));
            Assert.True(tab.Editor.HasPendingEdits);
            Assert.Equal("die", to.SelectedItem);
            Assert.Equal(source, tab.Document.FilePath);
            Assert.Equal(original, File.ReadAllBytes(source));
            Assert.False(File.Exists(copy));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    });
}
