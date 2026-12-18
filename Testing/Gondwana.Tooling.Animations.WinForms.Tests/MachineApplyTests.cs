using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Editing;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

public sealed partial class AnimationEditorTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void EarlierObserverCanUndoOrReplaceAnApplyBeforeTheEditorReceivesIt(bool packed, bool undo) => RunSta(() =>
    {
        string directory = CreateTempDirectory();

        try
        {
            using var document = CreateAnimationSourceDocument(directory, packed);
            var original = document.ApplyMachine(null, Machine(0));
            document.History.ResetSaved();
            document.Changed += Intervene;
            using var host = new Form { Opacity = 0, ShowInTaskbar = false, Size = new(1200, 800) };
            using var editor = new AnimationEditorControl(document);
            host.Controls.Add(editor);
            host.Show();
            editor.ShowPane("State machines");
            var tree = Field<MachineStateTree>(editor, "_machineTree");
            tree.SelectedNode = tree.Nodes["movement"]!.Nodes["States"]!.Nodes["idle"];
            editor.ShowPane("Preview");
            Application.DoEvents();
            var machine = Assert.Single(Descendants<MachineDefinitionEditor>(editor));
            var transition = Assert.Single(Descendants<MachineTransitionEditor>(machine));
            Field<DataGridView>(transition, "_conditions").Rows[0].Cells[2].Value = "2";
            Assert.True(machine.TryApply());
            Application.DoEvents();

            var current = Assert.Single(document.StateMachines);
            Assert.Equal(undo ? 0d : -2d, current.Transitions[0].Conditions[0].Value);
            Assert.Equal(!undo, document.IsDirty);
            Assert.False(editor.HasPendingEdits);
            Assert.Same(current, tree.Nodes[0].Tag);
            Assert.Same(current, Assert.Single(Descendants<MachineDefinitionEditor>(editor)).Machine);
            var session = Field<MachinePreviewSession>(editor, "_previewSession");
            Assert.Same(current, session.Machine);
            var number = Assert.Single(session.Toolbar.Items.OfType<ToolStripControlHost>().Select(item => item.Control).OfType<NumericUpDown>());
            number.Value = 1;
            Assert.Single(session.Toolbar.Items.OfType<ToolStripButton>(), item => item.Text == "Evaluate").PerformClick();
            Assert.Equal("idle", session.CurrentState);

            void Intervene(object? sender, EventArgs args)
            {
                if (args is not AnimationDocument.MachineReplacement change || change.Previous != original)
                    return;

                document.Changed -= Intervene;

                if (undo)
                    document.History.Undo();
                else
                    document.ApplyMachine(change.Current, Machine(-2));
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }

        static AnimationStateMachineDefinition Machine(double threshold) => new()
        {
            Key = "movement",
            DefaultState = "idle",
            States =
            [
                new() { Name = "idle", AnimationKey = "actor.walk" },
                new() { Name = "hurt", AnimationKey = "actor.jump" }
            ],
            Parameters = [new() { Name = "Health", Kind = AnimationParameterKind.Number }],
            Transitions =
            [
                new()
                {
                    From = "idle",
                    To = "hurt",
                    Conditions = [new() { Parameter = "Health", Comparison = AnimationComparison.LessOrEqual, Value = threshold }]
                }
            ]
        };
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ApplyingPriorityThenConditionPreservesTheLivePaneAndPlayback(bool packed, bool paused) =>
        WithAnimationSources(packed, (editor, document) =>
        {
            var original = AddAdventurer(document);
            IDefinitionDocument<AnimationDefinition> monitored = document;
            string signature = monitored.SourceReferenceSignature();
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
            Assert.Equal(signature, monitored.SourceReferenceSignature());
            Assert.True(document.RemoveTilesheetSource("test-sheet"));
            Assert.NotEqual(signature, monitored.SourceReferenceSignature());

            AnimationStateMachineDefinition AssertApplied(int expectedPriority, int threshold, int expectedNotifications)
            {
                Application.DoEvents();
                Assert.Equal(signature, monitored.SourceReferenceSignature());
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

    [Theory]
    [InlineData("apply")]
    [InlineData("save")]
    [InlineData("navigate")]
    [InlineData("undo")]
    public void AnEarlierDocumentObserverCanLeaveANewerDraftDuringApply(string command) => RunSta(() =>
    {
        using var document = AnimationDocument.Create(Environment.CurrentDirectory);
        document.ApplyMachine(null, new()
        {
            Key = "movement",
            DefaultState = "idle",
            States = [new() { Name = "idle" }, new() { Name = "run" }],
            Parameters = [new() { Name = "speed", Kind = AnimationParameterKind.Number }],
            Transitions = [new()
            {
                From = "idle",
                To = "run",
                Conditions = [new() { Parameter = "speed", Comparison = AnimationComparison.Greater, Value = 0 }]
            }]
        });
        document.ApplyMachine(null, new()
        {
            Key = "other",
            DefaultState = "idle",
            States = [new() { Name = "idle" }]
        });
        document.History.ResetSaved();
        Action? changeDraft = null;
        document.Changed += (_, args) =>
        {
            if (args is AnimationDocument.MachineReplacement)
                changeDraft?.Invoke();
        };
        using var host = new Form { ShowInTaskbar = false, Opacity = 0, Size = new(1200, 800) };
        using var editor = new AnimationEditorControl(document);
        host.Controls.Add(editor);
        host.Show();
        editor.ShowPane("State machines");
        Application.DoEvents();
        var tree = Field<MachineStateTree>(editor, "_machineTree");
        tree.SelectedNode = tree.Nodes["movement"];
        var machine = Assert.Single(Descendants<MachineDefinitionEditor>(editor));
        var transition = Assert.Single(Descendants<MachineTransitionEditor>(machine));
        var priority = Field<NumericUpDown>(transition, "_priority");
        var cell = Field<DataGridView>(transition, "_conditions").Rows[0].Cells[2];
        var key = Field<TextBox>(machine, "_key");
        priority.Value = 3;
        cell.Value = " 02 ";
        changeDraft = () =>
        {
            changeDraft = null;
            priority.Value = 4;
            cell.Value = " 05 ";
            key.Text = "travel";
        };

        switch (command)
        {
            case "apply":
                Assert.True(machine.TryApply());
                break;
            case "save":
                Assert.False(editor.CommitEdits(out var message));
                Assert.Contains("draft changed", message);
                break;
            case "navigate":
                tree.SelectedNode = tree.Nodes["other"];
                break;
            case "undo":
                ((IPendingEditUndo)editor).UndoPendingEdits();
                break;
        }

        Application.DoEvents();
        Assert.Same(machine, Assert.Single(Descendants<MachineDefinitionEditor>(editor)));
        Assert.Same(machine.Root, tree.SelectedNode);
        Assert.Same(document.StateMachines[0], machine.Machine);
        Assert.Equal("movement", machine.Machine.Key);
        Assert.Equal(3, machine.Machine.Transitions[0].Priority);
        Assert.Equal(2d, machine.Machine.Transitions[0].Conditions[0].Value);
        Assert.True(editor.HasPendingEdits);
        Assert.Equal("travel", key.Text);
        Assert.Equal(4, priority.Value);
        Assert.Equal(" 05 ", cell.Value);
        Assert.True(machine.TryApply());
        Application.DoEvents();
        Assert.False(editor.HasPendingEdits);
        Assert.Equal("travel", machine.Machine.Key);
        Assert.Equal(4, machine.Machine.Transitions[0].Priority);
        Assert.Equal(5d, machine.Machine.Transitions[0].Conditions[0].Value);
        Assert.Equal("5", cell.Value);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SelectingTheSameLocalClipDuringMachineNavigationRetainsLocalPlayback(bool activeSession) =>
        WithAnimationSources(false, (editor, document) =>
        {
            var original = AddAdventurer(document);
            editor.ShowPane("Animations");
            editor.ShowPane("State machines");
            var tree = Field<MachineStateTree>(editor, "_machineTree");
            var root = (MachineRootNode)tree.Nodes[original.Key]!;
            var animations = Field<TreeView>(editor, "_animationSourceTree");

            if (activeSession)
                tree.SelectedNode = root.States.Nodes["idle"];
            else
                editor.SelectDefinition(document.Definition);

            var target = document.Definitions.Single(cycle => cycle.Key == "adventurer.hurt");
            document.Changed += SelectLocal;
            tree.SelectedNode = root.States.Nodes["hurt"];
            Application.DoEvents();
            Assert.Same(target, document.Definition);
            Assert.Same(target, Field<object>(editor, "_previewedLocalCycle"));
            Assert.Null(Field<object?>(editor, "_previewSession"));
            Assert.Same(target, Field<AnimationPreviewControl>(editor, "_preview").DisplayedAnimation);
            Assert.Same(target.Frames[0], Field<ListView>(editor, "_frames").Items[0].Tag);

            void SelectLocal(object? sender, EventArgs args)
            {
                if (!ReferenceEquals(document.Definition, target))
                    return;

                document.Changed -= SelectLocal;
                animations.SelectedNode = animations.Nodes["self"]!.Nodes[target.Key];
            }
        });

    [Fact]
    public void ApplyingDuringMemberSelectionUpdatesTheEvaluatorAndFinishesNavigation() =>
        WithAnimationSources(false, (editor, document) =>
        {
            var original = AddAdventurer(document);
            editor.ShowPane("State machines");
            var tree = Field<MachineStateTree>(editor, "_machineTree");
            var root = (MachineRootNode)tree.Nodes[original.Key]!;
            tree.SelectedNode = root.States.Nodes["idle"];
            var session = Field<MachinePreviewSession>(editor, "_previewSession");
            var machine = Assert.Single(Descendants<MachineDefinitionEditor>(editor));
            Field<ComboBox>(machine, "_edges").SelectedIndex = 1;
            var transition = Assert.Single(Descendants<MachineTransitionEditor>(machine));
            Field<NumericUpDown>(transition, "_priority").Value = 7;
            document.Changed += ApplyDuringSelection;
            tree.SelectedNode = root.States.Nodes["hurt"];
            Application.DoEvents();
            Assert.Equal(7, document.StateMachines[0].Transitions[1].Priority);
            Assert.Same(document.StateMachines[0], session.Machine);
            Assert.Same(session, Field<MachinePreviewSession>(editor, "_previewSession"));
            Assert.Same(machine, Assert.Single(Descendants<MachineDefinitionEditor>(editor)));
            Assert.Equal("hurt", session.CurrentState);
            Assert.Equal("adventurer.hurt", session.DisplayedCycle);
            Assert.Equal(session.DisplayedCycle, document.Definition.Key);

            void ApplyDuringSelection(object? sender, EventArgs args)
            {
                if (document.Definition.Key != "adventurer.hurt")
                    return;

                document.Changed -= ApplyDuringSelection;
                Assert.True(machine.TryApply());
            }
        });

    [Fact]
    public void PausingDoesNotRestoreAStaleTreeSelectionOverANewerState() =>
        WithAnimationSources(false, (editor, document) =>
        {
            var original = AddAdventurer(document);
            editor.ShowPane("State machines");
            var tree = Field<MachineStateTree>(editor, "_machineTree");
            var root = (MachineRootNode)tree.Nodes[original.Key]!;
            tree.SelectedNode = root.States.Nodes["idle"];
            var session = Field<MachinePreviewSession>(editor, "_previewSession");
            session.SelectState("hurt");
            Assert.Equal("adventurer.idle", document.Definition.Key);
            document.Changed += SelectRun;
            session.TogglePlay();
            Application.DoEvents();
            Assert.Same(root.States.Nodes["run"], tree.SelectedNode);
            Assert.Equal("run", session.CurrentState);
            Assert.Equal("adventurer.run", document.Definition.Key);
            Assert.Same(document.Definition, Field<AnimationPreviewControl>(editor, "_preview").DisplayedAnimation);

            void SelectRun(object? sender, EventArgs args)
            {
                if (document.Definition.Key != "adventurer.hurt")
                    return;

                document.Changed -= SelectRun;
                tree.SelectedNode = root.States.Nodes["run"];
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
