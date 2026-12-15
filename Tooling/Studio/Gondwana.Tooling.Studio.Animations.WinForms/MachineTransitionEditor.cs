using System.Globalization;
using Gondwana.Drawing.Animation;
using static Gondwana.Tooling.Studio.Animations.WinForms.MachineEditorFields;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

internal sealed class MachineTransitionEditor : UserControl
{
    private readonly ComboBox _from = Selector("From state");
    private readonly ComboBox _to = Selector("To state");
    private readonly ComboBox _timing = Selector("Transition timing");
    private readonly NumericUpDown _priority = new() { AccessibleName = "Priority", Minimum = int.MinValue, Maximum = int.MaxValue };
    private readonly DataGridView _clips;
    private readonly DataGridView _conditions;

    internal MachineTransitionEditor(AnimationTransitionDefinition edge, string[] states,
        AnimationParameterDefinition[] parameters, IEnumerable<string> oneShots, Action changed)
    {
        Dock = DockStyle.Fill;
        Choices(_from, states, edge.From);
        Choices(_to, states, edge.To);
        Choices(_timing, Enum.GetNames<AnimationTransitionTiming>(), edge.Timing.ToString());
        _priority.Value = edge.Priority;
        _clips = Grid("Transition clips", Pick("One-shot cycle", oneShots));
        _conditions = Grid("Conditions", Pick("Parameter", parameters.Select(p => p.Name)),
            Pick("Comparison", Enum.GetNames<AnimationComparison>()), MachineEditorFields.Text("Numeric value"));

        foreach (var key in edge.AnimationKeys)
            AddRow(_clips, key);

        foreach (var condition in edge.Conditions)
            AddRow(_conditions, condition.Parameter, condition.Comparison.ToString(), condition.Value?.ToString("R", CultureInfo.CurrentCulture));

        void ConfigureCondition(DataGridViewRow row)
        {
            var name = Value(row, 0);
            var parameter = parameters.FirstOrDefault(p => StringComparer.OrdinalIgnoreCase.Equals(p.Name, name));

            if (parameter is null)
                return;

            var comparisons = parameter.Kind switch
            {
                AnimationParameterKind.Boolean => new[] { AnimationComparison.IsTrue, AnimationComparison.IsFalse },
                AnimationParameterKind.Trigger => [AnimationComparison.Triggered],
                _ => [AnimationComparison.Equal, AnimationComparison.NotEqual, AnimationComparison.Less, AnimationComparison.LessOrEqual,
                    AnimationComparison.Greater, AnimationComparison.GreaterOrEqual]
            };
            var cell = (DataGridViewComboBoxCell)row.Cells[1];
            var previous = Value(row, 1);
            cell.Value = null;
            cell.Items.Clear();
            cell.Items.AddRange(comparisons.Select(c => (object)c.ToString()).ToArray());
            cell.Value = cell.Items.Contains(previous) ? previous : comparisons[0].ToString();
            row.Cells[2].ReadOnly = parameter.Kind != AnimationParameterKind.Number;

            if (row.Cells[2].ReadOnly)
                row.Cells[2].Value = null;
        }

        foreach (var row in Rows(_conditions))
            ConfigureCondition(row);

        _conditions.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_conditions.IsCurrentCellDirty && _conditions.CurrentCell is DataGridViewComboBoxCell)
                _conditions.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _conditions.CellValueChanged += (_, e) =>
        {
            if (e.ColumnIndex == 0 && e.RowIndex >= 0)
                ConfigureCondition(_conditions.Rows[e.RowIndex]);
        };

        var tabs = new TabControl { Dock = DockStyle.Fill };
        AddGridTab(tabs, _clips, "GaniTransitionClipsToolbar", allowReorder: true);
        AddGridTab(tabs, _conditions, "GaniConditionsToolbar");
        Controls.Add(tabs);
        Controls.Add(Fields(("From", _from), ("To", _to), ("Timing", _timing), ("Priority", _priority)));
        TrackGrid(_clips, changed);
        TrackGrid(_conditions, changed);
        _from.SelectedIndexChanged += (_, _) => changed();
        _to.SelectedIndexChanged += (_, _) => changed();
        _timing.SelectedIndexChanged += (_, _) => changed();
        _priority.ValueChanged += (_, _) => changed();
    }

    internal void UpdateOneShots(IEnumerable<string> keys) => UpdateCycleChoices(_clips, 0, keys);

    internal AnimationTransitionDefinition Read()
    {
        var conditions = new List<AnimationConditionDefinition>();

        foreach (var row in RowsByName(_conditions))
        {
            if (!Enum.TryParse<AnimationComparison>(Value(row, 1), out var comparison))
                throw new InvalidDataException("Choose a parameter and comparison for every condition.");

            string value = Value(row, 2);
            conditions.Add(new()
            {
                Parameter = Value(row, 0),
                Comparison = comparison,
                Value = value.Length == 0 ? null : double.Parse(value, CultureInfo.CurrentCulture)
            });
        }

        return new()
        {
            From = _from.SelectedItem as string ?? throw new InvalidDataException("Choose a source state."),
            To = _to.SelectedItem as string ?? throw new InvalidDataException("Choose a destination state."),
            Priority = (int)_priority.Value,
            Timing = Enum.Parse<AnimationTransitionTiming>((string)_timing.SelectedItem!),
            Conditions = conditions,
            AnimationKeys = Rows(_clips).Select(row => Value(row, 0)).ToList()
        };
    }
}
