using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Newtonsoft.Json;
using static Gondwana.Tooling.Studio.Animations.WinForms.MachineEditorFields;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

internal sealed class MachineEditorDialog : Form
{
    private readonly TextBox _key = new() { AccessibleName = "Machine key", Width = 210 };
    private readonly ComboBox _default = Selector("Default state");
    private readonly DataGridView _states;
    private readonly DataGridView _parameters;
    private readonly ListBox _edges = new() { Dock = DockStyle.Fill, AccessibleName = "Transitions" };
    private readonly List<AnimationTransitionDefinition> _transitions;
    private readonly string[] _oneShots;

    internal MachineEditorDialog(AnimationStateMachineDefinition machine, IReadOnlyList<AnimationDefinition> cycles,
        Action<AnimationStateMachineDefinition> apply)
    {
        Text = "Edit state machine";
        Size = new Size(800, 530);
        _key.Text = machine.Key;
        _oneShots = cycles.Where(c => c.CycleType == CycleType.Simple).Select(c => c.Key).ToArray();
        _states = Grid("States", MachineEditorFields.Text("State"), Pick("Cycle (optional)", cycles.Select(c => c.Key).Prepend("")));
        foreach (var state in machine.States)
        {
            AddRow(_states, state.Name, state.AnimationKey);
            _states.Rows[_states.Rows.Count - 2].Tag = state.Name;
        }

        _parameters = Grid("Parameters", MachineEditorFields.Text("Parameter"), Pick("Type", Enum.GetNames<AnimationParameterKind>()));
        foreach (var parameter in machine.Parameters)
        {
            AddRow(_parameters, parameter.Name, parameter.Kind.ToString());
            _parameters.Rows[_parameters.Rows.Count - 2].Tag = parameter.Name;
        }

        _transitions = JsonConvert.DeserializeObject<List<AnimationTransitionDefinition>>(
            JsonConvert.SerializeObject(machine.Transitions))!;
        Choices(_default, machine.States.Select(s => s.Name), machine.DefaultState);
        _default.DropDown += (_, _) => SyncNames();
        var tabs = new TabControl { Dock = DockStyle.Fill };
        AddGridTab(tabs, _states);
        AddGridTab(tabs, _parameters);
        var edges = new TabPage("Transitions");
        edges.Controls.Add(_edges);
        edges.Controls.Add(Bar(Button("Add…", () => EditTransition(true)), Button("Edit…", () => EditTransition(false)),
            Button("Remove", () =>
            {
                int index = _edges.SelectedIndex;
                if (index >= 0)
                {
                    _transitions.RemoveAt(index);
                    RefreshEdges(index);
                }
            }), Button("Move up", () => MoveEdge(-1)), Button("Move down", () => MoveEdge(1))));
        tabs.TabPages.Add(edges);
        tabs.SelectedIndexChanged += (_, _) => SyncNames();
        _edges.DoubleClick += (_, _) => EditTransition(false);
        Controls.Add(tabs);
        Controls.Add(Bar(Label("Machine key"), _key, Label("Default state"), _default));
        RefreshEdges(0);
        Finish(this, () =>
        {
            SyncNames();
            var result = new AnimationStateMachineDefinition
            {
                Key = _key.Text.Trim(),
                DefaultState = _default.SelectedItem as string ?? "",
                States = Rows(_states).Select(row => new AnimationStateDefinition
                {
                    Name = Value(row, 0),
                    AnimationKey = Value(row, 1) is { Length: > 0 } cycle ? cycle : null
                }).ToList(),
                Parameters = Parameters().ToList(),
                Transitions = _transitions
            };
            apply(result);
            return true;
        });
    }

    private AnimationParameterDefinition[] Parameters() => Rows(_parameters).Select(row =>
        new AnimationParameterDefinition
        {
            Name = Value(row, 0),
            Kind = Enum.TryParse<AnimationParameterKind>(Value(row, 1), out var kind)
                ? kind : throw new InvalidDataException("Choose a type for every parameter.")
        }).ToArray();

    private static Dictionary<string, string> Renames(DataGridView grid)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var rows = Rows(grid).ToArray();
        // Keep references intact while the author is midway through editing a duplicate or empty name.
        if (rows.Any(row => Value(row, 0).Length == 0) ||
            rows.Select(row => Value(row, 0)).Distinct(StringComparer.OrdinalIgnoreCase).Count() != rows.Length)
            return names;

        foreach (var row in rows)
        {
            var name = Value(row, 0);
            if (row.Tag is string old && old != name)
                names[old] = name;

            row.Tag = name;
        }

        return names;
    }

    private void SyncNames()
    {
        var states = Renames(_states);
        var parameters = Renames(_parameters);
        foreach (var edge in _transitions)
        {
            edge.From = states.GetValueOrDefault(edge.From, edge.From);
            edge.To = states.GetValueOrDefault(edge.To, edge.To);
            foreach (var condition in edge.Conditions)
                condition.Parameter = parameters.GetValueOrDefault(condition.Parameter, condition.Parameter);
        }

        string selected = _default.SelectedItem as string ?? "";
        Choices(_default, Rows(_states).Select(row => Value(row, 0)).Where(name => name.Length > 0),
            states.GetValueOrDefault(selected, selected));
        RefreshEdges(_edges.SelectedIndex);
    }

    private void EditTransition(bool add)
    {
        int index = _edges.SelectedIndex;
        if (!add && index < 0)
            return;

        try
        {
            SyncNames();
            using var dialog = new MachineTransitionDialog(add ? new() : _transitions[index],
                Rows(_states).Select(row => Value(row, 0)).Where(name => name.Length > 0).ToArray(), Parameters(), _oneShots);
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;

            if (add)
                _transitions.Add(dialog.Result!);
            else
                _transitions[index] = dialog.Result!;
            RefreshEdges(add ? _transitions.Count - 1 : index);
        }
        catch (InvalidDataException ex)
        {
            ThemedMessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void MoveEdge(int offset)
    {
        int index = _edges.SelectedIndex;
        int target = index + offset;
        if (index < 0 || target < 0 || target >= _transitions.Count)
            return;

        (_transitions[target], _transitions[index]) = (_transitions[index], _transitions[target]);
        RefreshEdges(target);
    }

    private void RefreshEdges(int index)
    {
        _edges.Items.Clear();
        foreach (var edge in _transitions)
            _edges.Items.Add($"{edge.From} → {edge.To}    Priority {edge.Priority}    {edge.AnimationKeys.Count} clips    {edge.Conditions.Count} conditions");
        if (_edges.Items.Count > 0)
            _edges.SelectedIndex = Math.Clamp(index, 0, _edges.Items.Count - 1);
    }
}
