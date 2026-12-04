using Gondwana.Timers;
using EngineTimer = Gondwana.Timers.Timer;

namespace Gondwana.Tests;

/// <summary>Characterizes timing and callback membership before and after ownership extraction.</summary>
[Collection("NonParallelTimerTests")]
public sealed class TimerRegistryOwnershipTests : IDisposable
{
    public TimerRegistryOwnershipTests()
    {
        TimerManager.Instance.Clear();
        TimerManager.Instance.PausedAll = false;
        EngineSimulationClock.BeginTimerDriven(0);
    }

    [Fact]
    public void DisposingReplacedInstancePreservesReplacement()
    {
        using var original = TimerManager.Instance.Add("replace", TimerType.PreCycle, TimerCycles.Repeating, 1);
        var replacement = TimerManager.Instance.Add("replace", TimerType.PreCycle, TimerCycles.Once, 2);
        original.Dispose();
        Assert.Same(replacement, TimerManager.Instance.Get("replace"));
    }

    [Theory]
    [InlineData(TimerCycles.Once)]
    [InlineData(TimerCycles.Repeating)]
    public void CallbackReplacementSurvivesAndEndsOldCatchUp(TimerCycles cycles)
    {
        using var original = TimerManager.Instance.Add("replace", TimerType.PreCycle, cycles, 1);
        EngineTimer? replacement = null;
        var originalTicks = 0;
        var replacementTicks = 0;
        original.Tick += () =>
        {
            originalTicks++;
            replacement = TimerManager.Instance.Add("replace", TimerType.PreCycle, TimerCycles.Repeating, 1);
            replacement.Tick += () => replacementTicks++;
        };

        TimerManager.Instance.RaiseEvents(TimerType.PreCycle, original.Length * 3);
        Assert.Equal(1, originalTicks);
        Assert.Equal(0, replacementTicks);
        Assert.Same(replacement, TimerManager.Instance.Get("replace"));
        TimerManager.Instance.RaiseEvents(TimerType.PreCycle, original.Length * 3);
        Assert.Equal(3, replacementTicks);
    }

    [Fact]
    public void CallbackRemovalStopsRepeatingTimerAndDefersNewRegistration()
    {
        var original = TimerManager.Instance.Add("remove", TimerType.PreCycle, TimerCycles.Repeating, 1);
        var originalTicks = 0;
        var addedTicks = 0;
        original.Tick += () =>
        {
            originalTicks++;
            TimerManager.Instance.Remove("remove");
            var added = TimerManager.Instance.Add("added", TimerType.PreCycle, TimerCycles.Repeating, 1);
            added.Tick += () => addedTicks++;
        };

        TimerManager.Instance.RaiseEvents(TimerType.PreCycle, original.Length * 3);
        Assert.Equal(1, originalTicks);
        Assert.Equal(0, addedTicks);
        Assert.DoesNotContain("remove", TimerManager.Instance.TimerIDs);
        TimerManager.Instance.RaiseEvents(TimerType.PreCycle, original.Length * 3);
        Assert.Equal(3, addedTicks);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PauseRealignsScheduleWithoutCatchUp(bool global)
    {
        var timer = TimerManager.Instance.Add("pause", TimerType.PreCycle, TimerCycles.Repeating, 1);
        var ticks = 0;
        timer.Tick += () => ticks++;
        timer.Paused = !global;
        TimerManager.Instance.PausedAll = global;
        TimerManager.Instance.RaiseEvents(TimerType.PreCycle, timer.Length * 5);
        timer.Paused = false;
        TimerManager.Instance.PausedAll = false;
        TimerManager.Instance.RaiseEvents(TimerType.PreCycle, timer.Length * 6 - 1);
        Assert.Equal(0, ticks);
        TimerManager.Instance.RaiseEvents(TimerType.PreCycle, timer.Length * 6);
        Assert.Equal(1, ticks);
    }

    [Fact]
    public void PreCycleUsesSimulationTimeAndPostCycleUsesPresentationTime()
    {
        var before = HighResTimer.GetCurrentTick();
        var pre = TimerManager.Instance.Add("pre", TimerType.PreCycle, TimerCycles.Once, 1);
        var post = TimerManager.Instance.Add("post", TimerType.PostCycle, TimerCycles.Once, 1);
        var after = HighResTimer.GetCurrentTick();
        var preTicks = 0;
        var postTicks = 0;
        pre.Tick += () => preTicks++;
        post.Tick += () => postTicks++;
        TimerManager.Instance.RaiseEvents(TimerType.PreCycle, pre.Length);
        Assert.Equal(1, preTicks);
        TimerManager.Instance.RaiseEvents(TimerType.PostCycle, before + post.Length - 1);
        Assert.Equal(0, postTicks);
        TimerManager.Instance.RaiseEvents(TimerType.PostCycle, after + post.Length);
        Assert.Equal(1, postTicks);
    }

    public void Dispose()
    {
        TimerManager.Instance.Clear();
        TimerManager.Instance.PausedAll = false;
        EngineSimulationClock.UseWallClock();
    }
}
