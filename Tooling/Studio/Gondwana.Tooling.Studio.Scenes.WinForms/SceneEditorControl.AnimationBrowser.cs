using Gondwana.Drawing.Animation.GANI;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

public sealed partial class SceneEditorControl
{
    private SceneTilesheetSource? AnimationFrameSource(SceneAnimationSource source, AnimationFrameDefinition frame) =>
        source.Definition.TilesheetSources.Any(item => item.Tilesheet == frame.Tilesheet)
            ? source.FindTilesheet(frame.Tilesheet)
            : FindTilesheet(frame.Tilesheet) ?? source.FindTilesheet(frame.Tilesheet);

    private FramePreview? ResolveAnimationBrowserFrame(SceneAnimationSource source, AnimationFrameDefinition frame)
    {
        var tilesheet = AnimationFrameSource(source, frame);
        var reference = new SceneFrameDefinition
        {
            Tilesheet = frame.Tilesheet,
            RegionName = frame.RegionName,
            XTile = frame.XTile,
            YTile = frame.YTile
        };

        return tilesheet?.Image is not null && tilesheet.TryResolve(reference, out _, out var bounds)
            ? new FramePreview(tilesheet.Image, bounds)
            : null;
    }

    private void DragAnimationFrame(SceneAnimationSource source, AnimationFrameDefinition frame)
    {
        if (AnimationFrameSource(source, frame) is not { } tilesheet)
            return;

        var payload = new TilesheetFrameDrag(new ResourceAddress(tilesheet.Resource, tilesheet.Definition.Name),
            frame.RegionName, frame.XTile, frame.YTile);
        _animationBrowser.DoDragDrop(new ResourceDragData<TilesheetFrameDrag>(payload), DragDropEffects.Copy);
    }
}
