using System.ComponentModel;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Physics.Collisions;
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
            Assert.True(doc.AddMachineCycle(replacement, "walk"));
            Assert.False(doc.AddMachineCycle(replacement, "WALK"));
            Assert.Equal("walk", Assert.Single(replacement.States).AnimationKey);
            var destination = Path.Combine(root, "relocated", "machine.gani");
            doc.Save(destination);
            using var reopened = AnimationDocument.Open(destination);
            Assert.Equal(external, Path.GetFullPath(Assert.Single(reopened.AnimationSources).GaniPath!, reopened.BaseDirectory));
            Assert.Equal("Walk", Assert.Single(reopened.StateMachines).DefaultState);
            Assert.Equal("walk", Assert.Single(reopened.StateMachines[0].States).AnimationKey);
            Assert.Empty(reopened.Definitions);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void MachinePaneTracksSelectionAndUndoRedoInAMachineOnlyDocument() => RunSta(() =>
    {
        string directory = CreateTempDirectory();

        try
        {
            string path = Path.Combine(directory, "actors.gani");
            var idle = new AnimationStateMachineDefinition
            {
                Key = "player",
                DefaultState = "idle",
                States = [new() { Name = "idle" }]
            };
            AnimationDefinitionSerializer.Instance.SaveDocument(path, new() { StateMachines = [idle] });
            using var document = AnimationDocument.Open(path);
            using var host = new Form { ShowInTaskbar = false, Opacity = 0 };
            using var editor = new AnimationEditorControl(document);
            host.Controls.Add(editor);
            host.Show();
            Assert.True(editor.ShowPane("State machines"));
            Application.DoEvents();

            var tree = Assert.Single(Descendants<TreeView>(editor), t => t.AccessibleName == "State machines");
            var bar = Assert.Single(Descendants<ToolStrip>(editor), b => b.Name == "GaniStateMachinesToolbar");
            var buttons = bar.Items.OfType<ToolStripButton>().ToDictionary(b => b.AccessibleName!);
            Assert.Equal(new[] { "Machine", "Machine" }, bar.Items.Cast<ToolStripItem>().Select(item => item.Text));
            Assert.Equal(new[] { "Add machine", "Remove machine" }, buttons.Keys);
            Assert.All(buttons.Values, button =>
            {
                Assert.NotNull(button.Image);
                Assert.Equal(button.AccessibleName, button.ToolTipText);
            });
            Assert.Equal("player", Assert.Single(Descendants<TextBox>(editor), box => box.AccessibleName == "Machine key").Text);
            Assert.False(buttons["Remove machine"].Enabled);
            var player = Assert.Single(document.StateMachines);
            Assert.Same(player, tree.SelectedNode!.Tag);

            var guard = new AnimationStateMachineDefinition
            {
                Key = "guard",
                DefaultState = "stand",
                States = [new() { Name = "stand" }]
            };
            document.ApplyMachine(null, guard);
            Application.DoEvents();
            tree.SelectedNode = tree.Nodes[guard.Key];
            Assert.True(buttons["Remove machine"].Enabled);
            buttons["Remove machine"].PerformClick();
            Assert.Same(player, tree.SelectedNode!.Tag);
            Assert.False(buttons["Remove machine"].Enabled);

            document.History.Undo();
            Application.DoEvents();
            Assert.Same(guard, tree.Nodes[1].Tag);
            Assert.Same(player, tree.SelectedNode!.Tag);
            Assert.True(buttons["Remove machine"].Enabled);
            document.History.Redo();
            Application.DoEvents();
            Assert.Single(tree.Nodes.Cast<TreeNode>());
            Assert.False(buttons["Remove machine"].Enabled);

            buttons["Add machine"].PerformClick();
            Assert.Equal("movement", tree.SelectedNode!.Text);
            Assert.Equal("movement", Assert.Single(Descendants<TextBox>(editor), box => box.AccessibleName == "Machine key").Text);
            buttons["Add machine"].PerformClick();
            Assert.Equal("movement 2", tree.SelectedNode!.Text);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MachineTreeSharesCycleIconsAndCanvasAndAcceptsAnUndoableDrop(bool packed) =>
        WithAnimationSources(packed, (editor, document) =>
        {
            foreach (var definition in document.Definitions)
                definition.ThrottleTime = 1;

            var machine = new AnimationStateMachineDefinition
            {
                Key = "actor.movement",
                DefaultState = "idle",
                States = [new() { Name = "idle", AnimationKey = "actor.idle" }, new() { Name = "rest", AnimationKey = "actor.idle" }, new() { Name = "unmapped" }],
                Transitions = [new() { From = "idle", To = "rest", AnimationKeys = ["actor.jump"] }]
            };
            document.ApplyMachine(null, machine);
            Application.DoEvents();
            document.History.ResetSaved();
            var animations = Field<TreeView>(editor, "_animationSourceTree");
            var machines = Field<TreeView>(editor, "_machineTree");
            var canvas = Field<AnimationPreviewControl>(editor, "_preview");
            var self = animations.Nodes["self"]!;
            var frames = Field<ListView>(editor, "_frames");
            editor.ShowPane("State machines");
            Application.DoEvents();
            var root = Assert.Single(machines.Nodes.Cast<TreeNode>());
            Assert.Equal("machine", root.ImageKey);
            Assert.True(machines.ImageList!.Images.ContainsKey(root.ImageKey));
            Assert.Equal(new[] { "States", "Parameters", "actor.jump" }, root.Nodes.Cast<TreeNode>().Select(node => node.Text));
            Assert.True(machines.ImageList.Images.ContainsKey("state"));
            Assert.Equal(new[] { "idle", "rest", "unmapped" }, root.Nodes["States"]!.Nodes.Cast<TreeNode>().Select(node => node.Text));
            Assert.All(root.Nodes["States"]!.Nodes.OfType<MachineStateNode>(), node => Assert.Equal("state", node.ImageKey));
            var clip = Assert.Single(root.Nodes.Cast<TreeNode>(), node => node.Tag is string);
            Assert.Equal(self.Nodes[0].ImageKey, clip.ImageKey);
            machines.SelectedNode = clip;
            Assert.False(Field<ToolStripButton>(editor, "_addMachineItem").Enabled);
            Assert.False(Field<ToolStripButton>(editor, "_removeMachineItem").Enabled);
            machines.SelectedNode = root;
            var remove = Field<ToolStripButton>(editor, "_removeMachineItem");
            Assert.True(remove.Enabled);
            machines.SelectedNode = root.Nodes["States"]!.Nodes["rest"];
            Assert.Equal("rest", Field<MachinePreviewSession>(editor, "_previewSession").CurrentState);
            machines.SelectedNode = root.Nodes["States"]!.Nodes["unmapped"];
            Assert.Null(canvas.DisplayedAnimation);
            machines.SelectedNode = root.Nodes["States"]!.Nodes["idle"];
            Application.DoEvents();
            Assert.Equal("Remove state", remove.AccessibleName);
            Assert.True(remove.Enabled);
            Assert.Equal("actor.idle", document.Definition.Key);
            var toolbar = Assert.Single(canvas.Parent!.Controls.OfType<ToolStrip>(), bar => bar.Name == "GaniMachinePreviewToolbar");
            var states = Assert.Single(toolbar.Items.OfType<ToolStripComboBox>());
            var setState = Assert.Single(toolbar.Items.OfType<ToolStripButton>(), button => button.Text == "Set state");
            Assert.NotNull(setState.Image);
            Assert.Equal(ToolStripItemDisplayStyle.ImageAndText, setState.DisplayStyle);
            Assert.Equal(TextImageRelation.ImageBeforeText, setState.TextImageRelation);
            int dividerIndex = toolbar.Items.IndexOf(setState) + 1;
            Assert.IsType<ToolStripSeparator>(toolbar.Items[dividerIndex]);
            var gear = Assert.IsType<ToolStripLabel>(toolbar.Items[dividerIndex + 1]);
            Assert.Equal("State machine", gear.AccessibleName);
            Assert.Equal(ToolStripItemDisplayStyle.Image, gear.DisplayStyle);
            Assert.NotNull(gear.Image);
            var status = Assert.IsType<ToolStripLabel>(toolbar.Items[dividerIndex + 2]);
            Assert.Equal("idle", states.SelectedItem);
            states.SelectedItem = "rest";
            Assert.Equal("idle · actor.idle", status.Text);
            setState.PerformClick();
            Assert.Equal("rest · actor.jump", status.Text);
            Assert.Equal("actor.jump", Field<AnimationDefinition>(canvas, "_definition").Key);
            Assert.Equal("actor.idle", document.Definition.Key);
            var jump = document.Definitions.Single(item => item.Key == "actor.jump");
            Assert.Same(jump.Frames[0], Assert.Single(frames.SelectedItems.Cast<ListViewItem>()).Tag);
            Assert.False(frames.AllowDrop);
            Assert.False(Field<ToolStrip>(editor, "_sequenceToolbar").Enabled);
            Field<ToolStripButton>(editor, "_playButton").PerformClick();
            var inspector = Field<PropertyGrid>(editor, "_sourceProperties");
            Assert.Same(jump, document.Definition);
            Assert.True(Field<ToolStrip>(editor, "_sequenceToolbar").Enabled);
            Assert.Equal(jump.Frames[0].XTile, Assert.IsType<AnimationFramePropertyAdapter>(inspector.SelectedObject).Column);
            states.SelectedItem = "unmapped";
            setState.PerformClick();
            Assert.Empty(frames.Items.Cast<ListViewItem>());
            Assert.Null(inspector.SelectedObject);
            Assert.False(document.IsDirty);

            editor.ShowPane("Animations");
            var selectedCycle = animations.SelectedNode!;
            Assert.Same(self.Nodes["actor.jump"], selectedCycle);
            typeof(TreeView).GetMethod("OnNodeMouseClick", PrivateInstance)!.Invoke(animations,
                [new TreeNodeMouseClickEventArgs(selectedCycle, MouseButtons.Left, 1, 0, 0)]);
            Assert.False(canvas.Parent.Controls.ContainsKey("GaniMachinePreviewToolbar"));
            Assert.Same(jump, canvas.DisplayedAnimation);
            Assert.Same(document.Definition.Frames[0], Assert.Single(frames.SelectedItems.Cast<ListViewItem>()).Tag);
            Assert.True(frames.AllowDrop);
            Assert.False(Field<ToolStrip>(editor, "_sequenceToolbar").Enabled);

            animations.SelectedNode = self.Nodes["actor.walk"];
            Application.DoEvents();
            Assert.DoesNotContain(canvas.Parent.Controls.OfType<ToolStrip>(), bar => bar.Name == "GaniMachinePreviewToolbar");
            Assert.Equal("actor.walk", Field<AnimationDefinition>(canvas, "_definition").Key);
            Assert.Null(editor.CreateMachineCycleDrag(self));
            var data = Assert.IsType<DataObject>(editor.CreateMachineCycleDrag(animations.SelectedNode!));

            editor.ShowPane("State machines");
            var parameters = root.Nodes["Parameters"]!;
            parameters.EnsureVisible();
            var paramPoint = machines.PointToScreen(new Point(parameters.Bounds.Left + 2, parameters.Bounds.Top + 2));
            var parameterDrop = new DragEventArgs(data, 0, paramPoint.X, paramPoint.Y, DragDropEffects.Copy, DragDropEffects.None);
            RaiseDrag(machines, "Over", parameterDrop);
            Assert.Equal(DragDropEffects.None, parameterDrop.Effect);
            root.EnsureVisible();
            Application.DoEvents();
            var point = machines.PointToScreen(new Point(root.Bounds.Left + 2, root.Bounds.Top + 2));
            var drop = new DragEventArgs(data, 0, point.X, point.Y, DragDropEffects.Copy, DragDropEffects.None);
            RaiseDrag(machines, "Over", drop);
            Assert.Equal(DragDropEffects.Copy, drop.Effect);
            RaiseDrag(machines, "Drop", drop);
            Assert.Equal(DragDropEffects.Copy, drop.Effect);
            Application.DoEvents();
            Assert.Equal("walk", machines.SelectedNode!.Name);
            Assert.Equal("actor.walk", machine.States.Single(state => state.Name == "walk").AnimationKey);
            RaiseDrag(machines, "Drop", drop);
            Assert.Equal(DragDropEffects.None, drop.Effect);
            document.History.Undo();
            Application.DoEvents();
            Assert.False(document.IsDirty);
            Assert.Null(machines.Nodes[0].Nodes["States"]!.Nodes["walk"]);
            document.History.Redo();
            Application.DoEvents();
            Assert.NotNull(machines.Nodes[0].Nodes["States"]!.Nodes["walk"]);
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StateTreeReusesTheSessionAndSharedSheetsWhileInterruptingTransitionClips(bool packed) =>
        WithAnimationSources(packed, (editor, document) =>
        {
            var walk = document.Definitions.Single(cycle => cycle.Key == "actor.walk");
            var jump = document.Definitions.Single(cycle => cycle.Key == "actor.jump");
            var idle = document.Definitions.Single(cycle => cycle.Key == "actor.idle");

            foreach (var cycle in document.Definitions)
                cycle.ThrottleTime = 10;

            document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "walk",
                States = [new() { Name = "walk", AnimationKey = walk.Key }, new() { Name = "jump", AnimationKey = jump.Key },
                    new() { Name = "idle", AnimationKey = idle.Key }],
                Transitions = [new() { From = "walk", To = "idle", AnimationKeys = [jump.Key, walk.Key] }]
            });
            document.History.ResetSaved();
            Application.DoEvents();
            editor.ShowPane("State machines");
            var tree = Field<TreeView>(editor, "_machineTree");
            var root = tree.Nodes["movement"]!;
            tree.SelectedNode = root.Nodes["States"]!.Nodes["walk"];
            var session = Field<MachinePreviewSession>(editor, "_previewSession");
            var canvas = Field<AnimationPreviewControl>(editor, "_preview");
            var sheets = Field<TreeView>(editor, "_sourceTree");
            var sharedSource = sheets.Nodes[0];
            var validation = Field<object>(editor, "_validationSnapshot");
            var frames = Field<ListView>(editor, "_frames");
            var row = frames.Items[0];
            var sharedSheet = Assert.IsType<TilesheetSource>(session.FindFrameSource("test-sheet"));
            Assert.Single(session.Toolbar.Items.OfType<ToolStripComboBox>()).SelectedItem = "idle";
            Assert.Single(session.Toolbar.Items.OfType<ToolStripButton>(), button => button.Text == "Set state").PerformClick();
            Assert.Same(jump, canvas.DisplayedAnimation);
            Assert.False(canvas.Advance());

            // The previous clip's completion is posted. A direct tree selection must cancel it and its queue.
            tree.SelectedNode = root.Nodes["States"]!.Nodes["jump"];
            Application.DoEvents();
            Assert.Same(session, Field<MachinePreviewSession>(editor, "_previewSession"));
            Assert.Equal("jump", session.CurrentState);
            Assert.Same(jump, canvas.DisplayedAnimation);
            Assert.Same(jump, document.Definition);
            Assert.Same(sharedSource, sheets.Nodes[0]);
            Assert.Same(sharedSheet, session.FindFrameSource("test-sheet"));
            Assert.Same(row, frames.Items[0]);
            Assert.Same(jump.Frames[0], row.Tag);
            var browserSheet = Assert.IsType<TilesheetSource>(sharedSource.Tag);
            Assert.NotSame(sharedSheet, browserSheet);
            Assert.Same(sharedSheet!.Image, browserSheet.Image);

            // The idle cycle uses the same logical sheet name in a different file or GAF entry.
            tree.SelectedNode = root.Nodes["States"]!.Nodes["idle"];
            Assert.Same(idle, document.Definition);
            Assert.Same(idle, canvas.DisplayedAnimation);
            Assert.Same(row, frames.Items[0]);
            Assert.Same(idle.Frames[0], row.Tag);
            Assert.Equal(idle.Frames[0].XTile.ToString(), row.SubItems[4].Text);
            Assert.NotSame(sharedSource, sheets.Nodes[0]);
            Assert.NotSame(sharedSheet, session.FindFrameSource("test-sheet"));
            Assert.Null(browserSheet.Image);
            Assert.NotNull(sharedSheet.Image);
            var other = Assert.IsType<TilesheetSource>(sheets.Nodes[0].Tag);
            Assert.Same(session.FindFrameSource("test-sheet")!.Image, other.Image);
            tree.SelectedNode = root.Nodes["States"]!.Nodes["walk"];
            Assert.Same(sharedSheet, session.FindFrameSource("test-sheet"));
            Assert.Null(other.Image);
            Assert.Same(sharedSheet.Image, Assert.IsType<TilesheetSource>(sheets.Nodes[0].Tag).Image);

            Assert.Same(validation, Field<object>(editor, "_validationSnapshot"));
            document.Edit(walk, "Change cycle", () => walk.ThrottleTime = 11);
            Application.DoEvents();
            Assert.NotSame(validation, Field<object>(editor, "_validationSnapshot"));
            document.History.Undo();
            Application.DoEvents();

            editor.ReloadSources();
            Assert.Same(session, Field<MachinePreviewSession>(editor, "_previewSession"));
            Assert.NotSame(sharedSheet, session.FindFrameSource("test-sheet"));
            Assert.Null(sharedSheet.Image);
            Assert.Same(walk, canvas.DisplayedAnimation);
            Assert.False(document.IsDirty);
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangingAnExistingSheetReferenceReloadsTheExactMember(bool packed) =>
        WithAnimationSources(packed, (editor, document) =>
        {
            var sheets = Field<TreeView>(editor, "_sourceTree");
            var first = Assert.IsType<TilesheetSource>(sheets.Nodes[0].Tag);
            Assert.Equal(Color.Red.ToArgb(), first.Image!.GetPixel(0, 0).ToArgb());
            var reference = Assert.Single(document.Definition.TilesheetSources);

            if (packed)
                reference.AssetEntryName = "second/sheet.gts";
            else
                reference.GtsPath = "second/sheet.gts";

            document.MarkChanged();
            Application.DoEvents();
            var second = Assert.IsType<TilesheetSource>(sheets.Nodes[0].Tag);
            Assert.Null(first.Image);
            Assert.Equal(Color.Blue.ToArgb(), second.Image!.GetPixel(0, 0).ToArgb());
        });

    [Theory]
    [InlineData(CycleType.Simple, 2, false)]
    [InlineData(CycleType.Repeating, 0, true)]
    [InlineData(CycleType.PingPong, 1, true)]
    public void SelectingTheSameCycleFromEitherPaneStartsAtFrameOneAndUsesItsTraversal(
        CycleType type, int finalIndex, bool keepsPlaying) =>
        WithAnimationSources(false, (editor, document) =>
        {
            var cycle = document.Definitions.Single(item => item.Key == "actor.idle");
            cycle.CycleType = type;
            cycle.ThrottleTime = 10;
            cycle.Frames.Add(new() { Tilesheet = "test-sheet", RegionName = "walk", DurationSeconds = 5 });
            cycle.Frames.Add(new() { Tilesheet = "test-sheet", RegionName = "walk", XTile = 1 });
            document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "idle",
                States = [new() { Name = "idle", AnimationKey = cycle.Key }]
            });
            Application.DoEvents();
            document.History.ResetSaved();

            var animations = Field<TreeView>(editor, "_animationSourceTree");
            var machines = Field<TreeView>(editor, "_machineTree");
            var canvas = Field<AnimationPreviewControl>(editor, "_preview");
            editor.ShowPane("State machines");
            machines.SelectedNode = machines.Nodes["movement"]!.Nodes["States"]!.Nodes["idle"];
            AssertTraversal();
            Assert.True(canvas.Parent!.Controls.ContainsKey("GaniMachinePreviewToolbar"));

            editor.ShowPane("Animations");
            // The machine selection already synchronized the local tree. Click that same highlighted row.
            var selected = animations.SelectedNode!;
            Assert.Equal(cycle.Key, selected.Name);
            typeof(TreeView).GetMethod("OnNodeMouseClick", PrivateInstance)!.Invoke(animations,
                [new TreeNodeMouseClickEventArgs(selected, MouseButtons.Left, 1, 0, 0)]);
            AssertTraversal();
            Assert.False(canvas.Parent.Controls.ContainsKey("GaniMachinePreviewToolbar"));
            Assert.NotNull(editor.CreateAnimationDrag());
            Assert.False(document.IsDirty);

            void AssertTraversal()
            {
                var frames = Field<ListView>(editor, "_frames");
                var inspector = Field<PropertyGrid>(editor, "_sourceProperties");
                var hint = Field<Label>(editor, "_framePlaybackHint");
                var firstRow = frames.Items[0];
                var commands = Field<ToolStrip>(editor, "_sequenceToolbar").Items.OfType<ToolStripButton>().ToArray();
                Assert.Equal(new[] { "Add", "Remove", "Up", "Down" }, commands.Select(item => item.Text));
                Assert.Same(cycle, canvas.DisplayedAnimation);
                Assert.True(canvas.IsPlaying);
                Assert.True(hint.Visible);
                Assert.False(inspector.Visible);
                AssertCommandsEnabled(false);
                AssertHighlighted(0);
                Assert.True(canvas.Advance());
                AssertHighlighted(1);
                Assert.True(canvas.Advance());
                AssertHighlighted(2);
                Assert.Null(inspector.SelectedObject);
                Assert.Equal(keepsPlaying, canvas.Advance());
                AssertHighlighted(finalIndex);
                Assert.Equal(keepsPlaying, canvas.IsPlaying);
                Assert.Equal(keepsPlaying, hint.Visible);

                if (!keepsPlaying)
                    Assert.Equal(cycle.Frames[finalIndex].XTile, Assert.IsType<AnimationFramePropertyAdapter>(inspector.SelectedObject).Column);

                AssertCommandsEnabled(!keepsPlaying);
                Assert.Same(firstRow, frames.Items[0]);

                var transport = canvas.Parent!.Controls.OfType<ToolStrip>().Single(bar => bar.Name == "GaniPreviewToolbar");
                transport.Items.Cast<ToolStripItem>().Single(item => item.Text == "Restart").PerformClick();
                AssertHighlighted(0);
                AssertCommandsEnabled(false);
                transport.Items.Cast<ToolStripItem>().Single(item => item.Text == "Step").PerformClick();
                AssertHighlighted(1);
                Assert.False(canvas.IsPlaying);
                Assert.False(hint.Visible);
                Assert.True(inspector.Visible);
                Assert.Equal(5d, Assert.IsType<AnimationFramePropertyAdapter>(inspector.SelectedObject).DurationSeconds);
                AssertCommandsEnabled(true);

                var playPause = transport.Items.Cast<ToolStripItem>().Single(item => item.Text == "Play");
                playPause.PerformClick();
                AssertCommandsEnabled(false);
                Assert.True(hint.Visible);
                Assert.Null(inspector.SelectedObject);
                playPause.PerformClick();
                AssertCommandsEnabled(true);
                Assert.False(hint.Visible);

                void AssertCommandsEnabled(bool enabled) => Assert.All(commands, button => Assert.Equal(enabled, button.Enabled));

                void AssertHighlighted(int index)
                {
                    Assert.Equal(index, canvas.CurrentFrameIndex);
                    var row = Assert.Single(frames.SelectedItems.Cast<ListViewItem>());
                    Assert.Equal(index, row.Index);
                    Assert.Same(cycle.Frames[index], row.Tag);
                    Assert.False(canvas.IsShowingSourceFrame);
                }
            }
        });

    [Fact]
    public void SettingHurtInPreviewPlaysItsFourFramesOnceBeforeTheSevenDeathFrames() =>
        WithAnimationSources(false, (editor, document) =>
        {
            var hurt = OneShot("actor.walk", 4);
            var die = OneShot("actor.jump", 7);
            document.ApplyMachine(null, new()
            {
                Key = "movement",
                DefaultState = "idle",
                States = [new() { Name = "idle", AnimationKey = "actor.idle" }, new() { Name = "hurt", AnimationKey = hurt.Key },
                    new() { Name = "die", AnimationKey = die.Key }],
                Transitions = [new() { From = "idle", To = "hurt" },
                    new() { From = "hurt", To = "die", Timing = AnimationTransitionTiming.OnCycleEnd, Priority = -1 },
                    new() { From = "hurt", To = "idle", Timing = AnimationTransitionTiming.OnCycleEnd, Priority = -1 }]
            });
            Application.DoEvents();
            editor.ShowPane("State machines");
            var tree = Field<MachineStateTree>(editor, "_machineTree");
            tree.SelectedNode = ((MachineRootNode)tree.Nodes["movement"]!).States.Nodes["idle"];
            var session = Field<MachinePreviewSession>(editor, "_previewSession");
            var canvas = Field<AnimationPreviewControl>(editor, "_preview");
            Assert.Equal("idle", session.CurrentState);
            var states = Assert.Single(session.Toolbar.Items.OfType<ToolStripComboBox>(), box => box.AccessibleName == "Preview state");
            states.SelectedItem = "hurt";
            Assert.Single(session.Toolbar.Items.OfType<ToolStripButton>(), button => button.Text == "Set state").PerformClick();
            PlayOnce("hurt", hurt);
            PlayOnce("die", die);
            Assert.False(canvas.IsPlaying);
            Assert.Same(die, canvas.DisplayedAnimation);
            Assert.Equal(6, canvas.CurrentFrameIndex);

            AnimationDefinition OneShot(string key, int count)
            {
                var cycle = document.Definitions.Single(definition => definition.Key == key);
                cycle.CycleType = CycleType.Simple;
                cycle.ThrottleTime = 60;

                while (cycle.Frames.Count < count)
                    cycle.Frames.Add(new() { Tilesheet = "test-sheet", RegionName = "walk", XTile = cycle.Frames.Count % 2 });

                return cycle;
            }

            void PlayOnce(string state, AnimationDefinition cycle)
            {
                Assert.Equal(state, session.CurrentState);
                Assert.True(canvas.IsPlaying);

                for (int frame = 0; frame < cycle.Frames.Count; frame++)
                {
                    Assert.Same(cycle, canvas.DisplayedAnimation);
                    Assert.Equal(frame, canvas.CurrentFrameIndex);
                    Assert.Equal(frame < cycle.Frames.Count - 1, canvas.Advance());
                }

                Application.DoEvents();
            }
        });

    [Fact]
    public void PausingAfterAttackReturnsToIdleEditsTheHighlightedIdleFrame() =>
        WithAnimationSources(false, (editor, document) =>
        {
            var attack = document.Definitions.Single(c => c.Key == "actor.jump");
            var idle = document.Definitions.Single(c => c.Key == "actor.idle");
            attack.Key = "adventurer.attack1";
            idle.Key = "adventurer.idle";
            idle.CycleType = CycleType.Repeating;
            attack.ThrottleTime = idle.ThrottleTime = 10;

            for (int i = 1; i < 12; i++)
                idle.Frames.Add(new() { Tilesheet = "test-sheet", RegionName = "walk", XTile = i % 2 });

            var attackFrame = Assert.Single(attack.Frames);
            var idleFrames = idle.Frames.ToArray();
            document.ApplyMachine(null, new()
            {
                Key = "adventurer.movement",
                DefaultState = "attack1",
                States = [new() { Name = "attack1", AnimationKey = attack.Key }, new() { Name = "idle", AnimationKey = idle.Key }],
                Transitions = [new() { From = "attack1", To = "idle", Timing = AnimationTransitionTiming.OnCycleEnd }]
            });
            document.History.ResetSaved();
            Application.DoEvents();
            editor.ShowPane("State machines");
            var machines = Field<TreeView>(editor, "_machineTree");
            machines.SelectedNode = machines.Nodes["adventurer.movement"]!.Nodes["States"]!.Nodes["attack1"];
            var session = Field<MachinePreviewSession>(editor, "_previewSession");
            var canvas = Field<AnimationPreviewControl>(editor, "_preview");
            Assert.Same(attack, canvas.DisplayedAnimation);
            Assert.True(canvas.IsPlaying);
            Assert.False(canvas.Advance());
            Application.DoEvents();
            Assert.Same(idle, canvas.DisplayedAnimation);
            Assert.Same(attack, document.Definition);
            var commands = Field<ToolStrip>(editor, "_sequenceToolbar").Items.OfType<ToolStripButton>().ToArray();
            Assert.All(commands, command => Assert.False(command.Enabled));

            for (int i = 0; i < 6; i++)
                Assert.True(canvas.Advance());

            var play = Field<ToolStripButton>(editor, "_playButton");
            play.PerformClick();
            Application.DoEvents();
            Assert.Same(session, Field<MachinePreviewSession>(editor, "_previewSession"));
            Assert.False(canvas.IsPlaying);
            Assert.Equal(6, canvas.CurrentFrameIndex);
            Assert.Same(idle, document.Definition);
            Assert.Equal("idle", machines.SelectedNode!.Name);
            Assert.Equal(idle.Key, Field<TreeView>(editor, "_animationSourceTree").SelectedNode!.Name);
            Assert.Same(idleFrames[6], Assert.Single(Field<ListView>(editor, "_frames").SelectedItems.Cast<ListViewItem>()).Tag);
            Assert.All(commands, command => Assert.True(command.Enabled));
            Assert.False(document.IsDirty);

            var inspector = Field<PropertyGrid>(editor, "_sourceProperties");
            Assert.IsType<AnimationFramePropertyAdapter>(inspector.SelectedObject).DurationSeconds = 0.75;
            Application.DoEvents();
            Assert.Same(session, Field<MachinePreviewSession>(editor, "_previewSession"));
            Assert.False(canvas.IsPlaying);
            Assert.Equal(6, canvas.CurrentFrameIndex);
            Assert.True(inspector.Visible);
            Assert.Equal(0.75, Assert.IsType<AnimationFramePropertyAdapter>(inspector.SelectedObject).DurationSeconds);

            commands.Single(command => command.Text == "Remove").PerformClick();
            Application.DoEvents();
            Assert.DoesNotContain(idleFrames[6], idle.Frames);
            Assert.Equal(11, idle.Frames.Count);
            Assert.Same(attackFrame, Assert.Single(attack.Frames));
            Assert.False(canvas.IsPlaying);
            document.History.Undo();
            Application.DoEvents();
            Assert.Equal(idleFrames, idle.Frames);
            Assert.Equal(0.75, idleFrames[6].DurationSeconds);
            document.History.Undo();
            Application.DoEvents();
            Assert.Null(idleFrames[6].DurationSeconds);
            Assert.False(document.IsDirty);
        });

    [Fact]
    public void ExternalMachineCyclePreviewsItsOwnArtworkWithoutSwitchingTheEditedDefinition() =>
        WithAnimationSources(false, (editor, document) =>
        {
            var edited = document.Definition;
            string sheetPath = Path.Combine(document.BaseDirectory, "second", "sheet.gts");
            var sheet = TilesheetDefinitionSerializer.Instance.Load(sheetPath);
            sheet.Regions.Single(region => region.Name == "walk").CollisionType = TileCollisionType.Trigger;
            TilesheetDefinitionSerializer.Instance.Save(sheetPath, sheet);
            var cycle = new AnimationDefinition
            {
                Key = "other.slide",
                ThrottleTime = 1,
                Frames = [new() { Tilesheet = "test-sheet", RegionName = "walk", XTile = 1 }, new() { Tilesheet = "test-sheet", RegionName = "walk", DurationSeconds = 5 }],
                TilesheetSources = [AnimationTilesheetSourceDefinition.Loose("test-sheet", Path.Combine("second", "sheet.gts"))]
            };
            string path = Path.Combine(document.BaseDirectory, "other.gani");
            AnimationDefinitionSerializer.Instance.SaveAll(path, [cycle]);
            editor.AddAnimationSources([path]);
            var machine = new AnimationStateMachineDefinition
            {
                Key = "movement",
                DefaultState = "slide",
                States = [new() { Name = "slide" }]
            };
            document.ApplyMachine(null, machine);
            Application.DoEvents();
            var animations = Field<TreeView>(editor, "_animationSourceTree");
            var machines = Field<TreeView>(editor, "_machineTree");
            var canvas = Field<AnimationPreviewControl>(editor, "_preview");
            var external = animations.Nodes["other.gani"]!.Nodes["other.slide"]!;
            var data = Assert.IsType<DataObject>(editor.CreateMachineCycleDrag(external));
            editor.ShowPane("State machines");
            Application.DoEvents();
            var root = machines.Nodes["movement"]!;
            var point = machines.PointToScreen(new Point(root.Bounds.Left + 2, root.Bounds.Top + 2));
            var drop = new DragEventArgs(data, 0, point.X, point.Y, DragDropEffects.Copy, DragDropEffects.None);
            RaiseDrag(machines, "Drop", drop);
            Application.DoEvents();
            Assert.Equal(DragDropEffects.Copy, drop.Effect);
            Assert.Equal("other.slide", Assert.Single(machine.States).AnimationKey);
            Assert.Same(edited, document.Definition);
            Assert.True(canvas.Parent!.Controls.ContainsKey("GaniMachinePreviewToolbar"));
            AssertArtwork();

            editor.ShowPane("Animations");
            animations.SelectedNode = external;
            Assert.False(canvas.Parent.Controls.ContainsKey("GaniMachinePreviewToolbar"));
            Assert.Same(edited, document.Definition);
            AssertArtwork();

            void AssertArtwork()
            {
                var shown = Assert.IsType<AnimationDefinition>(canvas.DisplayedAnimation);
                var frames = Field<ListView>(editor, "_frames");
                Assert.True(canvas.IsPlaying);
                Assert.Equal("other.slide", shown.Key);
                Assert.True(Field<Label>(editor, "_framePlaybackHint").Visible);
                Assert.Same(shown.Frames[0], Assert.Single(frames.SelectedItems.Cast<ListViewItem>()).Tag);
                Assert.True(canvas.Advance());
                var row = Assert.Single(frames.SelectedItems.Cast<ListViewItem>());
                var frame = shown.Frames[1];
                Assert.Same(frame, row.Tag);
                var preview = canvas.ResolveAnimationFrame(frame)!.Value;
                Assert.Equal(Color.Blue.ToArgb(), preview.Image.GetPixel(preview.SourceBounds.Left, preview.SourceBounds.Top).ToArgb());
                using var thumbnail = (Bitmap)frames.SmallImageList!.Images[row.ImageIndex];
                Assert.Equal(Color.Blue.ToArgb(), thumbnail.GetPixel(thumbnail.Width / 2, thumbnail.Height / 2).ToArgb());
                Assert.False(frames.AllowDrop);
                Field<ToolStripButton>(editor, "_playButton").PerformClick();
                Assert.False(canvas.IsPlaying);
                Assert.False(Field<ToolStrip>(editor, "_sequenceToolbar").Enabled);
                var adapter = Assert.IsType<ReadOnlyAnimationFramePropertyAdapter>(Field<PropertyGrid>(editor, "_sourceProperties").SelectedObject);
                Assert.Equal(frame.XTile, adapter.Column);
                Assert.Equal(TileCollisionType.Trigger, adapter.CollisionType);
                var duration = TypeDescriptor.GetProperties(adapter)[nameof(adapter.DurationSeconds)]!;
                Assert.True(duration.IsReadOnly);
                Assert.Equal(5d, duration.GetValue(adapter));
            }
        });

    [Fact]
    public void MachinePreviewPlaysOrderedClipsAndClearsArtworkForAnUnmappedState() => RunSta(() =>
    {
        var machine = new AnimationStateMachineDefinition
        {
            Key = "movement",
            DefaultState = "IDLE",
            States = [new() { Name = "idle" }, new() { Name = "walk", AnimationKey = "loop" }],
            Transitions = [new() { From = "idle", To = "walk", AnimationKeys = ["start", "step"] }]
        };
        var cycles = new[] { "start", "step", "loop" }.ToDictionary(key => key, key => new MachineCycle(
            new AnimationDefinition { Key = key, CycleType = CycleType.Simple, ThrottleTime = 1, Frames = [new(), new()] }, Path.GetTempPath()));
        using var packages = new AssetPackageCatalog();
        using var host = new Form { Opacity = 0, ShowInTaskbar = false };
        using var canvas = new AnimationPreviewControl();
        host.Controls.Add(canvas);
        host.Show();
        using var preview = new MachinePreviewSession(canvas, machine, cycles, packages, _ => null);
        preview.Start(null);
        Assert.Equal("idle", Assert.Single(preview.Toolbar.Items.OfType<ToolStripComboBox>()).SelectedItem);
        preview.SelectState("walk");
        Assert.Equal("start", preview.DisplayedCycle);
        var compatible = new AnimationStateMachineDefinition
        {
            Key = machine.Key,
            DefaultState = machine.DefaultState,
            States = [.. machine.States, new() { Name = "wait" }],
            Transitions = [new() { From = "idle", To = "walk", Priority = 5, AnimationKeys = ["start", "step"] }]
        };
        Assert.True(preview.TryUpdateAppliedMachine(compatible));
        Assert.False(preview.TryUpdateAppliedMachine(new()
        {
            Key = machine.Key,
            DefaultState = machine.DefaultState,
            States = compatible.States,
            Transitions = [new() { From = "idle", To = "walk", AnimationKeys = ["start"] }]
        }));
        Assert.Same(compatible, preview.Machine);
        CompleteClip();
        Assert.Equal("step", preview.DisplayedCycle);
        CompleteClip();
        Assert.Equal("loop", preview.DisplayedCycle);
        preview.SelectState("idle");
        Assert.Null(preview.DisplayedCycle);
        Assert.True(canvas.IsShowingSourceFrame);

        void CompleteClip()
        {
            Assert.True(canvas.Advance());
            Assert.False(canvas.Advance());
            Application.DoEvents();
        }
    });
}
