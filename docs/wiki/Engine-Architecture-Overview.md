A Gondwana game has three main parts. A **host** sets up the platform and game content. The **engine** advances the simulation and schedules frames. A **render surface** presents one or more views of a scene.

For example, when a player moves, the input handler can start a movement path. The engine advances the sprite, resolves collisions and updates the camera that follows the player. Each view then maps the resulting world position to its own viewport.

## Engine diagrams

![Gondwana engine architecture](diagrams/architecture-diagram.svg)

![Gondwana component dependencies](diagrams/component-diagram.svg)

See [[Architecture Diagrams]] for the class relationships, content flow and rendering paths.

## Startup and the game loop

A platform host derives from `GameHostBase`. WinForms, Avalonia and Blazor supply platform-specific input and rendering adapters. The game supplies its assets, scenes and behavior through host hooks.

1. `GameHostBase.Initialize()` configures logging, the platform and input.
2. `LoadContent()` calls `LoadAssets()`, `LoadTilesheets()` and `LoadAnimationCycles()` in order. Register any sprite templates a saved scene needs before loading the scene.
3. `CreateSceneGraph()` creates the initial scene and views, then calls `OnSceneGraphCreated()`. The host binds the scene to the surface and runs `OnSceneBound()`.
4. `InitializeSceneObjects()` calls `CreateSprites()` and `CreateDirectDrawings()`. The host then initializes and starts the engine.

Desktop hosts use `Engine.Start(syncContext)` to run the loop on a background task. Blazor uses `Engine.StartTimerDriven(syncContext)` and calls `Tick()` from browser callbacks.

During a simulation step the engine refreshes gamepad state when due, raises `SimulationUpdating` and runs the pre-cycle hooks. Background work processes timers and input, advances animations and movement, resolves collisions and updates cameras. Foreground work runs when a frame is due. It advances effects and direct drawings and prepares the frame for each surface.

See [[Game Hosts and Application Startup]] for host examples and [[Gondwana Engine Lifecycle]] for event order, threading and shutdown.

## Scenes, views and rendering

A [[Scene|Scenes and SceneLayers]] contains layers. Each layer supplies its tile grid, coordinate system, parallax and collision registry. Sprites move in layer space. [[DirectDrawing]] objects can belong to the world or to a view, which lets a HUD stay fixed while the camera follows a sprite.

A render surface's `ViewManager` coordinates its views. Each `View` pairs a camera with a viewport. Two views of the same scene can follow different players at different zoom levels. Use the view's coordinate conversions for picking and drawing. See [[Using Views and Cameras]] and [[Coordinate Spaces]].

| Rendering path | How a frame reaches the screen |
| --- | --- |
| [[Bitmap Rendering Path]] | The engine uses each layer's `RefreshQueue` to identify dirty regions, maps them through each view and posts an image snapshot to the adapter for presentation. |
| [[GL Rendering Path]] | The engine records a `RenderFrameSnapshot` during foreground work. The desktop GL paint callback replays the latest completed recording with the graphics context current. |
| [[WebGL Rendering Path]] | The browser's `SKGLView` paint callback draws a due scene frame directly with the WebGL context current. |

## Runtime objects, managers, serializers, and Engine

`Engine.Instance` coordinates clocks, update order and shutdown. Runtime objects hold their own state and behavior. Managers track live objects and resources. Serializers read and write content definitions.

### Runtime membership and ownership

[![Runtime registry ownership](diagrams/runtime-registry-ownership-diagram.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/runtime-registry-ownership-diagram.svg)

[View full-size SVG](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/runtime-registry-ownership-diagram.svg) · [PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/runtime-registry-ownership-diagram.puml)

Game code reaches the process-wide managers through `Engine.Instance.Managers`. Each property points to the same singleton that independent tools access directly. For example, `Engine.Instance.Managers.Scenes` and `SceneManager.Instance` share one registry.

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

Registration and disposal are separate responsibilities. A scene owns its layer collection, and each layer maintains its collision registry. Disposing a scene detaches the layers. The owner of a retained layer must dispose it to release its tiles. Render hosts and detached archives have their own disposal lifetimes.

The scene and archive lists and `Animations.AnimatingTiles` are read-only views that reflect membership changes. Lists of cycle keys, scene IDs and timer IDs are snapshots. `RenderSurfaces.All` supplies a read-only snapshot in registration order. `AnimationManager.Instance.GetCycles()` returns a separate list of canonical definitions. Calling `GetCycle(key)` on that manager returns a playback clone or `null`. See [[Tile Animation]].

### Native serialization access

`Engine.Instance.Serializers` exposes six definition serializers through `Tilesheets`, `Animations`, `Scenes`, `Sprites`, `Audio` and `Video`. Authoring tools can use each serializer's `.Instance` without initializing the engine. Games register the dependencies a definition needs before creating its runtime objects. See [[Native Content Serialization]].

Core supplies audio resource management and playback contracts. [[Audio]] describes backend selection, including NAudio on Windows and browser playback from URLs or packed media. Core also reads and writes GVID clip metadata. Desktop video playback uses the optional `Gondwana.Video` package.

### Sprite ownership

`SpriteManager` registers reusable [[SpriteTemplate]] objects and live [[Sprites]]. A [[GSPR file|GSPR-Files]] defines templates. A [[GSCN file|GSCN-Files]] places sprites on layers by template key and can override instance properties. Each live sprite has its own rendering, movement, collision and animation state.

Each scene owns its [[Navigation Profiles]]. A template stores an optional name. The sprite resolves that name in its current scene when planning a route.

## Reading the source

| Question | Where to start |
| --- | --- |
| How does a game start? | [GameHostBase.cs](https://github.com/Isthimius/Gondwana/blob/master/Gondwana.Hosting/GameHostBase.cs) and the [Spot WinForms host](https://github.com/Isthimius/Gondwana/blob/master/Games/Spot/WinForms/Hosts/SpotGameHost.cs) with its [shared game code](https://github.com/Isthimius/Gondwana/tree/master/Games/Spot/Shared) |
| What runs each cycle? | `RunSimulationCycle`, `DoBackgroundTasks` and `DoForegroundTasks` in [Engine.cs](https://github.com/Isthimius/Gondwana/blob/master/Gondwana/Engine.cs) |
| How do layers and cameras interact? | [SceneLayer.cs](https://github.com/Isthimius/Gondwana/blob/master/Gondwana/Scenes/SceneLayer.cs), [View.cs](https://github.com/Isthimius/Gondwana/blob/master/Gondwana/Rendering/Views/View.cs) and [RefreshQueue.cs](https://github.com/Isthimius/Gondwana/blob/master/Gondwana/Rendering/RefreshQueue.cs) |
| How does each host present a frame? | [WinForms](https://github.com/Isthimius/Gondwana/tree/master/Gondwana.WinForms/Rendering), [Avalonia](https://github.com/Isthimius/Gondwana/tree/master/Gondwana.Avalonia/Rendering) and [Blazor](https://github.com/Isthimius/Gondwana/tree/master/Gondwana.Blazor/Rendering) rendering adapters |

For a local build, see [developer setup](Tooling-Scripts#setup-gondwana-devps1). For the full frame sequence, see [[Rendering Pipeline]].
