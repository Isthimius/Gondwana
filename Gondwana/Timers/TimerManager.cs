using System.Collections.Concurrent;

namespace Gondwana.Timers;

/// <summary>Owns timer registration, global pause and coordinated timer dispatch.</summary>
/// <remarks>Registry operations retain ConcurrentDictionary synchronization. Individual timer state
/// and callbacks follow the engine-thread contract. Dispatch uses a detached membership snapshot;
/// callbacks run outside registry locks and newly registered timers wait until the next dispatch.</remarks>
public sealed class TimerManager
{
    private static readonly Lazy<TimerManager> _instance = new(() => new TimerManager());

    /// <summary>Gets the independent timer manager singleton.</summary>
    public static TimerManager Instance => _instance.Value;

    private TimerManager() { }

    private readonly ConcurrentDictionary<string, Timer> _timers = new();

    /// <summary>
    /// Gets or sets a value indicating whether all operations are globally paused.
    /// </summary>
    public bool PausedAll { get; set; }

    /// <summary>
    /// Creates a new timer with the specified parameters and adds it to the collection of active timers.
    /// </summary>
    /// <remarks>The created timer is automatically added to the internal collection of active timers and can
    /// be retrieved or managed using its <paramref name="timerID"/>. IDs are case-sensitive.
    /// Replacing a registration does not dispose the previous object; disposing that old instance
    /// cannot unregister the replacement.</remarks>
    /// <param name="timerID">An identifier for the timer. Cannot be null; an existing identifier is replaced.</param>
    /// <param name="type">Gets the type of the timer, indicating whether it is a pre-cycle or post-cycle timer.</param>
    /// <param name="cycles">Gets the current timer cycles, representing whether the timer is set to run once or repeatedly.</param>
    /// <param name="length">The duration of the timer in seconds.</param>
    /// <returns>The newly created <see cref="Timer"/> instance.</returns>
    public Timer Add(
        string timerID,
        TimerType type,
        TimerCycles cycles,
        double length)
    {
        ArgumentNullException.ThrowIfNull(timerID);

        long startTick = type == TimerType.PreCycle
            ? EngineSimulationClock.GetCurrentTick()
            : HighResTimer.GetCurrentTick();

        var timer = new Timer(
            type,
            cycles,
            startTick,
            length)
        {
            TimerID = timerID
        };

        _timers[timerID] = timer;
        return timer;
    }

    /// <summary>
    /// Creates and adds a new timer with the specified type, cycle count, and duration.
    /// </summary>
    /// <param name="type">Gets the type of the timer, indicating whether it is a pre-cycle or post-cycle timer.</param>
    /// <param name="cycles">Gets the current timer cycles, representing whether the timer is set to run once or repeatedly.</param>
    /// <param name="length">The duration of the timer in seconds.</param>
    /// <returns>A <see cref="Timer"/> instance representing the newly created timer.</returns>
    public Timer Add(TimerType type, TimerCycles cycles, double length)
    {
        string timerID = Guid.NewGuid().ToString();

        return Add(
            timerID,
            type,
            cycles,
            length);
    }

    /// <summary>
    /// Removes the timer associated with the specified timer ID and releases its resources.
    /// </summary>
    /// <remarks>If a timer with the specified <paramref name="timerID"/> exists, it is disposed and removed
    /// from the collection. If no timer is found for the given ID, the method performs no action.</remarks>
    /// <param name="timerID">The identifier of the timer to remove. Cannot be null.</param>
    public void Remove(string timerID)
    {
        if (_timers.TryRemove(timerID, out var timer))
            timer.Dispose();
    }

    /// <summary>
    /// Retrieves the <see cref="Timer"/> instance associated with the specified timer ID.
    /// </summary>
    /// <param name="timerID">The unique identifier of the timer to retrieve. Cannot be <see langword="null"/>.</param>
    /// <returns>The <see cref="Timer"/> instance associated with the specified timer ID.</returns>
    public Timer Get(string timerID) => _timers[timerID];

    /// <summary>
    /// Gets the total number of active timers.
    /// </summary>
    public int Count => _timers.Count;

    /// <summary>
    /// Gets a detached array of currently registered timer identifiers.
    /// </summary>
    public string[] TimerIDs => _timers.Keys.ToArray();

    /// <summary>
    /// Removes and disposes all active timers, clearing the entire timer collection.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This method iterates through all active timers, disposes each one, and removes it from
    /// the internal collection. After calling this method, the timer collection will be empty
    /// and all previously active timers will no longer raise events.
    /// </para>
    /// <para>
    /// This method is typically called during engine shutdown or when resetting the engine state.
    /// It ensures proper cleanup of all timer resources and event subscriptions.
    /// </para>
    /// <para>
    /// This method is thread-safe and can be called from any thread.
    /// </para>
    /// </remarks>
    public void Clear()
    {
        foreach (var key in _timers.Keys.ToArray())
            Remove(key);
    }

    internal bool IsRegistered(Timer timer) =>
        _timers.TryGetValue(timer.TimerID, out var current) && ReferenceEquals(current, timer);

    internal void Unregister(Timer timer) =>
        _timers.TryRemove(new KeyValuePair<string, Timer>(timer.TimerID, timer));

    internal void RaiseEvents(TimerType type, long engineTick)
    {
        var expired = new List<Timer>();

        foreach (var (_, timer) in _timers.ToArray())
        {
            if (timer.Type != type || !IsRegistered(timer))
                continue;

            if (timer.Advance(engineTick, this))
                expired.Add(timer);
        }

        // A callback may have registered a different timer under the same ID.
        foreach (var timer in expired)
            Unregister(timer);
    }
}
