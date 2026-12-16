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

    /// <summary>Whether the inline machine editor has unapplied changes.</summary>
    public bool HasPendingEdits => _machineEditor?.HasChanges == true;

    void IPendingEditUndo.UndoPendingEdits()
    {
        if (_machineEditor is not { HasChanges: true } editor)
            return;

        var previous = editor.Machine;

        // A valid draft becomes one redoable history entry. An incomplete draft has no model change to undo.
        if (!editor.TryApply())
            RefreshMachineTree(reloadEditor: true);
        else if (!ReferenceEquals(previous, editor.Machine))
            Document.History.Undo();
    }

    /// <summary>Raised when inline edits begin, are applied, or are reverted.</summary>
    public event EventHandler? PendingEditsChanged;

    private ToolStripButton _removeMachine = null!;
    private ToolStripButton _addState = null!;
    private ToolStripButton _removeState = null!;
    private ToolStripButton _addParameter = null!;
    private ToolStripButton _removeParameter = null!;
    private MachinePreviewSession? _previewSession;
    private AnimationSourceEntry? _externalPreview;
    private bool _rebuildingMachineTree;

    private static AnimationStateMachineDefinition? MachineAt(TreeNode? node) =>
        MachineRootNode.Of(node)?.Tag as AnimationStateMachineDefinition;

    private ToolStrip BuildMachineToolbar()
    {
        var bar = new PaneToolStrip("GaniStateMachinesToolbar") { ShowItemToolTips = true };
        _machinePane.Controls.Add(_machineSplit);
        _machineSplit.Panel1.Controls.Add(_machineTree);
        _machineSplit.Panel1.Controls.Add(BuildMachineColumnHeaders());

        ToolStripButton Command(string label, string action, ToolbarGlyphs.EditingCommand glyph, Action click)
        {
            var button = bar.AddCommand(action, glyph, (_, _) => click(), showText: true);
            button.Text = label;
            return button;
        }

        Command("Machine", "Add machine", ToolbarGlyphs.EditingCommand.Add, AddMachine);
        _removeMachine = Command("Machine", "Remove machine", ToolbarGlyphs.EditingCommand.Remove, RemoveSelectedMachine);
        bar.Items.Add(new ToolStripSeparator());
        _addState = Command("State", "Add state", ToolbarGlyphs.EditingCommand.Add, () =>
        {
            if (_machineEditor is { } editor)
                _machineTree.AddState(editor.Root.States);
        });
        _removeState = Command("State", "Remove state", ToolbarGlyphs.EditingCommand.Remove, RemoveSelectedState);
        bar.Items.Add(new ToolStripSeparator());
        _addParameter = Command("Parameter", "Add parameter", ToolbarGlyphs.EditingCommand.Add, () => _machineEditor?.AddParameter());
        _removeParameter = Command("Parameter", "Remove parameter", ToolbarGlyphs.EditingCommand.Remove, RemoveSelectedParameter);
        _machineTree.StateEdited += () => _machineEditor?.MarkChanged();
        _machineTree.KeyDown += (_, e) =>
        {
            if (e.KeyData == Keys.Delete && _machineTree.SelectedNode is MachineStateNode { IsEditing: false })
            {
                e.SuppressKeyPress = true;
                RemoveSelectedState();
            }
            else if (e.KeyData == Keys.Delete && _machineTree.SelectedNode is MachineParameterNode)
            {
                e.SuppressKeyPress = true;
                RemoveSelectedParameter();
            }
        };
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

    private SplitContainer BuildMachineColumnHeaders()
    {
        var columns = new SplitContainer
        {
            AccessibleName = "State column width",
            AccessibleDescription = "Drag the divider between State and Cycle to resize the columns.",
            Dock = DockStyle.Top,
            Orientation = Orientation.Vertical,
            Size = new Size(360, 24),
            SplitterWidth = 6,
            SplitterDistance = 177,
            Panel1MinSize = 40,
            Panel2MinSize = 64
        };
        columns.Panel1.Controls.Add(Heading("State"));
        columns.Panel2.Controls.Add(Heading("Cycle (optional)"));
        columns.Panel2.LocationChanged += (_, _) => _machineTree.SetCycleColumnLeft(columns.Panel2.Left);
        _machineTree.SetCycleColumnLeft(columns.Panel2.Left);
        columns.FontChanged += (_, _) => SizeHeadings();
        columns.DpiChangedAfterParent += (_, _) => SizeHeadings();
        SizeHeadings();
        columns.Paint += (_, e) =>
        {
            var divider = columns.SplitterRectangle;
            int x = divider.Left + divider.Width / 2;
            using var pen = new Pen(ToolingAppearance.Palette.Border);
            e.Graphics.DrawLine(pen, x, divider.Top, x, divider.Bottom);
        };
        return columns;

        void SizeHeadings() => columns.Height = columns.Font.Height + columns.LogicalToDeviceUnits(6);

        static Label Heading(string text) => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(3, 0, 0, 0)
        };
    }

    private void RemoveSelectedState()
    {
        if (_machineTree.SelectedNode is MachineStateNode state)
            _machineEditor?.RemoveState(state);
    }

    private void RemoveSelectedMachine()
    {
        if (_machineTree.SelectedNode?.Tag is AnimationStateMachineDefinition && CommitMachineEdits() &&
            _machineEditor is { } editor && Document.RemoveMachine(editor.Machine))
            RefreshMachineTree();
    }

    private void RemoveSelectedParameter()
    {
        if (_machineTree.SelectedNode is MachineParameterNode parameter)
            _machineEditor?.RemoveParameter(parameter);
    }

    private static MachineRootNode BuildMachineRoot(AnimationStateMachineDefinition machine)
    {
        var root = new MachineRootNode(machine);

        foreach (var state in machine.States.OrderBy(state => state.Name, StringComparer.OrdinalIgnoreCase))
            root.States.Nodes.Add(new MachineStateNode(state.Name, state.AnimationKey));

        foreach (var parameter in machine.Parameters.OrderBy(parameter => parameter.Name, StringComparer.OrdinalIgnoreCase))
            root.Parameters.Nodes.Add(new MachineParameterNode(parameter.Name, parameter.Kind.ToString()));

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
                .Select(parameter => (parameter.Name, parameter.Kind.ToString()))) &&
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
        _addState.Enabled = MachineAt(selected) is not null;
        _removeState.Enabled = selected is MachineStateNode;
        _addParameter.Enabled = _addState.Enabled;
        _removeParameter.Enabled = selected is MachineParameterNode;
        _removeMachine.Enabled = selected?.Tag is AnimationStateMachineDefinition &&
            (Document.Definitions.Count > 0 || Document.StateMachines.Count > 1);
    }

    private bool CommitMachineEdits()
    {
        if (_machineTree.SelectedNode is { IsEditing: true } editing)
            editing.EndEdit(cancel: false);

        return _machineEditor?.TryApply() ?? true;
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

            if (selected == root.Parameters || selected?.Parent == root.Parameters)
                _machineEditor.ShowParameter(selected as MachineParameterNode);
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

        if (_machineEditor?.SyncingParameterNodes == true)
            return;

        var root = MachineRootNode.Of(node)!;

        if (refresh || _machineEditor?.Root != root)
            RefreshMachineEditor();

        if (node == root.Parameters || node?.Parent == root.Parameters)
        {
            if (!refresh)
                _machineEditor?.ShowParameter(node as MachineParameterNode);

            if (!refresh && ReferenceEquals(_previewSession?.Machine, machine))
                return;
        }

        if (!refresh && node == root.States && ReferenceEquals(_previewSession?.Machine, machine))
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
            SelectDocumentMember(cycle.Definition);
            RefreshSelectedDefinition(preservePreview: true);
        }

        if (session is not null)
        {
            session.Cycles = cycles;
            session.Start(key, state?.Name);
        }
        else
            StartPreviewSession(machine, key, cycles, stateName: state?.Name);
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
            SelectDocumentMember(cycle);
            RefreshSelectedDefinition(preservePreview: true);
            SyncPlayingFrame();
        }

        if (_machineTree.SelectedNode is { } selected && (selected is MachineStateNode || selected.Tag is string) &&
            MachineRootNode.Of(selected) is { } root && FindCycleNode(root, cycle.Key, _previewSession?.CurrentState) is { } child &&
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
