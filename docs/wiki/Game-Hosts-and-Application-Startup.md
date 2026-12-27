A Gondwana game host is the bridge between your game code, the Gondwana engine, and the application framework that owns the window or browser surface.

For most games, the host is the right place to organize startup and shutdown. It gives asset loading, scene creation, input setup, render-surface binding, engine startup, and cleanup a predictable order without forcing those responsibilities into `Program.cs`, a Form, an Avalonia Window, or a Blazor component.

This page focuses on using the host model as a game developer. For lower-level lifecycle and threading details, see [[Gondwana Engine Lifecycle]].

---

## Platform hosting diagram

![Gondwana platform hosting and frame ownership](diagrams/platform-hosting-diagram.svg)

See [[Architecture Diagrams]] for the full set of diagrams.

---

## The short version

```mermaid
flowchart LR
    APP[Application framework<br/>WinForms / Avalonia / Blazor]
    HOST[Game host<br/>startup + platform wiring]
    GAME[Game content<br/>scene + tiles + sprites + logic]
    ENGINE[Gondwana Engine<br/>timing + input + rendering]

    APP --> HOST
    HOST --> GAME
    HOST --> ENGINE
    ENGINE --> GAME
```

The application framework creates the render surface and your game host. The host then performs Gondwana initialization in a defined order.

For ordinary game code:

- derive from the platform-specific game host
- override lifecycle hooks to load content and build the game
- call `Initialize()` once from the platform/UI startup path
- dispose the host when the game surface shuts down

---

## `GameHostBase`

`GameHostBase` in `Gondwana.Hosting` coordinates the platform-neutral lifecycle.

The public entry point is:

```csharp
host.Initialize();
```

Conceptually, initialization runs in this order:

```mermaid
flowchart TD
    A[Initialize] --> B[OnInitializing]
    B --> C[Configure logging]
    C --> D[Configure platform]
    D --> E[Configure input]
    E --> F[Load assets]
    F --> G[Load tilesheets]
    G --> H[Load animation cycles]
    H --> I[Create initial Scene]
    I --> J[CreateInitialViews]
    J --> K[OnSceneGraphCreated]
    K --> L[Bind Scene]
    L --> M[OnSceneBound]
    M --> N[Create sprites]
    N --> O[Create DirectDrawings / widgets]
    O --> P[Engine.Initialize]
    P --> Q[OnEngineInitialized]
    Q --> R[Start Engine]
    R --> S[OnEngineStarted]
    S --> T[OnInitialized]
```

The value of the host is not that any one step is complicated. The value is that game code can rely on the same ordering across platforms.

---

## Choose the platform host

Most games should derive from a platform host rather than directly from `GameHostBase`.

| Platform | Bitmap / compatibility host | GPU host |
| --- | --- | --- |
| WinForms | `WinFormsGameHost` | `WinFormsGpuGameHost` |
| Avalonia | `AvaloniaBitmapGameHost` | `AvaloniaGpuGameHost` |
| Blazor | `BlazorGameHost` | `BlazorGpuGameHost` |

These hosts already know how to wire their render surface, input adapters, scene binding, and platform behavior into the base lifecycle.

For example, WinForms owns the standard keyboard and mouse initialization and exposes narrower hooks such as `OnKeyboardAdapterInitialized()` and `OnMouseAdapterInitialized()` for game-specific work.

### GPU versus bitmap

The host also selects the rendering path used by that application surface:

- WinForms and Avalonia provide bitmap and GPU hosts.
- Blazor uses `BlazorGameHost` for the Canvas 2D/bitmap compatibility path and `BlazorGpuGameHost` for WebGL/GPU rendering.

Scene, tile, sprite, camera, and gameplay code should generally remain independent of that choice.

See [[GL Rendering Path]], [[WebGL Rendering Path]], and [[Bitmap Rendering Path]].

### Responsive Blazor presentation

