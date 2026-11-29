using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

/// <summary>Creates outer workspace strips; each strip chooses its metrics from the pane's current appearance.</summary>
/// <remarks>DockPanel Suite assigns DockState after creating the strip and caches tab objects across pane moves.</remarks>
internal sealed class DocumentTabStripFactory : DockPanelExtender.IDockPaneStripFactory
{
    public DockPaneStripBase CreateDockPaneStrip(DockPane pane) => new DocumentTabStrip(pane);
}
