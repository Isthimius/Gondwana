using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

/// <summary>Creates workspace strips with prominent file tabs or compact editor pane tabs.</summary>
/// <remarks>DockPanel Suite assigns DockState after creating the strip and caches tab objects across pane moves.</remarks>
internal sealed class DocumentTabStripFactory(bool fitPaneTitles = false) : DockPanelExtender.IDockPaneStripFactory
{
    public DockPaneStripBase CreateDockPaneStrip(DockPane pane) => new DocumentTabStrip(pane, fitPaneTitles);
}
