using SkiaSharp;

namespace Gondwana.Demos.StarSiege;

/// <summary>Original, procedural arcade artwork packed into one tilesheet.</summary>
internal static class StarSiegeArt
{
    internal const int FrameSize = 96;

    internal static SKBitmap CreateBitmap()
    {
        var bitmap = new SKBitmap(FrameSize * 9, FrameSize, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        using var paint = new SKPaint { IsAntialias = true };
        for (int frame = 0; frame < 9; frame++)
        {
            canvas.Save();
            canvas.Translate(frame * FrameSize + 48, 48);

            switch (frame)
            {
                case 0:
                    Hull(canvas, paint, new SKColor(49, 153, 220), new(0, -44), new(16, -8), new(42, 25), new(40, 40), new(0, 23), new(-40, 40), new(-42, 25), new(-16, -8));
                    Disk(canvas, paint, 0, -9, 10, new SKColor(176, 250, 255));
                    Disk(canvas, paint, -16, 24, 6, SKColors.Cyan);
                    Disk(canvas, paint, 16, 24, 6, SKColors.Cyan);
                    break;
                case 1:
                    Hull(canvas, paint, new SKColor(202, 57, 107), new(-40, -30), new(-15, -18), new(0, -34), new(15, -18), new(40, -30), new(27, 15), new(0, 39), new(-27, 15));
                    Disk(canvas, paint, 0, 10, 9, SKColors.Orange);
                    break;
                case 2:
                    Hull(canvas, paint, new SKColor(134, 66, 218), new(-43, -25), new(-25, -39), new(-10, -15), new(10, -15), new(25, -39), new(43, -25), new(32, 30), new(0, 42), new(-32, 30));
                    Disk(canvas, paint, -20, 13, 8, SKColors.HotPink);
                    Disk(canvas, paint, 20, 13, 8, SKColors.HotPink);
                    break;
                case 3:
                    Hull(canvas, paint, new SKColor(178, 91, 45), new(-30, -42), new(30, -42), new(42, -10), new(30, 34), new(0, 44), new(-30, 34), new(-42, -10));
                    Disk(canvas, paint, 0, 16, 13, SKColors.Gold);
                    break;
                case 4:
                    Disk(canvas, paint, 0, 0, 43, SKColors.Cyan);
                    Disk(canvas, paint, 0, 0, 25, SKColors.White);
                    break;
                case 5:
                    Disk(canvas, paint, 0, 0, 43, SKColors.OrangeRed);
                    Disk(canvas, paint, 0, 0, 23, SKColors.Yellow);
                    break;
                case 6:
                    Hull(canvas, paint, new SKColor(76, 93, 135), new(-24, -44), new(24, -44), new(42, -16), new(36, 25), new(0, 45), new(-36, 25), new(-42, -16));
                    Disk(canvas, paint, 0, 7, 22, SKColors.DarkRed);
                    Disk(canvas, paint, 0, 7, 14, SKColors.OrangeRed);
                    Disk(canvas, paint, 0, 7, 6, SKColors.White);
                    break;
                case 7:
                    Hull(canvas, paint, new SKColor(125, 70, 128), new(-38, -35), new(38, -35), new(42, 17), new(17, 39), new(-17, 39), new(-42, 17));
                    Disk(canvas, paint, 0, 0, 22, SKColors.MediumVioletRed);
                    Disk(canvas, paint, 0, 11, 10, SKColors.Gold);
                    break;
                case 8:
                    Hull(canvas, paint, new SKColor(78, 115, 150), new(-36, -43), new(36, -43), new(44, 8), new(22, 41), new(-22, 41), new(-44, 8));
                    Disk(canvas, paint, 0, -9, 14, SKColors.DeepSkyBlue);
                    Disk(canvas, paint, 0, 18, 7, SKColors.White);
                    break;
            }

            canvas.Restore();
        }

        canvas.Flush();
        return bitmap;
    }

    private static void Hull(SKCanvas canvas, SKPaint paint, SKColor color, params SKPoint[] points)
    {
        using var path = new SKPath();
        path.MoveTo(points[0]);

        for (int i = 1; i < points.Length; i++)
            path.LineTo(points[i]);

        path.Close();
        paint.Style = SKPaintStyle.Fill;
        paint.Color = color;
        canvas.DrawPath(path, paint);
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = 3;
        paint.Color = new SKColor(214, 229, 245);
        canvas.DrawPath(path, paint);
        paint.Style = SKPaintStyle.Fill;
    }

    private static void Disk(SKCanvas canvas, SKPaint paint, float x, float y, float radius, SKColor color)
    {
        paint.Color = color;
        canvas.DrawCircle(x, y, radius, paint);
    }
}