For a browser game with fixed logical coordinates, call
`host.ConfigureLogicalResolution(width, height)` after host initialization.
The Blazor host waits for the first real canvas size rather than its initial
1×1 WebGL placeholder, establishes `RenderScale` once, and automatically
cleans up its resize handler. Later browser resizing adjusts presentation and
mouse/touch coordinate transforms rather than resizing the game backbuffer.
The call is optional for games with dynamic logical dimensions. This Blazor host helper is **not** the same as `RenderSurfaceHost<TBackbuffer>.RequestLogicalResolution(width, height)`: `ConfigureLogicalResolution` establishes a fixed logical size during startup via `RenderScale`, while `RequestLogicalResolution` is an explicit, one-time request for exact dimensions on a particular render surface. An application that intentionally follows viewport size must request subsequent logical resizes itself; normal browser layout changes still affect presentation only. See [[Backbuffers]].

Use aspect-preserving browser CSS separately. The `gondwana-blazor` template
demonstrates a `Fit` layout capped at desktop size (`LogicalWidth`/
`LogicalHeight` in `GameRenderSurface.razor`). The template also ships a
pre-WebAssembly HTML loader and a matching Razor overlay for initialization,
both sharing `wwwroot/css/startup.css`. Those screens are separate from
the in-engine `SplashScreen`.

---

## Where to put game code

