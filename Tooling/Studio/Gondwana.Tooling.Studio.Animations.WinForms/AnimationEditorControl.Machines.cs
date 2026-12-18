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

    private readonly MachineStateTree _machineTree = new()
    {
        Dock = DockStyle.Fill,
        AccessibleName = "State machines",
        LabelEdit = true,
        HideSelection = false,
        ShowNodeToolTips = true,
        AllowDrop = true
    };

    private readonly Panel _machinePane = new() { Dock = DockStyle.Fill };

    private readonly SplitContainer _machineSplit = new()
    {
        Dock = DockStyle.Fill,
        Orientation = Orientation.Horizontal,
        Size = new Size(360, 640),
        FixedPanel = FixedPanel.Panel1,
        SplitterDistance = 210,
        Panel1MinSize = 40,
        Panel2MinSize = 80
    };
    private MachineDefinitionEditor? _machineEditor;
    private long _retiredDraftRevisions;

    /// <summary>Whether the inline machine editor has unapplied changes.</summary>
    public bool HasPendingEdits => _machineEditor?.HasChanges == true;

    void IPendingEditUndo.UndoPendingEdits()
    {
        if (_machineEditor is not { HasChanges: true } editor)
            return;

        var previous = editor.Machine;

        // A valid draft becomes one redoable history entry. An incomplete draft has no model change to undo.
        UndoRedoPolicy.UndoPending(Document.History, () =>
        {
            if (!editor.TryApply())
            {
                RefreshMachineTree(reloadEditor: true);
                return false;
            }

            return !HasPendingEdits && !ReferenceEquals(previous, editor.Machine);
        });
    }

    /// <summary>Raised when inline edits begin, are applied, or are reverted.</summary>
    public event EventHandler? PendingEditsChanged;

    private ToolStripButton _addMachineItem = null!;
    private ToolStripButton _removeMachineItem = null!;
    private MachinePreviewSession? _previewSession;
    private int _previewRequest;
    private AnimationSourceEntry? _externalPreview;
    private bool _rebuildingMachineTree;

    private static AnimationStateMachineDefinition? MachineAt(TreeNode? node) =>
        MachineRootNode.Of(node)?.Tag as AnimationStateMachineDefinition;

    private ToolStrip BuildMachineToolbar()
    {
        var bar = new PaneToolStrip("GaniStateMachinesToolbar") { ShowItemToolTips = true };
        _machinePane.Controls.Add(_machineSplit);
        _machineSplit.Panel1.Controls.Add(_machineTree);
        _addMachineItem = bar.AddCommand("Add machine", ToolbarGlyphs.EditingCommand.Add, (_, _) => AddMachineItem(), showText: true);
        _removeMachineItem = bar.AddCommand("Remove machine", ToolbarGlyphs.EditingCommand.Remove, (_, _) => RemoveMachineItem(), showText: true);
        _machineTree.MappingEdited += () => _machineEditor?.MarkChanged();
        _machineTree.DefinitionsEdited += () =>
        {
            _machineEditor?.DefinitionsChanged();
            UpdateMachineCommands();
        };
        _machineTree.KeyDown += (_, e) =>
        {
            if (e.KeyData == Keys.Delete && _machineTree.SelectedNode is MachineRowNode { IsEditing: false } && _removeMachineItem.Enabled)
            {
                e.SuppressKeyPress = true;
                RemoveMachineItem();
            }
        };
        _machineTree.BeforeSelect += (_, e) =>
        {
            if (_rebuildingMachineTree || Disposing)
                return;

            e.Cancel = !CommitFocusedProperties() ||
                (_machineEditor is { HasChanges: true } editor && !ReferenceEquals(MachineAt(e.Node), editor.Machine) &&
                    !editor.TryApply(requireClean: true));
        };
        NavigationSizing.Attach(_machineTree, pixels => AnimationSourceBrowser<AnimationDefinition>.CreateTreeImages(pixels, includeMachine: true));
        _machineTree.AfterSelect += (_, e) => SelectMachineNode(e.Node);
        _machineTree.NodeMouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && e.Node == _machineTree.SelectedNode)
                SelectMachineNode(e.Node);
        };
        AttachNodeMenu(_machineTree, node =>
        {
            if (node is MachineRowNode)
                return ($"Remove {node.Text}", _removeMachineItem);

            var root = MachineRootNode.Of(node);

            if (node == root?.States)
                return ("Add state", _addMachineItem);

            if (node == root?.Parameters)
                return ("Add parameter", _addMachineItem);

            return null;
        });
        WireMachineCycleDrop();
        RefreshMachineTree();
        return bar;
    }

    private enum MachineItem { Machine, State, Parameter, Clip }

    private MachineItem SelectedMachineItem()
    {
        var selected = _machineTree.SelectedNode;
        var root = MachineRootNode.Of(selected);

        if (selected is null || selected == root)
            return MachineItem.Machine;

        if (selected is MachineStateNode || selected == root?.States)
            return MachineItem.State;

        if (selected is MachineParameterNode || selected == root?.Parameters)
            return MachineItem.Parameter;

        return MachineItem.Clip;
    }

    private void AddMachineItem()
    {
        switch (SelectedMachineItem())
        {
            case MachineItem.Machine:
                AddMachine();
                break;
            case MachineItem.State when _machineEditor is { } stateEditor:
                _machineTree.AddRow(stateEditor.Root.States);
                break;
            case MachineItem.Parameter when _machineEditor is { } parameterEditor:
                _machineTree.AddRow(parameterEditor.Root.Parameters);
                break;
        }
    }

    private void RemoveMachineItem()
    {
        switch (_machineTree.SelectedNode)
        {
            case MachineStateNode state:
                _machineEditor?.RemoveState(state);
                break;
            case MachineParameterNode parameter:
                _machineEditor?.RemoveParameter(parameter);
                break;
            case MachineRootNode when CommitMachineEdits() && _machineEditor is { } editor && Document.RemoveMachine(editor.Machine):
                RefreshMachineTree();
                break;
        }
    }

    private static MachineRootNode BuildMachineRoot(AnimationStateMachineDefinition machine)
    {
        var root = new MachineRootNode(machine);

        foreach (var state in machine.States.OrderBy(state => state.Name, StringComparer.OrdinalIgnoreCase))
            root.States.Nodes.Add(new MachineStateNode(state.Name, state.AnimationKey));

        foreach (var parameter in machine.Parameters.OrderBy(parameter => parameter.Name, StringComparer.OrdinalIgnoreCase))
            root.Parameters.Nodes.Add(new MachineParameterNode(parameter.Name, parameter.Kind));

        foreach (string clip in MachineStateNode.TransitionOnlyClips(machine))
        {
            root.Nodes.Add(new TreeNode(clip)
            {
                Tag = clip,
                ImageKey = "animation",
                SelectedImageKey = "animation",
                ToolTipText = $"Transition clip: {clip}"
            });
        }

        return root;
    }

    private static bool MatchesMachineRows(MachineRootNode root, AnimationStateMachineDefinition machine) =>
        root.Text == machine.Key &&
        root.States.Nodes.OfType<MachineStateNode>().Select(row => (row.Text, row.CycleKey))
            .SequenceEqual(machine.States.OrderBy(state => state.Name, StringComparer.OrdinalIgnoreCase)
                .Select(state => (state.Name, state.AnimationKey))) &&
        root.Parameters.Nodes.OfType<MachineParameterNode>().Select(row => (row.Text, row.Kind))
            .SequenceEqual(machine.Parameters.OrderBy(parameter => parameter.Name, StringComparer.OrdinalIgnoreCase)
                .Select(parameter => (parameter.Name, parameter.Kind))) &&
        root.Nodes.Cast<TreeNode>().Select(node => node.Tag).OfType<string>()
            .SequenceEqual(MachineStateNode.TransitionOnlyClips(machine));

    private void RefreshMachineTree(AnimationStateMachineDefinition? preferred = null, bool reloadEditor = false)
    {
        var roots = _machineTree.Nodes.Cast<MachineRootNode>().ToArray();
        var previous = _machineTree.SelectedNode;
        var previousRoot = MachineRootNode.Of(previous);
        var updatedRoots = Document.StateMachines.Select(machine =>
        {
            var root = roots.FirstOrDefault(node => ReferenceEquals(node.Tag, machine));

            if (root is not null && !(reloadEditor && root == previousRoot) &&
                ((HasPendingEdits && root == _machineEditor?.Root) || MatchesMachineRows(root, machine)))
                return root;

            return BuildMachineRoot(machine);
        }).ToArray();

        if (!roots.SequenceEqual(updatedRoots))
        {
            var collapsed = roots.Where(root => !root.IsExpanded).Select(root => root.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var closedGroups = roots.SelectMany(root => new[] { root.States, root.Parameters }
                .Where(group => group.Nodes.Count > 0 && !group.IsExpanded).Select(group => (root.Name, group.Name))).ToHashSet();
            var previousMachine = MachineAt(previous);
            _rebuildingMachineTree = true;
            _machineTree.BeginUpdate();

            try
            {
                _machineTree.Nodes.Clear();
                _machineTree.Nodes.AddRange(updatedRoots);

                foreach (var root in updatedRoots)
                {
                    foreach (var group in new[] { root.States, root.Parameters })
                    {
                        if (!closedGroups.Contains((root.Name, group.Name)))
                            group.Expand();
                    }

                    if (!collapsed.Contains(root.Name))
                        root.Expand();
                }

                if (updatedRoots.Length > 0)
                {
                    var root = updatedRoots.FirstOrDefault(node => ReferenceEquals(node.Tag, preferred ?? previousMachine))
                        ?? _machineTree.Nodes[previousRoot?.Name ?? ""] as MachineRootNode
                        ?? updatedRoots[Math.Clamp(Array.IndexOf(roots, previousRoot), 0, updatedRoots.Length - 1)];
                    var updated = (AnimationStateMachineDefinition)root.Tag!;
                    TreeNode? child = null;

                    // A removed state falls back to its machine's default. Removing the whole
                    // machine selects the next gear row, even when both machines share state names.
                    bool sameMachine = StringComparer.OrdinalIgnoreCase.Equals(previousRoot?.Name, root.Name) ||
                        (_machineEditor?.Root == previousRoot && ReferenceEquals(_machineEditor?.Machine, updated));

                    if (preferred is null && sameMachine)
                    {
                        if (previous is MachineStateNode state)
                            child = MachineStateNode.Find(root, state.Text) ?? MachineStateNode.Find(root, state.Name)
                                ?? MachineStateNode.Find(root, updated.DefaultState);
                        else if (previous?.Tag is string clip)
                            child = FindCycleNode(root, clip, null);
                        else if (previous is MachineParameterNode)
                            child = root.Parameters.Nodes[previous.Name] ?? root.Parameters;
                        else if (previous == previousRoot?.Parameters)
                            child = root.Parameters;
                        else if (previous == previousRoot?.States)
                            child = root.States;
                    }

                    _machineTree.SelectedNode = child ?? root;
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

    private static TreeNode? FindCycleNode(MachineRootNode root, string key, string? state)
    {
        var active = MachineStateNode.Find(root, state);

        if (active is not null && StringComparer.OrdinalIgnoreCase.Equals(active.CycleKey, key))
            return active;

        return root.Nodes.Cast<TreeNode>().FirstOrDefault(node => node.Tag is string clip && StringComparer.OrdinalIgnoreCase.Equals(clip, key))
            ?? root.States.Nodes.OfType<MachineStateNode>().FirstOrDefault(row => StringComparer.OrdinalIgnoreCase.Equals(row.CycleKey, key));
    }

    private void UpdateMachineCommands()
    {
        var selected = _machineTree.SelectedNode;
        var item = SelectedMachineItem();
        string noun = item.ToString();
        bool hasCommand = item != MachineItem.Clip;
        SetCommand(_addMachineItem, "Add", hasCommand);
        bool removable = selected switch
        {
            MachineRootNode => Document.Definitions.Count > 0 || Document.StateMachines.Count > 1,
            MachineStateNode state => state.Parent!.Nodes.Count > 1,
            MachineParameterNode => true,
            _ => false
        };
        SetCommand(_removeMachineItem, "Remove", removable);

        void SetCommand(ToolStripButton button, string verb, bool enabled)
        {
            button.Text = hasCommand ? noun : verb;
            button.AccessibleName = button.ToolTipText = hasCommand ? $"{verb} {noun.ToLowerInvariant()}" : verb;
            button.Enabled = enabled;
        }
    }

    private bool CommitMachineEdits()
    {
        if (_machineTree.SelectedNode is { IsEditing: true } editing)
            editing.EndEdit(cancel: false);

        return _machineEditor?.TryApply(requireClean: true) ?? true;
    }

    private void RefreshMachineEditor(bool force = false)
    {
        var selected = _machineTree.SelectedNode;
        var root = MachineRootNode.Of(selected);
        var machine = root?.Tag as AnimationStateMachineDefinition;

        if (machine is null && _machineEditor is null)
        {
            _machineSplit.Panel2Collapsed = true;
            return;
        }

        var cycles = MachineCycles().Values.Select(c => c.Definition).ToArray();

        _machineTree.SetCycles(cycles.Select(cycle => cycle.Key));

        if (!force && machine is not null && _machineEditor is { } editor && editor.Root == root && editor.Matches(machine))
        {
            editor.UpdateCycles(cycles);
            return;
        }

        bool hadPending = HasPendingEdits;
        // Close approval belongs to the whole document. Replacing the pane must not let
        // an equal number of keystrokes on a different draft reuse the old approval.
        _retiredDraftRevisions += _machineEditor?.DraftRevision ?? 0;
        _machineEditor?.Dispose();
        _machineEditor = null;
        _machineSplit.Panel2Collapsed = machine is null;

        if (root is not null && machine is not null)
        {
            _machineEditor = new MachineDefinitionEditor(root, machine, cycles, Document,
                () => RefreshMachineTree(reloadEditor: true), () => PendingEditsChanged?.Invoke(this, EventArgs.Empty));
            _machinePane.Controls.Add(_machineEditor.MachineFields);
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

        var root = MachineRootNode.Of(node)!;

        if (refresh || _machineEditor?.Root != root)
            RefreshMachineEditor();

        if (!refresh && (node == root.States || node == root.Parameters || node is MachineParameterNode) &&
            ReferenceEquals(_previewSession?.Machine, machine))
            return;

        var state = node as MachineStateNode;
        var applied = state is null ? null : machine.States.FirstOrDefault(candidate =>
            StringComparer.OrdinalIgnoreCase.Equals(candidate.Name, state.Name));
        string? key = applied?.AnimationKey ?? node!.Tag as string;

        var session = _previewSession is { } active && active.MatchesMachine(machine) ? active : null;

        if (!refresh && session is not null &&
            session.SelectedCycle == key && session.SelectedState == state?.Name &&
            (state is null || StringComparer.OrdinalIgnoreCase.Equals(session.CurrentState, state.Name)) &&
            (key is null || StringComparer.OrdinalIgnoreCase.Equals(key, session.DisplayedCycle)))
            return;

        var cycles = refresh || session is null ? MachineCycles() : session.Cycles;

        if (!refresh && key is not null && cycles.TryGetValue(key, out var cycle) &&
            Document.Definitions.Contains(cycle.Definition) && !ReferenceEquals(cycle.Definition, Definition))
        {
            if (!SelectMachineCycle(cycle.Definition) || !ReferenceEquals(_machineTree.SelectedNode, node))
                return;

            // A local Apply in a selection observer can rebind this very node.
            // Resolve the applied state and mapping before finishing navigation.
            if (!ReferenceEquals(MachineAt(node), machine))
            {
                SelectMachineNode(node);
                return;
            }
        }

        if (session is not null)
        {
            session.Cycles = cycles;

            if (refresh && session.TryRefreshDisplayedCycle())
                return;

            session.Start(key, state?.Name);
        }
        else
            StartPreviewSession(machine, key, cycles, stateName: state?.Name);
    }

    private bool SelectMachineCycle(AnimationDefinition cycle)
    {
        // A document observer or credential prompt can select another preview, even
        // for the very same definition. Keep the browser current but yield playback.
        int request = ++_previewRequest;
        int? generation = _previewSession?.Generation;

        if (!CommitFocusedProperties() || !Current())
            return false;

        SelectDocumentMember(cycle);

        if (IsDisposed || Disposing || !ReferenceEquals(Definition, cycle))
            return false;

        RefreshSelectedDefinition(preservePreview: true);
        return Current() && ReferenceEquals(Definition, cycle);

        bool Current() => !IsDisposed && !Disposing && request == _previewRequest && generation == _previewSession?.Generation;
    }

    private void StartPreviewSession(AnimationStateMachineDefinition? machine, string? key,
        IReadOnlyDictionary<string, MachineCycle> cycles, AnimationSourceEntry? external = null, string? stateName = null)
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
        session.Start(key, stateName);
    }

    private void SelectPausedMachineCycle(AnimationDefinition cycle)
    {
        if (IsDisposed || Disposing || !Document.Definitions.Contains(cycle))
            return;

        // Switch the authoring target without restarting the machine or losing its position and inputs.
        if (!ReferenceEquals(cycle, Definition))
        {
            if (!SelectMachineCycle(cycle))
                return;

            SyncPlayingFrame();
        }

        if (_previewSession is { } session && ReferenceEquals(_preview.DisplayedAnimation, cycle) &&
            _machineTree.SelectedNode is { } selected && (selected is MachineStateNode || selected.Tag is string) &&
            MachineRootNode.Of(selected) is { } root && FindCycleNode(root, cycle.Key, session.CurrentState) is { } child &&
            child != _machineTree.SelectedNode)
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
        _previewRequest++;
        _previewedLocalCycle = null;

        if (_previewSession is null)
            return;

        _previewSession.EvaluationChanged -= UpdatePlaybackControls;
        _previewSession.CyclePaused -= SelectPausedMachineCycle;
        _previewSession.Dispose();
        _previewSession = null;
        _listedSheetRevision = null;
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
