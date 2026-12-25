using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace Gondwana.Drawing.Animation;

/// <summary>Owns canonical animation definitions and active tile animation membership.</summary>
/// <remarks>The independent singleton does not initialize Engine. Both collections use the engine
/// thread, with no added synchronization. Canonical definitions and per-object playback remain
/// distinct: GetCycle returns a playback clone, while GetCycles returns canonical references.</remarks>
public sealed class AnimationManager
{
    private static readonly Lazy<AnimationManager> _instance = new(() => new AnimationManager());

    /// <summary>Gets the independent animation manager singleton.</summary>
    public static AnimationManager Instance => _instance.Value;

    private AnimationManager()
    {
        AnimatingTiles = _tilesAnimating.AsReadOnly();
    }

    internal void UnregisterCycle(Cycle cycle)
    {
        if (_cycles.TryGetValue(cycle.CycleKey, out var registered) && ReferenceEquals(registered, cycle))
            _cycles.Remove(cycle.CycleKey);
    }

    private readonly Dictionary<string, AnimationStateMachine> _stateMachines = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the registered state machine by its case-insensitive key.</summary>
    public AnimationStateMachine GetStateMachine(string key) =>
        _stateMachines.TryGetValue(key, out var machine) ? machine :
            throw new KeyNotFoundException($"No registered animation state machine has key '{key}'.");

    internal AnimationStateMachine? FindStateMachine(string key) => _stateMachines.GetValueOrDefault(key);

    internal Dictionary<string, AnimationStateMachine> GetRegisteredStateMachinesSnapshot() =>
        new(_stateMachines, _stateMachines.Comparer);

    // A later archive stage can fail after every GANI has been registered.
    internal void RollbackStateMachines(IReadOnlyDictionary<string, AnimationStateMachine> previous)
    {
        _stateMachines.Clear();

        foreach (var machine in previous.Values)
            RegisterStateMachine(machine);
    }

    /// <summary>Registers a resolved machine for lookup by key on the engine thread.</summary>
    /// <remarks>Registering the same key replaces the entry for future lookups. Sprites retain their current bindings.</remarks>
    public void RegisterStateMachine(AnimationStateMachine machine)
    {
        ArgumentNullException.ThrowIfNull(machine);
        _stateMachines[machine.Key] = machine;
    }

    private readonly Dictionary<string, Cycle> _cycles = new(StringComparer.OrdinalIgnoreCase);

    // Canonical definitions are required by serializers and provenance. Playback callers use
    // GetCycle, which deliberately returns a clone instead.
    internal bool TryGetRegisteredCycle(string key, [NotNullWhen(true)] out Cycle? cycle) =>
        _cycles.TryGetValue(key, out cycle);

    internal Dictionary<string, Cycle> GetRegisteredCyclesSnapshot() =>
        new(_cycles, _cycles.Comparer);

    internal void RegisterCycle(Cycle cycle) => _cycles[cycle.CycleKey] = cycle;

    internal void RollbackRegistration(Cycle created, Cycle? previous)
    {
        if (!_cycles.TryGetValue(created.CycleKey, out var registered) || !ReferenceEquals(registered, created))
            return;

        created.Dispose();

        if (previous is not null)
            RegisterCycle(previous);
    }

    internal void RollbackRegistrations(
        IEnumerable<Cycle> created,
        IReadOnlyDictionary<string, Cycle> previous)
    {
        foreach (var cycle in created)
        {
            previous.TryGetValue(cycle.CycleKey, out var original);
            RollbackRegistration(cycle, original);
        }
    }

    /// <summary>
    /// Gets the total number of animation cycles currently registered
    /// </summary>
    public int CycleCount => _cycles.Count;

    /// <summary>
    /// Retrieves a detached mutable snapshot of all registered animation cycle keys
    /// </summary>
    /// <returns>A list containing all cycle keys</returns>
    public List<string> GetCycleKeys() => new List<string>(_cycles.Keys);

    /// <summary>
    /// Retrieves a detached mutable snapshot of canonical registered cycles (not playback clones)
    /// </summary>
    /// <returns>A list containing all registered <see cref="Cycle"/> instances</returns>
    public List<Cycle> GetCycles() => new List<Cycle>(_cycles.Values);

    /// <summary>
    /// Retrieves a clone of the animation cycle with the specified key
    /// </summary>
    /// <param name="cycleKey">The unique identifier of the cycle to retrieve</param>
    /// <returns>A cloned <see cref="Cycle"/> instance if found; otherwise, null</returns>
    public Cycle? GetCycle(string cycleKey)
    {
        if (_cycles.TryGetValue(cycleKey, out var cycle))
            return (Cycle)cycle.Clone();
        else
            return null;
    }

    /// <summary>
    /// Removes and disposes the animation cycle with the specified key
    /// </summary>
    /// <param name="cycleKey">The unique identifier of the cycle to clear</param>
    public void RemoveCycle(string cycleKey)
    {
        if (_cycles.ContainsKey(cycleKey))
            _cycles[cycleKey].Dispose();
    }

    /// <summary>
    /// Removes all registered state machines and disposes all registered animation cycles
    /// </summary>
    public void ClearCycles()
    {
        _stateMachines.Clear();
        var tempCycles = new List<Cycle>(_cycles.Values);

        foreach (Cycle cyc in tempCycles)
            cyc.Dispose();
    }

    private readonly List<Tile> _tilesAnimating = new();
    private bool _advancingAnimations;
    private int _animationIndex;
    private int _animationEnd;

    /// <summary>
    /// Gets a live read-only view of active animation membership, in registration order.
    /// </summary>
    /// <remarks>
    /// Use the tile's animator to start or stop playback. Inspect and mutate animations on the
    /// engine thread. Registrations added during an update are first advanced on the next update.
    /// </remarks>
    public ReadOnlyCollection<Tile> AnimatingTiles { get; }

    /// <summary>Gets the number of active animation registrations.</summary>
    public int ActiveAnimationCount => _tilesAnimating.Count;

    internal void RegisterAnimation(Tile tile)
    {
        if (!_tilesAnimating.Contains(tile))
            _tilesAnimating.Add(tile);
    }

    internal void UnregisterAnimation(Tile tile)
    {
        int index = _tilesAnimating.IndexOf(tile);

        if (index < 0)
            return;

        _tilesAnimating.RemoveAt(index);

        if (!_advancingAnimations)
            return;

        if (index < _animationEnd)
            _animationEnd--;

        if (index <= _animationIndex)
            _animationIndex--;
    }

    internal void Update(long tick)
    {
        if (_advancingAnimations)
            return;

        _advancingAnimations = true;
        _animationEnd = _tilesAnimating.Count;

        try
        {
            // Removal adjusts both cursors. Appended registrations stay beyond the boundary,
            // including a tile stopped and restarted by a callback. No per-update copy is needed.
            for (_animationIndex = 0; _animationIndex < _animationEnd; _animationIndex++)
                _tilesAnimating[_animationIndex].TileAnimator.CycleAnimation(tick);
        }
        finally
        {
            _advancingAnimations = false;
        }
    }
}
