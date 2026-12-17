using Gondwana.Drawing.Animation;
using Gondwana.Tooling.Animations.Editing;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

public sealed partial class AnimationEditorTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ApplyingPriorityThenConditionPreservesTheLivePaneAndPlayback(bool packed, bool paused) =>
        WithAnimationSources(packed, (editor, document) =>
        {
            var original = AddAdventurer(document);
            Assert.True(editor.ShowPane("State machines"));
            var tree = Field<MachineStateTree>(editor, "_machineTree");
            var root = (MachineRootNode)tree.Nodes[original.Key]!;
            var sibling = tree.Nodes["other"]!;
            sibling.Collapse();
            tree.SelectedNode = root.States.Nodes["hurt"];
            var session = Field<MachinePreviewSession>(editor, "_previewSession");
            var preview = Field<AnimationPreviewControl>(editor, "_preview");
            Assert.Equal("hurt", session.CurrentState);
            Assert.True(preview.Advance());

            if (paused)
                session.TogglePlay();

            Application.DoEvents();
            var machine = Assert.Single(Descendants<MachineDefinitionEditor>(editor));
            var edges = Field<ComboBox>(machine, "_edges");
            edges.SelectedIndex = 1;
            var transition = Assert.Single(Descendants<MachineTransitionEditor>(machine));
            var priority = Field<NumericUpDown>(transition, "_priority");
            var conditions = Field<DataGridView>(transition, "_conditions");
            var tabs = (TabControl)conditions.Parent!.Parent!;
            tabs.SelectedTab = (TabPage)conditions.Parent;
            var cell = conditions.Rows[0].Cells[2];
            conditions.CurrentCell = cell;
            var apply = Field<Button>(machine, "_apply");
            Application.DoEvents();
            var selected = tree.SelectedNode;
            var top = tree.TopNode;
            var handle = sibling.Handle;
            var pickers = tree.Controls.OfType<ComboBox>().ToArray();
            var sheet = session.FindFrameSource("test-sheet")!;
            var artwork = sheet.Image;
            var scroll = Assert.Single(machine.Controls.OfType<Panel>(), panel => panel.AutoScroll);
            scroll.AutoScrollPosition = new Point(0, 33);
            var offset = scroll.AutoScrollPosition;
            var key = Field<TextBox>(machine, "_key");
            Assert.True(key.Focus());
            key.Select(2, 3);
            int frameChanges = 0;
            int pendingChanges = 0;
            int memberChanges = 0;
            int notifications = 0;
            preview.CurrentFrameChanged += (_, _) => frameChanges++;
            editor.PendingEditsChanged += (_, _) => pendingChanges++;
            var members = Assert.Single(Field<ToolStrip>(editor, "_definitionBar").Items.OfType<ToolStripComboBox>());
            members.SelectedIndexChanged += (_, _) => memberChanges++;
            document.Changed += (_, _) => notifications++;
            priority.Value = 7;
            apply.PerformClick();
            var first = AssertApplied(7, 0, 1);
            Assert.True(key.Focused);
            Assert.Equal((2, 3), (key.SelectionStart, key.SelectionLength));
            Assert.NotSame(original, first);
            Assert.Equal(0, original.Transitions[1].Priority);

            cell.Value = " 02 ";
            apply.PerformClick();
            var second = AssertApplied(7, 2, 2);
            Assert.Equal("2", cell.Value);
            Assert.Equal(0d, first.Transitions[1].Conditions[0].Value);
            Assert.NotSame(first, second);
            priority.Value = 8;
            priority.Value = 7;
            apply.PerformClick();
            Assert.Same(second, AssertApplied(7, 2, 2));
            Assert.Equal(6, pendingChanges);
            Assert.Equal(0, memberChanges);
            Assert.Equal(0, frameChanges);

            for (int i = 8; i <= 12; i++)
            {
                priority.Value = i;
                apply.PerformClick();
            }

            AssertApplied(12, 2, 7);
            Assert.Equal(16, pendingChanges);
            Assert.Equal(0, frameChanges);
            Assert.Equal(0, memberChanges);

            // The newly applied threshold is live and the current cycle still finishes exactly once.
            var input = Assert.Single(session.Toolbar.Items.OfType<ToolStripComboBox>(), item => item.AccessibleName == "Preview parameter");
            input.SelectedItem = "Health";
            var number = Assert.Single(session.Toolbar.Items.OfType<ToolStripControlHost>().Select(host => host.Control).OfType<NumericUpDown>());
            number.Value = 1;
            Assert.Single(session.Toolbar.Items.OfType<ToolStripButton>(), item => item.Text == "Evaluate").PerformClick();
            Assert.Equal("hurt", session.CurrentState);
            Assert.False(preview.Advance());
            Application.DoEvents();
            Assert.Equal("die", session.CurrentState);
            Assert.Equal("adventurer.die", session.DisplayedCycle);

            // Replay several edits before the posted update. The evaluator must follow
            // every replacement synchronously, and the pane must bind the final snapshot.
            for (int i = 0; i < 5; i++)
                document.History.Undo();

            Assert.Same(second, document.StateMachines[0]);
            Assert.Same(second, session.Machine);
            document.History.Undo();
            Assert.Same(first, document.StateMachines[0]);
            Assert.Same(first, session.Machine);
            document.History.Undo();
            Assert.Same(original, document.StateMachines[0]);
            Assert.Same(original, session.Machine);
            Assert.False(document.IsDirty);
            Assert.False(document.History.CanUndo);
            document.History.Redo();
            Application.DoEvents();
            Assert.True(document.IsDirty);
            Assert.Same(first, document.StateMachines[0]);
            Assert.Same(first, session.Machine);
            Assert.Same(first, Assert.Single(Descendants<MachineDefinitionEditor>(editor)).Machine);
            Assert.True(machine.IsDisposed);

            AnimationStateMachineDefinition AssertApplied(int expectedPriority, int threshold, int expectedNotifications)
            {
                Application.DoEvents();
                var applied = document.StateMachines[0];
                Assert.False(machine.IsDisposed);
                Assert.Same(machine, Assert.Single(Descendants<MachineDefinitionEditor>(editor)));
                Assert.Same(transition, Assert.Single(Descendants<MachineTransitionEditor>(machine)));
                Assert.Same(applied, machine.Machine);
                Assert.Same(applied, root.Tag);
                Assert.Same(applied, session.Machine);
                Assert.Same(root, tree.Nodes[0]);
                Assert.Same(sibling, tree.Nodes[1]);
                Assert.Equal(handle, sibling.Handle);
                Assert.False(sibling.IsExpanded);
                Assert.Equal(pickers, tree.Controls.OfType<ComboBox>());
                Assert.Same(selected, tree.SelectedNode);
                Assert.Same(top, tree.TopNode);
                Assert.Equal(offset, scroll.AutoScrollPosition);
                Assert.Same(conditions.Parent, tabs.SelectedTab);
                Assert.Same(cell, conditions.CurrentCell);
                Assert.Equal(1, edges.SelectedIndex);
                Assert.Contains($"Priority {expectedPriority}", edges.Text);
                Assert.Equal(expectedPriority, applied.Transitions[1].Priority);
                Assert.Equal((double)threshold, applied.Transitions[1].Conditions[0].Value);
                Assert.Equal(original.States.Select(state => state.Name), applied.States.Select(state => state.Name));
                Assert.Equal(original.Parameters.Select(parameter => parameter.Name), applied.Parameters.Select(parameter => parameter.Name));
                Assert.False(editor.HasPendingEdits);
                Assert.True(document.IsDirty);
                Assert.Equal(expectedNotifications, notifications);
                Assert.Same(session, Field<MachinePreviewSession>(editor, "_previewSession"));
                Assert.Same(sheet, session.FindFrameSource("test-sheet"));
                Assert.Same(artwork, sheet.Image);
                Assert.Equal("hurt", session.CurrentState);
                Assert.Equal(!paused, preview.IsPlaying);
                Assert.Equal(1, preview.CurrentFrameIndex);
                return applied;
            }
        });

    [Fact]
    public void ApplyingDuringAFrameEditPreservesTheNewerDraftAndRefreshesBoth() =>
        WithAnimationSources(false, (editor, document) =>
        {
            var original = document.ApplyMachine(null, new()
            {
                Key = "move",
                DefaultState = "idle",
                States = [new() { Name = "idle" }, new() { Name = "run" }],
                Transitions = [new() { From = "idle", To = "run" }]
            });
            Application.DoEvents();
            editor.ShowPane("State machines");
            var machine = Assert.Single(Descendants<MachineDefinitionEditor>(editor));
            var priority = Assert.Single(Descendants<NumericUpDown>(machine), control => control.AccessibleName == "Priority");
            var frame = document.Definition.Frames[0];
            priority.Value = 3;
            document.Changed += MoreEdits;
            Assert.True(machine.TryApply());
            Application.DoEvents();
            Assert.Equal(0, original.Transitions[0].Priority);
            Assert.Equal(3, machine.Machine.Transitions[0].Priority);
            Assert.True(machine.HasChanges);
            Assert.Equal(4, priority.Value);
            Assert.Equal("0.375", Field<ListView>(editor, "_frames").Items[0].SubItems[6].Text);
            Assert.True(machine.TryApply());
            Application.DoEvents();
            Assert.Equal(4, machine.Machine.Transitions[0].Priority);
            Assert.False(machine.HasChanges);

            void MoreEdits(object? sender, EventArgs args)
            {
                document.Changed -= MoreEdits;
                priority.Value = 4;
                document.Edit(frame, "Edit duration", () => frame.DurationSeconds = .375);
            }
        });

    private static AnimationStateMachineDefinition AddAdventurer(AnimationDocument document)
    {
        string[] keys = ["run", "attack2", "die", "hurt", "idle", "attack1"];

        while (document.Definitions.Count < keys.Length)
            document.DuplicateDefinition();

        for (int i = 0; i < keys.Length; i++)
        {
            var cycle = document.Definitions[i];
            cycle.Key = $"adventurer.{keys[i]}";
            cycle.CycleType = CycleType.Simple;
            cycle.ThrottleTime = 60;
            cycle.Frames.Add(new() { Tilesheet = "test-sheet", RegionName = "walk" });
        }

        var machine = document.ApplyMachine(null, new()
        {
            Key = "adventurer.movement",
            DefaultState = "idle",
            States = keys.Select(name => new AnimationStateDefinition { Name = name, AnimationKey = $"adventurer.{name}" }).ToList(),
            Parameters =
            [
                new() { Name = "IsMoving", Kind = AnimationParameterKind.Boolean },
                new() { Name = "GotHit", Kind = AnimationParameterKind.Trigger },
                new() { Name = "Health", Kind = AnimationParameterKind.Number }
            ],
            Transitions =
            [
                new() { From = "idle", To = "hurt", Conditions = [new() { Parameter = "GotHit", Comparison = AnimationComparison.Triggered }] },
                new()
                {
                    From = "hurt",
                    To = "die",
                    Timing = AnimationTransitionTiming.OnCycleEnd,
                    Conditions = [new() { Parameter = "Health", Comparison = AnimationComparison.LessOrEqual, Value = 0 }]
                },
                new() { From = "idle", To = "run", Conditions = [new() { Parameter = "IsMoving", Comparison = AnimationComparison.IsTrue }] }
            ]
        });
        document.ApplyMachine(null, new()
        {
            Key = "other",
            DefaultState = "idle",
            States = [new() { Name = "idle", AnimationKey = "adventurer.idle" }, new() { Name = "run", AnimationKey = "adventurer.run" }],
            Transitions = [new() { From = "idle", To = "run", AnimationKeys = ["adventurer.attack1", "adventurer.attack2"] }]
        });
        document.History.ResetSaved();
        Application.DoEvents();
        return machine;
    }
}
