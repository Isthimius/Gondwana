using Gondwana.Drawing.Animation.GANI;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

public sealed partial class SceneEditorControl : ITileVisualPropertySource
{
    bool ITileVisualPropertySource.IsCurrent(TilePropertyAdapter adapter) =>
        !IsDisposed && !Disposing && ReferenceEquals(_selectionProperties.SelectedObject, adapter);

    ThumbnailChoices ITileVisualPropertySource.Frames(SceneFrameDefinition? current) => new TileFrameChoices(
        _tilesheetSources.Where(source => ReferenceEquals(source, FindTilesheet(source.Definition.Name))), current,
        source => _tilesheetSources.Contains(source) && ReferenceEquals(source, FindTilesheet(source.Definition.Name)));

    ThumbnailChoices ITileVisualPropertySource.Animations(string? current) => new TileAnimationChoices(
        _animationSources.Where(source => ReferenceEquals(source, FindAnimation(source.Definition.Key)) &&
                                          AnimationDefinitionValidator.Validate(source.Definition).Count == 0), current,
        source => _animationSources.Contains(source) && ReferenceEquals(source, FindAnimation(source.Definition.Key)),
        TilePropertyAnimationPreview);

    FramePreview? ITileVisualPropertySource.FramePreview(SceneFrameDefinition? frame, string? animationKey)
    {
        if (frame is null)
            return null;

        var animation = animationKey is { } key ? FindAnimation(key) : null;
        var source = animation?.Definition.TilesheetSources.Any(item => item.Tilesheet == frame.Tilesheet) == true
            ? animation.FindTilesheet(frame.Tilesheet)
            : FindTilesheet(frame.Tilesheet) ?? animation?.FindTilesheet(frame.Tilesheet);

        return TileVisualChoices.Preview(source, frame);
    }

    FramePreview? ITileVisualPropertySource.AnimationPreview(string? key) =>
        key is not null && FindAnimation(key) is { } source
            ? TilePropertyAnimationPreview(source)
            : null;

    private FramePreview? TilePropertyAnimationPreview(SceneAnimationSource source) =>
        source.Definition.Frames.FirstOrDefault() is { } frame
            ? TileVisualChoices.Preview(AnimationFrameSource(source, frame), source.FirstPreviewFrame())
            : null;
}
