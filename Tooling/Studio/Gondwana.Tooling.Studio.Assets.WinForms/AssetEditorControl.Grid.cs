using System.Globalization;
using Gondwana.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

public sealed partial class AssetEditorControl
{
    private readonly Dictionary<AssetTypes, Bitmap> _assetIcons = [];
    private static readonly StringComparer NaturalNames = StringComparer.Create(
        CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);
    private string _sortColumn = "Name";
    private bool _sortDescending;
    private bool _bindingAssets;

    private void ConfigureAssetGrid()
    {
        _grid.Columns.Add(new DataGridViewImageColumn
        {
            Name = "Icon",
            HeaderText = "",
            ImageLayout = DataGridViewImageCellLayout.Normal,
            Width = 30,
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
            DataPropertyName = nameof(AssetRecord.AssetName),
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            SortMode = DataGridViewColumnSortMode.Programmatic
        });
        _grid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 ||
                _grid.Rows[e.RowIndex].DataBoundItem is not AssetRecord record)
                return;

            if (_grid.Columns[e.ColumnIndex].Name == "Icon")
            {
                e.Value = AssetIcon(record.AssetType);
                e.FormattingApplied = true;
            }
            else if (_grid.Columns[e.ColumnIndex].Name == "Type")
            {
                e.Value = record.DisplayType;
                e.FormattingApplied = true;
            }
        };
        _grid.ColumnHeaderMouseClick += (_, e) =>
        {
            if (e.ColumnIndex < 0)
                return;

            var name = _grid.Columns[e.ColumnIndex].Name;

            if (name == "Icon")
                return;

            _sortDescending = name == _sortColumn && !_sortDescending;
            _sortColumn = name;
            BindSortedRecords(_records.ToArray(), GetSelectedRecord(),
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
        _grid.Columns["Icon"].Width = ToolbarSizing.Pixels(30, _grid.DeviceDpi);

        foreach (DataGridViewRow row in _grid.Rows)
            row.Height = height;

        foreach (var icon in _assetIcons.Values)
            icon.Dispose();

        _assetIcons.Clear();
        _grid.Invalidate();
    }

    private Bitmap AssetIcon(AssetTypes type)
    {
        if (_assetIcons.TryGetValue(type, out var icon))
            return icon;

        string file = type switch
        {
            AssetTypes.TilesheetDefinition => "icons8-small-icons.png",
            AssetTypes.AnimationDefinition or AssetTypes.Video => "icons8-video.png",
            AssetTypes.SceneDefinition => "icons8-nature.png",
            AssetTypes.SpriteDefinition => ToolingIconResources.SpriteFileName,
            AssetTypes.AudioDefinition or AssetTypes.Audio => "icons8-sound.png",
            AssetTypes.Image or AssetTypes.Svg => "icons8-insert-raster-image.png",
            AssetTypes.Cursor => "icons8-cursor.png",
            _ => "icons8-deployment.png"
        };
        icon = ToolingIconResources.CreateBitmap(IconProvider.Icons8, file, ToolbarSizing.Pixels(16, _grid.DeviceDpi));
        _assetIcons.Add(type, icon);
        return icon;
    }

    private void BindSortedRecords(IEnumerable<AssetRecord> records, AssetRecord? selected, int oldRow, int scroll)
    {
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
        var sorted = ordered.ThenBy(record => record.AssetName, NaturalNames)
            .ThenBy(record => record.AssetType).ToArray();
        _bindingAssets = true;
        _records.RaiseListChangedEvents = false;

        try
        {
            _records.Clear();

            foreach (var record in sorted)
                _records.Add(record);
        }
        finally
        {
            _records.RaiseListChangedEvents = true;
            _records.ResetBindings();
            _bindingAssets = false;
        }

        foreach (DataGridViewColumn column in _grid.Columns)
            if (column.SortMode != DataGridViewColumnSortMode.NotSortable)
                column.HeaderCell.SortGlyphDirection = column.Name == _sortColumn
                    ? (_sortDescending ? SortOrder.Descending : SortOrder.Ascending)
                    : SortOrder.None;

        if (_grid.Rows.Count > 0)
        {
            int index = Array.FindIndex(sorted, record => selected is not null &&
                record.AssetType == selected.AssetType && record.AssetName == selected.AssetName);
            _grid.CurrentCell = _grid.Rows[index >= 0 ? index : Math.Min(oldRow, _grid.Rows.Count - 1)].Cells["Name"];

            if (scroll >= 0)
                _grid.FirstDisplayedScrollingRowIndex = Math.Min(scroll, _grid.Rows.Count - 1);
        }

        UpdateUiState();
        QueuePreview();
    }
}
