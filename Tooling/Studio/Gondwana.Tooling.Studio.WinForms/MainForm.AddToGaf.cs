using System.ComponentModel;
using Gondwana.Tooling.Studio.Assets.WinForms;

namespace Gondwana.Tooling.Studio.WinForms;

public sealed partial class MainForm
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<IWin32Window, string, string?> AddToGafDestination { get; set; } = (owner, directory) =>
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Add to .GAF — choose an existing archive",
            InitialDirectory = directory,
            Filter = "Gondwana asset files (*.gaf)|*.gaf",
            DefaultExt = "gaf"
        };

        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileName : null;
    };

    private void AddToGaf(string source)
    {
        if (PackageOperationBusy)
            return;

        try
        {
            string? destination = AddToGafDestination(this, Path.GetDirectoryName(source)!);

            if (string.IsNullOrWhiteSpace(destination))
                return;

            if (!Path.GetExtension(destination).Equals(".gaf", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Choose a .gaf file as the destination.");

            var tab = OpenDocument(destination);

            if (tab.Saves.Busy || !tab.Enabled)
                throw new InvalidOperationException("Wait for the archive to finish saving before importing files.");

            var editor = (AssetEditorControl)tab.Document.Editor;
            editor.ReviewImport(source);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ReportError(ex);
        }
    }
}
