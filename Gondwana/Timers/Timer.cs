namespace Gondwana.Timers;

/// <summary>
/// Represents a high-resolution timer that can trigger events at specified intervals and supports various timer types
/// and cycles. This class is designed to be used within the Gondwana engine.
/// </summary>
/// <remarks>The <see cref="Timer"/> class provides functionality for creating and managing timers that can
/// trigger events based on a specified duration and cycle type. Timers can be paused, resumed, and disposed of when no
/// longer needed. Use <see cref="TimerManager"/> to create, retrieve and remove registered timers.
/// Individual timer instances do not guarantee thread safety; use appropriate synchronization when
/// accessing their state from multiple threads.</remarks>
public sealed class Timer : IDisposable
{
    /// <summary>
    /// Occurs when the timer interval has elapsed.
    /// </summary>
    /// <remarks>This event is raised each time the timer completes its interval. Subscribers can handle this
    /// event to execute custom logic at regular intervals. Ensure the timer is started and enabled for the event to be
    /// raised.</remarks>
    public event Action? Tick;

    /// <summary>
    /// Gets the type of the timer, indicating whether it is a pre-cycle or post-cycle timer.
    /// </summary>
    public TimerType Type { get; }

    /// <summary>
    /// Gets the current timer cycles, representing whether the timer is set to run once or repeatedly.
    /// </summary>
    public TimerCycles Cycles { get; }

    /// <summary>
    /// Gets the length of the current timer interval in high-resolution ticks.
    /// </summary>
    public long Length { get; }

    /// <summary>
    /// Gets the unique identifier for the Timer.
    /// </summary>
    public string TimerID { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the Timer is currently paused.
    /// </summary>
    public bool Paused { get; set; }

    private long _lastEventTick { get; set; }
    private bool _disposed;

    internal Timer(
        TimerType type,
        TimerCycles cycles,
        long startTick,
        double length)
    {
        if (!double.IsFinite(length) || length <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(length),
                length,
                "Timer length must be finite and greater than zero.");

        double lengthInTicks = length * HighResTimer.TicksPerSecond;

        if (lengthInTicks < 1 || lengthInTicks >= long.MaxValue)
            throw new ArgumentOutOfRangeException(
                nameof(length),
                length,
                "Timer length must convert to at least one high-resolution tick and fit in a positive Int64.");

        Type = type;
        Cycles = cycles;
        _lastEventTick = startTick;
        Length = (long)lengthInTicks;
        Paused = false;
    }

    internal void RaiseTickEvent() => Tick?.Invoke();

    // Returns true when this one-shot timer expires; the manager owns membership changes.
    internal bool Advance(long engineTick, TimerManager manager)
    {
        if (_disposed)
            return false;

        if (manager.PausedAll || Paused)
        {
            _lastEventTick += engineTick - _lastEventTick;
            return false;
        }

        while (engineTick - _lastEventTick >= Length)
        {
            // Advance the scheduled time, preserving catch-up without cumulative drift.
            _lastEventTick += Length;
            RaiseTickEvent();

            if (Cycles == TimerCycles.Once)
                return true;

            // Removal or replacement by a callback ends this instance's catch-up pass.
            if (_disposed || !manager.IsRegistered(this))
                break;
        }

        return false;
    }

    /// <summary>
    /// Releases all resources used by the <see cref="Timer"/> and removes it from the collection of active timers.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This method performs cleanup of the timer instance, including:
    /// </para>
    /// <list type="bullet">
    ///   <item><description>Removing the timer from the internal collection of active timers</description></item>
    ///   <item><description>Clearing all event subscribers from the <see cref="Tick"/> event</description></item>
    ///   <item><description>Marking the timer as disposed to prevent further use</description></item>
    /// </list>
    /// <para>
    /// After disposal, the timer will no longer raise <see cref="Tick"/> events and cannot be reused.
    /// Calling <see cref="Dispose"/> multiple times is safe and will have no effect after the first call.
    /// </para>
    /// <para>
    /// This method suppresses finalization to prevent the finalizer from running, as cleanup has
    /// already been performed.
    /// </para>
    /// </remarks>
    public void Dispose()
    {
        if (_disposed)
            return;

        GC.SuppressFinalize(this);
        TimerManager.Instance.Unregister(this);
        Tick = null;
        _disposed = true;
    }

    /// <summary>
    /// Finalizes an instance of the <see cref="Timer"/> class, releasing resources if the timer
    /// was not explicitly disposed.
    /// </summary>
    /// <remarks>
    /// This finalizer ensures that timer resources are cleaned up even if <see cref="Dispose"/>
    /// is not called explicitly. However, it is recommended to always call <see cref="Dispose"/>
    /// or use the timer in a <c>using</c> statement to ensure deterministic cleanup.
    /// </remarks>
    ~Timer() => Dispose();
}
