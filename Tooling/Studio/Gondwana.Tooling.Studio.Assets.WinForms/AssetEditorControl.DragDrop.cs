using System.Runtime.InteropServices;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

public sealed partial class AssetEditorControl
{
    private void InitializeFileDrop()
    {
        InitializeEntryCommands();
        InitializeEntryDrag();

        // Panes can float outside this control. Keep each drag local to its target.
        foreach (var surface in new Control[] { this, _grid, _assetPreview })
        {
            string[]? pending = null;
            EntryTransfer? entry = null;
            surface.AllowDrop = true;
            surface.DragEnter += (_, e) =>
            {
                entry = CanAcceptFileDrop(e) ? ReadEntry(e.Data) : null;
                pending = entry is null ? ReadDropPaths(e) : null;
                e.Effect = entry is not null || pending is not null ? DragDropEffects.Copy : DragDropEffects.None;
            };

            // DragOver fires continuously. Recheck the files on release, not on every mouse move.
            surface.DragOver += (_, e) => e.Effect = (entry is not null || pending is not null) && CanAcceptFileDrop(e)
                ? DragDropEffects.Copy
                : DragDropEffects.None;
            surface.DragLeave += (_, _) =>
            {
                pending = null;
                entry = null;
            };
            surface.DragDrop += (_, e) =>
            {
                var expected = pending;
                pending = null;
                e.Effect = DragDropEffects.None;

                if (entry is { } requested)
                {
                    entry = null;

                    if (CanAcceptFileDrop(e) && ReadEntry(e.Data) == requested && ReviewEntry(requested))
                        e.Effect = DragDropEffects.Copy;

                    return;
                }

                if (expected is null || ReadDropPaths(e) is not { } paths ||
                    !expected.SequenceEqual(paths, StringComparer.OrdinalIgnoreCase))
                {
                    return;
                }

                // Never authorize the OLE source to delete anything. Only a confirmed
                // Move in the shared import workflow can retire loose files.
                e.Effect = DragDropEffects.Copy;
                ReviewFiles(paths);
            };
        }
    }

    private void InitializeEntryDrag()
    {
        AssetRecord? pressed = null;
        Rectangle threshold = default;
        _grid.MouseDown += (_, e) =>
        {
            pressed = null;
            var hit = _grid.HitTest(e.X, e.Y);

            if (e.Button == MouseButtons.Right)
            {
                _grid.CurrentCell = hit.Type == DataGridViewHitTestType.Cell
                    ? _grid.Rows[hit.RowIndex].Cells[hit.ColumnIndex]
                    : null;
                return;
            }

            if (hit.Type != DataGridViewHitTestType.Cell || e.Button != MouseButtons.Left || e.Clicks != 1 ||
                _grid.Rows[hit.RowIndex].DataBoundItem is not AssetRecord { Parent: null } file ||
                (hit.ColumnIndex == 0 && file.CanExpand))
                return;

            var size = SystemInformation.DragSize;
            threshold = new Rectangle(e.X - size.Width / 2, e.Y - size.Height / 2, size.Width, size.Height);
            pressed = file;
        };

        _grid.MouseUp += (_, _) => pressed = null;
        _grid.MouseMove += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || pressed is not { } file || threshold.Contains(e.Location))
                return;

            // The selection can move with the pointer. Always copy the row where the drag began.
            pressed = null;

            if (_files.Contains(file) && CreateEntryData(file) is { } data)
                _grid.DoDragDrop(data, DragDropEffects.Copy);
        };
    }

    private bool CanAcceptFileDrop(DragEventArgs e) =>
        Enabled && !IsDisposed && !Disposing && CanSave && (e.AllowedEffect & DragDropEffects.Copy) != 0;

    private string[]? ReadDropPaths(DragEventArgs e)
    {
        if (!CanAcceptFileDrop(e) || e.Data is not ITypedDataObject data)
            return null;

        try
        {
            if (!data.TryGetData<string[]>(DataFormats.FileDrop, autoConvert: false, out var dropped) ||
                dropped is not { Length: > 0 })
            {
                return null;
            }

            var paths = new string[dropped.Length];
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < dropped.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(dropped[i]) || !Path.IsPathFullyQualified(dropped[i]))
                    return null;

                var path = Path.GetFullPath(dropped[i]);

                if (AssetArchiveFormat.IsArchive(path) || string.Equals(path, FilePath, StringComparison.OrdinalIgnoreCase) ||
                    !seen.Add(path) || !File.Exists(path))
                {
                    return null;
                }

                paths[i] = path;
            }

            return paths;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException
            or NotSupportedException or InvalidOperationException or COMException)
        {
            return null;
        }
    }
}
