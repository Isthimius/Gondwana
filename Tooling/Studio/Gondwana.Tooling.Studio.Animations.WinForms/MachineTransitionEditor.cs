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
    private AnimationParameterDefinition[] _parameters;
    private bool _updatingInputs;

    internal MachineTransitionEditor(AnimationTransitionDefinition edge, string[] states,
        AnimationParameterDefinition[] parameters, IEnumerable<string> oneShots, Action changed,
        Action<string, string> endpointsChanged, Func<ImageList?> images)
    {
        _parameters = parameters;
        Dock = DockStyle.Fill;
        Choices(_from, states, edge.From);
        Choices(_to, states, edge.To);
        Choices(_timing, Enum.GetNames<AnimationTransitionTiming>(), edge.Timing.ToString());
        _priority.Value = edge.Priority;
        _clips = Grid("Transition clips", Pick("One-shot cycle", oneShots));
        _conditions = Grid("Conditions", Pick("Parameter", parameters.Select(p => p.Name)),
            Pick("Comparison", Enum.GetNames<AnimationComparison>()), MachineEditorFields.Text("Numeric value"));
        ShowParameterIcons(images);

        foreach (var key in edge.AnimationKeys)
            AddRow(_clips, key);

        foreach (var condition in edge.Conditions)
            AddRow(_conditions, condition.Parameter, condition.Comparison.ToString(), condition.Value?.ToString("R", CultureInfo.CurrentCulture));

        foreach (var row in Rows(_conditions))
            ConfigureCondition(row);

        _conditions.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_conditions.IsCurrentCellDirty && _conditions.CurrentCell is DataGridViewComboBoxCell)
                _conditions.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _conditions.CellValueChanged += (_, e) =>
        {
            if (!_updatingInputs && e.ColumnIndex == 0 && e.RowIndex >= 0)
                ConfigureCondition(_conditions.Rows[e.RowIndex]);
        };

        var tabs = new TabControl { Dock = DockStyle.Fill };
        AddGridTab(tabs, _clips, "GaniTransitionClipsToolbar", allowReorder: true);
        AddGridTab(tabs, _conditions, "GaniConditionsToolbar");
        Controls.Add(tabs);
        Controls.Add(Fields(("From", _from), ("To", _to), ("Timing", _timing), ("Priority", _priority)));
        TrackGrid(_clips, changed);
        TrackGrid(_conditions, changed);
        _from.SelectedIndexChanged += ChangeEndpoints;
        _to.SelectedIndexChanged += ChangeEndpoints;
        _timing.SelectedIndexChanged += (_, _) => changed();
        _priority.ValueChanged += (_, _) => changed();

        void ChangeEndpoints(object? sender, EventArgs e)
        {
            if (_from.SelectedItem is string from && _to.SelectedItem is string to)
                endpointsChanged(from, to);
        }
    }

    private void ConfigureCondition(DataGridViewRow row)
    {
        var name = Value(row, 0);
        var parameter = _parameters.FirstOrDefault(p => StringComparer.OrdinalIgnoreCase.Equals(p.Name, name));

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

    internal void UpdateInputs(string[] states, AnimationParameterDefinition[] parameters,
        Dictionary<string, string> stateRenames, Dictionary<string, string> parameterRenames)
    {
        if (stateRenames.Count > 0 || !_from.Items.Cast<string>().SequenceEqual(states))
        {
            UpdateState(_from);
            UpdateState(_to);
        }

        if (parameterRenames.Count == 0 && _parameters.Select(p => (p.Name, p.Kind)).SequenceEqual(parameters.Select(p => (p.Name, p.Kind))))
            return;

        var previous = _parameters;
        _parameters = parameters;
        var rows = Rows(_conditions).ToArray();
        var column = (DataGridViewComboBoxColumn)_conditions.Columns[0];
        var names = parameters.Select(p => p.Name).ToArray();
        bool namesChanged = !previous.Select(p => p.Name).SequenceEqual(names);
        bool renamedCondition = false;
        _updatingInputs = true;

        try
        {
            // Keep both sides of a rename selectable while existing cells move to the new name.
            if (parameterRenames.Count > 0)
                column.DataSource = names.Concat(rows.Select(row => Value(row, 0))).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

            foreach (var row in rows)
            {
                string authored = Value(row, 0);
                string name = parameterRenames.GetValueOrDefault(authored, authored);

                if (name != authored)
                {
                    row.Cells[0].Value = name;
                    renamedCondition = true;
                }

                var old = previous.FirstOrDefault(p => StringComparer.OrdinalIgnoreCase.Equals(p.Name, authored));
                var current = parameters.FirstOrDefault(p => StringComparer.OrdinalIgnoreCase.Equals(p.Name, name));

                if (old?.Kind != current?.Kind)
                    ConfigureCondition(row);
            }

            if (namesChanged || renamedCondition)
                column.DataSource = names.Concat(rows.Select(row => Value(row, 0))).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

            // The Conditions tab can be hidden and have no handle to process a deferred sort.
            if (renamedCondition)
                SortRowsByName(_conditions);
        }
        finally
        {
            _updatingInputs = false;
        }

        void UpdateState(ComboBox box)
        {
            string value = box.SelectedItem as string ?? "";
            Choices(box, states, stateRenames.GetValueOrDefault(value, value));
        }
    }

    private void ShowParameterIcons(Func<ImageList?> images)
    {
        var column = _conditions.Columns[0];
        void SizeIcon() => column.DefaultCellStyle.Padding = new Padding(_conditions.LogicalToDeviceUnits(20), 0, 0, 0);
        SizeIcon();
        _conditions.DpiChangedAfterParent += (_, _) => SizeIcon();
        _conditions.CellPainting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex != column.Index || e.Value is not string { Length: > 0 } ||
                (_conditions.IsCurrentCellInEditMode && _conditions.CurrentCellAddress == new Point(e.ColumnIndex, e.RowIndex)) ||
                images() is not { } list || e.Graphics is null)
                return;

            int index = list.Images.IndexOfKey("parameter");

            if (index < 0)
                return;

            e.Paint(e.ClipBounds, e.PaintParts);
            int size = Math.Min(column.DefaultCellStyle.Padding.Left - 4, e.CellBounds.Height - 4);

            if (size > 0)
                list.Draw(e.Graphics, e.CellBounds.Left + 2, e.CellBounds.Top + (e.CellBounds.Height - size) / 2, size, size, index);

            e.Handled = true;
        };
        _conditions.EditingControlShowing += (_, e) =>
        {
            if (e.Control is not ComboBox box)
                return;

            // WinForms can reuse the same editor for the Parameter and Comparison columns.
            box.DrawMode = DrawMode.OwnerDrawFixed;
            box.DrawItem -= DrawItem;
            box.DrawItem += DrawItem;
        };

        void DrawItem(object? sender, DrawItemEventArgs e) => ToolingAppearance.DrawComboItemWithIcon(
            (ComboBox)sender!, e, images(), _conditions.CurrentCell?.ColumnIndex == column.Index ? "parameter" : null);
    }

    internal void UpdateOneShots(IEnumerable<string> keys) => UpdateCycleChoices(_clips, 0, keys);

    internal void NormalizeValues(AnimationTransitionDefinition applied)
    {
        var conditions = applied.Conditions.OrderBy(condition => condition.Parameter, StringComparer.OrdinalIgnoreCase);

        foreach (var (row, condition) in RowsByName(_conditions).Zip(conditions))
        {
            var cell = row.Cells[2];
            string? normalized = condition.Value?.ToString("R", CultureInfo.CurrentCulture);

            if (!Equals(cell.Value, normalized))
                cell.Value = normalized;
        }
    }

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
