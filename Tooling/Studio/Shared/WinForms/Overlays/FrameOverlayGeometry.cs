using System.Drawing.Drawing2D;
using Gondwana.Drawing.Tilesheets.GTS;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Source-pixel geometry shared by tilesheet and animation frame previews.</summary>
internal readonly record struct FrameOverlayGeometry(
    Rectangle Frame,
    RectangleF Padding,
    RectangleF Overhang,
    Rectangle Collision)
{
    /// <summary>Uses the frame collision override when present, otherwise the region default.</summary>
    internal static FrameOverlayGeometry Create(
        TilesheetRegionDefinition region,
        Rectangle bounds,
        TilesheetFrameDefinition? frame) =>
        new(
            bounds,
            RectangleF.FromLTRB(
                (float)bounds.X - region.TilePadding.Left,
                (float)bounds.Y - region.TilePadding.Top,
                (float)bounds.X + bounds.Width + region.TilePadding.Right,
                (float)bounds.Y + bounds.Height + region.TilePadding.Bottom),
            // The source frame already contains the overhanging artwork.
            RectangleF.FromLTRB(
                (float)bounds.X + region.Overhang.Left,
                (float)bounds.Y + region.Overhang.Top,
                (float)bounds.X + bounds.Width - region.Overhang.Right,
                (float)bounds.Y + bounds.Height - region.Overhang.Bottom),
            (frame?.CollisionAdjust ?? region.CollisionAdjust).ApplyTo(bounds));

    /// <summary>Includes outward geometry only for visible overlays, without adding viewport padding.</summary>
    internal RectangleF VisibleBounds(Func<OverlayKind, bool> visible)
    {
        RectangleF result = Frame;

        Include(OverlayKind.Padding, Padding);
        Include(OverlayKind.Collision, Collision);
        return result;

        void Include(OverlayKind kind, RectangleF bounds)
        {
            if (visible(kind) && bounds.Width >= 0 && bounds.Height >= 0)
                result = RectangleF.Union(result, bounds);
        }
    }

    /// <summary>Draws the existing GTS frame legend styles in source coordinates at a uniform display scale.</summary>
    internal void Draw(
        Graphics graphics,
        OverlaySettings colors,
        Func<OverlayKind, bool> visible,
        float zoom,
        bool selected)
    {
        if (visible(OverlayKind.Padding))
            Outline(graphics, Padding, colors[OverlayKind.Padding], zoom, style: DashStyle.Dot);

        if (visible(OverlayKind.Overhang) && Overhang.Width > 0 && Overhang.Height > 0)
            Outline(graphics, Overhang, colors[OverlayKind.Overhang], zoom, style: DashStyle.Dash);

        if (visible(OverlayKind.Frames))
            Outline(graphics, Frame, colors[OverlayKind.Frames], zoom);

        if (visible(OverlayKind.Collision))
            Outline(graphics, Collision, colors[OverlayKind.Collision], zoom, style: DashStyle.DashDot);

        if (selected && visible(OverlayKind.SelectedFrame))
            Outline(graphics, Frame, colors[OverlayKind.SelectedFrame], zoom, width: 3);
    }

    /// <summary>Draws an outline with a constant screen-pixel stroke width.</summary>
    internal static void Outline(
        Graphics graphics,
        RectangleF rectangle,
        Color color,
        float zoom,
        float width = 1,
        DashStyle style = DashStyle.Solid)
    {
        if (rectangle.Width < 0 || rectangle.Height < 0)
            return;

        using var pen = new Pen(color, width / zoom) { DashStyle = style };

        graphics.DrawRectangle(
            pen,
            rectangle.X,
            rectangle.Y,
            rectangle.Width,
            rectangle.Height);
    }
}
