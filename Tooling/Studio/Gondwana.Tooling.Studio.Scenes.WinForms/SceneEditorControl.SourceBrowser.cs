using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

public sealed partial class SceneEditorControl
{
    private readonly TilesheetSourceBrowser _sourceBrowser = new();

    private void ConfigureSourceBrowser()
    {
        SourceNavigationNode.Attach(_sourceTree, address => OpenSourceRequested?.Invoke(address));
        _sourceTree.AfterSelect += (_, e) =>
        {
            ShowSourceRegion(e.Node?.Tag is RegionTag region ? region : null);
            SourceFrameSelected();
        };

        _sourceTree.Enter += (_, _) => SourceFrameSelected();
        _sourceFrames.Enter += (_, _) => SourceFrameSelected();
        _sourceBrowser.FrameSelected += (_, _) => SourceFrameSelected();
        _sourceBrowser.FrameActivated += (_, _) => AssignSelectedSourceFrame();
    }

    private void ShowSourceRegion(RegionTag? selected)
    {
        if (selected is not { } region)
            _sourceBrowser.ShowRegion(null);
        else
            _sourceBrowser.ShowRegion(
                region.Region,
                region.Source.Image,
                (x, y) => new FrameTag(region.Source, region.Region, x, y),
                (x, y) => SceneTilesheetSource.FrameBounds(region.Region, x, y));
    }

    private void SourceFrameSelected()
    {
        if (_restoringSourceSelection)
            return;

        _paintSourceKind = PaintSourceKind.Frame;
        UpdatePaintSourceLabel();
    }

    private void AssignSelectedSourceFrame()
    {
        if (SelectedPaintFrame() is null)
            return;

        _paintSourceKind = PaintSourceKind.Frame;
        UpdatePaintSourceLabel();
        EditSelectedCells(erase: false);
    }
}
