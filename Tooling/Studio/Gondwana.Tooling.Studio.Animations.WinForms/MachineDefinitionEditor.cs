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
    internal TreeNode Root { get; }
    internal TableLayoutPanel MachineFields { get; }
    private readonly DataGridView _parameters;
    private readonly ComboBox _edges = Selector("Transitions");
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly TabPage _edgesTab = new("Transitions");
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
    private string _baseline;

    internal AnimationStateMachineDefinition Machine { get; private set; }
    internal bool HasChanges { get; private set; }

    internal MachineDefinitionEditor(TreeNode root, AnimationStateMachineDefinition machine, IReadOnlyList<AnimationDefinition> cycles,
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
        _parameters = Grid("Parameters", MachineEditorFields.Text("Parameter"), Pick("Type", Enum.GetNames<AnimationParameterKind>()));

        foreach (var parameter in machine.Parameters)
        {
            AddRow(_parameters, parameter.Name, parameter.Kind.ToString());
            _parameters.Rows[_parameters.Rows.Count - 2].Tag = parameter.Name;
        }

        Choices(_default, StateNames(), machine.DefaultState);
        AddGridTab(_tabs, _parameters, "GaniParametersToolbar");
        var commands = new PaneToolStrip("GaniTransitionsToolbar");
        commands.AddCommand("Add transition", ToolbarGlyphs.EditingCommand.Add, (_, _) => TryAction(AddTransition));
        commands.AddCommand("Remove transition", ToolbarGlyphs.EditingCommand.Remove, (_, _) => TryAction(RemoveTransition));
        commands.AddCommand("Move up", ToolbarGlyphs.EditingCommand.Up, (_, _) => TryAction(() => MoveTransition(-1)));
        commands.AddCommand("Move down", ToolbarGlyphs.EditingCommand.Down, (_, _) => TryAction(() => MoveTransition(1)));
        _edgesTab.Controls.Add(_edgeHost);
        _edgesTab.Controls.Add(Fields(("Transition", _edges)));
        _edgesTab.Controls.Add(commands);
        commands.ShowItemToolTips = true;
        _tabs.TabPages.Add(_edgesTab);
        var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, AutoScrollMinSize = new Size(0, Font.Height * 22) };
        body.Controls.Add(_tabs);
        MachineFields = Fields(("Machine key", _key), ("Default state", _default));
        Controls.Add(body);
        _apply = Button("Apply", () => TryApply());
        _revert = Button("Revert", reload);
        _apply.Enabled = _revert.Enabled = false;
        var footer = Bar(_apply, _revert);
        footer.Dock = DockStyle.Bottom;
        Controls.Add(_error);
        Controls.Add(footer);

        _tabs.Deselecting += (_, e) =>
        {
            if (e.TabPage == _edgesTab)
                e.Cancel = !TryAction(StoreTransition);
        };
        _tabs.Selecting += (_, e) =>
        {
            if (e.TabPage == _edgesTab)
                e.Cancel = !TryAction(() =>
                {
                    SyncNames();
                    ShowTransitions(_edgeIndex);
                });
        };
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
        _default.DropDown += (_, _) => TryAction(() =>
        {
            if (_tabs.SelectedTab == _edgesTab)
                StoreTransition();

            SyncNames();

            if (_tabs.SelectedTab == _edgesTab)
                ShowTransitions(_edgeIndex);
        });
        _key.TextChanged += (_, _) => MarkChanged();
        _default.SelectedIndexChanged += (_, _) => MarkChanged();
        TrackGrid(_parameters, MarkChanged);
    }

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
        if (!_syncing && !Disposing && !IsDisposed)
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

    internal bool TryApply() => !HasChanges || TryAction(() => ApplyEdits());

    internal void RemoveState(MachineStateNode row)
    {
        // Keep earlier valid edits in their own undo entry. Removing an incomplete row can also repair an invalid draft.
        if (HasChanges)
            TryApply();

        if (TryAction(() => ApplyEdits(row)))
            _reload();
    }

    private void ApplyEdits(MachineStateNode? removedState = null)
    {
        if (_baseline != JsonConvert.SerializeObject(Machine))
            throw new InvalidOperationException("This machine changed while you were editing. Revert to load the current values.");

        if (_tabs.SelectedTab == _edgesTab)
            StoreTransition();

        SyncNames();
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
        if (removedState is not null)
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

        Machine = _document.ApplyMachine(Machine, result, removedState is null ? "Edit state machine" : "Remove state");
        _key.Text = Machine.Key;
        _baseline = JsonConvert.SerializeObject(Machine);
        SetPending(false);

        if (_tabs.SelectedTab == _edgesTab)
            ShowTransitions(_edgeIndex);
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

    private AnimationParameterDefinition[] Parameters() => RowsByName(_parameters).Select(row =>
        new AnimationParameterDefinition
        {
            Name = Value(row, 0),
            Kind = Enum.TryParse<AnimationParameterKind>(Value(row, 1), out var kind)
                ? kind : throw new InvalidDataException("Choose a type for every parameter.")
        }).ToArray();

    private static Dictionary<string, string> Renames<T>(IEnumerable<T> source, Func<T, string> nameOf,
        Func<T, string?> previousName, Action<T, string> remember)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var rows = source.Select(row => (Row: row, Name: nameOf(row))).ToArray();

        if (rows.Any(row => row.Name.Length == 0) ||
            rows.Select(row => row.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != rows.Length)
            return names;

        foreach (var row in rows)
        {
            if (previousName(row.Row) is { Length: > 0 } old && old != row.Name)
                names[old] = row.Name;

            remember(row.Row, row.Name);
        }

        return names;
    }

    private void SyncNames()
    {
        var states = Renames(StateRows(), row => row.Text, row => row.LastSyncedName, (row, name) => row.LastSyncedName = name);
        var parameters = Renames(Rows(_parameters), row => Value(row, 0), row => row.Tag as string, (row, name) => row.Tag = name);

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
            Choices(_default, StateNames(), states.GetValueOrDefault(selected, selected));
        }
        finally
        {
            _syncing = false;
        }
    }

    private IEnumerable<MachineStateNode> StateRows() =>
        Root.Nodes.OfType<MachineStateNode>().OrderBy(row => row.Text, StringComparer.OrdinalIgnoreCase);

    private string[] StateNames() => StateRows().Select(row => row.Text).Where(name => name.Length > 0).ToArray();

    private void StoreTransition()
    {
        if (_edgeEditor is not null)
            _transitions[_edgeIndex] = _edgeEditor.Read();
    }

    private void AddTransition()
    {
        StoreTransition();
        var states = StateNames();
        string from = _default.SelectedItem as string ?? states.FirstOrDefault() ?? "";
        _transitions.Add(new() { From = from, To = states.FirstOrDefault(s => s != from) ?? from });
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
                _edges.Items.Add($"{edge.From} → {edge.To}    Priority {edge.Priority}");

            _edgeIndex = _edges.SelectedIndex = _transitions.Count == 0 ? -1 : Math.Clamp(index, 0, _transitions.Count - 1);

            if (_edgeIndex >= 0)
            {
                _edgeEditor = new MachineTransitionEditor(_transitions[_edgeIndex], states, parameters, OneShots(), MarkChanged);
                _edgeHost.Controls.Add(_edgeEditor);
                ToolingAppearance.Apply(_edgeEditor);
            }
        }
        finally
        {
            _syncing = false;
        }
    }
}
