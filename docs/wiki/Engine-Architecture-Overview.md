A recommended reading order for getting up to speed on the Gondwana engine codebase quickly.

For audio, start with [[Audio]] and `Gondwana/Audio`: the core owns
`AudioResourceManager`, `AudioResource`, and backend-neutral playback contracts.
`Gondwana.Audio.NAudio` supplies Windows playback and reader registration;
`Gondwana.Audio.Browser` supports URI and in-memory playback, including media loaded from a GAF.
`Gondwana.Audio.Midi` extends the Windows NAudio backend. Core has no NAudio dependency.

---

## Engine diagrams

![Gondwana engine architecture](diagrams/architecture-diagram.svg)

![Gondwana component dependencies](diagrams/component-diagram.svg)

The engine orchestrates work through manager and serializer facades. Their subsystem singletons remain independently accessible; the facades do not own registry state. See [[Architecture Diagrams]] for the core class, serialization, and rendering views.

---

## ⚡ Optional: Automated Dev Setup (Windows / PowerShell)

If you're on Windows and want to get everything installed in one shot, run the [setup script](https://github.com/Isthimius/Gondwana/blob/master/Tooling/scripts/Setup-Gondwana-Dev.ps1) from the root of the cloned repository:

```powershell
# Gondwana 2.7.0 setup verifies/installs the required .NET 10 SDK,
# restores/builds the solution, installs CLI/templates, and checks optional
# WASM tooling and SDL2. It also explains app-local LibVLC deployment.
.\Tooling\scripts\Setup-Gondwana-Dev.ps1

# Core-only — skip WASM, SDL2, LibVLC guidance, git-cliff and butler
.\Tooling\scripts\Setup-Gondwana-Dev.ps1 -SkipOptional
```

The script is idempotent — safe to re-run at any time. It finishes with `gondwana doctor` when the command is available.

For optional contributor-side C# formatting, run `./Tooling/scripts/Format-Code.ps1 -All` or select individual files with `-Files`. This uses JetBrains CleanupCode and installs it on demand rather than as part of developer setup. See [Tooling Scripts](Tooling-Scripts#format-codeps1).

