using System.Drawing.Drawing2D;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

public static partial class ToolbarGlyphs
{
    public enum DefinitionCommand { Add, Import, Duplicate, Remove, Rename }

    /// <summary>Assigns an owned New-document image to a standard WinForms menu item.</summary>
    public static void SetNewDocumentMenuGlyph(ToolStripMenuItem item) =>
        SetFileOperationGlyph(item, "new");

    /// <summary>Assigns an owned file-operation image without changing the item's text or action.</summary>
    public static void SetFileOperationGlyph(ToolStripItem item, string kind, int pixels = 16)
    {
        ArgumentNullException.ThrowIfNull(item);

        var image = Studio(kind, pixels, ToolingAppearance.Palette);
        item.Image = image;
        item.Disposed += (_, _) => image.Dispose();
    }

    public static Bitmap Studio(string kind, int pixels, ToolingPalette palette)
    {
        string? fileName = kind switch
        {
            "new" => "document-new.png",
            "open" => "document-open.png",
            "save" => "document-save.png",
            "save-all" => "document-save-all.png",
            "save-as" => "document-save-as.png",
            "folder" => "folder-activities.png",
            "refresh" => "view-refresh.png",
            "validate" => "preflight-verifier.png",
            _ => null
        };

        if (fileName is not null && ToolingIconResources.TryCreateBitmap(IconProvider.Oxygen, fileName, pixels) is { } oxygen)
            return oxygen;

        var bitmap = new Bitmap(pixels, pixels);

        using (var g = Graphics.FromImage(bitmap))
        using (var pen = new Pen(palette.Foreground, 2f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        })
        {
            ToolbarGlyphs.Prepare(g, pixels, 24);
            void Lines(params PointF[] points) => g.DrawLines(pen, points);

            void Line(
                float x1,
                float y1,
                float x2,
                float y2) => g.DrawLine(
                pen,
                x1,
                y1,
                x2,
                y2);

            switch (kind)
            {
                case "Boolean":
                    g.DrawArc(pen, 2, 6, 12, 12, 90, 180);
                    g.DrawArc(pen, 10, 6, 12, 12, 270, 180);
                    Line(8, 6, 16, 6);
                    Line(8, 18, 16, 18);

                    using (var knob = new SolidBrush(palette.Accent))
                        g.FillEllipse(knob, 12, 8, 8, 8);

                    break;
                case "Number":
                    Line(10, 3, 7, 21);
                    Line(17, 3, 14, 21);
                    Line(4, 9, 21, 9);
                    Line(3, 15, 20, 15);
                    break;
                case "Trigger":
                    using (var bolt = new SolidBrush(palette.Accent))
                        g.FillPolygon(bolt, new Point[] { new(13, 2), new(4, 14), new(11, 14), new(9, 22), new(21, 9), new(14, 9) });

                    break;
                case "parameter":
                    using (var knob = new SolidBrush(palette.Accent))
                    {
                        foreach (var (x, y) in new[] { (8, 5), (16, 12), (10, 19) })
                        {
                            Line(3, y, 21, y);
                            g.FillEllipse(knob, x - 3, y - 3, 6, 6);
                        }
                    }

                    break;
                case "back":
                    Lines(new(11, 5), new(4, 12), new(11, 19));
                    Line(4, 12, 20, 12);
                    break;
                case "forward":
                    Lines(new(13, 5), new(20, 12), new(13, 19));
                    Line(4, 12, 20, 12);
                    break;
                case "new":
                    Lines(
                        new(6, 3),
                        new(15, 3),
                        new(19, 7),
                        new(19, 13));

                    Lines(new(15, 3), new(15, 7), new(19, 7));
                    Lines(new(6, 3), new(6, 21), new(13, 21));

                    Line(
                        17,
                        16,
                        17,
                        22);

                    Line(
                        14,
                        19,
                        20,
                        19);

                    break;
                case "open":
                case "folder":
                    Lines(
                        new(2, 8),
                        new(2, 5),
                        new(9, 5),
                        new(11, 8),
                        new(21, 8),
                        new(21, 19),
                        new(3, 19),
                        new(2, 8));

                    if (kind == "open")
                    {
                        Lines(
                            new(5, 12),
                            new(22, 12),
                            new(19, 21),
                            new(3, 21),
                            new(5, 12));
                    }

                    break;
                case "save":
                case "save-as":
                case "save-all":
                    if (kind == "save-all")
                    {
                        Lines(
                            new(3, 6),
                            new(3, 3),
                            new(17, 3),
                            new(20, 6),
                            new(20, 17));

                        // Leave room for the front sheet stroke and antialiasing at the edge.
                        g.TranslateTransform(1, 1);
                    }

                    Lines(
                        new(4, 3),
                        new(16, 3),
                        new(20, 7),
                        new(20, 21),
                        new(4, 21),
                        new(4, 3));

                    Lines(
                        new(8, 3),
                        new(8, 10),
                        new(16, 10),
                        new(16, 3));

                    Lines(
                        new(8, 21),
                        new(8, 14),
                        new(16, 14),
                        new(16, 21));

                    break;
                case "refresh":
                    g.DrawArc(
                        pen,
                        4,
                        4,
                        16,
                        16,
                        35,
                        285);

                    Lines(new(17, 3), new(21, 5), new(20, 10));
                    break;
                case "preview":
                    Lines(
                        new(8, 4),
                        new(20, 12),
                        new(8, 20),
                        new(8, 4));

                    break;
                case "validate":
                    g.DrawEllipse(
                        pen,
                        3,
                        3,
                        18,
                        18);

                    Lines(new(7, 12), new(11, 16), new(17, 9));
                    break;
            }
        }

        return bitmap;
    }

