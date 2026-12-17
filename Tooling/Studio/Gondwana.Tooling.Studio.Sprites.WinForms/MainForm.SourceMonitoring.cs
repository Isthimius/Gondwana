using Gondwana.Assets;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Sprites.WinForms;

internal sealed partial class MainForm
{
    private readonly EditorSourceMonitorController _sources = new();

    private void MonitorDocument(SpriteEditorDocument tab)
    {
        tab.Sources = _sources.Monitor(tab, tab.Document, tab.Editor, AssetTypes.SpriteDefinition, "gspr",
            member => member.Key, () => SaveDocument(tab, true), SpriteDocument.Open, ShowDocument, _statusBar.Report);
    }
}
