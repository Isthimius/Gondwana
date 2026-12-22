This document explains how a Gondwana game starts, runs, raises events, and shuts down. It is intended to be one place to answer **what runs when**, **on which thread**, and **which event or hook to use**.

This document covers the public runtime events exposed by the core `Gondwana` package and the lifecycle hooks in `Gondwana.Hosting` / `IEnginePlugin` that frame them.

> **Version note:** `GameHostBase` adopted this hosting model in 2.5.0. The descriptions below reflect the current runtime, including desktop GPU snapshots and browser timer-driven scheduling.

---

## Contents

1. [Lifecycle at a glance](#1-lifecycle-at-a-glance)
2. [Threading model](#2-threading-model)
3. [Hosted startup sequence (`GameHostBase.Initialize`)](#3-hosted-startup-sequence-gamehostbaseinitialize)
4. [Engine initialization sequence (`Engine.Initialize`)](#4-engine-initialization-sequence-engineinitialize)
5. [Engine start sequence (`Engine.Start` / `StartTimerDriven`)](#5-engine-start-sequence-enginestart--starttimerdriven)
6. [What happens every engine cycle](#6-what-happens-every-engine-cycle)
7. [Render-surface lifecycle](#7-render-surface-lifecycle)
8. [Shutdown and disposal sequence](#8-shutdown-and-disposal-sequence)
9. [Host hooks vs engine events vs plugin hooks](#9-host-hooks-vs-engine-events-vs-plugin-hooks)
10. [Complete public event reference](#10-complete-public-event-reference)
11. [Which hook should I use?](#11-which-hook-should-i-use)
12. [Final mental model](#12-final-mental-model)

---

## 1. Lifecycle at a glance

In a typical hosted game, the runtime sequence is:

1. Your UI creates a `GameHostBase` subclass.
2. `GameHostBase.Initialize()` configures logging, platform adapters, input, content, scene graph, scene binding, and the engine.
3. `GameHostBase` starts the engine using the platform-appropriate engine start path.
4. The engine repeats **background work** and **foreground/render work** until stopped.
5. `GameHostBase.Dispose()` stops and waits for the engine, unhooks events, and disposes the singleton.

Two important rules shape everything else:

- **Normal mode:** `Engine.Start(SynchronizationContext)` runs the main `Cycle()` loop on a background task.
- **Timer-driven mode:** `Engine.StartTimerDriven(SynchronizationContext)` does not create a background task; the caller must drive the engine by calling `Tick()`.

The host keeps startup and shutdown in a predictable order.

- **Lifecycle orchestration methods** are non-virtual where possible.
- **Derived games and platform hosts** customize behavior through focused hooks such as `LoadAssets`, `CreateInitialScene`, `OnSceneGraphCreated`, `OnSceneBound`, `StartEngineCore`, and `StopEngineCore`.
- **Platform hosts** should seal required platform setup overrides and expose safe `OnX` hooks for game-specific extension.

---

## 2. Threading model

| Area | Normal startup | Timer-driven startup |
| --- | --- | --- |
| `GameHostBase.Initialize()` | Calling thread, usually the UI thread | Calling thread, usually the UI thread |
| `Engine.Initialize()` | Calling thread (its public initialization events may be posted to `UiDispatcher`) | Calling thread (its public initialization events may be posted to `UiDispatcher`) |
| Main `Cycle()` loop | Engine background thread | Calling thread that invokes `Tick()` |
| Input poller events | Engine thread | Same thread as `Tick()` |
| `SimulationUpdating` | Engine thread | Same thread as `Tick()` |
| `BeforeBackgroundTasksExecute` / `AfterBackgroundTasksExecute` | Engine thread | Same thread as `Tick()` |
| `BeforeFrameRender` / `AfterFrameRender` | Engine thread | Same thread as `Tick()` |
| `RenderBackbufferPostScene` / `IEnginePlugin.OnPostRenderCanvas` | Engine thread (bitmap and desktop GPU snapshot recording) | Tick thread (bitmap); `SKGLView` paint callback (browser WebGL) |
| `CPSCalculated` *(legacy, obsolete `GOND0001`)* | Posted to `UiDispatcher` | Posted to `UiDispatcher` |
| `Disposing` / `Disposed` on `Engine` | Posted to `UiDispatcher` when available | Posted to `UiDispatcher` when available |

### Important nuance: initialization events can be inline or dispatched

`PreInitialization`, `PostInitialization`, and `InitializationComplete` behave differently depending on **when** `Initialize()` is called:

- If `GameHostBase.Initialize()` calls `Engine.Initialize()` first, `UiDispatcher` is not set yet, so those events run **inline on the calling thread**.
- If something calls `Engine.Start(...)` first and lets `Start(...)` auto-initialize the engine, `UiDispatcher` is already available, so those events are **posted to the UI dispatcher**.

The standard `GameHostBase` flow uses the first case.

### Platform note

Avalonia hosting is desktop-only: Windows, macOS, and Linux. Browser/WASM hosting belongs to Blazor and uses timer-driven mode. Bitmap Blazor is driven by Gondwana's JavaScript `requestAnimationFrame` loop; Blazor WebGL is driven by the `SKGLView` paint callback.

---

## 3. Hosted startup sequence (`GameHostBase.Initialize`)

The authoritative host order is:

```text
Initialize()
  → EnsureNotDisposed
  → EnsureNotInitialized
  → OnInitializing
  → ConfigureLogging
  → ConfigurePlatform
  → ConfigureInput
       → ConfigureKeyboard
       → ConfigureMouse
       → ConfigureGamepads
       → ConfigureTouch
       → OnInputConfigured
  → InitializeGameContent
       → LoadContent
            → LoadAssets
            → LoadTilesheets
            → LoadAnimationCycles
       → CreateSceneGraph
            → CreateInitialScene
            → CreateInitialViews
            → OnSceneGraphCreated
       → BindScene
       → OnSceneBound
       → InitializeSceneObjects
            → CreateSprites
            → CreateDirectDrawings
  → InitializeEngine
  → OnEngineInitialized
  → StartEngine
       → GetSynchronizationContext
       → StartEngineCore
  → OnEngineStarted
  → OnInitialized
```

### What each stage is for

| Stage | Purpose |
| --- | --- |
| `OnInitializing` | Optional earliest host hook before configuration begins. |
| `ConfigureLogging` | Sets engine logging verbosity before runtime work begins. |
| `ConfigurePlatform` | Wires render surfaces and platform-specific adapters. Platform host classes should generally seal this and expose narrower hooks. |
| `ConfigureInput` | Supplies keyboard, mouse, touch, and gamepad adapters/configuration. |
| `InitializeGameContent` | Loads assets, creates the scene graph, binds the scene, and creates runtime objects in fixed order. |
| `OnSceneGraphCreated` | Runs after `CreateInitialScene` / `CreateInitialViews`, but before the scene is bound. Use this for game-model setup that depends on the scene graph existing. |
| `BindScene` | Attaches the current scene to the render surface host. Platform hosts normally own this step. |
| `OnSceneBound` | Runs after binding, but before sprites/direct drawings are created. Use this for setup that needs a bound render surface. |
| `InitializeEngine` | Loads engine configuration and raises engine initialization events. |
| `OnEngineInitialized` | Runs after engine initialization but before the engine loop starts. |
| `StartEngine` | Captures or creates the required `SynchronizationContext`, then delegates to `StartEngineCore`. |
| `StartEngineCore` | Platform-specific engine start implementation. Default uses `Engine.Start(syncContext)`. Blazor overrides this for timer-driven mode. |
| `OnEngineStarted` | Runs after the engine has started. |
| `OnInitialized` | Runs after the full host initialization sequence completes. |

### Template method rule

`GameHostBase` follows a template-method style:

```text
Non-virtual orchestration method → virtual hook/core method → continue fixed order
```

That means derived hosts should not rearrange the lifecycle by overriding broad orchestration methods. Instead, they should use the smallest hook that matches the work:

| Do not override this kind of method | Use one of these hooks instead |
| --- | --- |
| `InitializeGameContent` | `LoadAssets`, `CreateInitialScene`, `OnSceneGraphCreated`, `OnSceneBound`, `CreateSprites`, `CreateDirectDrawings` |
| `LoadContent` | `LoadAssets`, `LoadTilesheets`, `LoadAnimationCycles` |
| `CreateSceneGraph` | `CreateInitialScene`, `CreateInitialViews`, `OnSceneGraphCreated` |
| `StartEngine` | `GetSynchronizationContext`, `StartEngineCore`, `OnEngineStarted` |
| `StopEngine` | `StopEngineCore`, `OnDisposing`, `OnDisposed` |

### Why the host does content setup before `Engine.Initialize`

This is intentional in the current implementation. A host can construct scenes, views, sprites, direct drawings, and other game objects before the engine loop starts. `Engine.Initialize()` applies the configuration store and any supplied input adapters. Restore player progress separately through your [game save model](Game-State-Files).

---

## 4. Engine initialization sequence (`Engine.Initialize`)

When `Engine.Initialize(...)` runs, the ordered flow is:

1. Return immediately if the engine is already initialized or currently initializing.
2. Raise `PreInitialization`.
3. Read the supplied configuration store, or use the JSON file and defaults. See [[Engine Configuration]].
4. Apply logging mode.
5. Initialize keyboard and mouse pollers if adapters were supplied.
6. Store the touch adapter if supplied, and replace the gamepad manager only when a non-null manager was supplied. A manager already installed by a platform host is preserved.
7. Raise `PostInitialization`.
8. Invoke registered plugin `OnInitialize` hooks.
9. Mark `IsInitialized = true`.
10. Raise `InitializationComplete`.

### Initialization event order

| Order | Event / hook | Notes |
| --- | --- | --- |
| 1 | `Engine.PreInitialization` | Earliest public engine event. |
| 2 | `Engine.PostInitialization` | Raised after configuration and input setup completes. |
| 3 | `IEnginePlugin.OnInitialize` | Plugin hook, not a C# event. |
| 4 | `Engine.InitializationComplete` | Final initialization signal. |

---

## 5. Engine start sequence (`Engine.Start` / `StartTimerDriven`)

`GameHostBase.StartEngine()` is the host-level wrapper. It obtains a synchronization context using `GetSynchronizationContext()` and then calls `StartEngineCore(syncContext)`.

The default `StartEngineCore(syncContext)` calls:

```csharp
Engine.Instance.Start(syncContext);
```

Platform hosts may override `StartEngineCore` when the engine must use a different start mechanism. Blazor WebAssembly uses `Engine.StartTimerDriven(syncContext)`. Its bitmap path drives `Engine.Tick()` from Gondwana's JavaScript `requestAnimationFrame` callback; the WebGL path calls `Engine.Tick()` within the `SKGLView` paint callback.

### `Engine.Start(SynchronizationContext)`

1. Return if already running.
2. Create `UiDispatcher` from the supplied `SynchronizationContext`.
3. Initialize if needed. When another thread is initializing the engine, wait up to `Configuration.StartInitializationWaitTimeout` seconds (default 30). A timeout or failed initialization throws `InvalidOperationException`.
4. Mark `IsRunning = true`.
5. Capture start/sampling ticks.
6. Launch the engine loop on a background task.
7. Bind `EngineDispatcher` to that engine thread.
8. Repeatedly call `Cycle()` until `IsRunning` becomes `false`.

### `Engine.StartTimerDriven(SynchronizationContext)`

1. Return if already running.
2. Create `UiDispatcher`.
3. Initialize immediately if needed.
4. Bind `EngineDispatcher` to the calling thread.
5. Mark `IsRunning = true`.
6. Return; the caller now owns the loop by calling `Tick()`.

Use timer-driven mode for single-threaded environments such as WebAssembly.

---

## 6. What happens every engine cycle

The desktop `Cycle()` method runs on the engine thread. Timer-driven `Tick()` instead accumulates elapsed time into zero or more fixed simulation steps (bounded by `MaxTimerDrivenSimulationSteps`) and renders at most once per tick when a frame is due. A browser paint can therefore render without a background update, or advance several simulation steps before a single foreground render.

### Desktop per-cycle order

```text
Cycle()
  → EngineDispatcher.Drain()
  → Gamepad UpdateConnections/Poll when each cadence is due
  → SimulationUpdating(deltaSeconds)
  → IEnginePlugin.OnPreCycle
  → DoBackgroundTasks
       → BeforeBackgroundTasksExecute
       → Managers.Timers.RaiseEvents(PreCycle)
       → Keyboard poll
       → Mouse poll
       → Touch poll
       → Gamepad button-event poll
       → Tile animation advance
       → Sprite movement advance
       → Collision resolution
       → Camera updates
       → AfterBackgroundTasksExecute
  → [if a frame is due]
       → IEnginePlugin.OnPreFrameRender
       → DoForegroundTasks
            → BeforeFrameRender
            → RenderSurfaceHost.Effects.Update
            → DirectDrawingManager.UpdateAll
            → RenderSurfaceHost.ProduceRenderFrameSnapshot (desktop GPU surfaces; includes RenderBackbufferPostScene and IEnginePlugin.OnPostRenderCanvas if scene was drawn)
            → RenderSurfaceHost.RenderToBackbuffer (CPU-backed surfaces; includes RenderBackbufferPostScene and IEnginePlugin.OnPostRenderCanvas if scene was drawn)
            → PresentBackbufferToAdapter (CPU-backed surfaces)
            → AfterFrameRender
            → Managers.Timers.RaiseEvents(PostCycle)
       → IEnginePlugin.OnPostFrameRender
  → [if CPS sampling is enabled]
       → CalculateCPS
            → Engine.CPSCalculated (legacy compatibility event; posted to UI dispatcher)
  → IEnginePlugin.OnPostCycle
```

### Runtime collection ownership

The simulation loop calls `Managers.Animations.Update` to advance active tile and sprite playback. Callback
additions and re-registrations wait for the next animation pass; removals take effect
immediately. See [[Tile Animation]] for catch-up and restart semantics.

SpriteManager owns registration and both deferred and immediate teardown. Movement and
disposal callbacks run outside its membership lock; normal `Sprite.Dispose()` and manager
removal remain deferred. Render-surface and plugin inspection return cached read-only
snapshots, while Scene and View inspection are live read-only views. None of these views
makes their contained runtime objects immutable or changes platform thread affinity.

### Background phase details

The background phase is where Gondwana advances simulation-oriented work:

- pre-cycle timers fire
- input devices are polled
- tile animations advance
- sprite movement paths advance
- collision resolvers run
- cameras update and can force a full refresh

If you need a hook that runs **every cycle even when no frame is rendered**, use:

- `SimulationUpdating` (preferred for time-based gameplay; receives the simulation delta in seconds)
- `BeforeBackgroundTasksExecute`
- `AfterBackgroundTasksExecute`
- `IEnginePlugin.OnPreCycle`
- `IEnginePlugin.OnPostCycle`

### Simulation updates for gameplay

Subscribe to `Engine.SimulationUpdating` in `OnEngineInitialized` and remove the same handler in `UnhookEvents` after the engine stops:

```csharp
protected override void OnEngineInitialized()
{
    Engine.SimulationUpdating += UpdateGame;
}

private void UpdateGame(double deltaSeconds)
{
    // Advance gameplay state by deltaSeconds.
}

protected override void UnhookEvents()
{
    Engine.SimulationUpdating -= UpdateGame;
}
```

The event is an `Action<double>`. The desktop loop supplies elapsed cycle time; timer-driven mode supplies the fixed duration of each simulation step. A render-only tick raises no simulation event; a catch-up tick raises one per step. It runs after scheduled native gamepad polling but before plugin pre-cycle hooks, pre-cycle timers, and input poller events. Use cached input state or react to input events when the newly polled keyboard/mouse/touch events are required. It is synchronous, not a UI-dispatched notification. The parameterless background events remain unchanged for phase-specific work.

### Foreground phase details

The foreground phase is throttled by `EngineConfiguration.TargetFPS` unless that value is `0` or less.

During this phase Gondwana:

- raises `BeforeFrameRender`
- updates retained direct drawings
- records and publishes immutable desktop GPU snapshots (latest completed frame wins)
- renders/presents non-GL backbuffers
- raises `AfterFrameRender`
- fires post-cycle timers

These hooks track foreground production cadence, not completed GPU presentation:

- `BeforeFrameRender`
- `AfterFrameRender`
- `IEnginePlugin.OnPreFrameRender`
- `IEnginePlugin.OnPostFrameRender`

### CPS/FPS sampling

`CPSCalculated` is a legacy compatibility event and is warning-only obsolete under `GOND0001`. It is still raised when the legacy `Configuration.SamplingTimeForCPS > 0` interval elapses. New diagnostics should use `Engine.Profiler`. The compatibility payload includes:

- gross cycle count / CPS
- net foreground production count / Engine FPS
- elapsed sample duration
- GPU FPS, when GPU backbuffers are present

---

## 7. Render-surface lifecycle

A `RenderSurfaceHost<TBackbuffer>` sits between a scene, a `ViewManager`, a backbuffer, and a platform adapter.

Desktop GPU render events run during engine snapshot recording, using CPU resources and a recording canvas. The later platform GL callback replays the latest completed commands; intermediate snapshots may be dropped. Browser WebGL instead renders a due Scene frame synchronously in its `SKGLView` paint callback. Bitmap dirty-region behavior is unchanged. See [[GL Rendering Path]] for callback details.

Typical bitmap render-surface flow:

1. A platform host creates or receives the render surface adapter/control/component.
2. `GameHostBase.CreateSceneGraph()` creates the initial `Scene` and calls `CreateInitialViews()`. The templates leave this hook empty.
3. The platform host's `BindScene()` implementation calls `Bind(scene)` on the render surface host.
4. `Bind(scene)` attaches the scene, creates a default full-surface view if needed, and raises `BindToScene`.
5. Configure [custom layouts](Game-Hosts-and-Application-Startup#onscenebound) in `OnSceneBound()` so new cameras use the bound scene.
6. `ViewManager` manages one or more `View` instances.
7. When a frame is rendered, `RenderSurfaceHost` raises `RenderBackbufferBegin`.
8. A clean, unchanged scene can raise `RenderBackbufferNoOp` and skip drawing. A pass that draws scene content raises `RenderBackbufferPostScene` and invokes `IEnginePlugin.OnPostRenderCanvas`.
9. The host raises `RenderBackbufferEnd` after either path.
10. Adapter resize changes raise `RenderSurfaceAdapterBase.Resized`.

View-related lifecycle signals:

- `ViewManager.ViewAdded` / `ViewRemoved`
- `Viewport.TargetRectChanged`
- `Viewport.ZoomChanged`

Scene-related changes can also force refreshes that show up during later render passes.

---

## 8. Shutdown and disposal sequence

In the standard hosted path, disposal starts at the host:

```text
GameHostBase.Dispose()
  → [if engine started]
       → StopEngine
            → StopEngineCore
                 → Engine.Stop()
  → [if engine initialized]
       → Engine.StopAndWait()
  → OnDisposing
  → Dispose the widget input router, if present
  → UnhookEvents
  → [if engine initialized]
       → DisposeEngine
            → Engine.Dispose()
  → OnDisposed
```

### `StopEngine` and `StopEngineCore`

`GameHostBase.StopEngine()` is non-virtual and owns host bookkeeping. It calls `StopEngineCore()`, then marks the engine as no longer started.

The default `StopEngineCore()` calls:

```csharp
Engine.Instance.Stop();
```

Platform hosts may override `StopEngineCore()` for platform-specific shutdown. For example, Blazor stops its JavaScript render loop before calling the base implementation.

Host cleanup hooks run only after `Engine.StopAndWait()` has waited for the background cycle to finish. Dispose hosts from the hosting/UI thread, outside engine callbacks; timer-driven hosts must stop scheduling and dispose between ticks. This prevents HUD/native drawing resources from being freed while Bitmap rendering is still using them.

### `Engine.Stop()`

`Stop()` only ends the loop:

1. Return if not running.
2. Set `IsRunning = false`.
3. Schedule plugin `OnShutdown` to run after the cycle task exits, or run it immediately if there is no active cycle task.

### `Engine.Dispose()`

`Dispose()` performs full teardown:

1. Mark `IsDisposing = true`.
2. Call `Stop()`.
3. Wait for the cycle task to exit. If the engine thread itself requests disposal during a running cycle, defer managed cleanup until the task finishes.
4. Raise or post `Disposing`.
5. Dispose the profiler and stop input monitoring.
6. Dispose the configuration store, saving settings when autosave is enabled.
7. Stop asynchronous logging, flushing queued entries if configured.
8. Clear timers, registered archives, tilesheets, animation cycles, scenes and sprites. Dispose managed audio resources and clear `ValueBag`.
9. Mark `IsDisposed = true`.
10. Raise or post `Disposed`.

### Shutdown rules to remember

- `Stop()` does **not** dispose resources.
- `Dispose()` does **not** restart the singleton; after disposal, treat the engine as finished for the process lifetime.
- `GameHostBase` does not use a finalizer; explicit disposal is the supported shutdown path.
- `GameHostBase.OnDisposed()` is the host-level cleanup hook after engine disposal. Use it instead of overriding `Dispose(bool)`.
- `Disposing` and `Disposed` are only raised for explicit engine disposal, not a finalizer path.

---

## 9. Host hooks vs engine events vs plugin hooks

Gondwana exposes lifecycle extension points in three different forms:

| Type | Examples | Use when |
| --- | --- | --- |
| Host virtual hooks | `LoadAssets`, `CreateInitialScene`, `OnSceneGraphCreated`, `OnSceneBound`, `OnEngineStarted` | You are composing one game/host instance. |
| Host core methods | `StartEngineCore`, `StopEngineCore`, `GetSynchronizationContext` | You are implementing a platform host that must customize a required lifecycle step without changing outer order. |
| Engine/runtime events | `InitializationComplete`, `BeforeFrameRender`, `SceneLayerAdded`, `KeyDown` | You want subscription-based notifications from runtime objects. |
| Plugin hooks | `OnInitialize`, `OnPreCycle`, `OnShutdown` | You want engine-wide cross-cutting behavior without wiring many event subscriptions. |

A good rule of thumb:

- Use **host hooks** for one-time composition/setup.
- Use **host core methods** for platform-specific lifecycle mechanics.
- Use **engine events** for object-specific runtime reactions.
- Use **plugins** for engine-wide instrumentation or framework extensions.

### Platform host convention

For example, `WinFormsGameHostBase` installs the adapter before invoking the game hook. The following excerpt belongs to the platform host. Game code overrides only `OnKeyboardAdapterInitialized`.

```csharp
protected sealed override void ConfigureKeyboard()
{
    Engine.Instance.InitializeWinFormsKeyboardAdapter(_renderSurface);
    OnKeyboardAdapterInitialized();
}

protected virtual void OnKeyboardAdapterInitialized()
{
}
```

This prevents derived game hosts from accidentally skipping required adapter setup while still giving them a safe extension point.

---

## 10. Complete public event reference

The tables below group the public runtime events exposed by the core `Gondwana` assembly.

### 10.1 Engine lifecycle and loop events

| Event | Raised when | Typical thread |
| --- | --- | --- |
| `Engine.PreInitialization` | Immediately before engine initialization work begins | Calling thread or UI dispatcher |
| `Engine.PostInitialization` | After configuration and input setup completes | Calling thread or UI dispatcher |
| `Engine.InitializationComplete` | At the end of successful initialization | Calling thread or UI dispatcher |
| `Engine.SimulationUpdating` | Once per simulation cycle, before plugin pre-cycle hooks; receives delta seconds | Engine thread / Tick thread |
| `Engine.BeforeBackgroundTasksExecute` | At the start of each background phase | Engine thread |
| `Engine.AfterBackgroundTasksExecute` | At the end of each background phase | Engine thread |
| `Engine.BeforeFrameRender` | Right before foreground/render work | Engine thread |
| `Engine.AfterFrameRender` | Right after foreground/render work | Engine thread |
| `Engine.CPSCalculated` *(legacy / obsolete `GOND0001`)* | When compatibility CPS/FPS sampling is computed | UI dispatcher |
| `Engine.Disposing` | When explicit engine disposal starts | UI dispatcher if available |
| `Engine.Disposed` | After explicit engine disposal completes | UI dispatcher if available |

### 10.2 Plugin lifecycle hooks (not C# events)

| Hook | Called when |
| --- | --- |
| `IEnginePlugin.OnInitialize` | During `Engine.Initialize`, after `PostInitialization` |
| `IEnginePlugin.OnPreCycle` | At the start of each engine cycle |
| `IEnginePlugin.OnPreFrameRender` | Right before the foreground/render phase |
| `IEnginePlugin.OnPostFrameRender` | Right after the foreground/render phase |
| `IEnginePlugin.OnPostRenderCanvas` | After all scene content is drawn to a surface's backbuffer canvas, once per surface per frame (not called when frame is skipped or surface has no views) |
| `IEnginePlugin.OnPostCycle` | At the end of each engine cycle |
| `IEnginePlugin.OnShutdown` | After the engine loop has stopped |

### 10.3 Timers and input events

| Event | Raised when | Notes |
| --- | --- | --- |
| `Timer.Tick` | A timer interval elapses | Fired from pre-cycle or post-cycle timer processing, depending on timer type |
| `KeyboardEventPoller.KeyDown` | A monitored key is pressed, repeated, or released | `KeyAction` indicates which transition occurred |
| `MouseEventPoller.MouseEvent` | Mouse movement/button/scroll activity matches poller config | Single consolidated mouse event stream |
| `GamepadEventPoller.ButtonDown` | A monitored gamepad button is pressed and throttle rules allow it | Only button-down events are exposed |
| `TouchEventPoller.TouchBegan` | A new touch contact is observed | Engine-thread touch polling event |
| `TouchEventPoller.TouchMoved` | An existing touch contact changes position | Engine-thread touch polling event |
| `TouchEventPoller.TouchEnded` | A tracked touch contact ends or is cancelled | Ended contacts are drained promptly even when throttled |
| `TouchEventPoller.TouchEvent` | A gesture recognizer emits tap/swipe/pinch output | Consolidated gesture stream |
| `TapGestureRecognizer.Tapped` | A qualifying tap completes | Single-finger tap recognizer |
| `SwipeGestureRecognizer.Swiped` | A qualifying swipe completes | Single-finger swipe recognizer |
| `PinchGestureRecognizer.PinchStarted` | Two contacts establish a pinch | Establishes the initial distance |
| `PinchGestureRecognizer.PinchEnded` | A pinch ends or is interrupted | Ends tracking of the current pair |
| `PinchGestureRecognizer.PinchUpdated` | Distance between two active touches changes | Emits incremental pinch/spread updates |

### 10.4 Scene, layer, view, and render-surface events

| Event | Raised when | Notes |
| --- | --- | --- |
| `Scene.SceneLayerAdded` | A layer is added to a scene | After internal scene bookkeeping completes |
| `Scene.SceneLayerRemoved` | A layer is removed from a scene | After internal cleanup completes |
| `Scene.SceneDisposing` | A scene starts disposing | Raised before layers are removed |
| `SceneLayer.SceneLayerTileSizeChanged` | Tile width/height changes | Usually implies full refresh |
| `SceneLayer.VisibleChanged` | Layer visibility changes | Affects visible layer set |
| `SceneLayer.WrappingChanged` | Horizontal/vertical wrapping changes | Usually implies full refresh |
| `SceneLayer.ShowGridLinesChanged` | Grid-line debug display changes | Usually implies full refresh |
| `SceneLayer.ShowCollisionBoxesChanged` | Collision-box debug display changes | Usually implies full refresh |
| `SceneLayer.ZOrderChanged` | Layer z-order changes | Can trigger resorting |
| `SceneLayer.ParallaxChanged` | Layer parallax changes | Usually implies full refresh |
| `SceneLayer.OriginPxChanged` | Layer origin changes | Usually implies full refresh |
| `SceneLayer.Disposing` | A layer starts disposing | Raised before tiles/resources are released |
| `ViewManager.ViewAdded` | A view is added to a render surface | Render surface marks scene for refresh |
| `ViewManager.ViewRemoved` | A view is removed from a render surface | Render surface marks scene for refresh |
| `Viewport.TargetRectChanged` | A viewport rectangle changes | Resize or move of the viewport |
| `Viewport.ZoomChanged` | A viewport zoom changes | Can force a full refresh |
| `RenderSurfaceAdapterBase.Resized` | The platform render surface changes size | Refit the presentation. An established logical backbuffer normally keeps its size. See [[Backbuffers]]. |
| `RenderSurfaceHost.BindToScene` | A render surface binds to a scene | Includes old/new scene info |
| `RenderSurfaceHost.GpuRenderFrameDiagnosticsCalculated` | A GPU frame produces diagnostics for a subscriber | Per-frame render measurements |
| `RenderSurfaceHostBase.GpuRenderSynchronizationDiagnosticsCalculated` | A subscribed GPU render or snapshot operation reports synchronization timings | See [[Runtime Telemetry]] |
| `RenderSurfaceHost.RenderBackbufferBegin` | A backbuffer render starts | Render-surface level render hook |
| `RenderSurfaceHost.RenderBackbufferEnd` | A backbuffer render finishes | Render-surface level render hook |
| `RenderSurfaceHost.RenderBackbufferPostScene` | All scene content for the frame has been drawn; canvas is ready for post-scene effects | Fires before `RenderBackbufferEnd`; not raised when frame is skipped or surface has no views. On CPU/bitmap surfaces using dirty-rectangle presentation (`RedrawDirtyRectangleOnly`), post-scene drawing that changes pixels outside the tracked dirty rect may not be presented; expand the dirty region or disable dirty-rect presentation for full-surface effects. |
| `RenderSurfaceHost.RenderBackbufferNoOp` | A render is skipped because nothing is dirty | Useful for diagnostics |

### 10.5 Sprite, movement, and animation events

| Event | Raised when | Notes |
| --- | --- | --- |
| `SpriteManager.SpriteCreated` | A new sprite is created | Raised by `CreateSprite` |
| `Sprite.SpriteMoved` | A sprite changes position | Movement/location event |
| `Sprite.StateChanged` | The sprite accepts a different logical state, including an automatic transition | Carries the previous and current states. Transition clips play after notification. See [[Sprites]]. |
| `Sprite.VisualBoundsChanged` | The drawable bounds change | Useful for tracking a sprite’s visible extent |
| `Sprite.Disposing` | A sprite begins disposing | Cleanup hook |
| `Sprite.ResizeComplete` | A resize/pulse leg completes or is cancelled | Covers both explicit resize and pulse behavior |
| `MovementController.ScriptedMovementStarted` | A scripted movement begins | Tween / `MoveTo` / `MoveToward` start |
| `MovementController.ScriptedMovementStopped` | A scripted movement ends or is cancelled | Final scripted movement signal |
| `Animator.Started` | Animation playback starts | Tile animator event |
| `Animator.Stopped` | Animation playback stops | Tile animator event |
| `Animator.Cycled` | Animation advances to the next frame | Per-cycle animation event |

### 10.6 Direct drawing, tilesheet, and audio events

| Event | Raised when | Notes |
| --- | --- | --- |
| `DisplayEffect.Completed` | An effect reaches its requested duration | See [[Using the Effects System]] |
| `DisplayEffect.Cancelled` | An effect is cancelled or replaced | Separate from completion |
| `DirectLightLayer.LightAdded` | The owner has added a light | Supplies the light |
| `DirectLightLayer.LightRemoving` | The owner is about to remove and dispose a light | Detach observers here |
| `DirectRadialLight.Changed` | Center, radius, base intensity or effective flicker intensity changes | Synchronizes tracked [darkness overlays](Direct-Lighting-and-Darkness) |
| `DirectDrawingBase.Disposing` | A direct drawing starts disposing | Base direct-drawing cleanup event |
| `DirectDrawingBase.FadeToCompleted` | A fade transition reaches its target opacity | Raised on the completion frame |
| `DirectComposite.Disposing` | A direct composite starts disposing | Composite-specific cleanup event |
| `TextBlock.TextRevealed` | More text becomes visible during a reveal animation | Argument is current revealed text |
| `TextBlock.TextRevealComplete` | A text reveal finishes | Argument is the full text |
| `Tilesheet.Disposed` | A tilesheet is disposed | Asset cleanup event |
| `AudioResource.PlaybackCompleted` | Non-looping audio playback finishes naturally | Raised by the configured NAudio or Browser backend; stop/unload do not count as completion |
| `AudioResource.Disposed` | An audio resource is disposed | Asset cleanup event |
| `AudioResourceManager.SoundDisposed` | A managed sound resource is disposed | Includes key/resource pair |

---

## 11. Which hook should I use?

| You want to... | Use |
| --- | --- |
| Run one-time setup before anything else in the host lifecycle | `OnInitializing` |
| Configure platform adapters in a platform host | `ConfigurePlatform`, usually sealed in the platform host base |
| Add extra setup after a platform adapter is initialized | Platform-specific hooks such as `OnKeyboardAdapterInitialized` / `OnMouseAdapterInitialized` |
| Load standalone assets | `LoadAssets` |
| Load tilesheets | `LoadTilesheets` |
| Load animation cycle definitions | `LoadAnimationCycles` |
| Create the initial scene | `CreateInitialScene` |
| Create initial views/cameras/viewports | `CreateInitialViews` |
| Run setup after the scene graph exists but before binding | `OnSceneGraphCreated` |
| Bind a scene to a platform render surface | `BindScene`, normally implemented by the platform host |
| Run setup after the scene is bound | `OnSceneBound` |
| Create sprites | `CreateSprites` |
| Create direct drawings / overlays | `CreateDirectDrawings` |
| Customize how the engine starts for a platform | `StartEngineCore` |
| Customize how the engine stops for a platform | `StopEngineCore` |
| Run work immediately after the engine starts | `OnEngineStarted` |
| Run work after full host initialization | `OnInitialized` |
| Unhook event subscriptions before engine disposal | `UnhookEvents` |
| Release game resources after the host has stopped the engine | `OnDisposing` |
| Run cleanup after host disposal work completes | `OnDisposed` |
| Observe engine initialization completion | `Engine.InitializationComplete` |
| Advance gameplay using simulation time | `Engine.SimulationUpdating` |
| Run logic every cycle, even if a frame is skipped | `BeforeBackgroundTasksExecute` / `AfterBackgroundTasksExecute` or plugin cycle hooks |
| Run logic only when a frame is actually rendered | `BeforeFrameRender` / `AfterFrameRender` |
| Draw post-scene effects onto a specific surface's canvas | `RenderSurfaceHost.RenderBackbufferPostScene` |
| Draw post-scene effects onto every surface's canvas from a plugin | `IEnginePlugin.OnPostRenderCanvas` |
| React to keyboard/mouse/touch/gamepad input | Input poller events |
| Track scene/view/render-surface composition changes | Scene / `ViewManager` / render-surface events |
| Track animation or scripted movement completion | `Animator` and `MovementController` events |
| Instrument the whole engine without wiring many subscriptions | `IEnginePlugin` hooks |

---

## 12. Final mental model

If you remember only one diagram, make it this one:

```text
UI Thread
  └─ GameHostBase.Initialize()
       ├─ OnInitializing
       ├─ platform/input/content composition
       │    ├─ LoadContent
       │    ├─ CreateSceneGraph
       │    ├─ OnSceneGraphCreated
       │    ├─ BindScene
       │    ├─ OnSceneBound
       │    └─ InitializeSceneObjects
       ├─ Engine.Initialize()
       ├─ OnEngineInitialized
       ├─ StartEngine
       │    └─ StartEngineCore
       ├─ OnEngineStarted
       └─ OnInitialized

Engine Thread (normal mode)
  └─ Cycle()
       ├─ plugins pre-cycle
       ├─ background work + input + movement + collisions
       ├─ optional frame render
       │    ├─ BeforeFrameRender
       │    ├─ RenderToBackbuffer (CPU surfaces) → RenderBackbufferPostScene
       │    └─ AfterFrameRender
       ├─ optional CPS sample
       └─ plugins post-cycle

Browser / WASM Timer-Driven Mode
  ├─ Bitmap: JavaScript requestAnimationFrame
  │    └─ BlazorGameHost.OnAnimationFrame() → Engine.Tick()
  └─ WebGL: SKGLView paint callback → Engine.Tick()
       (both: zero or more fixed simulation steps, at most one render)

Desktop GPU
  ├─ Engine foreground phase
  │    └─ Record/publish RenderFrameSnapshot (CPU SKPicture commands)
  └─ Platform GL paint callback
       └─ Replay latest completed snapshot to GPU backbuffer

Browser WebGL
  └─ SKGLView paint callback
       └─ Render a due Scene frame synchronously with WebGL context current

Shutdown
  └─ GameHostBase.Dispose()
       ├─ StopEngine → StopEngineCore
       ├─ Engine.StopAndWait
       ├─ OnDisposing
       ├─ Dispose the widget input router, if present
       ├─ UnhookEvents
       ├─ DisposeEngine
       └─ OnDisposed
```

That is the Gondwana lifecycle in practice: **host composes**, **engine cycles**, **events signal phase changes**, and **disposal shuts the whole graph down in order**.

Native content conversion and persistence are available through `Engine.Instance.Serializers`
(`Tilesheets`, `Animations`, `Scenes`, `Sprites`, `Audio`). Managers own live resources.
Independent authoring code uses each definition serializer's `.Instance` directly; serializer
access does not require engine initialization. See [Native Content Serialization](https://github.com/Isthimius/Gondwana/wiki/Native-Content-Serialization).

## Manager coordination and cleanup

Engine coordinates managers explicitly. Background order remains pre-cycle timers, input,
animations, sprite movement, scene-layer collisions, then cameras. Foreground work retains
effects, direct drawing, GPU snapshots, bitmap rendering/presentation and frame events before
post-cycle timers. EngineManagers provides access only.

Cleanup still clears timers, registered archives, tilesheets, canonical cycles, scenes, sprites
(deferred), audio resources and Engine.ValueBag in that order. Hosts and detached archives
remain independently owned. Scene disposal detaches layers; retained layers still require
individual disposal to release their tiles. Tile/layer disposal and the sprite sweep remove
active animations through their normal lifecycle; canonical cleanup does not blindly erase
active membership. These existing lifetime responsibilities are unchanged. See
[[Engine Architecture Overview]] for ownership and API migration.