    public static Bitmap Definition(DefinitionCommand command, int pixels, ToolingPalette palette)
    {
        EditingCommand? editing = command switch
        {
            DefinitionCommand.Add => EditingCommand.Add,
            DefinitionCommand.Import => EditingCommand.Import,
            DefinitionCommand.Duplicate => EditingCommand.Duplicate,
            DefinitionCommand.Remove => EditingCommand.Remove,
            DefinitionCommand.Rename => EditingCommand.Rename,
            _ => null
        };

        if (editing is { } selected && CreateEditingBitmap(selected, pixels) is { } oxygen)
            return oxygen;

        var image = new Bitmap(pixels, pixels);

        using (var graphics = Graphics.FromImage(image))
        using (var pen = new Pen(palette.Foreground, 3f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        })
        using (var accent = new Pen(palette.Accent, 3.5f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        })
        {
            ToolbarGlyphs.Prepare(graphics, pixels, 48);

            switch (command)
            {
                case DefinitionCommand.Add:
                    graphics.DrawLines(pen, new PointF[] { new(10, 7), new(27, 7), new(36, 16), new(36, 27) });
                    graphics.DrawLines(pen, new PointF[] { new(10, 7), new(10, 41), new(25, 41) });
                    graphics.DrawLines(pen, new PointF[] { new(27, 7), new(27, 16), new(36, 16) });

                    graphics.DrawLine(
                        accent,
                        34,
                        30,
                        34,
                        44);

                    graphics.DrawLine(
                        accent,
                        27,
                        37,
                        41,
                        37);

                    break;
                case DefinitionCommand.Import:
                    graphics.DrawLines(pen, new PointF[] { new(9, 31), new(9, 41), new(39, 41), new(39, 31) });

                    graphics.DrawLine(
                        accent,
                        24,
                        6,
                        24,
                        31);

                    graphics.DrawLines(accent, new PointF[] { new(14, 22), new(24, 32), new(34, 22) });
                    break;
                case DefinitionCommand.Duplicate:
                    graphics.DrawRectangle(
                        pen,
                        8,
                        7,
                        25,
                        29);

                    graphics.DrawRectangle(
                        pen,
                        16,
                        15,
                        25,
                        29);

                    break;
                case DefinitionCommand.Remove:
                    graphics.DrawLine(
                        pen,
                        10,
                        13,
                        38,
                        13);

                    graphics.DrawLine(
                        pen,
                        18,
                        8,
                        30,
                        8);

                    graphics.DrawLines(pen, new PointF[] { new(13, 18), new(16, 41), new(32, 41), new(35, 18) });

                    graphics.DrawLine(
                        pen,
                        21,
                        23,
                        21,
                        35);

                    graphics.DrawLine(
                        pen,
                        27,
                        23,
                        27,
                        35);

                    break;
                case DefinitionCommand.Rename:
                    graphics.DrawLines(pen, new PointF[] { new(9, 8), new(30, 8), new(37, 15), new(37, 23) });
                    graphics.DrawLines(pen, new PointF[] { new(9, 8), new(9, 41), new(19, 41) });
                    graphics.DrawLines(pen, new PointF[] { new(30, 8), new(30, 15), new(37, 15) });

                    graphics.DrawLines(
                        accent,
                        new PointF[] { new(22, 35), new(36, 21), new(42, 27), new(28, 41), new(22, 41), new(22, 35) });

                    graphics.DrawLine(
                        accent,
                        33,
                        24,
                        39,
                        30);

                    break;
            }
        }

        return image;
    }
}
