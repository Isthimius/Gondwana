using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>Scene-owned source resolution; property editors borrow artwork and never load or dispose dependencies.</summary>
internal interface ITileVisualPropertySource
{
    bool IsCurrent(TilePropertyAdapter adapter);
    ThumbnailChoices Frames(SceneFrameDefinition? current);
    ThumbnailChoices Animations(string? current);
    FramePreview? FramePreview(SceneFrameDefinition? frame, string? animationKey);
    FramePreview? AnimationPreview(string? key);
}

/// <summary>Logical frame labels and borrowed artwork shared by the scene property choice providers.</summary>
internal static class TileVisualChoices
{
    internal static string FrameText(SceneFrameDefinition? frame) => frame is null
        ? "(none)"
        : $"{frame.Tilesheet}:{frame.RegionName} ({frame.XTile},{frame.YTile})";

    internal static bool SameFrame(SceneFrameDefinition? left, SceneFrameDefinition? right) =>
        ReferenceEquals(left, right) || left is not null && right is not null &&
        string.Equals(left.Tilesheet, right.Tilesheet, StringComparison.Ordinal) &&
        string.Equals(left.RegionName, right.RegionName, StringComparison.OrdinalIgnoreCase) &&
        left.XTile == right.XTile && left.YTile == right.YTile;

    internal static FramePreview? Preview(SceneTilesheetSource? source, SceneFrameDefinition? frame)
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

    internal static string SourceText(SceneTilesheetSource source) => source.Resource.EntryName is { } entry
        ? $"{Path.GetFileName(source.Resource.Path)}/{entry}"
        : Path.GetFileName(source.Resource.Path);
}

internal sealed class TileFrameChoices : ThumbnailChoices
{
    private readonly ThumbnailGridIndex<(SceneTilesheetSource Source, TilesheetRegionDefinition Region)> _grid;
    private readonly Func<SceneTilesheetSource, bool> _isCurrent;
    private readonly SceneFrameDefinition? _unavailable;
    private readonly int _frameEnd;
    internal override int Count { get; }

    internal TileFrameChoices(IEnumerable<SceneTilesheetSource> sources, SceneFrameDefinition? current,
        Func<SceneTilesheetSource, bool> isCurrent)
    {
        _isCurrent = isCurrent;
        _grid = new(sources.SelectMany(source => source.Definition.Regions
            .Where(region => !string.IsNullOrWhiteSpace(source.Definition.Name) && !string.IsNullOrWhiteSpace(region.Name) &&
                             ReferenceEquals(region, source.Definition.Regions.FirstOrDefault(candidate =>
                                 string.Equals(candidate.Name, region.Name, StringComparison.OrdinalIgnoreCase))))
            .Select(region =>
            {
                var (columns, rows) = TilesheetDefinitionValidator.GridSize(region);
                return ((source, region), columns, rows);
            })));
        _frameEnd = _grid.Count + 1;

        if (current is not null && FindFrame(current) < 0)
            _unavailable = TilePropertyAdapter.CopyFrame(current);

        Count = _frameEnd + (_unavailable is null ? 0 : 1) + (_grid.Truncated ? 1 : 0);
    }

    internal override ThumbnailChoice this[int index]
    {
        get
        {
            if (index == 0)
                return new(null, "(none)", null);

            if (index == _frameEnd && _unavailable is not null)
                return new(_unavailable, TileVisualChoices.FrameText(_unavailable) + " (unavailable)", null, CanSelect: false);

            if (_grid.Truncated && index == Count - 1)
                return new(null, "Additional frames exceed the dropdown's display limit.", null, CanSelect: false);

            var (group, x, y) = _grid[index - 1];
            var frame = group.Source.CreateFrame(group.Region, x, y);
            bool current = _isCurrent(group.Source);

            return new(frame, TileVisualChoices.FrameText(frame) + " — " + TileVisualChoices.SourceText(group.Source),
                current ? TileVisualChoices.Preview(group.Source, frame) : null, current);
        }
    }

    internal override int IndexOf(object? value) => value switch
    {
        null => 0,
        SceneFrameDefinition frame when TileVisualChoices.SameFrame(frame, _unavailable) => _frameEnd,
        SceneFrameDefinition frame => FindFrame(frame),
        _ => -1
    };

    private int FindFrame(SceneFrameDefinition frame)
    {
        int index = _grid.FindIndex(
            region => string.Equals(region.Source.Definition.Name, frame.Tilesheet, StringComparison.Ordinal) &&
                      string.Equals(region.Region.Name, frame.RegionName, StringComparison.OrdinalIgnoreCase),
            frame.XTile, frame.YTile);

        return index >= 0 ? index + 1 : -1;
    }
}

internal sealed class TileAnimationChoices : ThumbnailChoices
{
    private readonly SceneAnimationSource[] _sources;
    private readonly Func<SceneAnimationSource, bool> _isCurrent;
    private readonly Func<SceneAnimationSource, FramePreview?> _preview;
    private readonly string? _unavailable;
    internal override int Count => _sources.Length + 1 + (_unavailable is null ? 0 : 1);

    internal TileAnimationChoices(IEnumerable<SceneAnimationSource> sources, string? current,
        Func<SceneAnimationSource, bool> isCurrent, Func<SceneAnimationSource, FramePreview?> preview)
    {
        _sources = sources.OrderBy(source => source.Definition.Key, StringComparer.OrdinalIgnoreCase).ToArray();
        _isCurrent = isCurrent;
        _preview = preview;

        if (!string.IsNullOrWhiteSpace(current) &&
            !_sources.Any(source => string.Equals(source.Definition.Key, current, StringComparison.OrdinalIgnoreCase)))
            _unavailable = current;
    }

    internal override ThumbnailChoice this[int index]
    {
        get
        {
            if (index == 0)
                return new(null, "(none)", null);

            if (index == _sources.Length + 1 && _unavailable is not null)
                return new(_unavailable, _unavailable + " (unavailable)", null, CanSelect: false);

            var source = _sources[index - 1];
            bool current = _isCurrent(source);
            string path = source.Resource.EntryName is { } entry
                ? $"{Path.GetFileName(source.Resource.Path)}/{entry}"
                : Path.GetFileName(source.Resource.Path);

            return new(source.Definition.Key, source.Definition.Key + " — " + path,
                current ? _preview(source) : null, current);
        }
    }

    internal override int IndexOf(object? value)
    {
        if (value is not string key || string.IsNullOrWhiteSpace(key))
            return 0;

        int index = Array.FindIndex(_sources,
            source => string.Equals(source.Definition.Key, key, StringComparison.OrdinalIgnoreCase));

        return index >= 0 ? index + 1 :
            string.Equals(_unavailable, key, StringComparison.OrdinalIgnoreCase) ? _sources.Length + 1 : -1;
    }
}
