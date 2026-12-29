using System.Globalization;
using Gondwana.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

public sealed partial class AssetEditorControl
{
    private readonly Dictionary<(AssetTypes, ToolbarGlyphs.EditingCommand?), Bitmap> _assetIcons = [];
    private readonly HashSet<(AssetTypes Type, string File, string? Member)> _expanded = [];
    private AssetRecord[] _files = [];
    private static readonly StringComparer NaturalNames = StringComparer.Create(
        CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);
    private string _sortColumn = "Name";
    private bool _sortDescending;
    private bool _bindingAssets;

    // During ResetBindings WinForms can still format the old current row after
    // Undo or a filter has shortened the list. Its DataBoundItem is then invalid.
    private AssetRecord? RecordAt(int index) =>
        index >= 0 && index < _records.Count ? _records[index] : null;

    private void ConfigureAssetGrid()
    {
        _grid.Columns.Add(new DataGridViewImageColumn
        {
            Name = "Icon",
            HeaderText = "",
            ImageLayout = DataGridViewImageCellLayout.Normal,
            DefaultCellStyle = new() { Alignment = DataGridViewContentAlignment.MiddleLeft },
            Width = 62,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Type",
            HeaderText = "Type",
            DataPropertyName = nameof(AssetRecord.AssetType),
            Width = 145,
            SortMode = DataGridViewColumnSortMode.Programmatic
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Size",
            HeaderText = "Size",
            DataPropertyName = nameof(AssetRecord.DisplaySize),
            Width = 110,
            SortMode = DataGridViewColumnSortMode.Programmatic,
            DefaultCellStyle = new() { Alignment = DataGridViewContentAlignment.MiddleRight }
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Name",
            HeaderText = "Name",
            DataPropertyName = nameof(AssetRecord.DisplayName),
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            SortMode = DataGridViewColumnSortMode.Programmatic
        });
        _grid.CellFormatting += (_, e) =>
        {
            if (e.ColumnIndex < 0 || RecordAt(e.RowIndex) is not { } record)
                return;

            if (_grid.Columns[e.ColumnIndex].Name == "Icon")
            {
                e.Value = AssetIcon(record);
                e.CellStyle!.Padding = new Padding(ToolbarSizing.Pixels(20 + 11 * record.Depth, _grid.DeviceDpi), 0, 0, 0);
                e.FormattingApplied = true;
            }
            else if (_grid.Columns[e.ColumnIndex].Name == "Type")
            {
                e.Value = record.DisplayType;
                e.FormattingApplied = true;
            }
            else if (_grid.Columns[e.ColumnIndex].Name == "Name" && record.Parent is not null)
                e.CellStyle!.Padding = new Padding(ToolbarSizing.Pixels(14 * record.Depth, _grid.DeviceDpi), 0, 0, 0);
        };
        _grid.CellPainting += PaintExpander;
        _grid.CellMouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && e.Clicks == 1 && e.ColumnIndex == 0 &&
                RecordAt(e.RowIndex) is { CanExpand: true } row)
                ToggleRow(row);
        };
        _grid.CellToolTipTextNeeded += (_, e) =>
        {
            if (e.ColumnIndex == 0 && RecordAt(e.RowIndex) is { CanExpand: true } row)
                e.ToolTipText = _expanded.Contains(row.ExpansionKey) ? "Collapse (Left)" : "Expand (Right)";
        };
        _grid.KeyDown += NavigateRows;
        _grid.ColumnHeaderMouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || e.ColumnIndex < 0)
                return;

            var name = _grid.Columns[e.ColumnIndex].Name;

            if (name == "Icon")
                return;

            _sortDescending = name == _sortColumn && !_sortDescending;
            _sortColumn = name;
            SortAndBindFiles(SelectedRow,
                _grid.CurrentRow?.Index ?? 0, _grid.FirstDisplayedScrollingRowIndex);
        };
        _grid.DpiChangedAfterParent += (_, _) => StyleAssetGrid();
    }

    private void StyleAssetGrid()
    {
        var palette = ToolingAppearance.Palette;
        int Blend(int a, int b) => (a * 3 + b) / 4;
        _grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(
            Blend(palette.Background.R, palette.Surface.R),
            Blend(palette.Background.G, palette.Surface.G),
            Blend(palette.Background.B, palette.Surface.B));
        int height = ToolbarSizing.Pixels(24, _grid.DeviceDpi);
        _grid.RowTemplate.Height = height;
        var iconColumn = _grid.Columns["Icon"] ?? throw new InvalidOperationException("Missing asset icon column.");
        iconColumn.Width = ToolbarSizing.Pixels(62, _grid.DeviceDpi);

        foreach (DataGridViewRow row in _grid.Rows)
            row.Height = height;

        foreach (var icon in _assetIcons.Values)
            icon.Dispose();

        _assetIcons.Clear();
        _grid.Invalidate();
    }

    private Bitmap AssetIcon(AssetRecord row)
    {
        var key = (row.AssetType, row.Glyph);

        if (_assetIcons.TryGetValue(key, out var icon))
            return icon;

        int pixels = ToolbarSizing.Pixels(16, _grid.DeviceDpi);
        var image = row.Glyph is { } command ? ToolbarGlyphs.CreateEditingBitmap(command, pixels) : null;
        image ??= ToolingIconResources.CreateBitmap(IconProvider.Icons8, AssetTypeIcons.FileName(row.AssetType), pixels);
        _assetIcons.Add(key, image);
        return image;
    }

    private void PaintExpander(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.ColumnIndex != 0 || e.Graphics is not { } graphics ||
            RecordAt(e.RowIndex) is not { CanExpand: true } row)
            return;

        e.Paint(e.ClipBounds, e.PaintParts);
        e.Handled = true;
        var style = e.CellStyle!;
        var color = e.State.HasFlag(DataGridViewElementStates.Selected) ? style.SelectionForeColor : style.ForeColor;
        int x = e.CellBounds.Left + ToolbarSizing.Pixels(10 + 11 * row.Depth, _grid.DeviceDpi);
        int y = e.CellBounds.Top + e.CellBounds.Height / 2;
        int r = ToolbarSizing.Pixels(4, _grid.DeviceDpi);
        using var brush = new SolidBrush(color);

        if (_expanded.Contains(row.ExpansionKey))
            graphics.FillPolygon(brush, new Point[] { new(x - r, y - r / 2), new(x + r, y - r / 2), new(x, y + r) });
        else
            graphics.FillPolygon(brush, new Point[] { new(x - r / 2, y - r), new(x - r / 2, y + r), new(x + r, y) });
    }

    private void NavigateRows(object? sender, KeyEventArgs e)
    {
        if (e.KeyData is not (Keys.Left or Keys.Right) || SelectedRow is not { } row)
            return;

        bool right = e.KeyCode == Keys.Right;
        bool expanded = row.CanExpand && _expanded.Contains(row.ExpansionKey);

        if (row.CanExpand && right != expanded)
            ToggleRow(row);
        else if (right && expanded)
            _grid.CurrentCell = _grid.Rows[_grid.CurrentRow!.Index + 1].Cells["Name"];
        else if (!right && row.Parent is { } parent)
            _grid.CurrentCell = _grid.Rows[_records.IndexOf(parent)].Cells["Name"];
        else
            return;

        e.SuppressKeyPress = true;
    }

    private void ToggleRow(AssetRecord row)
    {
        if (!_expanded.Remove(row.ExpansionKey))
            _expanded.Add(row.ExpansionKey);

        BindVisibleRows(row, _grid.CurrentRow?.Index ?? 0, _grid.FirstDisplayedScrollingRowIndex);
    }

    private void SortAndBindFiles(AssetRecord? selected, int oldRow, int scroll)
    {
        var records = _files;
        var ordered = _sortColumn switch
        {
            "Type" => _sortDescending
                ? records.OrderByDescending(record => record.DisplayType, NaturalNames)
                : records.OrderBy(record => record.DisplayType, NaturalNames),
            "Size" => _sortDescending
                ? records.OrderByDescending(record => record.SizeBytes)
                : records.OrderBy(record => record.SizeBytes),
            _ => _sortDescending
                ? records.OrderByDescending(record => record.AssetName, NaturalNames)
                : records.OrderBy(record => record.AssetName, NaturalNames)
        };
        _files = ordered.ThenBy(record => record.AssetName, NaturalNames)
            .ThenBy(record => record.AssetType).ToArray();

        foreach (DataGridViewColumn column in _grid.Columns)
            if (column.SortMode != DataGridViewColumnSortMode.NotSortable)
                column.HeaderCell.SortGlyphDirection = column.Name == _sortColumn
                    ? (_sortDescending ? SortOrder.Descending : SortOrder.Ascending)
                    : SortOrder.None;

        BindVisibleRows(selected, oldRow, scroll);
    }

    private void BindVisibleRows(AssetRecord? selected, int oldRow, int scroll)
    {
        // Children follow their owner in document order, irrespective of the file sort column.
        void AddRow(AssetRecord row)
        {
            _records.Add(row);

            if (!row.CanExpand || !_expanded.Contains(row.ExpansionKey))
                return;

            foreach (var child in row.Children(_assetsFile))
                AddRow(child);

            if (!row.CanExpand)
                _expanded.Remove(row.ExpansionKey);
        }

        _bindingAssets = true;
        try
        {
            // Finish the old cell while its record still exists.
            _grid.CurrentCell = null;
            _records.RaiseListChangedEvents = false;
            _records.Clear();

            foreach (var file in _files)
                AddRow(file);
        }
        finally
        {
            _records.RaiseListChangedEvents = true;

            try
            {
                _records.ResetBindings();
            }
            finally
            {
                _bindingAssets = false;
            }
        }

        if (_grid.Rows.Count > 0)
        {
            // Undo or replacement may remove the selected member. Prefer its nearest
            // surviving parent over an unrelated file that moved into the same row.
            AssetRecord? match = null;

            for (var candidate = selected; candidate is not null && match is null; candidate = candidate.Parent)
                match = _records.FirstOrDefault(candidate.Matches);

            int index = match is null ? Math.Min(oldRow, _grid.Rows.Count - 1) : _records.IndexOf(match);
            _grid.CurrentCell = _grid.Rows[index].Cells["Name"];

            if (scroll >= 0)
                _grid.FirstDisplayedScrollingRowIndex = Math.Min(scroll, _grid.Rows.Count - 1);
        }

        UpdateUiState();
        QueuePreview();
    }
}
