A recommended reading order for getting up to speed on the Gondwana engine codebase quickly.

For audio, start with [[Audio]] and `Gondwana/Audio`: the core owns
`AudioResourceManager`, `AudioResource`, and backend-neutral playback contracts.
`Gondwana.Audio.NAudio` supplies Windows playback and reader registration;
`Gondwana.Audio.Browser` supplies browser URI playback through the same model.
`Gondwana.Audio.Midi` extends the Windows NAudio backend. Core has no NAudio dependency.

---

## Engine diagrams

![Gondwana engine architecture](diagrams/architecture-diagram.svg)

![Gondwana component dependencies](diagrams/component-diagram.svg)

For the core class diagram and other rendering diagrams, see [[Architecture Diagrams]].

---

## ⚡ Optional: Automated Dev Setup (Windows / PowerShell)

If you're on Windows and want to get everything installed in one shot, run the [setup script](https://github.com/Isthimius/Gondwana/blob/master/Tooling/scripts/Setup-Gondwana-Dev.ps1) from anywhere inside the cloned repository:

```powershell
# Gondwana 2.7.0 setup verifies/installs the required .NET 10 SDK,
# restores/builds the solution, installs CLI/templates, and checks optional
# WASM tooling and native dependencies (SDL2, LibVLC).
.\Tooling\scripts\Setup-Gondwana-Dev.ps1

# Core-only — skips the WASM workload, SDL2, and LibVLC checks
.\Tooling\scripts\Setup-Gondwana-Dev.ps1 -SkipOptional
```

The script is idempotent — safe to re-run at any time. It ends with `gondwana doctor` to confirm your environment is healthy.

For optional contributor-side C# formatting, run `./Tooling/scripts/Format-Code.ps1 -All` or select individual files with `-Files`. This uses JetBrains CleanupCode and installs it on demand rather than as part of developer setup. See [Tooling Scripts](Tooling-Scripts#format-codeps1).

> **This step is entirely optional.** Everything the script does can also be done manually with `dotnet restore`, `dotnet build`, and `dotnet tool install`. See [`scripts README.md`](https://github.com/Isthimius/Gondwana/blob/master/Tooling/scripts/README.md) for a full description of all available scripts.

---

# 🗺️ Reading Order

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

**`Demos/Spot.WinForms/Hosts/SpotGameHost.cs`** + **`Demos/Spot.WinForms/GameWindow.cs`** — This is the most complete working game in the repo. Read the `SpotGameHost` partials to see how a real game wires up assets, scene layers, tilesheets, sprites, audio, input, widgets, and particle systems. The host subclasses `WinFormsGpuGameHost`, so you also see the Windows GPU adapter in practice.

## 4. Understand the Core Engine Loop

**`Gondwana/Engine.cs`** — The singleton engine. Read the event declarations to understand the hooks (`SimulationUpdating`, `BeforeBackgroundTasksExecute`, `BeforeFrameRender`, `AfterFrameRender`, etc.), then skim `DoBackgroundTasks` and `DoForegroundTasks` to see what happens every cycle.

> **Concurrency note:** `Engine.Start` runs the main loop (`Cycle` / `DoForegroundTasks`) on a background `Task`, not the UI thread.

## 5. Understand the Rendering Model (3 files, in order)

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
       │         └─ SceneLayerTile → Sprite → Tilesheet frame
       ├─ ViewManager
       │    └─ View (Camera + Viewport)  ← world↔screen math lives here
       ├─ DirectDrawingManager           ← HUD/overlays (not in scene grid)
       ├─ Input (Keyboard / Mouse / Gamepad)
       └─ Timers / Collisions / Animations
```

**Rendering distinction:** bitmap surfaces use `RefreshQueue` dirty regions, transformed by each `View`, to redraw affected screen areas. Desktop GPU surfaces instead record a `RenderFrameSnapshot` during the engine's foreground phase and replay the newest snapshot in the platform GL callback. Browser WebGL renders a due Scene frame synchronously in its `SKGLView` paint callback. GPU rendering does not use bitmap dirty-region presentation.

---

## Where to read next
- [[Gondwana Engine Lifecycle]]

### Native serialization access

`Engine.Instance.Serializers` exposes the five stateless native definition serializer
singletons. Managers own live resources; serializers convert and persist definitions.
Independent authoring tools use each serializer's `.Instance` without initializing Engine.
See [[Native Content Serialization]] for runtime and authoring examples.
