using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Editing;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

public sealed partial class AnimationEditorTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DraftUndoPreservesARenameDuringApply(bool prior) => RunSta(() =>
    {
        using var document = AnimationDocument.Create(Environment.CurrentDirectory);
        document.ApplyMachine(null, new()
        {
            Key = "movement",
            DefaultState = "idle",
            States = [new() { Name = "idle" }, new() { Name = "run" }],
            Transitions = [new() { From = "idle", To = "run" }]
        });
        document.History.ResetSaved();

        if (prior)
            document.RenameDefinition("ready");

        using var host = new Form { ShowInTaskbar = false, Opacity = 0, Size = new(1200, 800) };
        using var editor = new AnimationEditorControl(document);
        host.Controls.Add(editor);
        host.Show();
        editor.ShowPane("State machines");
        var tree = Field<MachineStateTree>(editor, "_machineTree");
        tree.SelectedNode = tree.Nodes["movement"];
        Application.DoEvents();
        var transition = Assert.Single(Descendants<MachineTransitionEditor>(editor));
        Field<NumericUpDown>(transition, "_priority").Value = 17;
        document.Changed += Rename;
        ((IPendingEditUndo)editor).UndoPendingEdits();
        Application.DoEvents();
        Assert.False(editor.HasPendingEdits);
        Assert.Equal(17, document.StateMachines[0].Transitions[0].Priority);
        Assert.Equal("observer", document.Definition.Key);
        Assert.False(document.History.CanRedo);
        document.History.Undo();
        Assert.NotEqual("observer", document.Definition.Key);
        document.History.Undo();
        Assert.Equal(0, document.StateMachines[0].Transitions[0].Priority);
        document.History.Redo();
        document.History.Redo();
        Assert.Equal(17, document.StateMachines[0].Transitions[0].Priority);
        Assert.Equal("observer", document.Definition.Key);

        void Rename(object? sender, EventArgs args)
        {
            if (args is not AnimationDocument.MachineReplacement)
                return;

            document.Changed -= Rename;
            document.RenameDefinition("observer");
        }
    });
}
