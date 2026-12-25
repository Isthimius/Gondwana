using System.Runtime.InteropServices;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

public sealed partial class AssetEditorControl
{
    private void InitializeFileDrop()
    {
        // Panes can float outside this control. Keep each drag local to its target.
        foreach (var surface in new Control[] { this, _grid, _assetPreview })
        {
            string[]? pending = null;
            surface.AllowDrop = true;
            surface.DragEnter += (_, e) =>
            {
                pending = ReadDropPaths(e);
                e.Effect = pending is null ? DragDropEffects.None : DragDropEffects.Copy;
            };

            // DragOver fires continuously. Recheck the files on release, not on every mouse move.
            surface.DragOver += (_, e) => e.Effect = pending is not null && CanAcceptFileDrop(e)
                ? DragDropEffects.Copy
                : DragDropEffects.None;
            surface.DragLeave += (_, _) => pending = null;
            surface.DragDrop += (_, e) =>
            {
                var expected = pending;
                pending = null;
                e.Effect = DragDropEffects.None;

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
