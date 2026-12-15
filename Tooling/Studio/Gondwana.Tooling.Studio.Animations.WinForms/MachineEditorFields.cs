using System.ComponentModel;
using System.Globalization;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

internal static class MachineEditorFields
{
    internal static ComboBox Selector(string name) => new()
    {
        AccessibleName = name,
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 190
    };

    internal static void Choices(ComboBox box, IEnumerable<string> choices, string? current)
    {
        var values = choices.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        box.Items.Clear();
        box.Items.AddRange(values);
        box.SelectedIndex = Array.FindIndex(values, value => StringComparer.OrdinalIgnoreCase.Equals(value, current));
    }

    internal static DataGridView Grid(string name, params DataGridViewColumn[] columns)
    {
        var grid = new DataGridView
        {
            AccessibleName = name,
            Dock = DockStyle.Fill,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.CellSelect,
            MultiSelect = false,
            AllowUserToOrderColumns = false
        };
        foreach (var column in columns)
        {
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.Columns.Add(column);
        }

        return grid;
    }

    internal static DataGridViewTextBoxColumn Text(string name) => new() { HeaderText = name };

    internal static DataGridViewComboBoxColumn Pick(string name, IEnumerable<string> choices)
    {
        var column = new DataGridViewComboBoxColumn { HeaderText = name, DisplayStyle = DataGridViewComboBoxDisplayStyle.ComboBox };
        column.Items.AddRange(choices.Distinct(StringComparer.OrdinalIgnoreCase).Cast<object>().ToArray());
        return column;
    }

    internal static void AddRow(DataGridView grid, params string?[] values)
    {
        // Preserve an unresolved authored value so it can be identified and repaired.
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] is { } value && grid.Columns[i] is DataGridViewComboBoxColumn column && !column.Items.Contains(value))
                column.Items.Add(value);
        }

        grid.Rows.Add(values.Cast<object?>().ToArray());
    }

    // Keep unresolved keys visible so an existing row can still be inspected and repaired.
    internal static void UpdateCycleChoices(DataGridView grid, int columnIndex, IEnumerable<string> keys)
    {
        var authored = grid.Rows.Cast<DataGridViewRow>().Where(row => !row.IsNewRow)
            .Select(row => row.Cells[columnIndex].Value).OfType<string>();
        var column = (DataGridViewComboBoxColumn)grid.Columns[columnIndex];
        column.DataSource = keys.Concat(authored).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static IEnumerable<DataGridViewRow> Rows(DataGridView grid)
    {
        if (!grid.EndEdit())
            throw new InvalidDataException($"Finish editing {grid.AccessibleName}.");

        return grid.Rows.Cast<DataGridViewRow>().Where(row => !row.IsNewRow);
    }

    // Apply can run before WinForms has finished repositioning a recently edited row.
    internal static IEnumerable<DataGridViewRow> RowsByName(DataGridView grid) =>
        Rows(grid).OrderBy(row => Value(row, 0), StringComparer.OrdinalIgnoreCase);

    internal static string Value(DataGridViewRow row, int column) =>
        Convert.ToString(row.Cells[column].Value, CultureInfo.CurrentCulture)?.Trim() ?? "";

    internal static Button Button(string label, Action click)
    {
        var button = new Button { Text = label, AutoSize = true };
        button.Click += (_, _) => click();
        return button;
    }

    internal static FlowLayoutPanel Bar(params Control[] controls)
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(4) };
        bar.Controls.AddRange(controls);
        return bar;
    }

    internal static Label Label(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(5, 8, 3, 3) };

    internal static void AddGridTab(TabControl tabs, DataGridView grid, string toolbarName, bool allowReorder = false,
        Action<DataGridViewRow>? removeRow = null)
    {
        var tab = new TabPage(grid.AccessibleName);
        var actions = new PaneToolStrip(toolbarName) { ShowItemToolTips = true };

        if (allowReorder)
        {
            actions.AddCommand("Move up", ToolbarGlyphs.EditingCommand.Up, (_, _) => Move(-1));
            actions.AddCommand("Move down", ToolbarGlyphs.EditingCommand.Down, (_, _) => Move(1));
        }
        else
        {
            SortGridByName(grid);
        }

        void RemoveCurrentRow()
        {
            if (grid.CurrentRow is { IsNewRow: false } row)
            {
                if (removeRow is null)
                    grid.Rows.Remove(row);
                else
                    removeRow(row);
            }
        }

        if (removeRow is not null)
        {
            grid.AllowUserToDeleteRows = false;
            grid.KeyDown += (_, e) =>
            {
                if (e.KeyData == Keys.Delete && !grid.IsCurrentCellInEditMode)
                {
                    e.SuppressKeyPress = true;
                    RemoveCurrentRow();
                }
            };
        }

        actions.AddCommand("Remove", ToolbarGlyphs.EditingCommand.Remove, (_, _) => RemoveCurrentRow(), showText: true);
        tab.Controls.Add(grid);
        tab.Controls.Add(actions);
        tabs.TabPages.Add(tab);

        void Move(int offset)
        {
            if (!grid.EndEdit() || grid.CurrentRow is not { IsNewRow: false } row)
                return;

            int target = row.Index + offset;

            if (target < 0 || target >= grid.Rows.Count - 1)
                return;

            grid.Rows.Remove(row);
            grid.Rows.Insert(target, row);
            grid.CurrentCell = row.Cells[0];
        }
    }

    private static void SortGridByName(DataGridView grid)
    {
        var nameColumn = grid.Columns[0];
        nameColumn.SortMode = DataGridViewColumnSortMode.Programmatic;
        grid.SortCompare += (_, e) =>
        {
            e.SortResult = StringComparer.OrdinalIgnoreCase.Compare((e.CellValue1 as string)?.Trim(), (e.CellValue2 as string)?.Trim());
            e.Handled = true;
        };

        void Sort()
        {
            var current = grid.CurrentCell;
            grid.Sort(nameColumn, ListSortDirection.Ascending);

            if (current?.DataGridView == grid && grid.CurrentCell != current)
                grid.CurrentCell = current;
        }

        Sort();
        bool posted = false;

        // A name can be committed while WinForms is still validating or creating its row.
        void QueueSort()
        {
            if (posted || !grid.IsHandleCreated || grid.Disposing)
                return;

            posted = true;
            grid.BeginInvoke(() =>
            {
                posted = false;

                if (!grid.IsDisposed && !grid.IsCurrentCellInEditMode)
                    Sort();
            });
        }

        grid.HandleCreated += (_, _) => QueueSort();
        grid.RowsAdded += (_, _) => QueueSort();
        grid.CellEndEdit += (_, _) => QueueSort();
        grid.CellValueChanged += (_, e) =>
        {
            if (e.ColumnIndex == nameColumn.Index)
                QueueSort();
        };
    }

    internal static TableLayoutPanel Fields(params (string Label, Control Editor)[] fields)
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        foreach (var (label, editor) in fields)
        {
            int row = panel.RowCount++;
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.Controls.Add(Label(label), 0, row);
            editor.Dock = DockStyle.Fill;
            panel.Controls.Add(editor, 1, row);
        }

        return panel;
    }

    internal static void TrackGrid(DataGridView grid, Action changed)
    {
        grid.CellValueChanged += (_, _) => changed();
        grid.RowsAdded += (_, _) => changed();
        grid.RowsRemoved += (_, _) => changed();
        grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (grid.IsCurrentCellDirty)
                changed();
        };
    }
}
