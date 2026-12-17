using Gondwana.Assets;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

internal sealed partial class MainForm
{
    private readonly EditorSourceMonitorController _sources = new();

    private void MonitorDocument(SceneEditorDocument tab)
    {
        tab.Sources = _sources.Monitor(tab, tab.Document, tab.Editor, AssetTypes.SceneDefinition, "gscn",
            member => member.ID, () => SaveDocument(tab, true), SceneDocument.Open,
            loaded =>
            {
                var replacement = ShowDocument(loaded);
                replacement.Editor.PreviewZoom = tab.Editor.PreviewZoom;
                return replacement;
            }, _statusBar.Report);
    }
}