Each current [project template](https://github.com/Isthimius/Gondwana/blob/master/Tooling/Gondwana.Templates/README.md) creates a solution with a `Shared/` class library and one executable host. The selected platform’s `GameHost.cs` still overrides the lifecycle hooks below. It passes most of the work to a `Game` instance. Start with these shared files.

| Lifecycle work | Generated file |
|---|---|
| Initialize, update and shut down the game | `Shared/Game.cs` |
| Handle input and release event handlers | `Shared/GameInput.cs` |
| Load additional assets and dispose the archives | `Shared/GameContent.cs` |
| Specify the startup archives and their order | `Shared/assets/packs.json` |
| Read the archives and register packed definitions | `Shared/GameContent.AssetPacks.cs` |
| Choose the initial scene | `Shared/GameScene.cs` |
| Create sprites and direct drawings | `Shared/GameObjects.cs` |

For a game named `MyGame`, the first scene comes from `Main.gscn` in `Shared/assets/MyGame.gaf`. Desktop hosts read the archive from the build output. Blazor downloads the linked archive before initialization. All three share the same scene and game code. Keep platform-specific controls, key codes and browser interop in the host.

WinForms and Avalonia windows await `GameHost.InitializeAsync`. The Blazor component awaits `GameHost.DownloadAssetsAsync` before calling `Initialize`. Both paths await `GameContent.ReadAssetsAsync(read, cancellationToken)` before initialization. All three hosts register the definitions on the host thread during `LoadAssets`. The host sets `IsContentLoaded` to `true` after `_game.Content.LoadAll(LoadStartupArchive)` succeeds. Scene binding and engine startup follow.

`GameScene.CreateInitialScene` selects a scene by ID from `GameContent.Scenes`, which includes scenes from every loaded GAF. Use `GameContent.Archives` to access the open files in startup order.

```csharp
Current = content.Scenes["Main"];
return Current;
```

Leave the `LoadTilesheets` and `LoadAnimationCycles` hooks empty unless you need to add content outside those definitions. For example, [[Make Your First Game in 30 Minutes]] uses a raw PNG from the archive to create an additional tilesheet.

From the generated game directory, `gondwana add avalonia`, `gondwana add winforms` or `gondwana add blazor` adds another host to the solution. See the [[Gondwana CLI Cheatsheet]] for project selection.

## Using installed asset packs

WinForms, Avalonia and Blazor templates generate `Shared/assets/packs.json`. A new game named `MyGame` starts with this list.

```json
{
  "packs": [
    { "fileName": "MyGame.gaf" }
  ]
}
```

All three hosts read the list first. They read the GAFs in the order shown, and `GameContent.LoadAll` registers them in that same order. Each entry names a GAF in `Shared/assets/` or its `packs/` subdirectory. Removing a line skips that archive at startup, even if it contains the game's original scene. Make sure one of the listed archives supplies the starting scene. You can load other archives later in game code.

To add a GAF, run `gondwana packs install ../Packs/Towers.gaf` from the game directory. Review the proposed changes, then repeat with `--commit`. The [[Gondwana CLI Cheatsheet|CLI]] copies the file unchanged into `Shared/assets/packs/` and inserts `packs/Towers.gaf` before `MyGame.gaf`, or at the end if that entry is absent. Only CLI installs get a `sha256` field. The CLI uses it to guard against overwriting local edits. A manual entry needs only `fileName`.

For a Blazor game served at `/game/`, the resulting requests are `/game/assets/packs.json`, `/game/assets/packs/Towers.gaf`, then `/game/assets/MyGame.gaf`. This lets the game use sprites from `Towers.gaf`. Leave sample scenes out of reusable GAFs because the loader creates every packed scene.

Each host imports `Shared/AssetPacks.targets` to copy the loose startup list on every build (Copy Always) and stage the listed archives. Keep the JSON and GAFs together in source control. Build after editing the sources so the output reflects your changes. A change made directly to the desktop output list takes effect on restart if the listed files are present. The next build replaces that list.

| Host | Where the startup files are available |
|---|---|
| WinForms and Avalonia | `assets/` beside the executable |
| Blazor development server | App-relative `assets/` URLs linked to the files in `Shared/assets/` |
| Published Blazor app | `wwwroot/assets/` inside the publish directory |

If a load fails, startup stops before binding a scene. Only the failed call rolls back immediately. Generated hosts pass `LoadStartupArchive` to `GameContent.LoadAll` so the host can track earlier registrations until engine initialization succeeds. Dispose a failed host before creating another. This releases those registrations in reverse order before `Game.OnDisposed` closes the archives. After successful initialization, normal engine teardown owns cleanup.

### Adopting packs in an existing game

Generate a separate sample with the current templates and matching Gondwana packages. Compare the following files and merge the changes into your project, preserving your own startup code.

1. Copy `Shared/AssetPacks.targets` and `Shared/GameContent.AssetPacks.cs`. Use your game's namespace. Create or update `Shared/assets/packs.json` to list every startup GAF, including your game's own GAF. Use `packs/` in the paths of installed files. Remove any earlier `EmbeddedResource` entry for `packs.json`.
2. Merge the `GameContent.cs` changes for archive ownership and disposal. In `GameScene.CreateInitialScene`, select your starting scene from `content.Scenes` and remove any earlier `LoadAll` call.
3. In each platform project, replace any separate game archive staging step with the shared targets import. Merge the startup and `LoadAssets` changes from `GameHost.cs`. Update `GameWindow.cs` to await `InitializeAsync` on desktop or `GameRenderSurface.razor` to await `DownloadAssetsAsync` on Blazor.
4. Build and run with your game archive listed, then try installing another GAF. Verify the published list and archives on every platform you ship.

Installing templates, adding a host or installing a pack never rewrites your existing game code.

## A typical WinForms host

This example builds a scene in code from a loose image. In a generated project, follow the calls into `Shared/` to customize the corresponding behavior.

```csharp
internal sealed class MyGameHost : WinFormsGameHost
{
    private Tilesheet _worldSheet = null!;
    private SceneLayer _worldLayer = null!;

    internal MyGameHost(WinFormBitmapRenderSurfaceControl renderSurface)
        : base(renderSurface)
    {
    }

    protected override void LoadTilesheets()
    {
        _worldSheet = TilesheetRegistry.Instance.LoadFromImageFile(
            "world",
            @"assets\world.png");
    }

    protected override void LoadAnimationCycles()
    {
        // Define reusable Cycle objects after tilesheets are loaded.
    }

    protected override Scene CreateInitialScene()
    {
        var scene = new Scene();

        _worldLayer = scene.AddLayer(
            columnCount: 40,
            rowCount: 24,
            width: 32,
            height: 32,
            zOrder: 0,
            parallax: 1f,
            coordinateSystem: CoordinateSystemTypes.Orthogonal);

        return scene;
    }

    protected override void CreateInitialViews()
    {
        // With the current host implementation, leave this empty for the
        // normal default view. Scene binding creates that view automatically.
    }

    protected override void OnSceneBound()
    {
        // Configure a custom view layout here if the default full view is not enough.
        // Example:
        // RenderSurface.Host.ViewManager.ConfigureVerticalSplit();
    }

    protected override void CreateSprites()
    {
        // Scene and layers now exist and are bound to the render surface.
    }

    protected override void OnEngineStarted()
    {
        // Begin work that assumes normal engine timing is active.
    }
}
```

The exact render-surface property differs by platform host, but the content lifecycle is the same.

The CLI project templates are useful starting points because they expose the intended host hooks in lifecycle order.

---

## What belongs in each hook

### `OnInitializing()`

Use this for game-level preparation that must happen before platform, input, or content initialization.

Examples include choosing configuration paths, initializing game-owned services, or determining startup mode.

Do not create scene objects here; the scene does not exist yet.

### `LoadAssets()`

The templates call `LoadAll` here to register the downloaded or locally read archives. You can also load audio, fonts, data files, or game-owned definitions.

Platform services have already been configured before this hook runs.

### `LoadTilesheets()`

Load additional images here. If you use `LoadAll`, leave the archive's `.gts` definitions for that call.

Use the public tilesheet manager/registry APIs, for example:

```csharp
_worldSheet = Engine.Managers.Tilesheets.LoadFromImageFile(
    "world",
    @"assets\world.png");
```

### `LoadAnimationCycles()`

Create reusable `FrameSequence` and `Cycle` definitions here for tilesheets loaded in the previous hook. In generated games, `LoadAll` handles packed [GANI cycles and state machines](GANI-Files) and [GSPR templates](GSPR-Files) when loading the [GSCN scene](GSCN-Files). If you load definitions individually, register the required templates before creating the scene.

See [[Tile Animation]] and [[Native Content Serialization]].

### `CreateInitialScene()`

Return the initial `Scene`. The generated game selects it from the scenes returned by `LoadAll`. You can also construct a scene and its layers in code as in the WinForms example above.

This is the natural place to establish:

- layer dimensions and tile size
- coordinate systems
- parallax
- layer Z-order
- scene/layer collision setup

### `CreateInitialViews()` — current implementation caveat

`GameHostBase` calls `CreateInitialViews()` before `BindScene()`.

With the current render-host implementation, `ViewManager` creates a `Camera` against the render host's **currently bound scene**. Before binding, that scene is `Scene.Empty`. For that reason, the standard Gondwana templates currently leave `CreateInitialViews()` empty.

When no views exist, `RenderSurfaceHost.Bind(...)` creates the default full-surface view after the real scene becomes current.

For custom view layouts, configure the `ViewManager` in `OnSceneBound()` with the current implementation. This ensures newly created cameras are associated with the bound scene.

This distinction is especially relevant for bitmap rendering because camera movement marks its associated scene for refresh.

### `OnSceneGraphCreated()`

This runs after the scene has been created but before binding. Use it for scene-graph work that does not require a bound render surface.

### `OnSceneBound()`

The scene is now attached to the platform render host.

This is the safe point for work that requires the bound `RenderSurfaceHost`, including custom view layouts:

```csharp
protected override void OnSceneBound()
{
    RenderSurface.Host.ViewManager.ConfigureVerticalSplit();
}
```

The property path shown above is for `WinFormsGameHost`; other platform hosts expose their own render-surface property.

### `CreateSprites()`

Create movable scene actors here. The scene and its layers already exist and are bound.

### `CreateDirectDrawings()`

Create DirectDrawing objects, HUD elements, and widgets here.

The method name predates the widget layer; it remains a reasonable place to create widgets backed by DirectDrawing.

### `OnEngineInitialized()`

`Engine.Initialize()` has completed, but the engine has not started running yet.

Use this only for work that specifically requires initialized engine state before the loop begins.

### `OnEngineStarted()`

The engine is running. This is a good place to start gameplay timers, music, or other behavior that assumes normal engine timing.

### `OnInitialized()`

The full host initialization sequence has completed.

---

## Platform input hooks

Platform hosts deliberately own the standard adapter setup.

A WinForms host, for example, initializes the keyboard adapter before calling your hook:

```csharp
protected override void OnKeyboardAdapterInitialized()
{
    if (Engine.Input.KeyboardEventPoller is not { } keyboard)
        return;

    keyboard.KeyDown += OnKeyDown;
    keyboard.StartMonitoringKey((int)System.Windows.Forms.Keys.Space);
}

protected override void UnhookEvents()
{
    if (Engine.Input.KeyboardEventPoller is { } keyboard)
        keyboard.KeyDown -= OnKeyDown;
}
```

The poller raises events for monitored keys. Provide an `OnKeyDown(KeyDownEventArgs args)` handler and check `args.KeyAction` for the transition you want. See [[Keyboard Input Quick Start]].

See [[Input Handling]].

---

## Scene binding

Constructing a `Scene` is not enough to render it. The platform host binds the scene to its `RenderSurfaceHost`:

```mermaid
flowchart LR
    S[Scene] --> RSH[RenderSurfaceHost]
    RSH --> VM[ViewManager]
    RSH --> BB[Backbuffer]
    RSH --> AD[Platform render adapter]
```

Binding makes the scene current for that surface, updates the view manager for the new scene, marks the scene for refresh, and lets the adapter present the resulting backbuffer.

For normal games, let the platform game host perform binding. Manual binding is mainly relevant when implementing custom platform/render integrations.

See [[Custom Platform Adapters and Render Surfaces]].

---

## Desktop and browser execution differ

The host lifecycle is intentionally similar across platforms, but execution scheduling is not identical.

Desktop hosts use Gondwana's normal desktop execution model. Browser hosts integrate engine advancement with browser animation scheduling; the Blazor GPU path is driven through the browser/WebGL render callback rather than pretending the browser has the same rendering-thread model as desktop.

Keep this difference behind the host boundary when possible. Gameplay code should not depend on a particular presentation callback unless it is genuinely platform-specific.

See [[Gondwana Engine Lifecycle]] and [[Rendering Pipeline]] for the detailed timing and threading rules.

---

## Shutdown and disposal

The host owns orderly shutdown as well as startup.

Dispose it from the hosting/UI thread when the game surface is closing:

```csharp
_host?.Dispose();
```

The base host coordinates engine stop/wait behavior before cleanup hooks release game-owned resources.

After the engine stops, the host runs these steps in order.

1. `OnDisposing()` releases game-owned resources.
2. The host disposes its widget input router, if present.
3. `UnhookEvents()` removes handlers installed during startup.
4. The host disposes the initialized engine and calls `OnDisposed()`.

Do not release render/native resources from an arbitrary engine callback while rendering may still be active.

---

## When to bypass the host model

Direct engine/render setup is appropriate when:

- integrating Gondwana into an unusual existing application
- building a new platform adapter or render surface
- writing specialized tooling or tests
- deliberately taking ownership of lifecycle and threading

For a normal game, the host model removes boilerplate and gives platform services a predictable place to integrate.

---

## Common mistakes

### Putting the whole game in `Program.cs` or a Form

Let the application framework create the window/surface. Put Gondwana startup and game construction in the game host.

### Rebuilding platform adapter setup

Use the hooks exposed by the platform host unless you are deliberately implementing a lower-level integration.

### Creating sprites before their layer exists

Create layers in `CreateInitialScene()` and sprites later in `CreateSprites()`.

### Defining animation cycles before their tilesheets

`LoadTilesheets()` runs before `LoadAnimationCycles()` for this reason.

### Creating custom views before the scene is bound

With the current implementation, let binding create the default view or configure custom views in `OnSceneBound()` so their cameras are associated with the real scene.

### Starting engine-timed behavior too early

If work assumes normal engine timing, start it in or after `OnEngineStarted()`.

### Forgetting disposal

The game host owns shutdown too. Dispose it when the application surface is finished.

---

## Where to read next

- [[Make Your First Game in 30 Minutes]] — end-to-end project setup
- [[Gondwana Engine Lifecycle]] — detailed lifecycle, timing, threading, and callback behavior
- [[Engine Architecture Overview]] — subsystem relationships
- [[Engine Configuration]] — configuration loading and startup order
- [[Views, Cameras, and Viewports]] — cameras and view layouts
- [[Rendering Pipeline]] — how a bound scene reaches the backbuffer
- [[Custom Platform Adapters and Render Surfaces]] — working below the standard host layer
