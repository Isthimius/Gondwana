using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

public sealed partial class AssetEditorControl
{
    // A saved entry address and its accepted file version cross process boundaries.
    // Never send the editor, decrypted entry data, or credentials to Windows.
    private const string EntryFormat = "Gondwana.Authoring.ArchiveEntry.v1";
    private sealed record EntryTransfer(string Path, AssetTypes Type, string Name, string Hash);

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<IDataObject?> ReadClipboard { get; set; } = Clipboard.GetDataObject;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<DataObject> WriteClipboard { get; set; } = data => Clipboard.SetDataObject(data, copy: true);

    private void InitializeEntryCommands()
    {
        _grid.ClipboardCopyMode = DataGridViewClipboardCopyMode.Disable;
        _grid.KeyDown += (_, e) =>
        {
            if (e.KeyData == Keys.F2)
            {
                e.SuppressKeyPress = true;
                _renameButton.PerformClick();
                return;
            }

            if (e.KeyData != (Keys.Control | Keys.C) && e.KeyData != (Keys.Control | Keys.V))
                return;

            e.SuppressKeyPress = true;

            if (e.KeyCode == Keys.C)
                CopySelectedEntry();
            else
                PasteEntry();
        };

        var menu = new ContextMenuStrip();
        var copy = new ToolStripMenuItem("Copy asset", null, (_, _) => CopySelectedEntry()) { ShortcutKeyDisplayString = "Ctrl+C" };
        var paste = new ToolStripMenuItem("Paste asset…", null, (_, _) => PasteEntry()) { ShortcutKeyDisplayString = "Ctrl+V" };
        var rename = new ToolStripMenuItem("Rename…", null, (_, _) => _renameButton.PerformClick()) { ShortcutKeyDisplayString = "F2" };
        menu.Items.Add(copy);
        menu.Items.Add(paste);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(rename);
        menu.Opening += (_, _) =>
        {
            copy.Enabled = CanSave && GetSelectedRecord() is not null;
            paste.Enabled = CanSave && ClipboardEntry() is not null;
            rename.Enabled = CanSave && _renameButton.Enabled;
        };

        _grid.ContextMenuStrip = menu;
        _grid.Disposed += (_, _) => menu.Dispose();
        ToolingAppearance.Apply(menu);
    }

    private void CopySelectedEntry()
    {
        if (GetSelectedRecord() is not { } row)
        {
            SetStatus("Select the containing file row to copy the entire asset.", MessageSeverity.Warning);
            return;
        }

        if (CreateEntryData(row) is not { } data)
            return;

        try
        {
            WriteClipboard(data);
            SetStatus($"Copied {row.AssetName}. Paste into another GAF to review.", MessageSeverity.Info);
        }
        catch (ExternalException ex)
        {
            ShowError("Could not copy the asset to the clipboard.", ex);
        }
    }

    private DataObject? CreateEntryData(AssetRecord row)
    {
        if (!CanSave || IsDirty || SourceVersion.PhysicalHash is not { } hash || !File.Exists(FilePath))
        {
            SetStatus("Save this GAF before copying an asset to another archive.", MessageSeverity.Warning);
            return null;
        }

        var data = new DataObject();
        var entry = new EntryTransfer(FilePath, row.AssetType, row.AssetName, hash);
        data.SetData(EntryFormat, autoConvert: false, JsonSerializer.Serialize(entry));
        return data;
    }

    private void PasteEntry()
    {
        if (ClipboardEntry() is { } entry)
            ReviewEntry(entry);
        else
            SetStatus("Copy an asset file from another GAF first.", MessageSeverity.Warning);
    }

    private EntryTransfer? ClipboardEntry()
    {
        try
        {
            return ReadEntry(ReadClipboard());
        }
        catch (ExternalException)
        {
            return null;
        }
    }

    private EntryTransfer? ReadEntry(IDataObject? data)
    {
        try
        {
            if (data is not ITypedDataObject typed ||
                !typed.TryGetData<string>(EntryFormat, autoConvert: false, out var json) ||
                json.Length > 65536 ||
                JsonSerializer.Deserialize<EntryTransfer>(json) is not { } entry ||
                !Enum.IsDefined(entry.Type) || string.IsNullOrWhiteSpace(entry.Name) ||
                entry.Hash is not { Length: 64 } || !entry.Hash.All(Uri.IsHexDigit) ||
                !Path.IsPathFullyQualified(entry.Path) || !AssetArchiveFormat.IsArchive(entry.Path))
                return null;

            var path = Path.GetFullPath(entry.Path);
            return string.Equals(path, FilePath, StringComparison.OrdinalIgnoreCase) ? null : entry with { Path = path };
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException
            or InvalidOperationException or ExternalException or JsonException)
        {
            return null;
        }
    }

    private bool ReviewEntry(EntryTransfer entry) =>
        ReviewCopy(new(entry.Type, entry.Path, entry.Name), entry.Hash);
}
