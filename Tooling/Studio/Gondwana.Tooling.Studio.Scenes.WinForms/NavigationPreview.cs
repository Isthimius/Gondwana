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
        bool showReachability)
    {
        Layer = layer;
        Start = start;
        Goal = goal;
        _grid = new NavigationGrid(renderer.GetProjection(layer));

        foreach (var tile in layer.Tiles)
        {
            if (tile.X < 0 || tile.X >= layer.Columns || tile.Y < 0 || tile.Y >= layer.Rows)
                continue;

            var settings = ResolveSettings(renderer, tile);

            if (settings.GetValidationError() is { } error)
                throw new InvalidOperationException($"Cell ({tile.X}, {tile.Y})\n{error}");

            _grid.SetSettings(new Point(tile.X, tile.Y), settings);
        }

        var report = new List<string> { $"Start {Position(start)}   Goal {Position(goal)}" };

        if (start is { } origin && _grid.IsWalkable(origin))
        {
            if (showReachability)
            {
                Reachable = _grid.GetReachableTiles(origin);
                report.Add($"{Reachable.Count:N0} reachable cells");
            }

            if (goal is { } destination && _grid.IsWalkable(destination))
            {
                Path = _grid.FindPath(origin, destination);
                report.Add(Path.Found
                    ? $"{Path.Waypoints.Count - 1} steps   Cost {Path.TotalCost:0.##}"
                    : "No route to the goal.");
            }
        }
        else if (start.HasValue)
        {
            report.Add("The start is blocked.");
        }

        if (goal is { } target && !_grid.IsWalkable(target))
            report.Add("The goal is blocked.");

        Report = string.Join(Environment.NewLine, report);
    }

    private static NavigationSettings ResolveSettings(ScenePreviewRenderer renderer, SceneLayerTileDefinition tile)
    {
        // Use the same source precedence and representative animation frame as the canvas.
        var reference = renderer.ResolvePreviewFrame(tile);

        if (reference is not null)
        {
            var source = renderer.ResolveTilesheetSource(reference, tile.AnimationKey);

            if (source is not null && source.TryResolve(reference, out var region, out _) && region is not null)
            {
                var frame = region.Frames.FirstOrDefault(candidate =>
                    candidate.XTile == reference.XTile && candidate.YTile == reference.YTile);

                return NavigationSettings.Resolve(tile.Navigation, frame?.Navigation, region.Navigation);
            }

            throw new InvalidOperationException($"Missing frame at {Position(new Point(tile.X, tile.Y))}.\nCheck Validation and reload sources.");
        }

        return NavigationSettings.Resolve(tile.Navigation, null, null);
    }

    private static string Position(Point? cell) => cell is { } point ? $"({point.X}, {point.Y})" : "—";

    internal bool IsWalkable(Point cell) => _grid.IsWalkable(cell);

    internal double Cost(Point cell) => _grid.GetTraversalCost(cell);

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
