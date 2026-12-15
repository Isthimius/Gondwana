using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Navigation;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

public sealed partial class AnimationEditorControl
{
    private Dictionary<string, MachineCycle> MachineCycles()
    {
        var candidates = Document.Definitions.Select(c => (c.Key, Cycle: (MachineCycle?)new MachineCycle(c, Document.BaseDirectory)))
            .Concat(_animationSources.Select(source => (source.Reference.AnimationKey,
                source.Definition is { } cycle && source.Resource is { } resource ? new MachineCycle(cycle, resource.BaseDirectory) : null)));
        return candidates.GroupBy(item => item.Item1, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() == 1 && group.First().Item2 is not null)
            .ToDictionary(group => group.Key, group => group.First().Item2!, StringComparer.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> MachineCycleIssues(AnimationStateMachineDefinition machine, Dictionary<string, MachineCycle> cycles)
    {
        foreach (var key in machine.ReferencedCycleKeys())
        {
            if (!cycles.TryGetValue(key, out var clip) || clip.Definition.Frames.Count == 0)
                yield return $"Machine '{machine.Key}' cannot preview cycle '{key}'. Choose a unique, non-empty cycle or add its GANI source.";
        }

        foreach (var key in machine.Transitions.SelectMany(t => t.AnimationKeys).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!cycles.TryGetValue(key, out var clip))
                continue;
            if (clip.Definition.CycleType != CycleType.Simple)
                yield return $"Transition clip '{key}' on '{machine.Key}' must be a Simple cycle.";
            for (int i = 0; i < clip.Definition.Frames.Count; i++)
            {
                double seconds = clip.Definition.Frames[i].DurationSeconds ?? clip.Definition.ThrottleTime;
                if (!AnimationTransitionDefinition.IsPlayableDuration(seconds))
                    yield return $"Transition clip '{key}', frame {i + 1} on '{machine.Key}' needs a positive playable duration.";
            }
        }
    }

    private readonly TreeView _machineTree = new()
    {
        Dock = DockStyle.Fill,
        AccessibleName = "State machines",
        HideSelection = false,
        ShowNodeToolTips = true,
        AllowDrop = true
    };

    private ToolStripButton _editMachine = null!;
    private ToolStripButton _removeMachine = null!;
    private MachinePreviewSession? _previewSession;
    private AnimationSourceEntry? _externalPreview;
    private bool _rebuildingMachineTree;

    private static AnimationStateMachineDefinition? MachineAt(TreeNode? node) =>
        (node?.Parent ?? node)?.Tag as AnimationStateMachineDefinition;

    private ToolStrip BuildMachineToolbar()
    {
        var bar = new PaneToolStrip("GaniStateMachinesToolbar");
        bar.AddCommand("Add…", ToolbarGlyphs.EditingCommand.Add, (_, _) => EditMachine(null), showText: true);
        _editMachine = bar.AddCommand("Edit…", ToolbarGlyphs.EditingCommand.Rename, (_, _) =>
        {
            if (MachineAt(_machineTree.SelectedNode) is { } machine)
                EditMachine(machine);
        }, showText: true);
        _removeMachine = bar.AddCommand("Remove", ToolbarGlyphs.EditingCommand.Remove, (_, _) =>
        {
            if (_machineTree.SelectedNode?.Tag is AnimationStateMachineDefinition machine && Document.RemoveMachine(machine))
                RefreshMachineTree();
        }, showText: true);

        NavigationSizing.Attach(_machineTree, pixels => AnimationSourceBrowser<AnimationDefinition>.CreateTreeImages(pixels, includeMachine: true));
        _machineTree.AfterSelect += (_, e) => SelectMachineNode(e.Node);
        _machineTree.NodeMouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && e.Node == _machineTree.SelectedNode)
                SelectMachineNode(e.Node);
        };
        _machineTree.NodeMouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && e.Node?.Tag is AnimationStateMachineDefinition machine)
                EditMachine(machine);
        };
        WireMachineCycleDrop();
        RefreshMachineTree();
        return bar;
    }

    private void RefreshMachineTree(AnimationStateMachineDefinition? preferred = null)
    {
        var machines = Document.StateMachines;
        var roots = _machineTree.Nodes.Cast<TreeNode>().ToArray();

        bool matches = roots.Length == machines.Count && roots.Zip(machines).All(pair =>
            ReferenceEquals(pair.First.Tag, pair.Second) && pair.First.Text == pair.Second.Key &&
            pair.First.Nodes.Cast<TreeNode>().Select(child => child.Name).SequenceEqual(pair.Second.ReferencedCycleKeys()));

        if (!matches)
        {
            var previous = _machineTree.SelectedNode;
            var previousRoot = previous?.Parent ?? previous;
            string? cycle = previous?.Tag as string;
            var selected = preferred ?? MachineAt(previous);
            var collapsed = roots.Where(root => root.Nodes.Count > 0 && !root.IsExpanded)
                .Select(root => root.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            _rebuildingMachineTree = true;
            _machineTree.BeginUpdate();

            try
            {
                _machineTree.Nodes.Clear();

                foreach (var machine in machines)
                {
                    var root = new TreeNode(machine.Key) { Name = machine.Key, Tag = machine, ImageKey = "machine", SelectedImageKey = "machine" };

                    foreach (string key in machine.ReferencedCycleKeys())
                    {
                        root.Nodes.Add(new TreeNode(key)
                        {
                            Name = key,
                            Tag = key,
                            ImageKey = "animation",
                            SelectedImageKey = "animation"
                        });
                    }

                    _machineTree.Nodes.Add(root);

                    if (!collapsed.Contains(root.Name))
                        root.Expand();
                }

                if (_machineTree.Nodes.Count > 0)
                {
                    var root = _machineTree.Nodes.Cast<TreeNode>().FirstOrDefault(node => ReferenceEquals(node.Tag, selected))
                        ?? _machineTree.Nodes[previousRoot?.Name ?? ""]
                        ?? _machineTree.Nodes[Math.Clamp(Array.IndexOf(roots, previousRoot), 0, machines.Count - 1)];
                    _machineTree.SelectedNode = (cycle is null ? null : root.Nodes[cycle]) ?? root;
                }
            }
            finally
            {
                _machineTree.EndUpdate();
                _rebuildingMachineTree = false;
            }
        }

        UpdateMachineCommands();
    }

    private void UpdateMachineCommands()
    {
        var selected = _machineTree.SelectedNode;
        _editMachine.Enabled = MachineAt(selected) is not null;
        _removeMachine.Enabled = selected?.Tag is AnimationStateMachineDefinition &&
            (Document.Definitions.Count > 0 || Document.StateMachines.Count > 1);
    }

    private void EditMachine(AnimationStateMachineDefinition? original)
    {
        var seed = original ?? new AnimationStateMachineDefinition
        {
            Key = "movement",
            DefaultState = "Idle",
            States = [new() { Name = "Idle" }]
        };
        using var dialog = new MachineEditorDialog(seed, MachineCycles().Values.Select(c => c.Definition).ToArray(), result =>
        {
            Document.ApplyMachine(original, result);
            RefreshMachineTree(result);
        });
        dialog.ShowDialog(this);
    }

    private void SelectMachineNode(TreeNode? node, bool refresh = false)
    {
        if (_rebuildingMachineTree || IsDisposed || Disposing || _machineTree.IsDisposed || _machineTree.Disposing ||
            _preview.Parent is null || MachineAt(node) is not { } machine)
            return;

        UpdateMachineCommands();
        string? key = node!.Tag as string;

        if (!refresh && _previewSession is { } session && ReferenceEquals(session.Machine, machine) &&
            session.SelectedCycle == key && (key is null || StringComparer.OrdinalIgnoreCase.Equals(key, session.DisplayedCycle)))
            return;

        var cycles = MachineCycles();

        if (!refresh && key is not null && cycles.TryGetValue(key, out var cycle) && Document.Definitions.Contains(cycle.Definition))
            SelectDefinition(cycle.Definition);

        StartPreviewSession(machine, key, cycles);
    }

    private void StartPreviewSession(AnimationStateMachineDefinition? machine, string? key,
        IReadOnlyDictionary<string, MachineCycle> cycles, AnimationSourceEntry? external = null)
    {
        EndPreviewSession();
        _externalPreview = external;
        var session = new MachinePreviewSession(_preview, machine, cycles, _packages, FindSource);
        _previewSession = session;
        _animationDragHandle.Available = false;

        if (machine is not null)
        {
            var pane = _preview.Parent!;
            pane.Controls.Add(session.Toolbar);
            pane.Controls.SetChildIndex(session.Toolbar, 1);
            ToolingAppearance.Apply(session.Toolbar);
        }

        session.EvaluationChanged += UpdatePlaybackControls;
        session.Start(key);
    }

    private void EndPreviewSession(bool restoreFrames = true)
    {
        _previewedLocalCycle = null;
        if (_previewSession is null)
            return;

        _previewSession.EvaluationChanged -= UpdatePlaybackControls;
        _previewSession.Dispose();
        _previewSession = null;
        _externalPreview = null;
        _animationDragHandle.Available = Document.Definitions.Count > 0;
        _preview.ClearSourceFrame();
        _preview.Configure(Definition, ResolveFramePreview);

        if (restoreFrames)
        {
            if (!ReferenceEquals(_listedDefinition, FrameListDefinition))
                PopulateFrameList(FrameListDefinition);

            UpdatePlaybackControls();
        }
    }

    private void RefreshContextualPreview()
    {
        if (_previewSession?.Machine is not null && MachineAt(_machineTree.SelectedNode) is not null)
            SelectMachineNode(_machineTree.SelectedNode, refresh: true);
        else if (_externalPreview is { } previous && _animationSources.FirstOrDefault(entry => entry.Reference == previous.Reference) is { } current)
            PreviewExternalAnimation(current);
        else
            EndPreviewSession();
    }

    private void PreviewExternalAnimation(AnimationSourceEntry entry)
    {
        var cycles = new Dictionary<string, MachineCycle>(StringComparer.OrdinalIgnoreCase);

        if (entry.Definition is { } definition && entry.Resource is { } resource)
            cycles[definition.Key] = new MachineCycle(definition, resource.BaseDirectory);

        StartPreviewSession(null, entry.Reference.AnimationKey, cycles, entry);
    }
}
