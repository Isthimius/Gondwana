using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Navigation;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Studio.Shared.WinForms.Preview;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>
/// Results for one active layer. Rebuild after an edit or endpoint change, never during a repaint.
/// The projection supplies the runtime grid geometry without registering a Scene or loading a game.
/// </summary>
internal sealed class NavigationPreview
{
    private readonly NavigationGrid _grid;
    private readonly NavigationProfile? _profile;

    internal SceneLayerDefinition Layer { get; }
    internal Point? Start { get; }
    internal Point? Goal { get; }
    internal NavigationPath? Path { get; }
    internal IReadOnlyDictionary<Point, double>? Reachable { get; }
    internal string Report { get; }

    internal NavigationPreview(
        ScenePreviewRenderer renderer,
        SceneLayerDefinition layer,
        Point? start,
        Point? goal,
        bool showReachability,
        NavigationProfile? profile = null)
    {
        _profile = profile;
        Layer = layer;
        Start = start;
        Goal = goal;
        _grid = new NavigationGrid(renderer.GetProjection(layer));

        // Many placements can share the same region. Index its frame settings once
        // per preview so a source edit is picked up on the very next rebuild.
        var regions = new Dictionary<TilesheetRegionDefinition, Dictionary<Point, NavigationSettings?>>();

        foreach (var tile in layer.Tiles)
        {
            if (tile.X < 0 || tile.X >= layer.Columns || tile.Y < 0 || tile.Y >= layer.Rows)
                continue;

            var settings = ResolveSettings(renderer, tile, regions);

            if (settings.GetValidationError() is { } error)
                throw new InvalidOperationException($"Cell ({tile.X}, {tile.Y})\n{error}");

            _grid.SetSettings(new Point(tile.X, tile.Y), settings);
        }

        var report = new List<string> { $"Start {Position(start)}   Goal {Position(goal)}" };

        if (start is { } origin && IsWalkable(origin))
        {
            if (showReachability)
            {
                Reachable = _grid.GetReachableTiles(origin, profile: _profile);
                report.Add($"{Reachable.Count:N0} reachable cells");
            }

            if (goal is { } destination && IsWalkable(destination))
            {
                Path = _grid.FindPath(origin, destination, _profile);
                report.Add(Path.Found
                    ? $"{Path.Waypoints.Count - 1} steps   Cost {Path.TotalCost:0.##}"
                    : "No route to the goal.");
            }
        }
        else if (start.HasValue)
        {
            report.Add("The start is blocked.");
        }

        if (goal is { } target && !IsWalkable(target))
            report.Add("The goal is blocked.");

        Report = string.Join(Environment.NewLine, report);
    }

    private static NavigationSettings ResolveSettings(
        ScenePreviewRenderer renderer,
        SceneLayerTileDefinition tile,
        Dictionary<TilesheetRegionDefinition, Dictionary<Point, NavigationSettings?>> regions)
    {
        // Use the same source precedence and representative animation frame as the canvas.
        var reference = renderer.ResolvePreviewFrame(tile);

        if (reference is not null)
        {
            var source = renderer.ResolveTilesheetSource(reference, tile.AnimationKey);

            if (source is not null && source.TryResolve(reference, out var region, out _) && region is not null)
            {
                if (!regions.TryGetValue(region, out var frames))
                {
                    frames = IndexFrames(region);
                    regions.Add(region, frames);
                }

                var cell = new Point(reference.XTile, reference.YTile);
                return NavigationSettings.Resolve(tile.Navigation, frames.GetValueOrDefault(cell), region.Navigation);
            }

            throw new InvalidOperationException($"Missing frame at {Position(new Point(tile.X, tile.Y))}.\nCheck Validation and reload sources.");
        }

        return NavigationSettings.Resolve(tile.Navigation, null, null);
    }

    private static Dictionary<Point, NavigationSettings?> IndexFrames(TilesheetRegionDefinition region)
    {
        var frames = new Dictionary<Point, NavigationSettings?>();

        // Validation reports null entries and duplicates. Keep the first usable
        // definition at each coordinate while the author repairs the source.
        foreach (var frame in region.Frames ?? [])
        {
            if (frame is not null)
                frames.TryAdd(new Point(frame.XTile, frame.YTile), frame.Navigation);
        }

        return frames;
    }

    internal static bool CrossesSeam(NavigationPath path, int waypointIndex)
    {
        // On a two-column ring both east and west lead to the same cell. The
        // actual offset tells us which side of the cell the unit passes through.
        var from = path.Waypoints[waypointIndex - 1];
        var offset = path.GetStepOffset(waypointIndex);
        return new Point(from.X + offset.X, from.Y + offset.Y) != path.Waypoints[waypointIndex];
    }

    private static string Position(Point? cell) => cell is { } point ? $"({point.X}, {point.Y})" : "—";

    internal bool IsWalkable(Point cell) => _grid.IsWalkable(cell, _profile);

    internal double Cost(Point cell) => _grid.GetTraversalCost(cell, _profile);

    internal string Describe(Point cell)
    {
        if (cell.X < 0 || cell.Y < 0 || cell.X >= Layer.Columns || cell.Y >= Layer.Rows)
            return "Select a cell.";

        string state = IsWalkable(cell) ? $"Cost {Cost(cell):0.##}" : "Blocked";

        if (IsWalkable(cell) && Reachable is not null && !Reachable.ContainsKey(cell))
            state += " • Isolated";

        return $"{Position(cell)}   {state}";
    }
}
