using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Sprites.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Sprites.WinForms;

/// <summary>Resolves property choices against the selected template's borrowed source models.</summary>
internal interface ISpriteVisualPropertySource
{
    bool IsCurrent(SpriteProperties properties);
    ThumbnailChoices Frames(SpriteFrameDefinition? current);
    ThumbnailChoices Animations(string? current);
    FramePreview? FramePreview(SpriteFrameDefinition? frame);
    FramePreview? AnimationPreview(string? key);
    void FrameAssigned(SpriteProperties properties);
    void AnimationAssigned(SpriteProperties properties);
}

public sealed partial class SpriteEditorControl : ISpriteVisualPropertySource
{
    bool ISpriteVisualPropertySource.IsCurrent(SpriteProperties properties) =>
        !IsDisposed && !Disposing && ReferenceEquals(_properties.SelectedObject, properties) &&
        properties.IsFor(Document.SelectedDefinition);

    ThumbnailChoices ISpriteVisualPropertySource.Frames(SpriteFrameDefinition? current) => new SpriteFrameChoices(
        _sources.Where(source => ReferenceEquals(source, PropertyTilesheet(source.Definition.Name))), current,
        source => ReferenceEquals(source, PropertyTilesheet(source.Definition.Name)));

    ThumbnailChoices ISpriteVisualPropertySource.Animations(string? current) => new SpriteAnimationChoices(
        _animationDefinitions.Where(animation => ReferenceEquals(animation, PropertyAnimation(animation.Key)) &&
                                                AnimationDefinitionValidator.Validate(animation).Count == 0), current,
        animation => ReferenceEquals(animation, PropertyAnimation(animation.Key)),
        animation => PropertySourceText(_animationResources[animation.Key]),
        PropertyAnimationPreview);

    FramePreview? ISpriteVisualPropertySource.FramePreview(SpriteFrameDefinition? frame) =>
        frame is null ? null : SpriteFrameChoices.Preview(PropertyTilesheet(frame.Tilesheet), frame);

    FramePreview? ISpriteVisualPropertySource.AnimationPreview(string? key) =>
        key is not null && PropertyAnimation(key) is { } animation ? PropertyAnimationPreview(animation) : null;

    void ISpriteVisualPropertySource.FrameAssigned(SpriteProperties properties)
    {
        if (((ISpriteVisualPropertySource)this).IsCurrent(properties))
            PreviewFrameAssignment(Document.SelectedDefinition);
    }

    void ISpriteVisualPropertySource.AnimationAssigned(SpriteProperties properties)
    {
        if (((ISpriteVisualPropertySource)this).IsCurrent(properties))
            PreviewAnimationAssignment(Document.SelectedDefinition);
    }

