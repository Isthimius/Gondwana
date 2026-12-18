using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Newtonsoft.Json;
using static Gondwana.Tooling.Studio.Animations.WinForms.MachineEditorFields;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

internal sealed class MachineDefinitionEditor : UserControl
{
    private readonly TextBox _key = new() { AccessibleName = "Machine key" };
    private readonly ComboBox _default = Selector("Default state");
    internal MachineRootNode Root { get; }
    internal TableLayoutPanel MachineFields { get; }
    private readonly ComboBox _edges = Selector("Transitions");
    private readonly ToolStripButton _addTransition;
    private readonly Panel _edgeHost = new() { Dock = DockStyle.Fill };
    private readonly TextBox _error = new()
    {
        AccessibleName = "State machine validation",
        ReadOnly = true,
        Multiline = true,
        Dock = DockStyle.Bottom,
        Height = 48,
        ScrollBars = ScrollBars.Vertical,
        Visible = false
    };
    private readonly Button _apply;
    private readonly Button _revert;
    private readonly AnimationDocument _document;
    private readonly Action _reload;
    private readonly Action _pendingChanged;
    private readonly List<AnimationTransitionDefinition> _transitions;
    private (string Key, CycleType Type)[] _cycles;
    private MachineTransitionEditor? _edgeEditor;
    private int _edgeIndex = -1;
    private bool _syncing;
    private AnimationStateMachineDefinition? _applying;
    private long _applyingRevision;
    private string _baseline;

    internal AnimationStateMachineDefinition Machine { get; private set; }
    internal bool HasChanges { get; private set; }
    internal long DraftRevision { get; private set; }
    internal string ValidationMessage => _error.Text;

    internal MachineDefinitionEditor(MachineRootNode root, AnimationStateMachineDefinition machine, IReadOnlyList<AnimationDefinition> cycles,
        AnimationDocument document, Action reload, Action pendingChanged)
    {
        Dock = DockStyle.Fill;
        Root = root;
        Machine = machine;
        _document = document;
        _reload = reload;
        _pendingChanged = pendingChanged;
        _baseline = JsonConvert.SerializeObject(machine);
        _cycles = cycles.Select(c => (c.Key, c.CycleType)).ToArray();
        _transitions = JsonConvert.DeserializeObject<List<AnimationTransitionDefinition>>(JsonConvert.SerializeObject(machine.Transitions))!;
        _key.Text = machine.Key;
        _default.DrawMode = DrawMode.OwnerDrawFixed;
        _default.DrawItem += (_, e) => ToolingAppearance.DrawComboItemWithIcon(_default, e, Root.TreeView?.ImageList, "state");
        Choices(_default, StateNames(), machine.DefaultState);
        var commands = new PaneToolStrip("GaniTransitionsToolbar");
        _addTransition = commands.AddCommand("Add transition", ToolbarGlyphs.EditingCommand.Add, (_, _) => TryAction(AddTransition));
        commands.AddCommand("Remove transition", ToolbarGlyphs.EditingCommand.Remove, (_, _) => TryAction(RemoveTransition));
        commands.AddCommand("Move up", ToolbarGlyphs.EditingCommand.Up, (_, _) => TryAction(() => MoveTransition(-1)));
        commands.AddCommand("Move down", ToolbarGlyphs.EditingCommand.Down, (_, _) => TryAction(() => MoveTransition(1)));
        var tabs = new TabControl { Dock = DockStyle.Fill };
        var edgesTab = new TabPage("Transitions");
        edgesTab.Controls.Add(_edgeHost);
        edgesTab.Controls.Add(Fields(("Transition", _edges)));
        edgesTab.Controls.Add(commands);
        commands.ShowItemToolTips = true;
        tabs.TabPages.Add(edgesTab);
        var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, AutoScrollMinSize = new Size(0, Font.Height * 22) };
        body.Controls.Add(tabs);
        MachineFields = Fields(("Machine key", _key), ("Default state", _default));
        Controls.Add(body);
        _apply = Button("Apply", () => TryApply());
        _revert = Button("Revert", reload);
        _apply.Enabled = _revert.Enabled = false;
        var footer = Bar(_apply, _revert);
        footer.Dock = DockStyle.Bottom;
        Controls.Add(_error);
        Controls.Add(footer);

