Gondwana uses a monotonic, high-resolution clock to measure elapsed real time and an engine-managed timer registry to schedule game work. These facilities live in the `Gondwana.Timers` namespace, but they serve different purposes:

- `Engine.SimulationUpdating` supplies elapsed simulation seconds for continuous gameplay.
- `HighResTimer` reads the underlying clock and converts raw timestamps into elapsed seconds.
- `Timer` raises one-shot or repeating `Tick` events at defined points in the engine cycle.

Use `HighResTimer` when code needs to *measure* time. Use `Timer` when code needs the engine to *schedule* an action. Neither API is a calendar clock, and `Timer` is not a separate worker thread.

## Table of contents

- [Timing at a glance](#timing-at-a-glance)
- [Simulation delta for gameplay](#simulation-delta-for-gameplay)
- [High-resolution time with HighResTimer](#high-resolution-time-with-highrestimer)
  - [Reading and comparing timestamps](#reading-and-comparing-timestamps)
  - [Ticks are not milliseconds](#ticks-are-not-milliseconds)
  - [Measuring elapsed work](#measuring-elapsed-work)
- [Scheduling work with Timer](#scheduling-work-with-timer)
  - [Create a repeating timer](#create-a-repeating-timer)
  - [Timers start when they are added](#timers-start-when-they-are-added)
  - [Choose PreCycle or PostCycle](#choose-precycle-or-postcycle)
  - [Choose Once or Repeating](#choose-once-or-repeating)
- [Interval accuracy, catch-up, and drift](#interval-accuracy-catch-up-and-drift)
- [Pausing timers](#pausing-timers)
- [Named timers and the timer registry](#named-timers-and-the-timer-registry)
- [Removing and disposing timers](#removing-and-disposing-timers)
- [Callback execution and thread safety](#callback-execution-and-thread-safety)
- [A complete timer-owning component](#a-complete-timer-owning-component)
- [Engine runtime and performance timing](#engine-runtime-and-performance-timing)
- [Common mistakes](#common-mistakes)
- [API quick reference](#api-quick-reference)
- [Source reference](#source-reference)
- [TimerManager ownership and replacement](#timermanager-ownership-and-replacement)

## Timing at a glance

| Requirement | Recommended API | Why |
| --- | --- | --- |
| Advance continuous gameplay | `Engine.SimulationUpdating` | Supplies the engine's simulation delta, independent of render cadence |
| Measure how long an operation took | `HighResTimer` | Reads a monotonic high-resolution clock |
| Run gameplay logic after a delay | `Timer` with `TimerCycles.Once` | Schedules the callback through the engine cycle |
| Run gameplay logic periodically | `Timer` with `TimerCycles.Repeating` | Maintains an interval without cumulative schedule drift |
| Update state before movement, collisions, and rendering | `TimerType.PreCycle` | Runs early in the background phase |
| Run diagnostics or cleanup after a rendered frame | `TimerType.PostCycle` | Runs at the end of the foreground phase |
| Read total engine runtime | `Engine.TotalSecondsEngineRunning` | Reports elapsed real time since the engine started |
| Observe update and render rates | `Engine.Profiler` or `ProfilerWidget` | Exposes opt-in sampled engine and presentation telemetry |

The desktop engine uses elapsed cycle time. In timer-driven mode, the engine accumulates elapsed time into fixed simulation steps, independently of rendering. This does not guarantee deterministic gameplay or provide game-specific time scaling or pause semantics.

## Simulation delta for gameplay

Use the engine's simulation event rather than sampling `HighResTimer` between update callbacks:

```csharp
protected override void OnEngineInitialized()
{
    Engine.SimulationUpdating += UpdateGame;
}

private void UpdateGame(double deltaSeconds)
{
    // For example, distance = speed in pixels/second * deltaSeconds.
}

protected override void UnhookEvents()
{
    Engine.SimulationUpdating -= UpdateGame;
}
```

On desktop the argument is elapsed cycle time. In Blazor, a browser tick may run zero or several fixed steps; each receives its own delta, even if all steps execute nearly instantaneously before the next render. The event runs before plugin pre-cycle hooks and background tasks. For measuring actual operation duration, continue using `HighResTimer`.

## High-resolution time with HighResTimer

`HighResTimer` is a small wrapper around .NET's `System.Diagnostics.Stopwatch` timing source. It provides a monotonic timestamp suitable for duration measurements. Unlike `DateTime.Now`, it is not affected by clock corrections, time-zone changes, or daylight-saving transitions.

The class exposes four members:

| Member | Meaning |
| --- | --- |
| `TicksPerSecond` | Frequency of the underlying performance counter |
| `HighPerfSupported` | Whether `Stopwatch` reports a high-resolution performance counter |
| `GetCurrentTick()` | Current raw performance-counter timestamp |
| `GetDuration(start, stop)` | Elapsed seconds between two timestamps |
| `GetElapsedSince(start)` | Elapsed seconds from a timestamp until now |

### Reading and comparing timestamps

Store timestamps as `long` values. Subtract or compare timestamps from the same timing source; do not interpret them as dates.

```csharp
using Gondwana.Timers;

long startedAt = HighResTimer.GetCurrentTick();

LoadLevel();

float elapsedSeconds = HighResTimer.GetElapsedSince(startedAt);
Console.WriteLine($"Level loaded in {elapsedSeconds * 1000f:N1} ms");
```

`GetDuration` is useful when both endpoints are already available:

```csharp
long previousTick = HighResTimer.GetCurrentTick();

// Later...
long currentTick = HighResTimer.GetCurrentTick();
float deltaSeconds = HighResTimer.GetDuration(previousTick, currentTick);
previousTick = currentTick;
```

### Ticks are not milliseconds

A `HighResTimer` tick is one unit of the platform's performance counter. Its frequency is exposed by `HighResTimer.TicksPerSecond` and may vary by runtime or platform. It is not a `TimeSpan` tick, a millisecond, a frame, or an engine cycle.

Convert a raw interval to seconds using the API:

```csharp
float seconds = HighResTimer.GetDuration(startTick, stopTick);
```

Or perform the conversion explicitly when `double` precision is useful:

```csharp
double seconds = (stopTick - startTick)
    / (double)HighResTimer.TicksPerSecond;
```

Raw timestamps are process-local timing values. Do not persist them as save-game dates, send them as wall-clock times, or compare them with `DateTime` or Unix timestamps.

### Measuring elapsed work

`HighResTimer` is appropriate for profiling and other code that needs actual wall-clock elapsed time without scheduling a callback. For simulation-based cooldowns, movement, and interpolation, prefer the delta supplied by `Engine.SimulationUpdating`.

To time one [[Pathfinding]] query, create the grid before starting the clock.

```csharp
var grid = new Gondwana.Navigation.NavigationGrid(groundLayer);
long pathfindingStarted = HighResTimer.GetCurrentTick();
var path = grid.FindPath(start, destination);
float pathfindingSeconds = HighResTimer.GetElapsedSince(pathfindingStarted);

if (pathfindingSeconds > 0.010f)
{
    Console.WriteLine(
        $"Pathfinding exceeded budget: {pathfindingSeconds * 1000f:N2} ms");
}
```

Measuring time does not involve the engine timer registry and does not raise an event. It simply reads the clock.

## Scheduling work with Timer

`Gondwana.Timers.Timer` is an engine-managed scheduler. A timer has:

- an interval, supplied in seconds;
- a phase, selected with `TimerType`;
- a lifecycle, selected with `TimerCycles`;
- a `Tick` event;
- an optional caller-supplied identifier;
- per-timer and global pause controls.

The name can conflict with other .NET timer types. An alias keeps examples and application code unambiguous:

```csharp
using Gondwana;
using Gondwana.Timers;
using EngineTimer = Gondwana.Timers.Timer;
```

### Create a repeating timer

Use `Engine.Instance.Managers.Timers.Add` to create and register a timer, then subscribe to `Tick`:

```csharp
private readonly EngineTimer _enemySpawnTimer;

public ArenaController()
{
    _enemySpawnTimer = Engine.Instance.Managers.Timers.Add(
        timerID: "arena.enemy-spawn",
        type: TimerType.PreCycle,
        cycles: TimerCycles.Repeating,
        length: 2.0);

    _enemySpawnTimer.Tick += SpawnEnemy;
}

private void SpawnEnemy()
{
    // Runs on an eligible engine cycle, approximately every two seconds.
}
```

The `length` argument is expressed in seconds and accepts fractional values. For example, `0.25` means 250 milliseconds.

Timer intervals must be finite and positive, must convert to at least one high-resolution tick, and must fit within a positive Int64. Engine.Instance.Managers.Timers.Add throws ArgumentOutOfRangeException before registering the timer when these requirements are not met.

### Timers start when they are added

There is no separate `Start` method. `Engine.Instance.Managers.Timers.Add` registers the timer and starts its interval immediately. `PreCycle` uses the simulation clock and `PostCycle` uses the high-resolution frame clock.

Create timers during initialization when practical, and attach the handler immediately after `Add`. If the engine is already cycling on another thread, an extremely short interval could become due before later setup has finished.

If no stable identifier is needed, use the overload that generates a GUID string:

```csharp
EngineTimer timer = Engine.Instance.Managers.Timers.Add(
    TimerType.PreCycle,
    TimerCycles.Once,
    length: 0.75);
```

Store the returned reference when the owning component will need to pause or dispose the timer later.

### Choose PreCycle or PostCycle

`TimerType` controls where Gondwana checks and raises a timer within an engine cycle.

| Type | Checked | Best suited for | Important consequence |
| --- | --- | --- | --- |
| `PreCycle` | Near the beginning of every background/update cycle | Gameplay state, AI decisions, spawning, cooldowns, scheduled movement changes | May run more often than rendered frames |
| `PostCycle` | At the end of a foreground/render cycle | Frame diagnostics, post-render bookkeeping, deferred cleanup | Runs only when the engine performs foreground work |

On desktop, one cycle runs in this order.

1. The engine samples elapsed time, refreshes gamepads when due, raises `SimulationUpdating` and runs pre-cycle hooks.
2. `PreCycle` timer events are raised.
3. Input is polled.
4. Animation and sprite movement advance.
5. Collisions are resolved.
6. Cameras update.
7. If the foreground frame is due, effects and direct drawings update.
8. For a due frame the engine records desktop GPU snapshots, draws and presents bitmap surfaces, and raises `AfterFrameRender`.
9. `PostCycle` timers run at the end of that foreground pass. The platform can present the desktop GPU snapshot later.

With `StartTimerDriven`, one `Tick()` may run several fixed simulation steps, each with a `PreCycle` pass. A due foreground frame uses the driver timestamp and has one `PostCycle` pass, even if no simulation step was due. A repeating timer can fire several times in one pass. See [simulation settings](Configuration-Settings#simulation-and-startup).

A `PreCycle` handler can therefore change game state in time for movement, collision handling, camera updates, and rendering in the same cycle. It is the normal choice for authoritative game behavior.

A `PostCycle` timer is tied to foreground cadence. When the engine's `Configuration.TargetFPS` setting throttles rendering, post-cycle timers are checked at that effective rate rather than at the potentially much higher background-cycle rate. Do not use `PostCycle` merely because an action is "later"; use it when the action genuinely belongs after foreground work.

### Choose Once or Repeating

`TimerCycles` controls whether the timer remains active after becoming due.

```csharp
EngineTimer closeGateTimer = Engine.Instance.Managers.Timers.Add(
    "arena.close-gate",
    TimerType.PreCycle,
    TimerCycles.Once,
    length: 1.5);

closeGateTimer.Tick += CloseGate;
```

- `TimerCycles.Once` raises exactly one `Tick` event when it becomes due and is then removed from the active registry. Unlike a repeating timer, an overdue one-shot timer does not raise catch-up events. The timer is removed from the active registry during the processing pass in which it becomes due.
- `TimerCycles.Repeating` remains registered and continues to raise `Tick` until it is removed or disposed.

A one-shot timer is removed from the registry automatically, but registry removal is not the same as calling `Dispose` on a timer reference retained by application code. See [Removing and disposing timers](#removing-and-disposing-timers).

## Interval accuracy, catch-up, and drift

An engine timer does not interrupt the process at the exact instant its interval expires. Gondwana checks it at the next eligible engine phase:

- `PreCycle` timers are checked on background cycles.
- `PostCycle` timers are checked only on foreground cycles.

The callback can therefore be late by up to a cycle or frame under normal operation, and longer if the engine stalls. This is cooperative scheduling, not a real-time deadline system.

Repeating timers preserve their scheduled timeline. After a timer fires, Gondwana advances its internal timestamp by exactly one configured interval rather than resetting it to the current time. This avoids cumulative drift.

It also means that an overdue repeating timer catches up. If a 100 ms repeating timer is checked after 350 ms have elapsed, its handler can be invoked three times during the same engine pass. That behavior preserves the number of elapsed intervals, but it can produce a burst of work after a hitch.

Catch-up behavior applies only to `TimerCycles.Repeating`. A `TimerCycles.Once` timer raises no more than one callback, regardless of how many intervals have elapsed before it is checked.

Design repeating handlers accordingly:

- Keep callbacks short.
- Expect sequential catch-up calls with little or no real time between them.
- Avoid starting unbounded asynchronous work on every tick.
- Use `HighResTimer` separately when the handler needs to know actual elapsed time.
- Prefer a coarser interval or an elapsed-time accumulator for work that should be coalesced rather than replayed.

The timer's `Tick` event has no event arguments and does not supply delta time. A timer interval says when work is due; it does not stand in for the measured time step of a simulation.

## Pausing timers

Pause an individual timer through its `Paused` property:

```csharp
_enemySpawnTimer.Paused = true;

// Later...
_enemySpawnTimer.Paused = false;
```

Pause the entire timer registry through the timer manager’s `PausedAll` property:

```csharp
Engine.Instance.Managers.Timers.PausedAll = true;
```

Each timer pass that observes a pause resets the timer’s baseline without raising `Tick`. The next interval counts from the last such pass. A pause toggled on and off between passes has no effect.

`PausedAll` affects Gondwana `Timer` callbacks only. It does not stop the engine, stop rendering, freeze `HighResTimer`, or pause movement and animation automatically. A complete game-pause system must coordinate whichever subsystems the game considers pauseable.

## Named timers and the timer registry

Every timer is stored in a process-wide registry and has a string `TimerID`. Named IDs are useful for diagnostics and for systems that need to locate timers without retaining direct references.

```csharp
EngineTimer timer = Engine.Instance.Managers.Timers.Get("arena.enemy-spawn");

int activeTimerCount = Engine.Instance.Managers.Timers.Count;
string[] activeTimerIDs = Engine.Instance.Managers.Timers.TimerIDs;
```

`Engine.Instance.Managers.Timers.Get` uses indexed lookup and throws if the ID is not registered. There is no `TryGet` API, so most components should retain their timer reference instead of repeatedly looking it up by name.

Treat caller-supplied IDs as unique. Adding another timer with an existing ID replaces the registry entry; it does not dispose the previously registered object. A component that deliberately reuses an ID should remove or dispose the existing timer first.

The registry is global rather than scene-specific. Loading a new scene does not automatically remove timers created by the old one. Scene controllers and other timer owners should clean up their own repeating timers.

## Removing and disposing timers

There are three principal cleanup operations:

```csharp
// Remove by identifier. If found, the timer is disposed.
Engine.Instance.Managers.Timers.Remove("arena.enemy-spawn");

// Remove the exact timer and clear its Tick subscribers.
_enemySpawnTimer.Dispose();

// Dispose and remove every registered timer.
Engine.Instance.Managers.Timers.Clear();
```

`Dispose` is idempotent. It removes the timer from the registry, clears its `Tick` subscribers, and prevents future engine-driven callbacks.

When a component owns a repeating timer, dispose it when the component is unloaded or disposed:

```csharp
public void Dispose()
{
    _enemySpawnTimer.Tick -= SpawnEnemy;
    _enemySpawnTimer.Dispose();
}
```

Explicitly unsubscribing is not required before `Dispose`, because disposal clears the event. Doing both can still make ownership obvious and remains safe.

A `Once` timer is automatically removed from the active registry after it becomes due. If application code retains a reference and wants deterministic event cleanup, it may still dispose that reference after the callback. An automatically removed timer cannot be restarted or re-added; create a new timer instead.

`Engine.Stop()` stops timer processing but does not clear the registry. `Engine.Dispose()` calls `Engine.Instance.Managers.Timers.Clear()`. If an application stops and later restarts the same engine session while retaining repeating timers, real time continues to advance and the timers can be overdue when processing resumes. If catch-up is unwanted, remove and recreate those timers or keep them paused through the first resumed timer pass.

## Callback execution and thread safety

Timer callbacks execute synchronously inside the engine cycle. The engine does not queue each `Tick` to a thread-pool worker.

The actual thread depends on how the engine is hosted:

- With `Engine.Start`, the main cycle normally runs on the engine's background task.
- With `Engine.StartTimerDriven`, the host calls `Engine.Tick`, so callbacks run on that calling thread—commonly the UI thread in a single-threaded environment.

Do not assume that a timer callback is always a UI callback or always a background callback. Use the host's dispatching mechanism when touching thread-affine controls, and keep gameplay mutations consistent with the engine's normal ownership rules.

`TimerManager.Instance` owns the registry and uses a concurrent collection, so adding and removing timers is safe across threads. Individual timer instances and application state modified by handlers are not automatically thread-safe.

Exceptions raised by a `Tick` handler are not isolated by `Timer`. An unhandled exception can escape into the engine cycle. Catch exceptions only where the application can handle them meaningfully; otherwise allow the normal application-level error policy to report and stop on a genuinely invalid state.

Avoid blocking work inside a handler. A slow `PreCycle` callback delays input, movement, collisions, and rendering. A slow `PostCycle` callback delays the next cycle. A repeating timer that is already catching up can magnify that cost.

## A complete timer-owning component

The following component owns one repeating gameplay timer and one replaceable one-shot timer. It uses explicit IDs, chooses `PreCycle` for game-state changes, and disposes everything it creates.

```csharp
using Gondwana;
using Gondwana.Timers;
using EngineTimer = Gondwana.Timers.Timer;

public sealed class EncounterController : IDisposable
{
    private readonly EngineTimer _spawnTimer;
    private EngineTimer? _gateTimer;
    private bool _disposed;

    public EncounterController()
    {
        _spawnTimer = Engine.Instance.Managers.Timers.Add(
            "encounter.enemy-spawn",
            TimerType.PreCycle,
            TimerCycles.Repeating,
            length: 2.0);

        _spawnTimer.Tick += OnEnemySpawnDue;
    }

    public void CloseGateAfter(double delaySeconds)
    {
        if (delaySeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(delaySeconds));

        _gateTimer?.Dispose();

        _gateTimer = Engine.Instance.Managers.Timers.Add(
            "encounter.close-gate",
            TimerType.PreCycle,
            TimerCycles.Once,
            delaySeconds);

        _gateTimer.Tick += OnGateCloseDue;
    }

    public void SetPaused(bool paused)
    {
        _spawnTimer.Paused = paused;

        if (_gateTimer is not null)
            _gateTimer.Paused = paused;
    }

    private void OnEnemySpawnDue()
    {
        SpawnEnemy();
    }

    private void OnGateCloseDue()
    {
        CloseGate();

        // Once removes the timer from the registry; Dispose also clears
        // the retained object's event subscription deterministically.
        _gateTimer?.Dispose();
        _gateTimer = null;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _spawnTimer.Tick -= OnEnemySpawnDue;
        _spawnTimer.Dispose();

        if (_gateTimer is not null)
        {
            _gateTimer.Tick -= OnGateCloseDue;
            _gateTimer.Dispose();
            _gateTimer = null;
        }

        _disposed = true;
    }

    private void SpawnEnemy()
    {
        // Application-specific behavior.
    }

    private void CloseGate()
    {
        // Application-specific behavior.
    }
}
```

## Engine runtime and performance timing

The engine uses `HighResTimer` internally to advance animation, movement, camera
state, effects, rendering cadence, and performance instrumentation. Applications
can always read total runtime:

```csharp
double runningSeconds = Engine.Instance.TotalSecondsEngineRunning;
long runningTicks = Engine.Instance.TotalTicksEngineRunning;
```

For performance rates, new code should use `Engine.Instance.Profiler` or
`ProfilerWidget`. With an active collection request, a completed snapshot exposes
both work duration and cadence:

```csharp
using var request = Engine.Instance.Profiler.Start();

TelemetrySnapshot? snapshot = Engine.Instance.Profiler.GetLatestSnapshot();
TelemetrySourceSnapshot? engine = snapshot?.Sources
    .FirstOrDefault(source => source.Backend == "Core");

if (snapshot is not null &&
    engine?.Metrics.TryGetValue("cycle.cpu.ms", out var cycles) == true)
{
    double cyclesPerSecond = cycles.Count / snapshot.ElapsedSeconds;
    Console.WriteLine($"Update CPS: {cyclesPerSecond:N1}");
}
```

Use `foreground.cpu.ms` the same way for foreground-production cadence and the
render source's `presentation.count` for actual GPU presentation cadence.

The older `Engine.CyclesPerSecond`, `Engine.FramesPerSecond`,
`Engine.CPSCalculated`, `SamplingTimeForCPS`, and
`SamplingTimeForCPSTicks` members remain functional for compatibility but are
warning-only obsolete under `GOND0001`. Their 1.5-second compatibility sampler is
separate from `RuntimeProfiler` and should not be used for new diagnostics.

These values are diagnostics, not clocks for gameplay logic.


## Common mistakes

### Treating raw ticks as milliseconds

Always convert with `TicksPerSecond`, `GetDuration`, or `GetElapsedSince`. The raw frequency is platform-dependent.

### Passing an invalid interval

Timer lengths must be finite, positive, large enough to represent at least one high-resolution tick, and small enough to fit in Int64. Invalid lengths cause Engine.Instance.Managers.Timers.Add to throw ArgumentOutOfRangeException.

### Expecting exact wall-clock callback times

Timers are checked during eligible engine phases. A callback runs on the next applicable cycle, not through a separate interrupt at an exact deadline.

### Assuming one callback per engine pass

An overdue repeating timer can raise several catch-up callbacks in one pass.

### Using PostCycle for authoritative game state

`PostCycle` follows foreground cadence. Prefer `PreCycle` for state that must remain independent of the rendered frame rate.

### Doing expensive work inside Tick

Callbacks run synchronously and directly extend the cycle in which they execute.

### Forgetting global ownership

Timers are not owned automatically by a `Scene` or `SceneLayer`. Dispose repeating timers when their owning controller or game mode ends.

### Reusing an ID without cleanup

Adding a timer with an existing ID replaces the registry entry without disposing the old object. Remove or dispose the existing timer first.

### Assuming pause preserves partial progress

Paused timers do not catch up, and the current interval effectively restarts when processing resumes.

## API quick reference

### HighResTimer

```csharp
long HighResTimer.TicksPerSecond
bool HighResTimer.HighPerfSupported
long HighResTimer.GetCurrentTick()
float HighResTimer.GetDuration(long start, long stop)
float HighResTimer.GetElapsedSince(long start)
```

### Timer creation and registry

```csharp
Engine.Instance.Managers.Timers.Add(string timerID, TimerType type, TimerCycles cycles, double length)
Engine.Instance.Managers.Timers.Add(TimerType type, TimerCycles cycles, double length)
Engine.Instance.Managers.Timers.Get(string timerID)
Engine.Instance.Managers.Timers.Remove(string timerID)
Engine.Instance.Managers.Timers.Clear()

int Engine.Instance.Managers.Timers.Count
string[] Engine.Instance.Managers.Timers.TimerIDs
bool Engine.Instance.Managers.Timers.PausedAll
```

### Timer instance members

```csharp
event Action? Tick

TimerType Type
TimerCycles Cycles
long Length          // Stored internally in high-resolution ticks
string TimerID
bool Paused

void Dispose()
```

## Source reference

- [`Gondwana/Timers/HighResTimer.cs`](https://isthimius.github.io/Gondwana/api/latest/HighResTimer_8cs_source.html)
- [`Gondwana/Timers/Timer.cs`](https://isthimius.github.io/Gondwana/api/latest/Timer_8cs_source.html)
- [`Gondwana/Timers/TimerType.cs`](https://isthimius.github.io/Gondwana/api/latest/TimerType_8cs_source.html)
- [`Gondwana/Timers/TimerCycles.cs`](https://isthimius.github.io/Gondwana/api/latest/TimerCycles_8cs_source.html)
- [`Gondwana/Engine.cs`](https://isthimius.github.io/Gondwana/api/latest/Engine_8cs_source.html)

## TimerManager ownership and replacement

Creation and global operations belong to `Engine.Instance.Managers.Timers`. Independent code
uses `TimerManager.Instance` without constructing Engine. Timer retains its individual state
and events. PreCycle uses simulation time; PostCycle uses presentation time. Duration validation,
pause realignment and repeating catch-up retain their established behavior.

Dispatch uses the existing membership snapshot and invokes callbacks outside registry locks.
Callback additions wait for the next dispatch. Removal or replacement ends the old repeating
timer's catch-up pass. Disposal and one-shot expiration unregister only the exact instance,
so replacements under the same ID survive. Replacement does not dispose the old object;
its caller still owns event cleanup. One-shot expiration unregisters without disposing the
retained object. Registry operations retain ConcurrentDictionary guarantees; individual timer
state remains subject to its existing threading contract. See [[Engine Architecture Overview]].
