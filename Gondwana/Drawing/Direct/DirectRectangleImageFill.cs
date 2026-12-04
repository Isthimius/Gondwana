using SkiaSharp;
using ImageFillMode = Gondwana.Drawing.Direct.DirectRectangle.ImageFillMode;

namespace Gondwana.Drawing.Direct;

/// <summary>
/// Draws borrowed rectangle image fills using caller-owned settings and cached paint.
/// </summary>
/// <remarks>
/// This helper retains no state or resources between draws. DirectRectangle keeps
/// source references, paint and shader lifetimes, configuration, and invalidation.
/// </remarks>
internal static class DirectRectangleImageFill
{
    internal static void Draw(
        SKCanvas canvas,
        SKRect fillRect,
        SKImage? image,
        SKBitmap? bitmap,
        ImageFillMode mode,
        float scale,
        SKPoint offsetPx,
        float cornerRadius,
        SKPaint paint)
    {
        int sourceWidth = image?.Width ?? bitmap?.Width ?? 0;
        int sourceHeight = image?.Height ?? bitmap?.Height ?? 0;

        if (sourceWidth <= 0 || sourceHeight <= 0)
            return;

        canvas.Save();

        try
        {
            using var clipPath = new SKPath();

            if (cornerRadius > 0f)
                clipPath.AddRoundRect(fillRect, cornerRadius, cornerRadius);
            else
                clipPath.AddRect(fillRect);

            canvas.ClipPath(
                clipPath,
                SKClipOperation.Intersect,
                antialias: cornerRadius > 0f);

            var source = new SKRect(
                0f,
                0f,
                sourceWidth,
                sourceHeight);

            if (mode == ImageFillMode.Repeat)
            {
                if (image is not null)
                {
                    DrawRepeatedImage(
                        canvas,
                        image,
                        source,
                        fillRect,
                        scale,
                        offsetPx,
                        paint);
                }
                else
                {
                    DrawRepeatedBitmap(
                        canvas,
                        bitmap!,
                        source,
                        fillRect,
                        scale,
                        offsetPx,
                        paint);
                }
            }
            else
            {
                SKRect destination = ComputeImageDestination(
                    fillRect,
                    source,
                    mode);

                if (image is not null)
                {
                    canvas.DrawImage(
                        image,
                        source,
                        destination,
                        paint);
                }
                else
                {
                    canvas.DrawBitmap(
                        bitmap!,
                        source,
                        destination,
                        paint);
                }
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private static void DrawRepeatedImage(
        SKCanvas canvas,
        SKImage image,
        SKRect source,
        SKRect fillRect,
        float scale,
        SKPoint offsetPx,
        SKPaint paint)
    {
        float tileWidth = image.Width * scale;
        float tileHeight = image.Height * scale;

        float offsetX = PositiveModulo(offsetPx.X, tileWidth);
        float offsetY = PositiveModulo(offsetPx.Y, tileHeight);

        float startX = fillRect.Left + offsetX;
        float startY = fillRect.Top + offsetY;

        if (startX > fillRect.Left)
            startX -= tileWidth;

        if (startY > fillRect.Top)
            startY -= tileHeight;

        for (float y = startY; y < fillRect.Bottom; y += tileHeight)
        {
            for (float x = startX; x < fillRect.Right; x += tileWidth)
            {
                canvas.DrawImage(
                    image,
                    source,
                    new SKRect(
                        x,
                        y,
                        x + tileWidth,
                        y + tileHeight),
                    paint);
            }
        }
    }

    private static void DrawRepeatedBitmap(
        SKCanvas canvas,
        SKBitmap bitmap,
        SKRect source,
        SKRect fillRect,
        float scale,
        SKPoint offsetPx,
        SKPaint paint)
    {
        float tileWidth = bitmap.Width * scale;
        float tileHeight = bitmap.Height * scale;

        float offsetX = PositiveModulo(offsetPx.X, tileWidth);
        float offsetY = PositiveModulo(offsetPx.Y, tileHeight);

        float startX = fillRect.Left + offsetX;
        float startY = fillRect.Top + offsetY;

        if (startX > fillRect.Left)
            startX -= tileWidth;

        if (startY > fillRect.Top)
            startY -= tileHeight;

        for (float y = startY; y < fillRect.Bottom; y += tileHeight)
        {
            for (float x = startX; x < fillRect.Right; x += tileWidth)
            {
                canvas.DrawBitmap(
                    bitmap,
                    source,
                    new SKRect(
                        x,
                        y,
                        x + tileWidth,
                        y + tileHeight),
                    paint);
            }
        }
    }

    private static SKRect ComputeImageDestination(
        SKRect bounds,
        SKRect source,
        ImageFillMode mode)
    {
        if (mode == ImageFillMode.Stretch)
            return bounds;

        if (mode == ImageFillMode.Center)
        {
            float x = bounds.MidX - source.Width * 0.5f;
            float y = bounds.MidY - source.Height * 0.5f;

            return new SKRect(
                x,
                y,
                x + source.Width,
                y + source.Height);
        }

        float scaleX = bounds.Width / source.Width;
        float scaleY = bounds.Height / source.Height;

        float scale = mode switch
        {
            ImageFillMode.Fit => MathF.Min(scaleX, scaleY),
            ImageFillMode.Fill => MathF.Max(scaleX, scaleY),
            ImageFillMode.PixelPerfect => MathF.Max(
                1f,
                MathF.Floor(MathF.Min(scaleX, scaleY))),
            _ => 1f
        };

        float width = source.Width * scale;
        float height = source.Height * scale;
        float left = bounds.MidX - width * 0.5f;
        float top = bounds.MidY - height * 0.5f;

        return new SKRect(
            left,
            top,
            left + width,
            top + height);
    }

    private static float PositiveModulo(float value, float modulus)
    {
        float remainder = value % modulus;

        return remainder < 0f
            ? remainder + modulus
            : remainder;
    }
}