        _edges.SelectedIndexChanged += (_, _) =>
        {
            if (_syncing || _edges.SelectedIndex == _edgeIndex)
                return;

            int requested = _edges.SelectedIndex;

            if (!TryAction(() =>
                {
                    StoreTransition();
                    ShowTransitions(requested);
                }))
            {
                _syncing = true;
                _edges.SelectedIndex = _edgeIndex;
                _syncing = false;
            }
        };
        _key.TextChanged += (_, _) => MarkChanged();
        _default.SelectedIndexChanged += (_, _) => MarkChanged();
        ShowTransitions(0);
    }

    internal void DefinitionsChanged()
    {
        MarkChanged();
        var stateRows = StateRows().ToArray();
        var parameterRows = ParameterRows().ToArray();

        // An incomplete rename must not erase a default state or endpoint. Wait until
        // the entire mapping is unambiguous, then update every reference together.
        if (!HasUniqueNames(stateRows) || !HasUniqueNames(parameterRows))
            return;

        var states = Renames(stateRows);
        var parameters = Renames(parameterRows);

        foreach (var edge in _transitions)
        {
            edge.From = states.GetValueOrDefault(edge.From, edge.From);
            edge.To = states.GetValueOrDefault(edge.To, edge.To);

            foreach (var condition in edge.Conditions)
                condition.Parameter = parameters.GetValueOrDefault(condition.Parameter, condition.Parameter);
        }

        string selected = _default.SelectedItem as string ?? "";
        _syncing = true;

        try
        {
            var names = StateNames();
            Choices(_default, names, states.GetValueOrDefault(selected, selected));
            _edgeEditor?.UpdateInputs(names, Parameters(), states, parameters);
            UpdateAddTransition();

            if (states.Count > 0)
            {
                for (int i = 0; i < _transitions.Count; i++)
                    _edges.Items[i] = TransitionLabel(_transitions[i]);
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    internal void RemoveParameter(MachineParameterNode node) => TryAction(() =>
    {
        StoreTransition();
        var users = _transitions.Where(edge => edge.Conditions.Any(condition =>
            StringComparer.OrdinalIgnoreCase.Equals(condition.Parameter, node.LastSyncedName)))
            .Select(edge => $"{edge.From} → {edge.To}").Distinct().ToArray();

        if (users.Length > 0)
            throw new InvalidDataException($"Remove the conditions using '{node.Text}' from these transitions first: {string.Join(", ", users)}.");

        Root.TreeView!.SelectedNode = Root.Parameters;
        node.Remove();
        DefinitionsChanged();
    });

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            MachineFields.Dispose();

        base.Dispose(disposing);
    }

    // History can replace the entire machine or modify its state list in place (a cycle drop).
    internal bool Matches(AnimationStateMachineDefinition machine) =>
        ReferenceEquals(Machine, machine) && (HasChanges || _baseline == JsonConvert.SerializeObject(machine));

    internal void UpdateCycles(IReadOnlyList<AnimationDefinition> cycles)
    {
        var choices = cycles.Select(c => (c.Key, c.CycleType)).ToArray();

        if (_cycles.SequenceEqual(choices))
            return;

        _cycles = choices;
        _syncing = true;

        try
        {
            _edgeEditor?.UpdateOneShots(OneShots());
        }
        finally
        {
            _syncing = false;
        }
    }

    private IEnumerable<string> OneShots() => _cycles.Where(c => c.Type == CycleType.Simple).Select(c => c.Key);

    internal void FocusKey()
    {
        _key.Focus();
        _key.SelectAll();
    }

    internal void MarkChanged()
    {
        if (_syncing || Disposing || IsDisposed)
            return;

        // Later keystrokes change an existing draft without raising another dirty-state transition.
        DraftRevision++;
        SetPending(true);
    }

    private void SetPending(bool pending)
    {
        if (HasChanges == pending)
            return;

        HasChanges = pending;
        _apply.Enabled = _revert.Enabled = pending;
        _pendingChanged();
    }

    internal bool TryApply(bool requireClean = false) => !HasChanges || TryAction(() =>
    {
        ApplyEdits();

        if (requireClean && HasChanges)
            throw new InvalidOperationException("The draft changed during Apply. Review the newer edits and try again.");
    });

    internal void RemoveState(MachineStateNode row)
    {
        // Keep earlier valid edits in their own undo entry. Removing an incomplete row can also repair an invalid draft.
        if (TryApply() && HasChanges)
            return;

        if (TryAction(() => ApplyEdits(row)))
            _reload();
    }

    private void ApplyEdits(MachineStateNode? removedState = null)
    {
        if (_applying is not null)
            throw new InvalidOperationException("This machine is already being applied.");

        if (_baseline != JsonConvert.SerializeObject(Machine))
            throw new InvalidOperationException("This machine changed while you were editing. Revert to load the current values.");

        StoreTransition();
        var stateRows = StateRows().ToArray();
        var result = new AnimationStateMachineDefinition
        {
            Key = _key.Text.Trim(),
            DefaultState = _default.SelectedItem as string ?? "",
            States = stateRows.Select(row => new AnimationStateDefinition
            {
                Name = row.Text,
                AnimationKey = row.CycleKey
            }).ToList(),
            Parameters = Parameters().ToList(),
            // Keep the document's undo snapshots independent of subsequent inline edits.
            Transitions = JsonConvert.DeserializeObject<List<AnimationTransitionDefinition>>(JsonConvert.SerializeObject(_transitions))!
        };

        if (removedState is null)
        {
            KeepAuthoredOrder(result.States, Machine.States, state => state.Name);
            KeepAuthoredOrder(result.Parameters, Machine.Parameters, parameter => parameter.Name);
        }
        else
        {
            if (stateRows.Length == 1)
                throw new InvalidDataException("A state machine needs at least one state. Add another state before removing this one.");

            int index = Array.IndexOf(stateRows, removedState);
            if (index < 0)
                throw new InvalidDataException("Select a state to remove.");

            string name = result.States[index].Name;
            result.States.RemoveAt(index);
            var comparer = StringComparer.OrdinalIgnoreCase;

            if (!result.States.Any(state => comparer.Equals(state.Name, name)))
            {
                result.Transitions.RemoveAll(edge => comparer.Equals(edge.From, name) || comparer.Equals(edge.To, name));

                if (comparer.Equals(result.DefaultState, name))
                    result.DefaultState = result.States[0].Name;
            }
        }

        // Only this exact draft can be accepted in place. Revert, history replay, other
        // editors and state deletion must still load their own values from the document.
        _applying = removedState is null ? result : null;
        _applyingRevision = DraftRevision;

        try
        {
            var applied = _document.ApplyMachine(Machine, result, removedState is null ? "Edit state machine" : "Remove state");

            // A no-op or a surrounding history transaction has no immediate notification.
            if (_applying is not null && !IsDisposed && _document.StateMachines.Contains(applied))
                AcceptDraft(applied);
        }
        finally
        {
            _applying = null;
        }
    }

    internal void AcceptReplacement(AnimationDocument.MachineReplacement change)
    {
        if (ReferenceEquals(change.Previous, Machine) && ReferenceEquals(change.Current, _applying))
            AcceptDraft(change.Current);
    }

    private void AcceptDraft(AnimationStateMachineDefinition applied)
    {
        _applying = null;
        Machine = applied;
        _baseline = JsonConvert.SerializeObject(applied);
        Root.Tag = applied;

        if (Root.Name != applied.Key)
            Root.Name = Root.Text = applied.Key;

        // Earlier document or preview observers can edit the controls synchronously.
        // Adopt the committed baseline without overwriting or accepting their newer draft.
        if (_applyingRevision != DraftRevision)
            return;

        _syncing = true;

        try
        {
            if (_key.Text != applied.Key)
                _key.Text = applied.Key;

            foreach (var row in Root.States.Nodes.OfType<MachineRowNode>().Concat(Root.Parameters.Nodes.OfType<MachineRowNode>()))
            {
                if (row.Name != row.Text)
                    row.Name = row.LastSyncedName = row.Text;
            }

            if (_edgeEditor is not null)
            {
                var edge = applied.Transitions[_edgeIndex];
                string label = TransitionLabel(edge);

                if (_edges.Items[_edgeIndex] as string != label)
                    _edges.Items[_edgeIndex] = label;

                _edgeEditor.NormalizeValues(edge);
            }
        }
        finally
        {
            _syncing = false;
        }

        SetPending(false);
    }

    private bool TryAction(Action action)
    {
        try
        {
            action();
            _error.Visible = false;
            return true;
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or FormatException or OverflowException or InvalidOperationException)
        {
            _error.Text = ex.Message;
            _error.Visible = true;
            return false;
        }
    }

    private IEnumerable<MachineParameterNode> ParameterRows() =>
        Root.Parameters.Nodes.OfType<MachineParameterNode>().OrderBy(row => row.Text, StringComparer.OrdinalIgnoreCase);

    private AnimationParameterDefinition[] Parameters() => ParameterRows().Select(row => new AnimationParameterDefinition
    {
        Name = row.Text,
        Kind = row.Kind
    }).ToArray();

    private static bool HasUniqueNames(MachineRowNode[] rows) =>
        rows.All(row => row.Text.Length > 0) &&
        rows.Select(row => row.Text).Distinct(StringComparer.OrdinalIgnoreCase).Count() == rows.Length;

    private static Dictionary<string, string> Renames(IEnumerable<MachineRowNode> rows)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            if (row.Text != row.LastSyncedName)
                names[row.LastSyncedName] = row.Text;

            row.LastSyncedName = row.Text;
        }

        return names;
    }

    private IEnumerable<MachineStateNode> StateRows() =>
        Root.States.Nodes.OfType<MachineStateNode>().OrderBy(row => row.Text, StringComparer.OrdinalIgnoreCase);

    private string[] StateNames() => StateRows().Select(row => row.Text).Where(name => name.Length > 0).ToArray();

    private void StoreTransition()
    {
        if (_edgeEditor is null)
            return;

        var edited = _edgeEditor.Read();
        KeepAuthoredOrder(edited.Conditions, _transitions[_edgeIndex].Conditions, condition => condition.Parameter);
        _transitions[_edgeIndex] = edited;
    }

    // The UI displays names alphabetically. A scalar edit must not silently reorder
    // untouched declarations, refresh their dropdowns or turn a no-op into history.
    private static void KeepAuthoredOrder<T>(List<T> sorted, List<T> original, Func<T, string> name)
    {
        if (sorted.Count != original.Count || sorted.Count < 2 || sorted.Select(name).SequenceEqual(original.Select(name)))
            return;

        var positions = Enumerable.Range(0, original.Count).OrderBy(i => name(original[i]), StringComparer.OrdinalIgnoreCase).ToArray();

        if (!sorted.Select(name).SequenceEqual(positions.Select(i => name(original[i]))))
            return;

        var items = sorted.ToArray();

        for (int i = 0; i < items.Length; i++)
            sorted[positions[i]] = items[i];
    }

    private (string From, string To)? FindAvailableTransition()
    {
        var comparer = StringComparer.OrdinalIgnoreCase;
        var states = StateNames();
        var defaultState = _default.SelectedItem as string;
        var destinations = _transitions.ToLookup(edge => edge.From, edge => edge.To, comparer);

        foreach (var from in states.OrderByDescending(name => comparer.Equals(name, defaultState)))
        {
            var used = destinations[from].ToHashSet(comparer);
            var to = Array.Find(states, name => !comparer.Equals(from, name) && !used.Contains(name));

            if (to is not null)
                return (from, to);
        }

        return null;
    }

    private void UpdateAddTransition()
    {
        _addTransition.Enabled = FindAvailableTransition().HasValue;
        _addTransition.ToolTipText = _addTransition.Enabled ? "Add transition" : "No unused transitions between different states.";
    }

    private void TransitionEndpointsChanged(string from, string to)
    {
        if (_syncing)
            return;

        var edge = _transitions[_edgeIndex];
        edge.From = from;
        edge.To = to;
        UpdateAddTransition();
        MarkChanged();
    }

    private void AddTransition()
    {
        StoreTransition();

        if (FindAvailableTransition() is not { } next)
            return;

        _transitions.Add(new() { From = next.From, To = next.To });
        MarkChanged();
        ShowTransitions(_transitions.Count - 1);
    }

    private void RemoveTransition()
    {
        if (_edgeIndex < 0)
            return;

        _transitions.RemoveAt(_edgeIndex);
        MarkChanged();
        ShowTransitions(_edgeIndex);
    }

    private void MoveTransition(int offset)
    {
        int target = _edgeIndex + offset;

        if (_edgeIndex < 0 || target < 0 || target >= _transitions.Count)
            return;

        StoreTransition();
        (_transitions[target], _transitions[_edgeIndex]) = (_transitions[_edgeIndex], _transitions[target]);
        MarkChanged();
        ShowTransitions(target);
    }

    private static string TransitionLabel(AnimationTransitionDefinition edge) => $"{edge.From} → {edge.To}    Priority {edge.Priority}";

    private void ShowTransitions(int index)
    {
        var states = StateNames();
        var parameters = Parameters();
        _syncing = true;

        try
        {
            _edgeEditor?.Dispose();
            _edgeEditor = null;
            _edges.Items.Clear();

            foreach (var edge in _transitions)
                _edges.Items.Add(TransitionLabel(edge));

            _edgeIndex = _edges.SelectedIndex = _transitions.Count == 0 ? -1 : Math.Clamp(index, 0, _transitions.Count - 1);

            if (_edgeIndex >= 0)
            {
                _edgeEditor = new MachineTransitionEditor(_transitions[_edgeIndex], states, parameters, OneShots(),
                    MarkChanged, TransitionEndpointsChanged, () => Root.TreeView?.ImageList);
                _edgeHost.Controls.Add(_edgeEditor);
                ToolingAppearance.Apply(_edgeEditor);
            }

            UpdateAddTransition();
        }
        finally
        {
            _syncing = false;
        }
    }
}