    private SpriteTilesheetSource? PropertyTilesheet(string name)
    {
        var matches = _sources.Where(source => source.Definition.Name == name).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private AnimationDefinition? PropertyAnimation(string key)
    {
        var matches = _animationDefinitions.Where(animation => string.Equals(
            animation.Key, key, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private FramePreview? PropertyAnimationPreview(AnimationDefinition animation)
    {
        if (animation.Frames.FirstOrDefault() is not { } frame)
            return null;

        return SpriteFrameChoices.Preview(AnimationFrameSource(animation, frame), new SpriteFrameDefinition
        {
            Tilesheet = frame.Tilesheet,
            RegionName = frame.RegionName,
            XTile = frame.XTile,
            YTile = frame.YTile
        });
    }

    private static string PropertySourceText(AuthoringResource resource) => resource.EntryName is { } entry
        ? $"{Path.GetFileName(resource.Path)}/{entry}"
        : Path.GetFileName(resource.Path);
}

internal sealed class SpriteFrameChoices : ThumbnailChoices
{
    private sealed record FrameGroup(SpriteTilesheetSource Source, TilesheetRegionDefinition Region);
    private readonly ThumbnailGridIndex<FrameGroup> _frames;
    private readonly Func<SpriteTilesheetSource, bool> _isCurrent;
    private readonly SpriteFrameDefinition? _unavailable;

    internal override int Count => _frames.Count + 1 + (_unavailable is null ? 0 : 1) + (_frames.Truncated ? 1 : 0);

    internal SpriteFrameChoices(IEnumerable<SpriteTilesheetSource> sources, SpriteFrameDefinition? current,
        Func<SpriteTilesheetSource, bool> isCurrent)
    {
        _isCurrent = isCurrent;
        _frames = new ThumbnailGridIndex<FrameGroup>(Grids(sources));

        if (current is not null && FindFrame(current) < 0)
            _unavailable = SpriteProperties.CopyFrame(current);
    }

    private static IEnumerable<(FrameGroup Group, long Columns, long Rows)> Grids(IEnumerable<SpriteTilesheetSource> sources)
    {
        foreach (var source in sources)
        {
            foreach (var region in source.Definition.Regions)
            {
                if (string.IsNullOrWhiteSpace(source.Definition.Name) || string.IsNullOrWhiteSpace(region.Name) ||
                    !ReferenceEquals(region, source.Definition.Regions.FirstOrDefault(candidate =>
                        string.Equals(candidate.Name, region.Name, StringComparison.OrdinalIgnoreCase))))
                    continue;

                var (columns, rows) = TilesheetDefinitionValidator.GridSize(region);
                yield return (new FrameGroup(source, region), columns, rows);
            }
        }
    }

    internal override ThumbnailChoice this[int index]
    {
        get
        {
            if (index == 0)
                return new(null, "(none)", null);

            if (index == _frames.Count + 1 && _unavailable is not null)
                return new(_unavailable, SpriteProperties.FrameText(_unavailable) + " (unavailable)", null, CanSelect: false);

            if (_frames.Truncated && index == Count - 1)
                return new(null, "Additional frames are not shown. Choose a frame in the Tilesheets pane.", null, CanSelect: false);

            var (group, x, y) = _frames[index - 1];
            var frame = group.Source.CreateFrame(group.Region, x, y);
            bool current = _isCurrent(group.Source);
            var resource = group.Source.Resource;
            string source = resource.EntryName is { } entry
                ? $"{Path.GetFileName(resource.Path)}/{entry}"
                : Path.GetFileName(resource.Path);

            return new(frame, SpriteProperties.FrameText(frame) + " — " + source,
                current ? Preview(group.Source, frame) : null, current);
        }
    }

    internal override int IndexOf(object? value) => value switch
    {
        null => 0,
        SpriteFrameDefinition frame when SameFrame(frame, _unavailable) => _frames.Count + 1,
        SpriteFrameDefinition frame => FindFrame(frame),
        _ => -1
    };

    private int FindFrame(SpriteFrameDefinition frame)
    {
        int index = _frames.FindIndex(group => group.Source.Definition.Name == frame.Tilesheet &&
                                             string.Equals(group.Region.Name, frame.RegionName, StringComparison.OrdinalIgnoreCase),
            frame.XTile, frame.YTile);
        return index < 0 ? -1 : index + 1;
    }

    private static bool SameFrame(SpriteFrameDefinition? left, SpriteFrameDefinition? right) =>
        ReferenceEquals(left, right) || left is not null && right is not null &&
        left.Tilesheet == right.Tilesheet &&
        string.Equals(left.RegionName, right.RegionName, StringComparison.OrdinalIgnoreCase) &&
        left.XTile == right.XTile && left.YTile == right.YTile;

    internal static FramePreview? Preview(SpriteTilesheetSource? source, SpriteFrameDefinition? frame)
    {
        try
        {
            return source?.Image is { } image && frame is not null &&
                   source.TryResolve(frame, out _, out var bounds) && bounds.Width > 0 && bounds.Height > 0 &&
                   new Rectangle(Point.Empty, image.Size).Contains(bounds)
                ? new FramePreview(image, bounds)
                : null;
        }
        catch (OverflowException)
        {
            return null;
        }
    }
}

internal sealed class SpriteAnimationChoices : ThumbnailChoices
{
    private readonly AnimationDefinition[] _animations;
    private readonly Func<AnimationDefinition, bool> _isCurrent;
    private readonly Func<AnimationDefinition, string> _source;
    private readonly Func<AnimationDefinition, FramePreview?> _preview;
    private readonly string? _unavailable;
    internal override int Count => _animations.Length + 1 + (_unavailable is null ? 0 : 1);

    internal SpriteAnimationChoices(IEnumerable<AnimationDefinition> animations, string? current,
        Func<AnimationDefinition, bool> isCurrent, Func<AnimationDefinition, string> source,
        Func<AnimationDefinition, FramePreview?> preview)
    {
        _animations = animations.OrderBy(animation => animation.Key, StringComparer.OrdinalIgnoreCase).ToArray();
        _isCurrent = isCurrent;
        _source = source;
        _preview = preview;

        if (!string.IsNullOrWhiteSpace(current) && !_animations.Any(animation => string.Equals(
                animation.Key, current, StringComparison.OrdinalIgnoreCase)))
            _unavailable = current;
    }

    internal override ThumbnailChoice this[int index]
    {
        get
        {
            if (index == 0)
                return new(null, "(none)", null);

            if (index == _animations.Length + 1 && _unavailable is not null)
                return new(_unavailable, _unavailable + " (unavailable)", null, CanSelect: false);

            var animation = _animations[index - 1];
            bool current = _isCurrent(animation);
            string label = current ? animation.Key + " — " + _source(animation) : animation.Key + " (unavailable)";
            return new(animation.Key, label, current ? _preview(animation) : null, current);
        }
    }

    internal override int IndexOf(object? value)
    {
        if (value is not string key || string.IsNullOrWhiteSpace(key))
            return 0;

        int index = Array.FindIndex(_animations,
            animation => string.Equals(animation.Key, key, StringComparison.OrdinalIgnoreCase));
        return index >= 0 ? index + 1 : _unavailable is not null ? _animations.Length + 1 : -1;
    }
}
