using System.Runtime.InteropServices;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Editing;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

public sealed partial class AnimationEditorTests
{
    [Fact]
    public void PreviewEvaluatesNewParametersAndConditionsOnlyAfterSuccessfulApply() =>
        WithAnimationSources(false, (editor, document) =>
        {
            var hurt = document.Definitions.Single(cycle => cycle.Key == "actor.walk");
            hurt.CycleType = CycleType.Simple;
            hurt.ThrottleTime = 60;
            var original = document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "idle",
                States = [new() { Name = "idle" }, new() { Name = "hurt", AnimationKey = hurt.Key }, new() { Name = "die" }],
                Parameters = [new() { Name = "IsMoving" }],
                Transitions = [new() { From = "hurt", To = "die", Timing = AnimationTransitionTiming.OnCycleEnd }]
            });
            document.History.ResetSaved();
            Application.DoEvents();
            editor.ShowPane("State machines");
            var tree = Field<MachineStateTree>(editor, "_machineTree");
            var root = (MachineRootNode)tree.Nodes[0];
            tree.SelectedNode = root.States.Nodes["hurt"];
            tree.SelectedNode = root.Parameters;
            var session = Field<MachinePreviewSession>(editor, "_previewSession");
            var inputs = Assert.Single(session.Toolbar.Items.OfType<ToolStripComboBox>(), box => box.AccessibleName == "Preview parameter");
            var moving = Assert.Single(session.Toolbar.Items.OfType<ToolStripControlHost>().Select(host => host.Control).OfType<CheckBox>());
            var evaluate = Assert.Single(session.Toolbar.Items.OfType<ToolStripButton>(), button => button.Text == "Evaluate");
            moving.Checked = true;
            evaluate.PerformClick();
            Field<ToolStripButton>(editor, "_addMachineItem").PerformClick();
            SetEditedLabel(tree, tree.SelectedNode!, "Health");
            Application.DoEvents();
            tree.Refresh();
            var type = Assert.Single(tree.Controls.OfType<ComboBox>(), box => box.AccessibleName == "Type for Health");
            type.SelectedItem = "Number";
            var author = Assert.Single(Descendants<MachineDefinitionEditor>(editor));
            var edge = Assert.Single(Descendants<MachineTransitionEditor>(author));
            var conditions = Field<DataGridView>(edge, "_conditions");
            int row = conditions.Rows.Add("Health", "LessOrEqual", null);
            Assert.DoesNotContain("Health", inputs.Items.Cast<string>());
            var apply = Field<Button>(author, "_apply");
            apply.PerformClick();
            Assert.True(editor.HasPendingEdits);
            Assert.Same(original, session.Machine);
            Assert.DoesNotContain("Health", inputs.Items.Cast<string>());
            conditions.Rows[row].Cells[2].Value = "0";
            apply.PerformClick();
            Assert.False(editor.HasPendingEdits);
            Assert.Same(Assert.Single(document.StateMachines), session.Machine);
            Assert.Equal(new[] { "Health", "IsMoving" }, inputs.Items.Cast<string>());
            Assert.Equal("IsMoving", inputs.SelectedItem);
            Assert.True(moving.Checked);
            Application.DoEvents();
            Assert.Same(session, Field<MachinePreviewSession>(editor, "_previewSession"));
            Assert.Equal("hurt", session.CurrentState);

            inputs.SelectedItem = "Health";
            var numeric = Assert.Single(session.Toolbar.Items.OfType<ToolStripControlHost>().Select(host => host.Control).OfType<NumericUpDown>());
            numeric.Value = 1;
            evaluate.PerformClick();
            var canvas = Field<AnimationPreviewControl>(editor, "_preview");
            Assert.False(canvas.Advance());
            Application.DoEvents();
            Assert.Equal("hurt", session.CurrentState);
            numeric.Value = 0;
            evaluate.PerformClick();
            Assert.Equal("die", session.CurrentState);

