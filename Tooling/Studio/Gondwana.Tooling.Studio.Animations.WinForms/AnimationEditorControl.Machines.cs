using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Editing;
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

    private readonly SplitContainer _machineSplit = new()
    {
        Dock = DockStyle.Fill,
        Orientation = Orientation.Horizontal,
        Size = new Size(360, 640),
        FixedPanel = FixedPanel.Panel1,
        SplitterDistance = 150,
        Panel1MinSize = 40,
        Panel2MinSize = 80
    };
    private MachineDefinitionEditor? _machineEditor;

    /// <summary>Whether the inline machine editor has unapplied changes.</summary>
    public bool HasPendingEdits => _machineEditor?.HasChanges == true;

    void IPendingEditUndo.UndoPendingEdits()
    {
        if (_machineEditor is not { HasChanges: true } editor)
            return;

        var previous = editor.Machine;

        // A valid draft becomes one redoable history entry. An incomplete draft has no model change to undo.
        if (!editor.TryApply())
            RefreshMachineEditor(force: true);
        else if (!ReferenceEquals(previous, editor.Machine))
            Document.History.Undo();
    }

    /// <summary>Raised when inline edits begin, are applied, or are reverted.</summary>
    public event EventHandler? PendingEditsChanged;

    private ToolStripButton _removeMachine = null!;
    private MachinePreviewSession? _previewSession;
    private AnimationSourceEntry? _externalPreview;
    private bool _rebuildingMachineTree;

    private static AnimationStateMachineDefinition? MachineAt(TreeNode? node) =>
        (node?.Parent ?? node)?.Tag as AnimationStateMachineDefinition;

    private ToolStrip BuildMachineToolbar()
    {
        var bar = new PaneToolStrip("GaniStateMachinesToolbar");
        _machineSplit.Panel1.Controls.Add(_machineTree);
        bar.AddCommand("Add", ToolbarGlyphs.EditingCommand.Add, (_, _) => AddMachine(), showText: true);
        _removeMachine = bar.AddCommand("Remove", ToolbarGlyphs.EditingCommand.Remove, (_, _) =>
        {
            if (_machineTree.SelectedNode?.Tag is AnimationStateMachineDefinition && CommitMachineEdits() &&
                _machineEditor is { } editor && Document.RemoveMachine(editor.Machine))
                RefreshMachineTree();
        }, showText: true);

        _machineTree.BeforeSelect += (_, e) =>
        {
            if (!_rebuildingMachineTree && !Disposing && _machineEditor is { HasChanges: true } editor &&
                !ReferenceEquals(MachineAt(e.Node), editor.Machine))
                e.Cancel = !editor.TryApply();
        };
        NavigationSizing.Attach(_machineTree, pixels => AnimationSourceBrowser<AnimationDefinition>.CreateTreeImages(pixels, includeMachine: true));
        _machineTree.AfterSelect += (_, e) => SelectMachineNode(e.Node);
        _machineTree.NodeMouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && e.Node == _machineTree.SelectedNode)
                SelectMachineNode(e.Node);
        };
        WireMachineCycleDrop();
        RefreshMachineTree();
        return bar;
    }

    private void RefreshMachineTree(AnimationStateMachineDefinition? preferred = null, bool reloadEditor = false)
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
            string? cycle = preferred is null ? previous?.Tag as string : null;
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
                    if (preferred is null && _previewSession is { CurrentState: { } active } session &&
                        ReferenceEquals(session.Machine, previousRoot?.Tag) && root.Tag is AnimationStateMachineDefinition updated &&
                        !updated.States.Any(state => StringComparer.OrdinalIgnoreCase.Equals(state.Name, active)))
                    {
                        cycle = updated.States.FirstOrDefault(state => StringComparer.OrdinalIgnoreCase.Equals(state.Name, updated.DefaultState))?.AnimationKey;
                    }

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
        RefreshMachineEditor(force: reloadEditor);
    }

    private void UpdateMachineCommands()
    {
        var selected = _machineTree.SelectedNode;
        _removeMachine.Enabled = selected?.Tag is AnimationStateMachineDefinition &&
            (Document.Definitions.Count > 0 || Document.StateMachines.Count > 1);
    }

    private bool CommitMachineEdits() => _machineEditor?.TryApply() ?? true;

    private void RefreshMachineEditor(bool force = false)
    {
        var machine = MachineAt(_machineTree.SelectedNode);

        if (machine is null && _machineEditor is null)
        {
            _machineSplit.Panel2Collapsed = true;
            return;
        }

        var cycles = MachineCycles().Values.Select(c => c.Definition).ToArray();

        if (!force && machine is not null && _machineEditor?.Matches(machine) == true)
        {
            _machineEditor.UpdateCycles(cycles);
            return;
        }

        bool hadPending = HasPendingEdits;
        _machineEditor?.Dispose();
        _machineEditor = null;
        _machineSplit.Panel2Collapsed = machine is null;

        if (machine is not null)
        {
            _machineEditor = new MachineDefinitionEditor(machine, cycles, Document,
                () => RefreshMachineTree(reloadEditor: true), () => PendingEditsChanged?.Invoke(this, EventArgs.Empty));
            _machineSplit.Panel2.Controls.Add(_machineEditor);
            ToolingAppearance.Apply(_machineEditor);
        }

        if (hadPending)
            PendingEditsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void AddMachine()
    {
        if (!CommitMachineEdits())
            return;

        string key = "movement";

        for (int suffix = 2; Document.StateMachines.Any(m => StringComparer.OrdinalIgnoreCase.Equals(m.Key, key)); suffix++)
            key = $"movement {suffix}";

        var machine = new AnimationStateMachineDefinition
        {
            Key = key,
            DefaultState = "Idle",
            States = [new() { Name = "Idle" }]
        };
        Document.ApplyMachine(null, machine);
        RefreshMachineTree(machine);
        SelectMachineNode(_machineTree.SelectedNode);
        _machineEditor?.FocusKey();
    }

    private void SelectMachineNode(TreeNode? node, bool refresh = false)
    {
        if (_rebuildingMachineTree || IsDisposed || Disposing || _machineTree.IsDisposed || _machineTree.Disposing ||
            _preview.Parent is null || MachineAt(node) is not { } machine)
            return;

        UpdateMachineCommands();
        RefreshMachineEditor();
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
        session.CyclePaused += SelectPausedMachineCycle;
        session.Start(key);
    }

    private void SelectPausedMachineCycle(AnimationDefinition cycle)
    {
        if (IsDisposed || Disposing || ReferenceEquals(cycle, Definition) || !Document.Definitions.Contains(cycle))
            return;

        // Switch the authoring target without restarting the machine or losing its position and inputs.
        SelectDocumentMember(cycle);
        RefreshSelectedDefinition(preservePreview: true);
        SyncPlayingFrame();

        if (_machineTree.SelectedNode?.Parent?.Nodes[cycle.Key] is { } child)
        {
            _rebuildingMachineTree = true;

            try
            {
                _machineTree.SelectedNode = child;
            }
            finally
            {
                _rebuildingMachineTree = false;
            }
        }
    }

    private void EndPreviewSession(bool restoreFrames = true)
    {
        _previewedLocalCycle = null;
        if (_previewSession is null)
            return;

        _previewSession.EvaluationChanged -= UpdatePlaybackControls;
        _previewSession.CyclePaused -= SelectPausedMachineCycle;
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
