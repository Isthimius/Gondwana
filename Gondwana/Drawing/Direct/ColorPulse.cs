using System.Runtime.CompilerServices;
using SkiaSharp;

namespace Gondwana.Drawing.Direct;

/// <summary>
/// Holds one color pulse's settings and evaluates its sine or triangle waveform.
/// </summary>
/// <remarks>
/// Callers own elapsed time, resolved colors, restoration, and invalidation. Supplying their
/// accumulated time preserves phase across configuration changes and keeps clock policies explicit.
/// This value type owns no rendering resources and requires no separate heap allocation.
/// </remarks>
internal struct ColorPulse
{
    public ColorPulse()
    {
        PeriodSec = 1f;
    }

    internal bool Enabled { get; private set; }
    internal SKColor From { get; private set; }
    internal SKColor To { get; private set; }
    internal float PeriodSec { get; private set; }
    internal bool Triangle { get; private set; }

    internal void Configure(
        SKColor from,
        SKColor to,
        float periodSec,
        bool enabled,
        bool triangle)
    {
        Enabled = enabled;
        From = from;
        To = to;
        PeriodSec = MathF.Max(0.0001f, periodSec);
        Triangle = triangle;
    }

    internal void Stop()
    {
        Enabled = false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly SKColor GetColor(float elapsedSeconds)
    {
        float phase = (elapsedSeconds / PeriodSec) % 1f;
        float t = Triangle
            ? (phase < 0.5f ? phase * 2f : 1f - (phase - 0.5f) * 2f)
            : 0.5f * (1f + MathF.Sin(phase * MathF.PI * 2f));

        return LerpColor(From, To, t);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static SKColor LerpColor(SKColor from, SKColor to, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        byte r = (byte)(from.Red + (to.Red - from.Red) * t);
        byte g = (byte)(from.Green + (to.Green - from.Green) * t);
        byte b = (byte)(from.Blue + (to.Blue - from.Blue) * t);
        byte a = (byte)(from.Alpha + (to.Alpha - from.Alpha) * t);

        return new SKColor(r, g, b, a);
    }
}
