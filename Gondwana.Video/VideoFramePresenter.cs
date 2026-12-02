using System.Drawing;
using Gondwana.Drawing.Direct;
using SkiaSharp;

namespace Gondwana.Video;

/// <summary>Reusable latest-frame presentation for engine drawings and desktop previews.</summary>
/// <remarks>Publish/Reset may run on decoder threads. Update, Draw and Dispose belong to one presentation thread.
/// Owns frame buffers, but never owns or controls a player. Dispose before joining decoder callbacks.</remarks>
public sealed class VideoFramePresenter : IDisposable
{
    private readonly VideoFrameMailbox _mailbox = new();
    private readonly int _maximumFramePixels;
    private SKBitmap? _frame;

    /// <summary>Creates a bounded frame presenter.</summary>
    /// <param name="maximumFramePixels">Maximum source pixels retained in each frame buffer.</param>
    public VideoFramePresenter(int maximumFramePixels = int.MaxValue / 4)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumFramePixels);
        _maximumFramePixels = maximumFramePixels;
    }

    /// <summary>Copies a borrowed frame before its decoder callback returns.</summary>
    /// <param name="frame">The callback-scoped BGRX frame.</param>
    public void Publish(VideoFrameReadyEventArgs frame)
    {
        if ((long)frame.Width * frame.Height > _maximumFramePixels)
            throw new InvalidDataException($"Video exceeds the {_maximumFramePixels:N0}-pixel frame limit.");

        _mailbox.Publish(frame);
    }

    /// <summary>Clears queued frames when the source changes; Update clears the displayed frame.</summary>
    public void Reset() => _mailbox.Reset();

    /// <summary>Consumes the latest frame on the presentation thread.</summary>
    /// <returns>Whether the displayed frame changed and needs repainting.</returns>
    public bool Update() => _mailbox.Consume(ref _frame);

    /// <summary>Draws the retained frame, fitting and clipping it to the requested bounds.</summary>
    /// <param name="canvas">The presentation canvas.</param>
    /// <param name="bounds">Destination bounds in canvas coordinates.</param>
    /// <param name="stretch">The scaling mode.</param>
    public void Draw(SKCanvas canvas, RectangleF bounds, StretchMode stretch = StretchMode.Uniform)
    {
        if (_frame is not { } bitmap)
            return;

        var destination = ComputeDestRect(
            bounds,
            bitmap.Width,
            bitmap.Height,
            stretch);
        canvas.Save();
        canvas.ClipRect(new SKRect(
            bounds.Left,
            bounds.Top,
            bounds.Right,
            bounds.Bottom));
        canvas.DrawBitmap(bitmap, destination);
        canvas.Restore();
    }

    /// <summary>Closes the callback mailbox and releases presentation-owned pixels.</summary>
    public void Dispose()
    {
        _mailbox.Dispose();
        _frame?.Dispose();
        _frame = null;
    }

    internal static SKRect ComputeDestRect(
        RectangleF bounds,
        int srcW,
        int srcH,
        StretchMode mode)
    {
        var b = bounds;

        var dst = new SKRect(
            b.Left,
            b.Top,
            b.Right,
            b.Bottom);

        if (mode == StretchMode.Fill || srcW <= 0 || srcH <= 0)
            return dst;

        float bw = b.Width;
        float bh = b.Height;
        float arSrc = (float)srcW / srcH;
        float arDst = bw / bh;

        if (mode == StretchMode.None)
            return new SKRect(
                b.Left,
                b.Top,
                b.Left + srcW,
                b.Top + srcH);

        if (mode == StretchMode.Uniform)
        {
            if (arSrc > arDst)
            {
                float w = bw;
                float h = w / arSrc;
                float y = b.Top + (bh - h) / 2f;

                return new SKRect(
                    b.Left,
                    y,
                    b.Left + w,
                    y + h);
            }
            else
            {
                float h = bh;
                float w = h * arSrc;
                float x = b.Left + (bw - w) / 2f;

                return new SKRect(
                    x,
                    b.Top,
                    x + w,
                    b.Top + h);
            }
        }

        // UniformToFill
        if (arSrc < arDst)
        {
            float w = bw;
            float h = w / arSrc;
            float y = b.Top + (bh - h) / 2f;

            return new SKRect(
                b.Left,
                y,
                b.Left + w,
                y + h);
        }
        else
        {
            float h = bh;
            float w = h * arSrc;
            float x = b.Left + (bw - w) / 2f;

            return new SKRect(
                x,
                b.Top,
                x + w,
                b.Top + h);
        }
    }
}
