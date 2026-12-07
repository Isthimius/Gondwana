using System.Drawing.Drawing2D;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

internal sealed record SceneSpriteVisual(
    SpritePlacementDefinition Placement,
    SpriteConfigurationDefinition Sprite,
    SceneLayerDefinition Layer,
    SceneSpriteArtwork? Artwork,
    Size InitialFrameSize)
{
    internal bool SameInstance(SceneSpriteVisual other) => ReferenceEquals(Placement, other.Placement);

    internal Rectangle Bounds(SceneLayer projection, PointF position)
    {
        var sprite = Sprite;

        var size = sprite.RenderSize;

        if (size.IsEmpty)
            size = SpriteManager.Instance.SizeNewSpritesToSceneLayer
                ? new Size(projection.TileWidth, projection.TileHeight)
                : InitialFrameSize;

        return Gondwana.Drawing.Sprites.Sprite.GetPlacementBounds(
            projection,
            position,
            size,
            sprite.HorizAlign,
            sprite.VertAlign,
            new(sprite.NudgeX, sprite.NudgeY));
    }

    internal static IEnumerable<SceneSpriteVisual> InDrawOrder(IEnumerable<SceneSpriteVisual> visuals,
        SceneLayerDefinition layer, SceneLayer projection) =>
        visuals.Where(visual => ReferenceEquals(visual.Layer, layer))
            .OrderBy(visual => Math.Max(1, visual.Sprite.ZOrder))
            .ThenBy(visual =>
                visual.Bounds(projection, visual.Placement.Position).Bottom - (visual.Artwork?.BottomOverhang ?? 0) - 1)
            .ThenBy(visual => visual.Placement.Position.X)
            .ThenBy(visual => visual.Placement.Id);

    internal RectangleF RotatedBounds(SceneLayer projection)
    {
        var bounds = Bounds(projection, Placement.Position);
        var corners = new PointF[]
        {
            bounds.Location, new(bounds.Right, bounds.Top), new(bounds.Right, bounds.Bottom),
            new(bounds.Left, bounds.Bottom)
        };

        using var rotation = new Matrix();
        rotation.RotateAt(Sprite.Rotation, new PointF(bounds.X + bounds.Width / 2f, bounds.Y + bounds.Height / 2f));
        rotation.TransformPoints(corners);

        return RectangleF.FromLTRB(
            corners.Min(point => point.X),
            corners.Min(point => point.Y),
            corners.Max(point => point.X),
            corners.Max(point => point.Y));
    }

    internal void Draw(Graphics graphics, RectangleF bounds, bool selected = false, bool ghost = false)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;

        var state = graphics.Save();

        try
        {
            using var transform = new Matrix();
            transform.RotateAt(Sprite.Rotation, new PointF(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2));
            graphics.MultiplyTransform(transform);

            if (Artwork is { } artwork)
                graphics.DrawImage(
                    artwork.Image,
                    bounds,
                    artwork.Bounds,
                    GraphicsUnit.Pixel);
            else
            {
                using var placeholder = new SolidBrush(
                    Color.FromArgb(
                        125,
                        115,
                        65,
                        140));

                graphics.FillRectangle(placeholder, bounds);
                using var cross = new Pen(Color.Plum);

                graphics.DrawLine(
                    cross,
                    bounds.Left,
                    bounds.Top,
                    bounds.Right,
                    bounds.Bottom);

                graphics.DrawLine(
                    cross,
                    bounds.Right,
                    bounds.Top,
                    bounds.Left,
                    bounds.Bottom);
            }

            if (ghost || selected)
            {
                using var outline = new Pen(Color.MediumSpringGreen, 2f)
                { DashStyle = ghost ? DashStyle.Dash : DashStyle.Solid };

                graphics.DrawRectangle(
                    outline,
                    bounds.X,
                    bounds.Y,
                    bounds.Width,
                    bounds.Height);
            }
        }
        finally
        {
            graphics.Restore(state);
        }
    }
}
