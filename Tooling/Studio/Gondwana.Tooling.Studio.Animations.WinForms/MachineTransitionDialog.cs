using System.Globalization;
using Gondwana.Drawing.Animation;
using static Gondwana.Tooling.Studio.Animations.WinForms.MachineEditorFields;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

internal sealed class MachineTransitionDialog : Form
{
    internal AnimationTransitionDefinition? Result { get; private set; }

    internal MachineTransitionDialog(AnimationTransitionDefinition edge, string[] states,
        AnimationParameterDefinition[] parameters, IEnumerable<string> oneShots)
    {
        Text = "State transition";
        Size = new Size(740, 460);
        var from = Selector("From state");
        var to = Selector("To state");
        Choices(from, states, edge.From);
        Choices(to, states, edge.To);
        var priority = new NumericUpDown { AccessibleName = "Priority", Minimum = int.MinValue, Maximum = int.MaxValue, Value = edge.Priority };
        var timing = Selector("Transition timing");
        Choices(timing, Enum.GetNames<AnimationTransitionTiming>(), edge.Timing.ToString());
        var clips = Grid("Transition clips", Pick("One-shot cycle", oneShots));

        foreach (var key in edge.AnimationKeys)
            AddRow(clips, key);

        var conditions = Grid("Conditions", Pick("Parameter", parameters.Select(p => p.Name)),
            Pick("Comparison", Enum.GetNames<AnimationComparison>()), TextColumn());
        foreach (var item in edge.Conditions)
            AddRow(conditions, item.Parameter, item.Comparison.ToString(), item.Value?.ToString("R", CultureInfo.CurrentCulture));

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

        conditions.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (conditions.IsCurrentCellDirty && conditions.CurrentCell is DataGridViewComboBoxCell)
                conditions.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        conditions.CellValueChanged += (_, e) =>
        {
            if (e.ColumnIndex == 0 && e.RowIndex >= 0)
                ConfigureCondition(conditions.Rows[e.RowIndex]);
        };

        foreach (var row in Rows(conditions))
            ConfigureCondition(row);

        var tabs = new TabControl { Dock = DockStyle.Fill };
        AddGridTab(tabs, clips);
        AddGridTab(tabs, conditions);
        Controls.Add(tabs);
        Controls.Add(Bar(Label("From"), from, Label("To"), to, Label("Priority"), priority, Label("Timing"), timing));
        Finish(this, () =>
        {
            var list = new List<AnimationConditionDefinition>();
            foreach (var row in Rows(conditions))
            {
                if (!Enum.TryParse<AnimationComparison>(Value(row, 1), out var comparison))
                    throw new InvalidDataException("Choose a parameter and comparison for every condition.");

                string value = Value(row, 2);
                list.Add(new()
                {
                    Parameter = Value(row, 0),
                    Comparison = comparison,
                    Value = value.Length == 0 ? null : double.Parse(value, CultureInfo.CurrentCulture)
                });
            }

            Result = new()
            {
                From = from.SelectedItem as string ?? throw new InvalidDataException("Choose a source state."),
                To = to.SelectedItem as string ?? throw new InvalidDataException("Choose a destination state."),
                Priority = (int)priority.Value,
                Timing = Enum.Parse<AnimationTransitionTiming>((string)timing.SelectedItem!),
                Conditions = list,
                AnimationKeys = Rows(clips).Select(row => Value(row, 0)).ToList()
            };
            return true;
        });
    }

    private static DataGridViewTextBoxColumn TextColumn() => MachineEditorFields.Text("Numeric value");
}
