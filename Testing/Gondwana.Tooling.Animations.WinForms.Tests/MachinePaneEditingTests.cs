using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

public sealed partial class AnimationEditorTests
{
    [Fact]
    public void InlineMachineAndTransitionEditsRoundTripAsOneUndoableEdit() =>
        WithAnimationSources(false, (editor, document) =>
        {
            var original = new AnimationStateMachineDefinition
            {
                Key = "movement",
                DefaultState = "idle",
                States = [new() { Name = "idle", AnimationKey = "actor.idle" }, new() { Name = "walk", AnimationKey = "actor.walk" }],
                Parameters = [new() { Name = "speed", Kind = AnimationParameterKind.Number }],
                Transitions = [new()
                {
                    From = "idle", To = "walk", AnimationKeys = ["actor.jump"],
                    Conditions = [new() { Parameter = "speed", Comparison = AnimationComparison.Greater, Value = 0.5 }]
                }]
            };
            document.ApplyMachine(null, original);
            Application.DoEvents();
            document.History.ResetSaved();
            editor.ShowPane("State machines");
            var tree = Field<TreeView>(editor, "_machineTree");
            tree.SelectedNode = tree.Nodes["movement"]!;
            var machine = Assert.Single(Descendants<MachineDefinitionEditor>(editor));
            Assert.False(editor.HasPendingEdits);
            var tabs = Field<TabControl>(machine, "_tabs");
            Field<TextBox>(machine, "_key").Text = "actor.movement";
            Field<DataGridView>(machine, "_states").Rows[0].Cells[0].Value = "stand";
            tabs.SelectedIndex = 1;
            Field<DataGridView>(machine, "_parameters").Rows[0].Cells[0].Value = "velocity";
            tabs.SelectedIndex = 2;

            var commands = Assert.Single(Descendants<ToolStrip>(machine), bar => bar.Name == "GaniTransitionsToolbar");
            var buttons = commands.Items.OfType<ToolStripButton>().ToDictionary(b => b.Text!);
            var transition = Assert.Single(Descendants<MachineTransitionEditor>(machine));
            Assert.Equal("stand", Field<ComboBox>(transition, "_from").SelectedItem);
            var conditions = Field<DataGridView>(transition, "_conditions");
            Assert.Equal("velocity", conditions.Rows[0].Cells[0].Value);
            conditions.Rows[0].Cells[2].Value = "2";
            Field<DataGridView>(transition, "_clips").Rows.Add("actor.walk");

            buttons["Add transition"].PerformClick();
            transition = Assert.Single(Descendants<MachineTransitionEditor>(machine));
            Field<ComboBox>(transition, "_from").SelectedItem = "walk";
            Field<ComboBox>(transition, "_to").SelectedItem = "stand";
            Field<ComboBox>(transition, "_timing").SelectedItem = nameof(AnimationTransitionTiming.OnCycleEnd);
            Field<NumericUpDown>(transition, "_priority").Value = 7;
            buttons["Move up"].PerformClick();
            buttons["Add transition"].PerformClick();
            buttons["Remove transition"].PerformClick();
            Assert.True(editor.HasPendingEdits);
            Assert.Same(original, Assert.Single(document.StateMachines));
            Assert.Equal(0.5, original.Transitions[0].Conditions[0].Value);

            Assert.True(editor.CommitEdits());
            Application.DoEvents();
            Assert.False(editor.HasPendingEdits);
            var edited = Assert.Single(document.StateMachines);
            Assert.Equal(edited.Key, tree.SelectedNode!.Name);
            AssertMachine(edited);
            string path = Path.Combine(document.BaseDirectory, "edited.gani");
            document.Save(path);
            using var reopened = AnimationDocument.Open(path);
            AssertMachine(Assert.Single(reopened.StateMachines));
            document.History.Undo();
            Application.DoEvents();
            Assert.Same(original, Assert.Single(document.StateMachines));
            Assert.Equal("movement", Assert.Single(Descendants<TextBox>(editor), box => box.AccessibleName == "Machine key").Text);
            document.History.Redo();
            Application.DoEvents();
            AssertMachine(Assert.Single(document.StateMachines));

            static void AssertMachine(AnimationStateMachineDefinition saved)
            {
                Assert.Equal("actor.movement", saved.Key);
                Assert.Equal("stand", saved.DefaultState);
                Assert.Equal("velocity", Assert.Single(saved.Parameters).Name);
                Assert.Collection(saved.Transitions, first =>
                {
                    Assert.Equal(("walk", "stand", 7, AnimationTransitionTiming.OnCycleEnd), (first.From, first.To, first.Priority, first.Timing));
                }, second =>
                {
                    Assert.Equal(("stand", "walk"), (second.From, second.To));
                    Assert.Equal(new[] { "actor.jump", "actor.walk" }, second.AnimationKeys);
                    var condition = Assert.Single(second.Conditions);
                    Assert.Equal("velocity", condition.Parameter);
                    Assert.Equal(2d, condition.Value);
                });
            }
        });

