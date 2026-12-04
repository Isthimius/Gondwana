using System.Reflection;
using Gondwana.Timers;
using EngineTimer = Gondwana.Timers.Timer;

namespace Gondwana.Tests;

/// <summary>
/// Contains unit tests for the <see cref="EngineTimer"/> class.
/// </summary>
[Collection("NonParallelTimerTests")]
public sealed class TimerTests : IDisposable
{
    /// <summary>
    /// Initializes the timer registry to a known state before each test.
    /// </summary>
    public TimerTests()
    {
        TimerManager.Instance.Clear();
        TimerManager.Instance.PausedAll = false;
    }

    /// <summary>
    /// Verifies that adding a timer with an explicit identifier registers it for lookup.
    /// </summary>
    [Fact]
    public void AddAndGet_WithExplicitId_RegistersTimer()
    {
        var timer = TimerManager.Instance.Add(
            "explicit",
            TimerType.PreCycle,
            TimerCycles.Repeating,
            0.01);

        Assert.Equal("explicit", timer.TimerID);
        Assert.Same(timer, TimerManager.Instance.Get("explicit"));
        Assert.True(timer.Length > 0);
        Assert.Equal(1, TimerManager.Instance.Count);
    }

    /// <summary>
    /// Verifies that adding a timer without an identifier generates and registers one.
    /// </summary>
    [Fact]
    public void AddWithoutId_GeneratesAndRegistersTimer()
    {
        var timer = TimerManager.Instance.Add(TimerType.PostCycle, TimerCycles.Once, 0.01);

        Assert.False(string.IsNullOrWhiteSpace(timer.TimerID));
        Assert.Contains(timer.TimerID, TimerManager.Instance.TimerIDs);
    }