> **This step is entirely optional.** Everything the script does can also be done manually with `dotnet restore`, `dotnet build`, and `dotnet tool install`. See [`scripts README.md`](https://github.com/Isthimius/Gondwana/blob/master/Tooling/scripts/README.md) for a full description of all available scripts.

---

# 🗺️ Reading Order

## Runtime membership and ownership

[![Runtime registry ownership](diagrams/runtime-registry-ownership-diagram.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/runtime-registry-ownership-diagram.svg)

[View full-size SVG](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/runtime-registry-ownership-diagram.svg) · [PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/runtime-registry-ownership-diagram.puml)

Global scene membership is separate from each scene's layers and collision registries. AnimationManager also keeps canonical cycles separate from active tile playback; registration does not imply exclusive lifetime ownership of every tracked object.

## 1. Get the Big Picture First

**`README.md`** — Read the whole thing (~5 min). It explains the engine's philosophy (dirty-region rendering, world-space first, code-first design), the runtime flow, and lists all namespaces with their responsibilities. This is the best single document in the repo.

## 2. Understand the Host/Lifecycle Contract

**`Gondwana.Hosting/GameHostBase.cs`** — The platform-neutral host lifecycle base class, showing the order in which game and platform setup occurs:

```
Initialize()
  → OnInitializing → ConfigureLogging → ConfigurePlatform → ConfigureInput
  → InitializeGameContent
       → LoadContent → CreateSceneGraph → BindScene → OnSceneBound
       → InitializeSceneObjects
  → InitializeEngine → StartEngine → OnInitialized
```

A thorough explanation of the engine lifecycle is available at [[Gondwana Engine Lifecycle]]. This tells you *every extension point* a game author can use as part of their particular implementation.

## 3. Read a Real Demo End-to-End

**`Demos/Spot.WinForms/Hosts/SpotGameHost.cs`** + **`Demos/Spot.WinForms/GameWindow.cs`** — Read the `SpotGameHost` partials and `Demos/Spot.Shared/` to see how a real game wires up assets, scene layers, tilesheets, sprites, audio, input, widgets, and particle systems. The host subclasses `WinFormsGpuGameHost`, so you also see the Windows GPU adapter in practice.

## 4. Understand the Core Engine Loop

**`Gondwana/Engine.cs`** — The singleton engine. Read the event declarations to understand the hooks (`SimulationUpdating`, `BeforeBackgroundTasksExecute`, `BeforeFrameRender`, `AfterFrameRender`, etc.), then skim `DoBackgroundTasks` and `DoForegroundTasks` to see what happens every cycle.

> **Concurrency note:** `Engine.Start` runs the main loop (`Cycle` / `DoForegroundTasks`) on a background `Task`, not the UI thread.

## 5. Understand the Rendering Model

1. **`Gondwana/Rendering/RefreshQueue.cs`** — The bitmap rendering path's dirty-region tracking. Scene changes can enqueue world-pixel rectangles here; GPU backbuffers instead redraw the full view.

2. **`Gondwana/Rendering/Views/View.cs`** — `View` = Camera + Viewport. Read the coordinate-conversion methods (`ScreenPxToWorldPx`, `WorldPxToScreenPx`, `WorldRectToScreenRect`, etc.) — this is the math that connects world-space to screen-space. Understanding this file means understanding the rendering model.

3. **`Gondwana/Rendering/Views/Camera.cs`** + **`Viewport.cs`** — Skim after `View.cs` to understand camera position/clamping and viewport zoom/offset.

## 6. Understand the Scene Graph

**`Gondwana/Scenes/SceneLayer.cs`** — The primary data structure for game content. A `SceneLayer` is a grid of tiles with its own coordinate system, parallax factor, and `RefreshQueue`. Understanding this explains how sprites, tiles, and parallax backgrounds coexist.

## 7. Drawing Primitives (pick what you need)

| File/Namespace | What it covers |
|---|---|
| `Gondwana/Drawing/Direct/DirectDrawingManager.cs` | Thread-safe manager for overlay drawables (HUD, particles, text) |
| `Gondwana/Drawing/Sprites/` | How sprites attach to scene layers and are positioned in world-space |
| `Gondwana/Drawing/Tilesheets/` | How image atlases are defined and how sprites reference frame regions |

## 8. Platform Adapter (WinForms)

**`Gondwana.WinForms/Rendering/`** — Only read if you're working on the host layer. Shows how a WinForms control wraps the SkiaSharp backbuffer and wires up paint/resize events.

---

# Quick-Reference Mental Model

```
GameHostBase
  └─ Engine (singleton, loop)
       ├─ Scene
       │    └─ SceneLayer (grid + parallax + RefreshQueue)
       │         ├─ SceneLayerTile → Frame
       │         └─ Sprite → Frame
       ├─ RenderSurfaceHost → ViewManager
       │    └─ View (Camera + Viewport)  ← world↔screen math lives here
       ├─ DirectDrawingManager           ← HUD/overlays (not in scene grid)
       ├─ Input (Keyboard / Mouse / Gamepad / Touch)
       └─ Timers / Collisions / Animations
```

**Rendering distinction:** bitmap surfaces use `RefreshQueue` dirty regions, transformed by each `View`, to redraw affected screen areas. Desktop GPU surfaces instead record a `RenderFrameSnapshot` during the engine's foreground phase and replay the newest snapshot in the platform GL callback. Browser WebGL renders a due Scene frame synchronously in its `SKGLView` paint callback. GPU rendering does not use bitmap dirty-region presentation.

---

## Where to read next
- [[Gondwana Engine Lifecycle]]

### Native serialization access

`Engine.Instance.Serializers` exposes six definition serializers through `Tilesheets`,
`Animations`, `Scenes`, `Sprites`, `Audio` and `Video`. Core reads and writes GVID clip
metadata. Desktop playback uses the optional `Gondwana.Video` package. Managers own live resources.
Independent authoring tools use each serializer's `.Instance` without initializing Engine.
See [[Native Content Serialization]] for runtime and authoring examples.

## Runtime objects, managers, serializers, and Engine

Use `Engine.Instance.Managers` as the game-facing entry point to independent subsystem
singletons. This facade owns no registry state and performs no lifecycle work. Studio,
CLI, importers, serializers and constructors use direct singleton access without creating
or initializing Engine. Existing audio, sprite, direct drawing, tilesheet, font and SVG
managers retain their identities. Managers remain process-wide, not per-Engine runtimes.

| Runtime membership | Facade property | Independent owner |
| --- | --- | --- |
| Global scenes | `Managers.Scenes` | `SceneManager.Instance` |
| Canonical cycles and active animations | `Managers.Animations` | `AnimationManager.Instance` |
| Registered archives | `Managers.Assets` | `AssetManager.Instance` |
| Timers and global pause | `Managers.Timers` | `TimerManager.Instance` |
| Render hosts | `Managers.RenderSurfaces` | `RenderSurfaceHostRegistry.Instance` |
| Audio resources | `Managers.AudioResources` | `AudioResourceManager.Instance` |
| Direct drawings | `Managers.DirectDrawings` | `DirectDrawingManager.Instance` |
| Fonts | `Managers.Fonts` | `FontManager.Instance` |
| Sprite templates and instances | `Managers.Sprites` | `SpriteManager.Instance` |
| Tilesheets | `Managers.Tilesheets` | `TilesheetRegistry.Instance` |
| SVG resources | `Managers.SvgResources` | `SvgResourceManager.Instance` |

Runtime objects retain individual state, behavior and disposal. Scene-local layers and
collision registries stay scene-owned. Serializers own definition conversion, persistence,
provenance and materialization; Engine owns subsystem ordering, clocks and shutdown.
This change adds no dependency injection, separate runtimes or automatic dependency loading.

### Migrating global static APIs

The former global management APIs on runtime object types have been removed. Here,
`managers` means `Engine.Instance.Managers`; tools use the independent manager directly.

| Previous API | Replacement |
| --- | --- |
| `Scene.GetSceneByID(id)` | `managers.Scenes.Get(id)` |
| `Scene.GetAllSceneIDs()` / `Scene.GetAllScenes()` | `managers.Scenes.GetIDs()` / `managers.Scenes.GetAll()` |
| `Scene.ClearAllScenes()` | `managers.Scenes.Clear()` |
| `Cycle.Count` / `Cycle.GetAnimationCycleKeys()` | `managers.Animations.CycleCount` / `managers.Animations.GetCycleKeys()` |
| `Cycle.GetAnimationCycles()` | `managers.Animations.GetCycles()` (canonical references) |
| `Cycle.GetAnimationCycle(key)` | `managers.Animations.GetCycle(key)` (playback clone, or null) |
| `Cycle.ClearAnimationCycle(key)` / `Cycle.ClearAllAnimationCycles()` | `managers.Animations.RemoveCycle(key)` / `managers.Animations.ClearCycles()` |
| `Tile.TilesAnimating` / `Tile.ActiveAnimationCount` | `managers.Animations.AnimatingTiles` / `managers.Animations.ActiveAnimationCount` |
| `AssetsFile.AllAssetsFiles` / `AssetsFile.ClearAll()` | `managers.Assets.GetAll()` / `managers.Assets.Clear()` |
| `Timer.Add`, `Get`, `Remove`, `Count`, `TimerIDs`, `PausedAll` | Same members on `managers.Timers` |
| `Timer.ClearAll()` | `managers.Timers.Clear()` |
| `RenderSurfaceHostRegistry.All` | `managers.RenderSurfaces.All` |

`new Scene()`, `Scene.Empty`, `new Cycle(...)`, `Cycle.Clone()`, animator playback APIs,
individual disposal, and `AssetsFile.LoadOrCreate`, `Load` and `Validate` remain.
`managers.Assets.LoadOrCreate(...)` is a registered-archive convenience. The retained
factories with `register: false` serve independently owned authoring archives.

Scene/archive enumeration and `Animations.AnimatingTiles` are cached live read-only views.
Cycle lists/keys, scene IDs and timer IDs are detached snapshots. Canonical cycle objects
remain editable; playback clones have independent state. Render-host `All` is a cached
read-only membership snapshot republished only when membership changes. Engine-thread
collections gain no locks; timers retain ConcurrentDictionary synchronization and render
hosts retain their registration lock. Application callbacks never run under those locks.

## Sprite ownership

SpriteManager registers reusable SpriteTemplate objects and independent live sprites. GSPR loads template definitions. GSCN layers own placements and resolve their logical template keys through the manager at creation. A live sprite may retain the exact originating template as an identity reference. Rendering, movement, collision and animation use the sprite's own state.