            document.History.Undo();
            Application.DoEvents();
            Assert.Equal(new[] { "IsMoving" }, inputs.Items.Cast<string>());
            Assert.True(moving.Checked);
            document.History.Redo();
            Application.DoEvents();
            Assert.Contains("Health", inputs.Items.Cast<string>());
            Assert.Same(session, Field<MachinePreviewSession>(editor, "_previewSession"));
        });

    [Fact]
    public void AppliedParameterControlsFollowFirstAddTypeChangesAndLastRemoval() =>
        WithAnimationSources(false, (editor, document) =>
        {
            var machine = document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "idle",
                States = [new() { Name = "idle" }]
            });
            Application.DoEvents();
            editor.ShowPane("State machines");
            var tree = Field<MachineStateTree>(editor, "_machineTree");
            tree.SelectedNode = ((MachineRootNode)tree.Nodes[0]).Parameters;
            var session = Field<MachinePreviewSession>(editor, "_previewSession");
            Assert.Empty(VisibleParameters());
            Apply(new AnimationParameterDefinition { Name = "Health", Kind = AnimationParameterKind.Number });
            var picker = Assert.Single(VisibleParameters());
            var controls = session.Toolbar.Items.OfType<ToolStripControlHost>().Select(host => host.Control);
            var number = Assert.Single(controls.OfType<NumericUpDown>());
            number.Value = 32;
            var evaluate = Assert.Single(session.Toolbar.Items.OfType<ToolStripButton>(), button => button.Text == "Evaluate");
            evaluate.PerformClick();
            Apply(new AnimationParameterDefinition { Name = "Health", Kind = AnimationParameterKind.Trigger });
            Assert.Equal("Trigger and evaluate", evaluate.Text);
            Apply(new AnimationParameterDefinition { Name = "Health", Kind = AnimationParameterKind.Number });
            Assert.Equal(0m, number.Value);
            Apply();
            Assert.Empty(VisibleParameters());
            Assert.False(evaluate.Available);
            document.History.Undo();
            Application.DoEvents();
            Assert.Same(picker, Assert.Single(VisibleParameters()));
            Assert.Equal("Health", picker.SelectedItem);

            IEnumerable<ToolStripComboBox> VisibleParameters() => session.Toolbar.Items.OfType<ToolStripComboBox>()
                .Where(box => box.AccessibleName == "Preview parameter" && box.Available);

            void Apply(params AnimationParameterDefinition[] parameters)
            {
                machine = document.ApplyMachine(machine, new()
                {
                    Key = machine.Key,
                    DefaultState = machine.DefaultState,
                    States = machine.States,
                    Parameters = [.. parameters]
                });
                Application.DoEvents();
                Assert.Same(session, Field<MachinePreviewSession>(editor, "_previewSession"));
            }
        });

    [Fact]
    public void ContextCommandsEditTypedParameterRowsAndProtectConditions() =>
        WithAnimationSources(false, (editor, document) =>
        {
            var original = document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "idle",
                States = [new() { Name = "idle" }, new() { Name = "walk" }],
                Parameters = [new() { Name = "moving", Kind = AnimationParameterKind.Boolean }],
                Transitions = [new() { From = "idle", To = "walk", Conditions = [new() { Parameter = "moving", Comparison = AnimationComparison.IsTrue }] }]
            });
            document.History.ResetSaved();
            Application.DoEvents();
            editor.ShowPane("State machines");
            var tree = Field<MachineStateTree>(editor, "_machineTree");
            var root = Assert.IsType<MachineRootNode>(tree.Nodes["movement"]);
            var machine = Assert.Single(Descendants<MachineDefinitionEditor>(editor));
            var bar = Assert.Single(Descendants<ToolStrip>(editor), item => item.Name == "GaniStateMachinesToolbar");
            var add = (ToolStripButton)bar.Items[0];
            var remove = (ToolStripButton)bar.Items[1];
            Assert.Equal(2, bar.Items.Count);
            Assert.DoesNotContain(Descendants<TabPage>(machine), tab => tab.Text == "Parameters");

            void CheckCommands(TreeNode selection, string noun, bool removable)
            {
                tree.SelectedNode = selection;
                Assert.Equal(noun, add.Text);
                Assert.Equal(noun, remove.Text);
                Assert.Equal($"Add {noun.ToLowerInvariant()}", add.ToolTipText);
                Assert.Equal($"Remove {noun.ToLowerInvariant()}", remove.AccessibleName);
                Assert.True(add.Enabled);
                Assert.Equal(removable, remove.Enabled);
            }

            CheckCommands(root, "Machine", true);
            CheckCommands(root.States, "State", false);
            CheckCommands(root.States.Nodes["idle"]!, "State", true);
            CheckCommands(root.Parameters, "Parameter", false);
            CheckCommands(root.Parameters.Nodes["moving"]!, "Parameter", true);
            Assert.Equal("parameter", tree.SelectedNode!.ImageKey);
            remove.PerformClick();
            Assert.Contains("idle → walk", Field<TextBox>(machine, "_error").Text);
            Assert.False(editor.HasPendingEdits);

            add.PerformClick();
            var added = Assert.IsType<MachineParameterNode>(tree.SelectedNode);
            SetEditedLabel(tree, added, "aiming");
            Application.DoEvents();
            tree.Refresh();
            Assert.Equal(new[] { "aiming", "moving" }, root.Parameters.Nodes.Cast<TreeNode>().Select(n => n.Text));
            var picker = Assert.Single(tree.Controls.OfType<ComboBox>(), box => box.AccessibleName == "Type for aiming");
            Assert.Equal(new[] { "Boolean", "Number", "Trigger" }, picker.Items.Cast<string>());
            Assert.Equal("Boolean", picker.SelectedItem);
            picker.SelectedIndex = -1;
            Assert.Equal("Boolean", picker.SelectedItem);

            foreach (string type in new[] { "Boolean", "Number", "Trigger" })
            {
                picker.SelectedItem = type;
                AssertPickerArtwork(picker, tree.ImageList!, type);
            }

            Assert.True(editor.CommitEdits());
            Application.DoEvents();
            machine = Assert.Single(Descendants<MachineDefinitionEditor>(editor));
            root = Assert.IsType<MachineRootNode>(tree.Nodes["movement"]);
            Assert.Equal("aiming", tree.SelectedNode!.Name);
            Assert.Equal(AnimationParameterKind.Trigger, document.StateMachines.Single().Parameters[0].Kind);
            tree.SelectedNode = root.Parameters.Nodes["moving"];
            var transition = Assert.Single(Descendants<MachineTransitionEditor>(machine));
            var conditions = Field<DataGridView>(transition, "_conditions");
            ((TabControl)conditions.Parent!.Parent!).SelectedTab = (TabPage)conditions.Parent;
            conditions.CurrentCell = conditions.Rows[0].Cells[0];
            Assert.True(conditions.BeginEdit(true));
            AssertPickerArtwork(Assert.IsAssignableFrom<ComboBox>(conditions.EditingControl), tree.ImageList!, "parameter");
            conditions.EndEdit();
            conditions.Rows.RemoveAt(0);
            remove.PerformClick();
            Assert.True(editor.CommitEdits());
            Application.DoEvents();
            Assert.Equal("aiming", Assert.Single(document.StateMachines[0].Parameters).Name);
            Assert.Empty(document.StateMachines[0].Transitions[0].Conditions);
            document.History.Undo();
            document.History.Undo();
            Application.DoEvents();
            Assert.Same(original, Assert.Single(document.StateMachines));
            Assert.False(document.IsDirty);
        });

    [Fact]
    public void MachineNodeMenusUseTheClickedGroupOrMemberAndRespectRemovalRules() =>
        WithAnimationSources(false, (editor, document) =>
        {
            var original = document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "idle",
                States = [new() { Name = "idle" }, new() { Name = "run" }],
                Parameters = [new() { Name = "moving" }],
                Transitions = [new() { From = "idle", To = "run", Conditions = [new() { Parameter = "moving" }] }]
            });
            document.History.ResetSaved();
            Application.DoEvents();
            editor.ShowPane("State machines");
            var tree = Field<MachineStateTree>(editor, "_machineTree");
            var root = (MachineRootNode)tree.Nodes[0];
            OpenNodeMenu(tree, root.Parameters, "Add parameter").PerformClick();
            var parameter = Assert.IsType<MachineParameterNode>(tree.SelectedNode);
            parameter.EndEdit(cancel: true);
            tree.SelectedNode = root.States;
            OpenNodeMenu(tree, parameter, "Remove Parameter").PerformClick();
            Assert.DoesNotContain(parameter, root.Parameters.Nodes.Cast<TreeNode>());
            OpenNodeMenu(tree, root.Parameters.Nodes["moving"]!, "Remove moving").PerformClick();
            var error = Assert.Single(Descendants<TextBox>(editor), box => box.AccessibleName == "State machine validation");
            Assert.Contains("idle → run", error.Text);
            Assert.NotNull(root.Parameters.Nodes["moving"]);
            OpenNodeMenu(tree, root.States, "Add state").PerformClick();
            var state = Assert.IsType<MachineStateNode>(tree.SelectedNode);
            state.EndEdit(cancel: true);
            OpenNodeMenu(tree, root.States.Nodes["run"]!, "Remove run").PerformClick();
            Application.DoEvents();
            var edited = Assert.Single(document.StateMachines);
            Assert.DoesNotContain(edited.States, row => row.Name == "run");
            Assert.Contains(edited.States, row => row.Name == state.Text);
            Assert.Empty(edited.Transitions);
            document.History.Undo();
            document.History.Undo();
            Application.DoEvents();
            Assert.Same(original, Assert.Single(document.StateMachines));
            root = (MachineRootNode)tree.Nodes[0];
            OpenNodeMenu(tree, root.States.Nodes["run"]!, "Remove run").PerformClick();
            Application.DoEvents();
            root = (MachineRootNode)tree.Nodes[0];
            Assert.False(OpenNodeMenu(tree, root.States.Nodes["idle"]!, "Remove idle").Enabled);
            tree.ContextMenuStrip!.Close();
        });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void RemovingThePlayingStateUpdatesTheTreePreviewAndFramesInOneUndoStep(bool sharedState, bool sharedClip) =>
        WithAnimationSources(false, (editor, document) =>
        {
            var run = document.Definitions.Single(cycle => cycle.Key == "actor.walk");
            var idle = document.Definitions.Single(cycle => cycle.Key == "actor.idle");
            run.CycleType = CycleType.Simple;
            idle.CycleType = CycleType.Repeating;
            run.ThrottleTime = idle.ThrottleTime = 10;
            run.Frames.Add(new() { Tilesheet = "test-sheet", RegionName = "walk", XTile = 1 });
            var machine = document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "idle",
                States = [new() { Name = "idle", AnimationKey = idle.Key }, new() { Name = "run", AnimationKey = run.Key },
                    new() { Name = "sleep", AnimationKey = sharedState ? run.Key : null }],
                Transitions = [new() { From = "idle", To = "RUN", AnimationKeys = ["actor.jump"] },
                    new() { From = "Run", To = "sleep" },
                    new() { From = "sleep", To = "idle", AnimationKeys = sharedClip ? [run.Key] : [] }]
            });
            document.History.ResetSaved();
            Application.DoEvents();
            editor.ShowPane("State machines");
            var tree = Field<TreeView>(editor, "_machineTree");
            tree.SelectedNode = tree.Nodes[machine.Key]!.Nodes["States"]!.Nodes["run"];
            Application.DoEvents();
            var preview = Field<AnimationPreviewControl>(editor, "_preview");
            var frames = Field<ListView>(editor, "_frames");
            Assert.True(preview.IsPlaying);
            Assert.Same(run, preview.DisplayedAnimation);
            Assert.Equal(2, frames.Items.Count);
            if (sharedClip)
                typeof(TreeView).GetMethod("OnKeyDown", PrivateInstance)!.Invoke(tree, [new KeyEventArgs(Keys.Delete)]);
            else
                Field<ToolStripButton>(editor, "_removeMachineItem").PerformClick();

            Application.DoEvents();
            var updated = Assert.Single(document.StateMachines);
            Assert.Equal(new[] { "idle", "sleep" }, updated.States.Select(state => state.Name));
            var edge = Assert.Single(updated.Transitions);
            Assert.Equal(("sleep", "idle"), (edge.From, edge.To));
            Assert.False(tree.Nodes[0].Nodes["States"]!.Nodes.ContainsKey("run"));
            Assert.Equal(sharedState ? run.Key : null, MachineStateNode.Find((MachineRootNode)tree.Nodes[0], "sleep")!.CycleKey);
            Assert.Equal(sharedClip && !sharedState, tree.Nodes[0].Nodes.Cast<TreeNode>().Any(node => Equals(node.Tag, run.Key)));
            Assert.DoesNotContain(tree.Nodes[0].Nodes.Cast<TreeNode>(), node => Equals(node.Tag, "actor.jump"));
            Assert.Equal("idle", tree.SelectedNode!.Name);
            var session = Field<MachinePreviewSession>(editor, "_previewSession");
            var chooser = Assert.Single(session.Toolbar.Items.OfType<ToolStripComboBox>());
            Assert.Equal(new[] { "idle", "sleep" }, chooser.Items.Cast<string>());
            Assert.Equal("idle", chooser.SelectedItem);
            Assert.Same(idle, preview.DisplayedAnimation);
            Assert.Same(idle.Frames[0], Assert.Single(frames.Items.Cast<ListViewItem>()).Tag);
            Assert.True(Field<TreeView>(editor, "_animationSourceTree").Nodes["self"]!.Nodes.ContainsKey(run.Key));
            Assert.Equal(2, run.Frames.Count);
            Assert.False(editor.HasPendingEdits);
            Assert.Equal("Remove state", document.History.UndoDescription);

            document.History.Undo();
            Application.DoEvents();
            Assert.Same(machine, Assert.Single(document.StateMachines));
            Assert.Equal(3, machine.Transitions.Count);
            Assert.True(tree.Nodes[0].Nodes["States"]!.Nodes.ContainsKey("run"));
            Assert.Contains(tree.Nodes[0].Nodes.Cast<TreeNode>(), node => Equals(node.Tag, "actor.jump"));
            Assert.False(document.History.CanUndo);
            document.History.Redo();
            Application.DoEvents();
            string path = Path.Combine(document.BaseDirectory, "removed-state.gani");
            document.Save(path);
            using var reopened = AnimationDocument.Open(path);
            var saved = Assert.Single(reopened.StateMachines);
            Assert.Equal(new[] { "idle", "sleep" }, saved.States.Select(state => state.Name));
            Assert.Single(saved.Transitions);
            Assert.Equal(sharedState || sharedClip, saved.ReferencedCycleKeys().Contains(run.Key));
            Assert.Equal(2, reopened.Definitions.Single(definition => definition.Key == run.Key).Frames.Count);
        });

    [Fact]
    public void RemovingTheDefaultChoosesTheFirstRemainingStateAndProtectsTheLastState() =>
        WithAnimationSources(false, (editor, document) =>
        {
            document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "Old",
                States = [new() { Name = "Zulu" }, new() { Name = "Old" }, new() { Name = "alpha" }]
            });
            document.History.ResetSaved();
            Application.DoEvents();
            editor.ShowPane("State machines");
            Field<TextBox>(Assert.Single(Descendants<MachineDefinitionEditor>(editor)), "_key").Text = "travel";
            Remove("Old");
            Assert.Equal("alpha", document.StateMachines[0].DefaultState);
            document.History.Undo();
            Application.DoEvents();
            Assert.Equal("travel", document.StateMachines[0].Key);
            Assert.Equal("Old", document.StateMachines[0].DefaultState);
            document.History.Redo();
            Application.DoEvents();
            Remove("Zulu");
            document.History.ResetSaved();
            Application.DoEvents();
            Remove("alpha");
            Assert.Equal("alpha", Assert.Single(document.StateMachines[0].States).Name);
            Assert.False(document.History.CanUndo);
            Assert.False(Field<ToolStripButton>(editor, "_removeMachineItem").Enabled);

            void Remove(string name)
            {
                var tree = Field<MachineStateTree>(editor, "_machineTree");
                tree.SelectedNode = tree.Nodes[0].Nodes["States"]!.Nodes[name];
                Field<ToolStripButton>(editor, "_removeMachineItem").PerformClick();
                Application.DoEvents();
            }
        });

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
            Field<TextBox>(machine, "_key").Text = "actor.movement";
            var idle = tree.Nodes[0].Nodes["States"]!.Nodes["idle"]!;
            RenameNode(tree, idle, "walk");
            Assert.False(machine.TryApply());
            Assert.Contains("duplicate", machine.ValidationMessage);
            Assert.Same(original, Assert.Single(document.StateMachines));
            Assert.False(document.IsDirty);
            Assert.Equal("idle", Field<ComboBox>(machine, "_default").SelectedItem);
            RenameNode(tree, idle, "stand");
            RenameNode(tree, tree.Nodes[0].Nodes["Parameters"]!.Nodes["speed"]!, "velocity");

            var commands = Assert.Single(Descendants<ToolStrip>(machine), bar => bar.Name == "GaniTransitionsToolbar");
            var buttons = commands.Items.OfType<ToolStripButton>().ToDictionary(b => b.Text!);
            var transition = Assert.Single(Descendants<MachineTransitionEditor>(machine));
            Assert.Equal("stand", Field<ComboBox>(transition, "_from").SelectedItem);
            var conditions = Field<DataGridView>(transition, "_conditions");
            Assert.Equal("velocity", conditions.Rows[0].Cells[0].Value);
            conditions.Rows[0].Cells[2].Value = "2";
            var clips = Field<DataGridView>(transition, "_clips");
            clips.Rows.Add("actor.walk");
            var clipBar = Assert.Single(Descendants<ToolStrip>(transition), bar => bar.Name == "GaniTransitionClipsToolbar");
            var clipButtons = clipBar.Items.OfType<ToolStripButton>().ToDictionary(b => b.Text!);

            foreach (var arrows in new[] { buttons, clipButtons })
            {
                foreach (var name in new[] { "Move up", "Move down" })
                {
                    Assert.Equal(ToolStripItemDisplayStyle.Image, arrows[name].DisplayStyle);
                    Assert.NotNull(arrows[name].Image);
                    Assert.Equal(name, arrows[name].AccessibleName);
                    Assert.Equal(name, arrows[name].ToolTipText);
                }
            }

            clips.CurrentCell = clips.Rows[1].Cells[0];
            clipButtons["Move up"].PerformClick();
            Assert.Equal("actor.walk", clips.Rows[0].Cells[0].Value);
            clipButtons["Move down"].PerformClick();
            Assert.Equal("actor.walk", clips.Rows[1].Cells[0].Value);

            buttons["Add transition"].PerformClick();
            transition = Assert.Single(Descendants<MachineTransitionEditor>(machine));
            Assert.Equal("walk", Field<ComboBox>(transition, "_from").SelectedItem);
            Assert.Equal("stand", Field<ComboBox>(transition, "_to").SelectedItem);
            Field<ComboBox>(transition, "_timing").SelectedItem = nameof(AnimationTransitionTiming.OnCycleEnd);
            Field<NumericUpDown>(transition, "_priority").Value = 7;
            buttons["Move up"].PerformClick();
            Assert.False(buttons["Add transition"].Enabled);
            Assert.True(editor.HasPendingEdits);
            Assert.Same(original, Assert.Single(document.StateMachines));
            Assert.Equal(0.5, original.Transitions[0].Conditions[0].Value);

            Assert.True(editor.CommitEdits());
            Application.DoEvents();
            Assert.False(editor.HasPendingEdits);
            var edited = Assert.Single(document.StateMachines);
            Assert.Equal(edited.Key, MachineRootNode.Of(tree.SelectedNode)!.Name);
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
    public void AddTransitionUsesUnusedDirectedPairsIncludingPendingEdits() =>
        WithAnimationSources(false, (editor, document) =>
        {
            document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "idle",
                States = [new() { Name = "attack1" }, new() { Name = "die" }, new() { Name = "idle" }],
                Transitions = [new() { From = "attack1", To = "idle" }, new() { From = "IDLE", To = "ATTACK1" }]
            });
            Application.DoEvents();
            editor.ShowPane("State machines");
            var machine = Assert.Single(Descendants<MachineDefinitionEditor>(editor));
            var commands = Assert.Single(Descendants<ToolStrip>(machine), bar => bar.Name == "GaniTransitionsToolbar");
            var add = Assert.Single(commands.Items.OfType<ToolStripButton>(), button => button.Text == "Add transition");
            var remove = Assert.Single(commands.Items.OfType<ToolStripButton>(), button => button.Text == "Remove transition");

            var edge = AddPair("idle", "die");
            Field<ComboBox>(edge, "_from").SelectedItem = "die";
            Field<ComboBox>(edge, "_to").SelectedItem = "idle";
            AddPair("idle", "die");
            AddPair("attack1", "die");
            var last = AddPair("die", "attack1");
            var toState = Field<ComboBox>(last, "_to");
            Assert.False(add.Enabled);
            toState.SelectedItem = "idle";
            Assert.True(add.Enabled);
            toState.SelectedItem = "attack1";
            Assert.False(add.Enabled);
            add.PerformClick();
            Assert.Equal(6, Field<ComboBox>(machine, "_edges").Items.Count);
            remove.PerformClick();
            AddPair("die", "attack1");
            Assert.True(editor.CommitEdits());
            string path = Path.Combine(document.BaseDirectory, "transitions.gani");
            document.Save(path);
            using var reopened = AnimationDocument.Open(path);
            var transitions = Assert.Single(reopened.StateMachines).Transitions;
            Assert.Equal(6, transitions.Count);
            Assert.Equal(6, transitions.Select(t => (t.From.ToUpperInvariant(), t.To.ToUpperInvariant())).Distinct().Count());

            MachineTransitionEditor AddPair(string from, string to)
            {
                Assert.True(add.Enabled);
                add.PerformClick();
                var added = Assert.Single(Descendants<MachineTransitionEditor>(machine));
                Assert.Equal(from, Field<ComboBox>(added, "_from").SelectedItem);
                Assert.Equal(to, Field<ComboBox>(added, "_to").SelectedItem);
                return added;
            }
        });

    [Fact]
    public void NamedRowsStayAlphabeticalWhenOpenedAddedAndRenamed() =>
        WithAnimationSources(false, (editor, document) =>
        {
            document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "Zulu",
                States = [new() { Name = "Zulu" }, new() { Name = "alpha" }, new() { Name = "Bravo" }],
                Parameters = [new() { Name = "speed" }, new() { Name = "Alpha" }, new() { Name = "Beta" }],
                Transitions = [new()
                {
                    From = "Zulu", To = "alpha",
                    Conditions = [new() { Parameter = "speed", Comparison = AnimationComparison.IsTrue },
                        new() { Parameter = "Alpha", Comparison = AnimationComparison.IsFalse }]
                }]
            });
            document.History.ResetSaved();
            Application.DoEvents();
            editor.ShowPane("State machines");
            var machine = Assert.Single(Descendants<MachineDefinitionEditor>(editor));
            var tree = Field<MachineStateTree>(editor, "_machineTree");
            AssertStateNames("alpha", "Bravo", "Zulu");
            Assert.False(editor.HasPendingEdits);

            var editedRow = tree.Nodes[0].Nodes["States"]!.Nodes["Zulu"]!;
            RenameNode(tree, editedRow, "Amber");
            Application.DoEvents();
            AssertStateNames("alpha", "Amber", "Bravo");
            Assert.Same(editedRow, tree.SelectedNode);
            Field<ToolStripButton>(editor, "_addMachineItem").PerformClick();
            var added = Assert.IsType<MachineStateNode>(tree.SelectedNode);
            added.EndEdit(cancel: true);
            RenameNode(tree, added, "aardvark");
            Application.DoEvents();
            AssertStateNames("aardvark", "alpha", "Amber", "Bravo");

            void AssertStateNames(params string[] names) =>
                Assert.Equal(names, tree.Nodes[0].Nodes["States"]!.Nodes.OfType<MachineStateNode>().Select(row => row.Text));

            var parameters = tree.Nodes[0].Nodes["Parameters"]!.Nodes;
            Assert.Equal(new[] { "Alpha", "Beta", "speed" }, parameters.Cast<TreeNode>().Select(node => node.Text));
            RenameNode(tree, parameters["speed"]!, "Agility");
            Application.DoEvents();
            Assert.Equal(new[] { "Agility", "Alpha", "Beta" }, parameters.Cast<TreeNode>().Select(node => node.Text));
            var transition = Assert.Single(Descendants<MachineTransitionEditor>(machine));
            var conditions = Field<DataGridView>(transition, "_conditions");
            ((TabControl)conditions.Parent!.Parent!).SelectedTab = (TabPage)conditions.Parent;
            AssertNames(conditions, "Agility", "Alpha");
            conditions.Rows[0].Cells[0].Value = "Beta";
            Application.DoEvents();
            AssertNames(conditions, "Alpha", "Beta");
            Assert.True(editor.CommitEdits());
            string path = Path.Combine(document.BaseDirectory, "ordered.gani");
            document.Save(path);
            using var reopened = AnimationDocument.Open(path);
            var saved = Assert.Single(reopened.StateMachines);
            Assert.Equal("Amber", saved.DefaultState);
            Assert.Equal(new[] { "aardvark", "alpha", "Amber", "Bravo" }, saved.States.Select(state => state.Name));
            Assert.Equal(new[] { "Agility", "Alpha", "Beta" }, saved.Parameters.Select(parameter => parameter.Name));
            var edge = Assert.Single(saved.Transitions);
            Assert.Equal("Amber", edge.From);
            Assert.Equal(new[] { "Alpha", "Beta" }, edge.Conditions.Select(condition => condition.Parameter));

            static void AssertNames(DataGridView grid, params string[] names)
            {
                var bar = Assert.Single(grid.Parent!.Controls.OfType<ToolStrip>());
                Assert.Equal("Remove", Assert.Single(bar.Items.OfType<ToolStripButton>()).Text);
                Assert.Equal(names, grid.Rows.Cast<DataGridViewRow>().Where(row => !row.IsNewRow).Select(row => row.Cells[0].Value as string));
                Assert.True(grid.Rows[grid.Rows.Count - 1].IsNewRow);
            }
        });

    [Fact]
    public void StateRowsHaveAlignedIndependentCyclePickersAndClearInOneUndo() =>
        WithAnimationSources(false, (editor, document) =>
        {
            var original = document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "idle",
                States = [new() { Name = "idle", AnimationKey = "actor.idle" },
                    new() { Name = "rest", AnimationKey = "actor.idle" }, new() { Name = "wait" }],
                Transitions = [new() { From = "idle", To = "rest", AnimationKeys = ["actor.jump"] }]
            });
            document.History.ResetSaved();
            Application.DoEvents();
            editor.ShowPane("State machines");
            var tree = Field<MachineStateTree>(editor, "_machineTree");
            var root = tree.Nodes["movement"]!;
            root.Expand();
            tree.Refresh();
            Application.DoEvents();
            Assert.DoesNotContain(Descendants<TabPage>(editor), tab => tab.Text == "States");
            Assert.Equal(3, tree.Controls.OfType<ComboBox>().Count());
            var idle = Picker("idle");
            var rest = Picker("rest");
            Assert.DoesNotContain(Descendants<Label>(editor), label => label.Text is "State" or "Cycle (optional)");
            var divider = Assert.Single(tree.Controls.OfType<Panel>(), panel => panel.AccessibleName == "Name column width");
            var fields = Assert.Single(Descendants<MachineDefinitionEditor>(editor)).MachineFields;
            Assert.True(fields.RectangleToScreen(fields.ClientRectangle).Bottom <= tree.PointToScreen(Point.Empty).Y);
            Assert.Contains(fields.Controls.OfType<TextBox>(), box => box.AccessibleName == "Machine key");
            var defaultState = Assert.Single(fields.Controls.OfType<ComboBox>(), box => box.AccessibleName == "Default state");
            AssertPickerArtwork(defaultState, tree.ImageList!, "state");
            int before = rest.Left;
            int distance = divider.Left;
            typeof(TreeView).GetMethod("OnKeyDown", PrivateInstance)!.Invoke(tree, [new KeyEventArgs(Keys.Control | Keys.Left)]);
            tree.Refresh();
            Assert.True(rest.Left < before);
            Assert.Equal(divider.Left - distance, rest.Left - before);
            Assert.False(editor.HasPendingEdits);
            Assert.Equal(idle.Left, rest.Left);
            Assert.Equal("actor.idle", rest.SelectedItem);
            AssertPickerArtwork(rest, tree.ImageList!);
            Assert.Equal("", Picker("wait").SelectedItem);
            var row = root.Nodes["States"]!.Nodes["rest"]!;
            Assert.InRange(rest.Top + rest.Height / 2, row.Bounds.Top, row.Bounds.Bottom);
            tree.SelectedNode = row;
            Assert.Equal("rest", Field<MachinePreviewSession>(editor, "_previewSession").CurrentState);
            rest.SelectedItem = "";
            Assert.True(editor.HasPendingEdits);
            Assert.Equal("actor.idle", original.States[1].AnimationKey);
            Assert.True(editor.CommitEdits());
            Application.DoEvents();
            var updated = Assert.Single(document.StateMachines);
            Assert.Null(updated.States.Single(state => state.Name == "rest").AnimationKey);
            Assert.Equal("actor.idle", updated.States.Single(state => state.Name == "idle").AnimationKey);
            Assert.Null(Field<AnimationPreviewControl>(editor, "_preview").DisplayedAnimation);
            document.History.Undo();
            Application.DoEvents();
            Assert.Same(original, Assert.Single(document.StateMachines));
            Assert.Equal("actor.idle", Picker("rest").SelectedItem);
            Assert.False(document.History.CanUndo);
            tree.Nodes[0].Collapse();
            tree.Refresh();
            Assert.Empty(tree.Controls.OfType<ComboBox>());

            ComboBox Picker(string state) => Assert.Single(tree.Controls.OfType<ComboBox>(),
                picker => picker.AccessibleName == $"Cycle (optional) for {state}");
        });

    [Fact]
    public void ScrollingTheStateTreeEditsTheVisibleRowAndRetiresOffscreenPickers() =>
        WithAnimationSources(false, (editor, document) =>
        {
            document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "state00",
                States = Enumerable.Range(0, 40).Select(i => new AnimationStateDefinition { Name = $"state{i:00}" }).ToList()
            });
            Application.DoEvents();
            editor.ShowPane("State machines");
            var tree = Field<MachineStateTree>(editor, "_machineTree");
            var root = tree.Nodes[0];
            root.Expand();
            tree.TopNode = root;
            tree.Refresh();
            var first = Assert.Single(tree.Controls.OfType<ComboBox>(), box => box.AccessibleName == "Cycle (optional) for state00");
            var last = root.Nodes["States"]!.Nodes["state39"]!;
            last.EnsureVisible();
            tree.Refresh();
            Assert.True(first.IsDisposed);
            var picker = Assert.Single(tree.Controls.OfType<ComboBox>(), box => box.AccessibleName == "Cycle (optional) for state39");
            Assert.InRange(picker.Top + picker.Height / 2, last.Bounds.Top, last.Bounds.Bottom);
            picker.SelectedItem = "actor.walk";
            Assert.True(editor.CommitEdits());
            var assigned = Assert.Single(document.StateMachines[0].States, state => state.AnimationKey is not null);
            Assert.Equal(("state39", "actor.walk"), (assigned.Name, assigned.AnimationKey));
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
            var tree = Field<MachineStateTree>(editor, "_machineTree");
            var picker = Assert.Single(tree.Controls.OfType<ComboBox>());
            Assert.Contains("other.jump", picker.Items.Cast<string>());
            picker.SelectedItem = "other.jump";
            Assert.True(editor.CommitEdits());
            var saved = Assert.Single(document.StateMachines);
            Assert.Equal("edited.movement", saved.Key);
            Assert.Equal("other.jump", saved.States[0].AnimationKey);
        });

    [Fact]
    public void DefinitionRenamePreservesMachineDraftsAndTreeLabelUndoStaysLocal() =>
        WithAnimationSources(false, (editor, document) =>
        {
            var cycle = document.Definition;
            document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "idle",
                States = [new() { Name = "idle", AnimationKey = cycle.Key }]
            });
            Application.DoEvents();
            editor.ShowPane("State machines");
            var tree = Field<MachineStateTree>(editor, "_machineTree");
            var state = ((MachineRootNode)tree.Nodes["movement"]!).States.Nodes["idle"]!;
            tree.SelectedNode = state;
            tree.Focus();
            state.BeginEdit();
            Assert.True(state.IsEditing);
            Assert.False(UndoRedoMenu.TryShortcut(editor, Keys.Control | Keys.Z, document.History, editor.CommitEdits));
            Assert.False(UndoRedoMenu.TryShortcut(editor, Keys.Control | Keys.Y, document.History, editor.CommitEdits));
            Assert.True(state.IsEditing);
            state.EndEdit(cancel: true);

            var key = Assert.Single(Descendants<TextBox>(editor), box => box.AccessibleName == "Machine key");
            key.Text = "";
            var originalName = cycle.Key;
            var error = Assert.Throws<InvalidDataException>(() => editor.RenameSelectedCycle("new-cycle"));
            Assert.Contains("State machines", error.Message);
            Assert.True(editor.HasPendingEdits);
            Assert.Equal(originalName, cycle.Key);
            key.Text = "travel";
            editor.RenameSelectedCycle("new-cycle");
            Application.DoEvents();
            var machine = Assert.Single(document.StateMachines);
            Assert.Equal("travel", machine.Key);
            Assert.Equal("new-cycle", Assert.Single(machine.States).AnimationKey);
            Assert.Equal("new-cycle", cycle.Key);
            Assert.False(editor.HasPendingEdits);
        });

    [Fact]
    public void UndoHandlesTheFirstPendingMachineEditAndTheFooterStaysInView() =>
        WithAnimationSources(false, (editor, document) =>
        {
            var original = document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "idle",
                States = [new() { Name = "idle" }]
            });
            document.History.ResetSaved();
            Application.DoEvents();
            editor.ShowPane("State machines");
            var split = Field<SplitContainer>(editor, "_machineSplit");
            split.SplitterDistance = split.ClientSize.Height - split.SplitterWidth - split.Panel2MinSize;
            Application.DoEvents();
            var machine = Assert.Single(Descendants<MachineDefinitionEditor>(editor));
            var revert = Field<Button>(machine, "_revert");
            Assert.True(split.Panel2.RectangleToScreen(split.Panel2.ClientRectangle).Contains(revert.RectangleToScreen(revert.ClientRectangle)));
            using var menu = new UndoRedoMenu(() => document.History, editor.CommitEdits, () => editor);
            var undo = (ToolStripMenuItem)menu.Menu.DropDownItems[0];
            var redo = (ToolStripMenuItem)menu.Menu.DropDownItems[1];
            Assert.False(undo.Enabled);
            Field<TextBox>(machine, "_key").Text = "travel";
            Assert.False(document.History.CanUndo);
            Assert.True(undo.Enabled);
            Field<TreeView>(editor, "_machineTree").Focus();
            Assert.True(UndoRedoMenu.TryShortcut(editor, Keys.Control | Keys.Z, document.History, editor.CommitEdits));
            Application.DoEvents();
            Assert.Same(original, Assert.Single(document.StateMachines));
            Assert.False(document.IsDirty);
            Assert.False(editor.HasPendingEdits);
            Assert.True(redo.Enabled);
            machine = Assert.Single(Descendants<MachineDefinitionEditor>(editor));
            Field<TextBox>(machine, "_key").Text = "another draft";
            Assert.False(redo.Enabled);
            Field<TreeView>(editor, "_machineTree").Focus();
            Assert.True(UndoRedoMenu.TryShortcut(editor, Keys.Control | Keys.Y, document.History, editor.CommitEdits));
            Assert.True(document.History.CanRedo);
            Assert.True(editor.HasPendingEdits);
            Assert.Same(original, Assert.Single(document.StateMachines));
            Field<Button>(machine, "_revert").PerformClick();
            Application.DoEvents();
            Assert.True(redo.Enabled);
            redo.PerformClick();
            Application.DoEvents();
            var travel = Assert.Single(document.StateMachines);
            Assert.Equal("travel", travel.Key);

            machine = Assert.Single(Descendants<MachineDefinitionEditor>(editor));
            Field<TextBox>(machine, "_key").Text = "";
            menu.Refresh();
            undo.PerformClick();
            Application.DoEvents();
            Assert.False(editor.HasPendingEdits);
            Assert.Same(travel, Assert.Single(document.StateMachines));
            Assert.Equal("travel", Assert.Single(Descendants<TextBox>(editor), box => box.AccessibleName == "Machine key").Text);
            Assert.True(document.History.CanUndo);
        });

    private static void AssertPickerArtwork(ComboBox picker, ImageList images, string icon = "animation")
    {
        int height = picker.ItemHeight;
        var bounds = new Rectangle(0, 0, 160, height);

        Bitmap DrawChoice(int index, DrawItemState state)
        {
            var image = new Bitmap(bounds.Width, height);
            using var graphics = Graphics.FromImage(image);
            typeof(ComboBox).GetMethod("OnDrawItem", PrivateInstance)!.Invoke(picker,
                [new DrawItemEventArgs(graphics, picker.Font, bounds, index, state)]);
            return image;
        }

        using var blank = picker.Items.Contains("") ? DrawChoice(picker.Items.IndexOf(""), DrawItemState.None) : null;
        using var listItem = DrawChoice(picker.SelectedIndex, DrawItemState.None);
        using var closed = DrawChoice(-1, DrawItemState.ComboBoxEdit);
        int gap = Math.Max(1, height / 10);
        int size = Math.Min(images.ImageSize.Height, Math.Max(1, height - 2 * gap));
        using var expected = new Bitmap(size, size);
        var background = listItem.GetPixel(0, 0);

        using (var graphics = Graphics.FromImage(expected))
        {
            graphics.Clear(background);
            images.Draw(graphics, 0, 0, size, size, images.Images.IndexOfKey(icon));
        }

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int row = (height - size) / 2 + y;
                if (blank is not null)
                    Assert.Equal(background, blank.GetPixel(gap + x, row));

                Assert.Equal(expected.GetPixel(x, y), listItem.GetPixel(gap + x, row));
                Assert.Equal(expected.GetPixel(x, y), closed.GetPixel(gap + x, row));
            }
        }
    }

    private static void RenameNode(TreeView tree, TreeNode node, string name)
    {
        tree.SelectedNode = node;
        node.EnsureVisible();
        tree.Focus();
        var bounds = node.Bounds;
        typeof(TreeView).GetMethod("OnNodeMouseDoubleClick", PrivateInstance)!.Invoke(tree,
            [new TreeNodeMouseClickEventArgs(node, MouseButtons.Left, 2, bounds.Left + 1, bounds.Top + bounds.Height / 2)]);
        SetEditedLabel(tree, node, name);
        Assert.Equal(name, node.Text);
    }

    private static void SetEditedLabel(TreeView tree, TreeNode node, string name)
    {
        Assert.True(node.IsEditing);
        const int TVM_GETEDITCONTROL = 0x110F;
        nint edit = SendTreeMessage(tree.Handle, TVM_GETEDITCONTROL, 0, 0);
        Assert.NotEqual(IntPtr.Zero, edit);
        Assert.True(SetLabelText(edit, name));
        node.EndEdit(cancel: false);
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendTreeMessage(nint window, int message, nint wParam, nint lParam);

    [DllImport("user32.dll", EntryPoint = "SetWindowTextW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLabelText(nint window, string text);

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
            tree.SelectedNode = tree.Nodes[first.Key]!.Nodes["States"]!.Nodes["idle"];
            Assert.Same(machine, Assert.Single(Descendants<MachineDefinitionEditor>(editor)));
            tree.SelectedNode = tree.Nodes[second.Key]!;
            Assert.Equal(first.Key, MachineRootNode.Of(tree.SelectedNode)!.Name);
            Assert.True(editor.HasPendingEdits);
            Assert.False(editor.CommitEdits());
            Assert.Contains("already exists", Field<TextBox>(machine, "_error").Text);
            Assert.False(document.IsDirty);
            var revisions = (IDefinitionEditor<AnimationDefinition>)editor;
            long rejected = revisions.DraftRevision;
            Field<Button>(machine, "_revert").PerformClick();
            Assert.False(editor.HasPendingEdits);
            machine = Assert.Single(Descendants<MachineDefinitionEditor>(editor));
            Assert.Equal(first.Key, Field<TextBox>(machine, "_key").Text);
            Field<TextBox>(machine, "_key").Text = "renamed";
            Assert.True(revisions.DraftRevision > rejected);
            tree.SelectedNode = tree.Nodes[second.Key]!;
            Application.DoEvents();
            Assert.Same(second, tree.SelectedNode!.Tag);
            Assert.Equal("renamed", document.StateMachines[0].Key);
            Assert.False(editor.HasPendingEdits);
        });
}
