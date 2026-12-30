using System.ComponentModel;
using Gondwana.Navigation;
using Gondwana.Scenes.GSCN;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

internal sealed partial class ScenePreviewControl
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool PaintingNavigation { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal NavigationPreview? Navigation { get; private set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal IReadOnlySet<Point>? NavigationStroke { get; set; }

    internal NavigationPreview ShowNavigation(
        SceneLayerDefinition layer,
        Point? start,
        Point? goal,
        bool reachability,
        NavigationProfile? profile = null)
    {
        Navigation = new NavigationPreview(_renderer, layer, start, goal, reachability, profile);
        Invalidate();
        return Navigation;
    }

    internal void ClearNavigation()
    {
        if (Navigation is null)
            return;

        Navigation = null;
        Invalidate();
    }

    private void DrawNavigation(Graphics graphics, NavigationPreview navigation)
    {
        var layer = navigation.Layer;
        var projection = GetProjection(layer);
        using var stroke = new SolidBrush(Color.FromArgb(155, Color.DodgerBlue));
        using var blocked = new SolidBrush(Color.FromArgb(140, Color.Firebrick));
        using var costly = new SolidBrush(Color.FromArgb(112, Color.Orange));
        using var reachable = new SolidBrush(Color.FromArgb(70, Color.LimeGreen));
        using var isolated = new SolidBrush(Color.FromArgb(135, Color.MediumPurple));
        using var cross = new Pen(Color.MistyRose, 2f);
        using var route = new Pen(Color.Cyan, 3f);
        using var contrast = new Pen(Color.FromArgb(180, Color.Black), 5f);
        using var centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        // Render the actual cell polygons, including hexes and diamonds. Empty cells
        // can carry navigation data, and can also be isolated by surrounding walls.
        var cells = new Rectangle(0, 0, layer.Columns, layer.Rows);
        cells.Intersect(VisibleCells(projection));

        for (int y = cells.Top; y < cells.Bottom; y++)
        {
            for (int x = cells.Left; x < cells.Right; x++)
            {
                var cell = new Point(x, y);
                bool painting = NavigationStroke?.Contains(cell) == true;
                bool walkable = navigation.IsWalkable(cell);
                bool expensive = walkable && navigation.Cost(cell) > 1;
                bool inaccessible = walkable && navigation.Reachable is { } area && !area.ContainsKey(cell);

                if (!painting && walkable && !expensive && navigation.Reachable is null)
                    continue;

                var points = TileOutline(projection, layer, x, y).Select(ToScreen).ToArray();

                if (points.Length < 3)
                    continue;

                // While dragging, mark the pending edit in blue. Recompute the route once
                // when the stroke commits instead of running A* for every mouse sample.
                if (painting)
                {
                    graphics.FillPolygon(stroke, points);
                    continue;
                }

                var fill = reachable;

                if (!walkable)
                    fill = blocked;
                else if (inaccessible)
                    fill = isolated;
                else if (expensive)
                    fill = costly;

                graphics.FillPolygon(fill, points);

                if (walkable && !expensive)
                    continue;

                var bounds = ToScreen(TileBounds(projection, layer, x, y));
                var center = new PointF(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);

                if (!walkable)
                {
                    float radius = Math.Min(bounds.Width, bounds.Height) * .18f;
                    graphics.DrawLine(cross, center.X - radius, center.Y - radius, center.X + radius, center.Y + radius);
                    graphics.DrawLine(cross, center.X - radius, center.Y + radius, center.X + radius, center.Y - radius);
                }
                else if (expensive && bounds.Width >= 28 && bounds.Height >= 20)
                {
                    var text = navigation.Cost(cell).ToString("0.##");
                    var size = graphics.MeasureString(text, Font);

                    if (size.Width < bounds.Width)
                    {
                        graphics.FillRectangle(Brushes.Black, center.X - size.Width / 2, center.Y - size.Height / 2, size.Width, size.Height);
                        graphics.DrawString(text, Font, Brushes.White, center, centered);
                    }
                }
            }
        }

        if (navigation.Path is { Found: true } path)
        {
            for (int i = 1; i < path.Waypoints.Count; i++)
            {
                var previous = path.Waypoints[i - 1];
                var next = path.Waypoints[i];
                var from = Center(previous);
                var to = Center(next);

                // A wrapped step crosses the seam. Joining its canonical coordinates
                // would draw a false straight line across every obstacle in between.
                if (NavigationPreview.CrossesSeam(path, i))
                {
                    graphics.FillEllipse(Brushes.Cyan, from.X - 4, from.Y - 4, 8, 8);
                    graphics.FillEllipse(Brushes.Cyan, to.X - 4, to.Y - 4, 8, 8);
                    continue;
                }

                graphics.DrawLine(contrast, from, to);
                graphics.DrawLine(route, from, to);
            }
        }

        if (navigation.Start is { } start)
            DrawMarker(start, start == navigation.Goal ? "S/G" : "S");

        if (navigation.Goal is { } goal && goal != navigation.Start)
            DrawMarker(goal, "G");

        PointF Center(Point point)
        {
            var bounds = ToScreen(TileBounds(projection, layer, point.X, point.Y));
            return new PointF(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
        }

        void DrawMarker(Point cell, string name)
        {
            var point = Center(cell);
            var size = graphics.MeasureString(name, Font);
            float radius = Math.Max(size.Height, size.Width) / 2 + 2;
            var bounds = new RectangleF(point.X - radius, point.Y - radius, 2 * radius, 2 * radius);
            graphics.FillEllipse(Brushes.Black, bounds);
            graphics.DrawEllipse(Pens.Cyan, bounds);
            graphics.DrawString(name, Font, Brushes.White, point, centered);
        }
    }
}
