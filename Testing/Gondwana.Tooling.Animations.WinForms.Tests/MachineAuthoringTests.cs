using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

public sealed partial class AnimationEditorTests
{
    [Fact]
    public void MachineOnlyDocumentCanBeEditedAndReopenedWithoutCreatingACycle()
    {
        var root = CreateTempDirectory();
        try
        {
            var path = Path.Combine(root, "movement.gani");
            var machine = new AnimationStateMachineDefinition { Key = "movement", DefaultState = "Idle", States = [new() { Name = "Idle" }] };
            AnimationDefinitionSerializer.Instance.SaveDocument(path, new() { StateMachines = [machine] });
            using var doc = AnimationDocument.Open(path);
            Assert.Empty(doc.Definitions);
            var original = Assert.Single(doc.StateMachines);
            Assert.False(doc.RemoveMachine(original));
            Assert.Throws<InvalidDataException>(() => doc.ApplyMachine(null, original));
            var replacement = new AnimationStateMachineDefinition { Key = "travel", DefaultState = "Walk", States = [new() { Name = "Walk" }] };
            doc.ApplyMachine(original, replacement);
            Assert.True(doc.IsDirty);
            doc.History.Undo();
            Assert.Same(original, Assert.Single(doc.StateMachines));
            doc.History.Redo();
            string external = Path.Combine(root, "external.gani");
            doc.AddAnimationSource("walk", new(external, Gondwana.Assets.AssetTypes.AnimationDefinition));
            var destination = Path.Combine(root, "relocated", "machine.gani");
            doc.Save(destination);
            using var reopened = AnimationDocument.Open(destination);
            Assert.Equal(external, Path.GetFullPath(Assert.Single(reopened.AnimationSources).GaniPath!, reopened.BaseDirectory));
            Assert.Equal("Walk", Assert.Single(reopened.StateMachines).DefaultState);
            Assert.Empty(reopened.Definitions);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void MachinePreviewPlaysOrderedClipsAndClearsArtworkForAnUnmappedState() => RunSta(() =>
    {
        var machine = new AnimationStateMachineDefinition
        {
            Key = "movement",
            DefaultState = "idle",
            States = [new() { Name = "idle" }, new() { Name = "walk", AnimationKey = "loop" }],
            Transitions = [new() { From = "idle", To = "walk", AnimationKeys = ["start", "step"] }]
        };
        var cycles = new[] { "start", "step", "loop" }.ToDictionary(key => key, key => new MachineCycle(
            new AnimationDefinition { Key = key, CycleType = CycleType.Simple, ThrottleTime = 1, Frames = [new(), new()] }, Path.GetTempPath()));
        using var packages = new AssetPackageCatalog();
        using var preview = new MachinePreviewDialog(machine, cycles, packages, _ => null);
        preview.SelectState("walk");
        Assert.Equal("start", preview.DisplayedCycle);
        preview.PlayNext();
        Assert.Equal("step", preview.DisplayedCycle);
        preview.PlayNext();
        Assert.Equal("loop", preview.DisplayedCycle);
        preview.SelectState("idle");
        Assert.Null(preview.DisplayedCycle);
    });
}
