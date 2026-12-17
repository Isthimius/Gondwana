using Gondwana.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Tilesheets.WinForms.Editing;

namespace Gondwana.Tooling.Studio.Tilesheets.WinForms;

internal sealed partial class MainForm
{
    private readonly EditorSourceMonitorController _sources = new();

    private void MonitorDocument(EditorDocument tab)
    {
        tab.Sources = _sources.Monitor(tab, tab.Document, tab.Editor, AssetTypes.TilesheetDefinition, "gts",
            member => member.Name, () => SaveDocument(tab, true), TilesheetDocument.Open,
            loaded =>
            {
                var replacement = ShowDocument(loaded);
                replacement.Editor.PreviewZoom = tab.Editor.PreviewZoom;
                return replacement;
            }, _statusBar.Report);
    }
}
