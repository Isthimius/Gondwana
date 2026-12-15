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
            var buttons = bar.Items.OfType<ToolStripButton>().ToDictionary(b => b.Text!);
            Assert.Equal(new[] { "Add…", "Edit…", "Remove" }, bar.Items.OfType<ToolStripButton>().Select(b => b.Text));
            Assert.True(buttons["Edit…"].Enabled);
            Assert.False(buttons["Remove"].Enabled);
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
            Assert.True(buttons["Remove"].Enabled);
            buttons["Remove"].PerformClick();
            Assert.Same(player, tree.SelectedNode!.Tag);
            Assert.False(buttons["Remove"].Enabled);

            document.History.Undo();
            Application.DoEvents();
            Assert.Same(guard, tree.Nodes[1].Tag);
            Assert.Same(player, tree.SelectedNode!.Tag);
            Assert.True(buttons["Remove"].Enabled);
            document.History.Redo();
            Application.DoEvents();
            Assert.Single(tree.Nodes.Cast<TreeNode>());
            Assert.False(buttons["Remove"].Enabled);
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
                States = [new() { Name = "idle", AnimationKey = "actor.idle" }, new() { Name = "rest", AnimationKey = "actor.idle" }],
                Transitions = [new() { From = "idle", To = "rest", AnimationKeys = ["actor.jump"] }]
            };
            document.ApplyMachine(null, machine);
            Application.DoEvents();
            document.History.ResetSaved();
            var animations = Field<TreeView>(editor, "_animationSourceTree");
            var machines = Field<TreeView>(editor, "_machineTree");
            var canvas = Field<AnimationPreviewControl>(editor, "_preview");
            var self = animations.Nodes["self"]!;
            editor.ShowPane("State machines");
            Application.DoEvents();
            var root = Assert.Single(machines.Nodes.Cast<TreeNode>());
            Assert.Equal("machine", root.ImageKey);
            Assert.True(machines.ImageList!.Images.ContainsKey(root.ImageKey));
            Assert.Equal(new[] { "actor.idle", "actor.jump" }, root.Nodes.Cast<TreeNode>().Select(node => node.Text));
            Assert.All(root.Nodes.Cast<TreeNode>(), node => Assert.Equal(self.Nodes[0].ImageKey, node.ImageKey));
            machines.SelectedNode = root.Nodes["actor.idle"];
            Application.DoEvents();
            Assert.Equal("actor.idle", document.Definition.Key);
            var toolbar = Assert.Single(canvas.Parent!.Controls.OfType<ToolStrip>(), bar => bar.Name == "GaniMachinePreviewToolbar");
            var states = Assert.Single(toolbar.Items.OfType<ToolStripComboBox>());
            Assert.Equal("idle", states.SelectedItem);
            states.SelectedItem = "rest";
            toolbar.Items.Cast<ToolStripItem>().Single(item => item.Text == "Set state").PerformClick();
            Assert.Equal("actor.jump", Field<AnimationDefinition>(canvas, "_definition").Key);
            Assert.Equal("actor.idle", document.Definition.Key);
            Assert.False(document.IsDirty);

            editor.ShowPane("Animations");
            var selectedCycle = animations.SelectedNode!;
            Assert.Same(self.Nodes["actor.idle"], selectedCycle);
            typeof(TreeView).GetMethod("OnNodeMouseClick", PrivateInstance)!.Invoke(animations,
                [new TreeNodeMouseClickEventArgs(selectedCycle, MouseButtons.Left, 1, 0, 0)]);
            Assert.False(canvas.Parent.Controls.ContainsKey("GaniMachinePreviewToolbar"));
            Assert.Equal("actor.idle", Field<AnimationDefinition>(canvas, "_definition").Key);

            animations.SelectedNode = self.Nodes["actor.walk"];
            Application.DoEvents();
            Assert.DoesNotContain(canvas.Parent.Controls.OfType<ToolStrip>(), bar => bar.Name == "GaniMachinePreviewToolbar");
            Assert.Equal("actor.walk", Field<AnimationDefinition>(canvas, "_definition").Key);
            Assert.Null(editor.CreateMachineCycleDrag(self));
            var data = Assert.IsType<DataObject>(editor.CreateMachineCycleDrag(animations.SelectedNode!));

            editor.ShowPane("State machines");
            root.EnsureVisible();
            Application.DoEvents();
            var point = machines.PointToScreen(new Point(root.Bounds.Left + 2, root.Bounds.Top + 2));
            var drop = new DragEventArgs(data, 0, point.X, point.Y, DragDropEffects.Copy, DragDropEffects.None);
            RaiseDrag(machines, "Over", drop);
            Assert.Equal(DragDropEffects.Copy, drop.Effect);
            RaiseDrag(machines, "Drop", drop);
            Assert.Equal(DragDropEffects.Copy, drop.Effect);
            Application.DoEvents();
            Assert.Equal("actor.walk", machines.SelectedNode!.Name);
            Assert.Equal("actor.walk", machine.States.Single(state => state.Name == "walk").AnimationKey);
            RaiseDrag(machines, "Drop", drop);
            Assert.Equal(DragDropEffects.None, drop.Effect);
            document.History.Undo();
            Application.DoEvents();
            Assert.False(document.IsDirty);
            Assert.Null(machines.Nodes[0].Nodes["actor.walk"]);
            document.History.Redo();
            Application.DoEvents();
            Assert.NotNull(machines.Nodes[0].Nodes["actor.walk"]);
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
            machines.SelectedNode = machines.Nodes["movement"]!.Nodes[cycle.Key];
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
                Assert.Same(cycle, Field<AnimationDefinition>(canvas, "_definition"));
                Assert.True(canvas.IsPlaying);
                Assert.Equal(0, canvas.CurrentFrameIndex);
                Assert.True(canvas.Advance());
                Assert.Equal(1, canvas.CurrentFrameIndex);
                Assert.True(canvas.Advance());
                Assert.Equal(2, canvas.CurrentFrameIndex);
                Assert.Equal(keepsPlaying, canvas.Advance());
                Assert.Equal(finalIndex, canvas.CurrentFrameIndex);
                Assert.Equal(keepsPlaying, canvas.IsPlaying);
            }
        });

    [Fact]
    public void ExternalMachineCyclePreviewsItsOwnArtworkWithoutSwitchingTheEditedDefinition() =>
        WithAnimationSources(false, (editor, document) =>
        {
            var edited = document.Definition;
            var cycle = new AnimationDefinition
            {
                Key = "other.slide",
                ThrottleTime = 1,
                Frames = [new() { Tilesheet = "test-sheet", RegionName = "walk", XTile = 1 }],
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
                var shown = Field<AnimationDefinition>(canvas, "_definition");
                var resolve = Field<Func<AnimationFrameDefinition, FramePreview?>>(canvas, "_resolver");
                Assert.True(canvas.IsPlaying);
                Assert.Equal("other.slide", shown.Key);
                var frame = Assert.Single(shown.Frames);
                var preview = resolve(frame)!.Value;
                Assert.Equal(Color.Blue.ToArgb(), preview.Image.GetPixel(preview.SourceBounds.Left, preview.SourceBounds.Top).ToArgb());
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
