using System.Globalization;
using System.Reflection;
using Gondwana.Timers;

namespace Gondwana.Tests;

/// <summary>
/// Contains unit tests for core utility and timer support types.
/// </summary>
public sealed class CoreUtilityTests
{
    /// <summary>
    /// Verifies that high-resolution timer duration and elapsed calculations are non-negative.
    /// </summary>
    [Fact]
    public void HighResTimer_GetDurationAndElapsedSince_AreNonNegative()
    {
        var start = HighResTimer.GetCurrentTick();
        var stop = start + HighResTimer.TicksPerSecond;

        var duration = HighResTimer.GetDuration(start, stop);
        var elapsed = HighResTimer.GetElapsedSince(start);

        Assert.Equal(1f, duration, 3);
        Assert.True(elapsed >= 0f);
        Assert.True(HighResTimer.TicksPerSecond > 0);
    }
}
