using Gondwana.Assets;
using Gondwana.Tooling.Audio.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Audio.WinForms;

internal sealed partial class MainForm
{
    private readonly EditorSourceMonitorController _sources = new();

    private void MonitorDocument(AudioEditorDocument tab)
    {
        tab.Sources = _sources.Monitor(tab, tab.Document, tab.Editor, AssetTypes.AudioDefinition, "gsnd",
            member => member.Key, () => SaveDocument(tab, true), AudioDocument.Open, ShowDocument, _statusBar.Report);
    }
}