    /// <summary>
    /// Verifies that timer lengths must be finite, positive, and representable as high-resolution ticks.
    /// </summary>
    /// <param name="length">The length value for this test case.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(-0.01)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.MaxValue)]
    public void Add_WithInvalidLength_Throws(double length)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TimerManager.Instance.Add(
                "invalid",
                TimerType.PreCycle,
                TimerCycles.Repeating,
                length));

        Assert.Equal(0, TimerManager.Instance.Count);
    }

    /// <summary>
    /// Verifies that a positive duration which truncates to zero high-resolution ticks is rejected.
    /// </summary>
    [Fact]
    public void Add_WithSubTickLength_Throws()
    {
        double length = 0.5 / HighResTimer.TicksPerSecond;

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TimerManager.Instance.Add(
                "sub-tick",
                TimerType.PreCycle,
                TimerCycles.Repeating,
                length));

        Assert.Equal(0, TimerManager.Instance.Count);
    }

    /// <summary>
    /// Verifies that removing an existing or missing timer identifier is safe.
    /// </summary>
    [Fact]
    public void Remove_ExistingAndMissingId_AreSafe()
    {
        TimerManager.Instance.Add(
            "to-remove",
            TimerType.PreCycle,
            TimerCycles.Repeating,
            0.01);

        TimerManager.Instance.Remove("to-remove");
        TimerManager.Instance.Remove("missing");

        Assert.Equal(0, TimerManager.Instance.Count);
    }

    /// <summary>
    /// Verifies that clearing all timers removes every registered timer.
    /// </summary>
    [Fact]
    public void ClearAll_RemovesAllTimers()
    {
        TimerManager.Instance.Add(
            "a",
            TimerType.PreCycle,
            TimerCycles.Repeating,
            0.01);

        TimerManager.Instance.Add(
            "b",
            TimerType.PostCycle,
            TimerCycles.Once,
            0.01);

        TimerManager.Instance.Clear();

        Assert.Equal(0, TimerManager.Instance.Count);
        Assert.Empty(TimerManager.Instance.TimerIDs);
    }

    /// <summary>
    /// Verifies that disposing a timer removes it from the registry.
    /// </summary>
    [Fact]
    public void Dispose_RemovesTimer()
    {
        var timer = TimerManager.Instance.Add(
            "disposable",
            TimerType.PreCycle,
            TimerCycles.Repeating,
            0.01);

        timer.Dispose();
        timer.Dispose();

        Assert.Equal(0, TimerManager.Instance.Count);
        Assert.DoesNotContain("disposable", TimerManager.Instance.TimerIDs);
    }

    /// <summary>
    /// Verifies that raising timer events invokes the tick handler for timers of the matching type.
    /// </summary>
    [Fact]
    public void RaiseTimerEvents_InvokesTickForMatchingType()
    {
        var timer = TimerManager.Instance.Add(
            "pre",
            TimerType.PreCycle,
            TimerCycles.Repeating,
            0.01);

        var ticks = 0;
        timer.Tick += () => ticks++;

        var engineTick = HighResTimer.GetCurrentTick() + timer.Length;
        InvokeRaiseTimerEvents(TimerType.PreCycle, engineTick);

        Assert.True(ticks >= 1);
    }

    /// <summary>
    /// Verifies that raising timer events does not invoke timers of a different type.
    /// </summary>
    [Fact]
    public void RaiseTimerEvents_DoesNotInvokeWhenTypeDiffers()
    {
        var timer = TimerManager.Instance.Add(
            "post",
            TimerType.PostCycle,
            TimerCycles.Repeating,
            0.01);

        var ticks = 0;
        timer.Tick += () => ticks++;

        var engineTick = HighResTimer.GetCurrentTick() + timer.Length;
        InvokeRaiseTimerEvents(TimerType.PreCycle, engineTick);

        Assert.Equal(0, ticks);
    }

    /// <summary>
    /// Verifies that a once timer is removed after its tick event is raised.
    /// </summary>
    [Fact]
    public void RaiseTimerEvents_OnceTimerIsRemovedAfterTick()
    {
        var timer = TimerManager.Instance.Add(
            "once",
            TimerType.PreCycle,
            TimerCycles.Once,
            0.01);

        var ticks = 0;
        timer.Tick += () => ticks++;

        var engineTick = GetLastEventTick(timer) + timer.Length;
        InvokeRaiseTimerEvents(TimerType.PreCycle, engineTick);

        Assert.Equal(1, ticks);
        Assert.DoesNotContain("once", TimerManager.Instance.TimerIDs);
    }

    /// <summary>
    /// Verifies that an overdue once timer raises exactly one event instead of catching up like a repeating timer.
    /// </summary>
    [Fact]
    public void RaiseTimerEvents_OverdueOnceTimerRaisesOnlyOneTick()
    {
        var timer = TimerManager.Instance.Add(
            "overdue-once",
            TimerType.PreCycle,
            TimerCycles.Once,
            0.01);

        var ticks = 0;
        timer.Tick += () => ticks++;

        var engineTick = GetLastEventTick(timer) + (timer.Length * 3);
        InvokeRaiseTimerEvents(TimerType.PreCycle, engineTick);

        Assert.Equal(1, ticks);
        Assert.DoesNotContain("overdue-once", TimerManager.Instance.TimerIDs);
    }

    /// <summary>
    /// Verifies that pausing all timers prevents tick events from being raised.
    /// </summary>
    [Fact]
    public void RaiseTimerEvents_PausedAll_PreventsTick()
    {
        var timer = TimerManager.Instance.Add(
            "paused",
            TimerType.PreCycle,
            TimerCycles.Repeating,
            0.01);

        var ticks = 0;
        timer.Tick += () => ticks++;
        TimerManager.Instance.PausedAll = true;

        var engineTick = HighResTimer.GetCurrentTick() + (timer.Length * 3);
        InvokeRaiseTimerEvents(TimerType.PreCycle, engineTick);

        Assert.Equal(0, ticks);
    }

    /// <summary>
    /// Verifies that repeating timers catch up on missed intervals when events are raised late.
    /// </summary>
    [Fact]
    public void RaiseTimerEvents_RepeatingTimerCatchesUp()
    {
        var timer = TimerManager.Instance.Add(
            "repeat",
            TimerType.PreCycle,
            TimerCycles.Repeating,
            0.01);

        var ticks = 0;
        timer.Tick += () => ticks++;

        var engineTick = HighResTimer.GetCurrentTick() + (timer.Length * 3);
        InvokeRaiseTimerEvents(TimerType.PreCycle, engineTick);

        Assert.True(ticks >= 3);
    }

    /// <summary>
    /// Releases resources used by this test fixture.
    /// </summary>
    public void Dispose()
    {
        TimerManager.Instance.Clear();
        TimerManager.Instance.PausedAll = false;
    }

    private static void InvokeRaiseTimerEvents(TimerType type, long engineTick)
    {
        TimerManager.Instance.RaiseEvents(type, engineTick);
    }

    private static long GetLastEventTick(EngineTimer timer)
    {
        var property = typeof(EngineTimer).GetProperty("_lastEventTick", BindingFlags.NonPublic | BindingFlags.Instance)
                       ?? throw new InvalidOperationException("Could not find Timer._lastEventTick via reflection.");

        return (long)(property.GetValue(timer) ?? throw new InvalidOperationException("Timer._lastEventTick is null."));
    }
}

/// <summary>
/// Defines the non-parallelized test collection used by <see cref="TimerTests"/>.
/// </summary>
[CollectionDefinition("NonParallelTimerTests", DisableParallelization = true)]
public sealed class NonParallelTimerTestsCollectionDefinition;
