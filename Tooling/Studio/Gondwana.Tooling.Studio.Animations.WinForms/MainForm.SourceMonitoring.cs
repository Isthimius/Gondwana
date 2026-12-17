using Gondwana.Assets;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

internal sealed partial class MainForm
{
    private readonly EditorSourceMonitorController _sources = new();

    private void MonitorDocument(AnimationEditorDocument tab)
    {
        tab.Sources = _sources.Monitor(tab, tab.Document, tab.Editor, AssetTypes.AnimationDefinition, "gani",
            member => member.Key, () => SaveDocument(tab, true), AnimationDocument.Open, ShowDocument, _statusBar.Report);

        tab.Editor.PendingEditsChanged += tab.Sources.Changed;
        tab.Disposed += (_, _) => tab.Editor.PendingEditsChanged -= tab.Sources.Changed;
    }
}