    [Fact]
    public void AddingAnAnimationSourceUpdatesInlineChoicesWithoutDiscardingTheDraft() =>
        WithAnimationSources(false, (editor, document) =>
        {
            document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "idle",
                States = [new() { Name = "idle", AnimationKey = "actor.idle" }]
            });
            Application.DoEvents();
            editor.ShowPane("State machines");
            var machine = Assert.Single(Descendants<MachineDefinitionEditor>(editor));
            Field<TextBox>(machine, "_key").Text = "edited.movement";
            string path = Path.Combine(document.BaseDirectory, "other.gani");
            AnimationDefinitionSerializer.Instance.SaveAll(path, [new() { Key = "other.jump", Frames = [new() { Tilesheet = "test-sheet" }] }]);
            editor.AddAnimationSources([path]);
            Application.DoEvents();
            Assert.Same(machine, Assert.Single(Descendants<MachineDefinitionEditor>(editor)));
            var states = Field<DataGridView>(machine, "_states");
            var choices = (DataGridViewComboBoxColumn)states.Columns[1];
            Assert.Contains("other.jump", choices.Items.Cast<string>());
            states.Rows[0].Cells[1].Value = "other.jump";
            Assert.True(editor.CommitEdits());
            var saved = Assert.Single(document.StateMachines);
            Assert.Equal("edited.movement", saved.Key);
            Assert.Equal("other.jump", saved.States[0].AnimationKey);
        });

    [Fact]
    public void InvalidInlineEditsStayWithTheirMachineUntilCorrectedOrReverted() =>
        WithAnimationSources(false, (editor, document) =>
        {
            AnimationStateMachineDefinition Add(string key) => document.ApplyMachine(null, new()
            {
                Key = key,
                DefaultState = "idle",
                States = [new() { Name = "idle", AnimationKey = "actor.idle" }]
            });
            var first = Add("first");
            var second = Add("second");
            Application.DoEvents();
            document.History.ResetSaved();
            editor.ShowPane("State machines");
            var tree = Field<TreeView>(editor, "_machineTree");
            tree.SelectedNode = tree.Nodes[first.Key]!;
            var machine = Assert.Single(Descendants<MachineDefinitionEditor>(editor));
            Field<TextBox>(machine, "_key").Text = second.Key;
            tree.SelectedNode = tree.Nodes[first.Key]!.Nodes["actor.idle"];
            Assert.Same(machine, Assert.Single(Descendants<MachineDefinitionEditor>(editor)));
            tree.SelectedNode = tree.Nodes[second.Key]!;
            Assert.Equal(first.Key, tree.SelectedNode!.Parent!.Name);
            Assert.True(editor.HasPendingEdits);
            Assert.False(editor.CommitEdits());
            Assert.Contains("already exists", Field<TextBox>(machine, "_error").Text);
            Assert.False(document.IsDirty);
            Field<Button>(machine, "_revert").PerformClick();
            Assert.False(editor.HasPendingEdits);
            machine = Assert.Single(Descendants<MachineDefinitionEditor>(editor));
            Assert.Equal(first.Key, Field<TextBox>(machine, "_key").Text);
            Field<TextBox>(machine, "_key").Text = "renamed";
            tree.SelectedNode = tree.Nodes[second.Key]!;
            Application.DoEvents();
            Assert.Same(second, tree.SelectedNode!.Tag);
            Assert.Equal("renamed", document.StateMachines[0].Key);
            Assert.False(editor.HasPendingEdits);
        });
}
