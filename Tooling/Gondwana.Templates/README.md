# Gondwana Templates

`dotnet new` templates for the [Gondwana Game Engine](https://github.com/Isthimius/Gondwana).

[![NuGet](https://img.shields.io/nuget/v/Gondwana.Templates)](https://www.nuget.org/packages/Gondwana.Templates)

---

## Install

```bash
dotnet new install Gondwana.Templates
```

Starting with 2.7.0, generated projects require the .NET 10 SDK. Each project pins its Gondwana dependencies to the installed template package version, such as `[2.7.0]` or `[2.7.0-rc.1]`. For a local build, include the matching runtime packages on a feed available to the generated project's restore.

Installing templates leaves existing games unchanged. See [Migrating to Gondwana 2.7.0](https://github.com/Isthimius/Gondwana/wiki/Migrating-to-Gondwana-2.7.0) to upgrade a game or keep it on .NET 8.

## Available Templates

| Template | Short name | Description |
|---|---|---|
| Gondwana WinForms Game | `gondwana-winforms` | Starter Windows desktop game using Gondwana + WinForms |
| Gondwana Avalonia Game | `gondwana-avalonia` | Starter cross-platform desktop game using Gondwana + Avalonia (Windows, macOS, Linux) |
| Gondwana Blazor WebAssembly Game | `gondwana-blazor` | Starter browser-based game using Gondwana + Blazor WebAssembly with GPU-backed WebGL rendering |

## What you get

Each `dotnet new` template creates one solution with **two projects**. The Shared class library contains your game. The executable host owns the platform window or browser component, render surface, device adapters and startup. The examples below use `MyGame` as the name.

| File in `MyGame/` | What to edit |
|---|---|
| `MyGame.sln` | Open this solution in your IDE. Select the host as the startup project. |
| `Shared/MyGame.Shared.csproj` | Dependencies that every host can use on .NET 10 |
| `Shared/Game.cs` | Initialization, simulation updates and cleanup |
| `Shared/GameContent.cs` | Load extra assets such as raw images and dispose the archives |
| `Shared/GameScene.cs` | Select the initial scene and configure views |
| `Shared/GameContent.AssetPacks.cs` | Read and register GAFs in startup order |
| `Shared/GameObjects.cs` | Sprites and direct drawings |
| `Shared/GameInput.cs` | Input subscriptions and responses shared across hosts |
| `Shared/assets/packs.json` | Choose which GAFs to load at startup and in what order |
| `Shared/assets/MyGame.gaf` | The editable source archive, including `Main.gscn` |
| `<Platform>/MyGame.<Platform>.csproj` | The host and its reference to the Shared project |
| `<Platform>/GameHost.cs` | Platform-specific hooks and calls into the shared game |

The host still receives the engine lifecycle callbacks in order. Follow a call like `_game.Objects.CreateSprites()` to find the corresponding hook in `GameObjects.cs`. The empty hooks and commented examples give you places to start. Keep platform key codes and platform-only packages in the host.

### Edit the starter scene

The first run loads **Main**, an 8×8 grid of 64-pixel cells on an orthogonal layer named **Ground**. In [Gondwana Studio](https://github.com/Isthimius/Gondwana/wiki/Gondwana-Studio), open `Shared/assets/MyGame.gaf`, edit the packed `Main.gscn`, save the changes to the archive, then rebuild and run. No editor is required at runtime.

WinForms and Avalonia await `GameHost.InitializeAsync`. Blazor awaits `GameHost.DownloadAssetsAsync` before initialization. All three read the files asynchronously, then register their definitions on the host thread in `GameHost.LoadAssets`. The host sets `IsContentLoaded` to `true` once `_game.Content.LoadAll(LoadStartupArchive)` succeeds.

`GameScene.CreateInitialScene` selects the starting scene by ID from the scenes in all loaded archives.

```csharp
Current = content.Scenes["Main"];
```

If you rename the scene ID in Studio, update `"Main"` here. The `LoadTilesheets` and `LoadAnimationCycles` hooks are for extra content such as a raw image with no tilesheet definition or a cycle created in code. Leave the packed definitions to `LoadAll` to avoid registering them twice.

### Choose the startup archives

All three templates generate `Shared/assets/packs.json`. A new game named `MyGame` starts with one entry.

```json
{
  "packs": [
    { "fileName": "MyGame.gaf" }
  ]
}
```

The host reads the list first, then reads and registers only those GAFs, in order. Use a filename in `Shared/assets/` or a path such as `packs/Towers.gaf`. Put each GAF before any that depend on it. The game archive follows the same rule as every other entry. You can still load other GAFs later from your own code.

Each host imports `Shared/AssetPacks.targets`. A normal build copies `packs.json` as a loose file (Copy Always) and stages the listed GAFs. WinForms and Avalonia use `assets/` beside the executable. Blazor links the files under the app-relative `assets/` URL and publishes them to `wwwroot/assets/`. Edit the sources in `Shared/assets/`. Copy Always runs at build time. If you edit the list directly in desktop output and the files are already there, restart the game to pick up the change. The next build copies the project list again.

After editing a pack or its position in the list, run `gondwana packs validate` from the game directory. With the matching CLI on `PATH`, `dotnet build -p:GondwanaValidatePacks=true` runs the same check before staging and fails on missing dependencies or duplicate keys. You can also set `GondwanaValidatePacks` to `true` in the host project or a shared `Directory.Build.props`. This check is off by default and skips design-time builds. See the [asset pipeline guide](https://github.com/Isthimius/Gondwana/wiki/Asset-Pipeline).

### Use an optional asset pack

From the game directory, preview the install before applying it.

```bash
gondwana packs install ../Packs/Towers.gaf
gondwana packs install ../Packs/Towers.gaf --commit
```

The CLI checks the proposed order, copies the GAF unchanged to `Shared/assets/packs/Towers.gaf` and inserts `packs/Towers.gaf` before `MyGame.gaf`. If the game's entry is absent, the CLI appends the new pack. Repeat for each pack, then build and run. Commit the list and all listed GAFs together.

The CLI adds `sha256` to its own installs so it can protect local edits when updating or removing them. The game's own entry and files you add by hand need only `fileName`.

For an existing game, see [Game Hosts and Application Startup](https://github.com/Isthimius/Gondwana/wiki/Game-Hosts-and-Application-Startup#using-installed-asset-packs) for the files to adopt. Adding a host leaves existing shared game code alone.

### Create multiple hosts

Install the [Gondwana CLI](https://github.com/Isthimius/Gondwana/blob/master/Tooling/Gondwana.Cli/README.md) with `dotnet tool install --global Gondwana.Cli`. For a new game, use `gondwana new all MyGame --backbuffer gpu` to create all three hosts or `gondwana new winforms,blazor MyGame --backbuffer gpu` for just those two. The desktop hosts use the selected backbuffer and Blazor uses WebGL.

### Add another platform

For an existing **WinForms** game, run these commands from the game's root directory.

```bash
gondwana add avalonia --backbuffer gpu
gondwana add blazor
gondwana run --project Avalonia
gondwana run blazor
```

Each addition uses the same Shared project and archive. You can also start with Avalonia or Blazor and use `gondwana add winforms`. With two desktop hosts, pass `--project WinForms` or `--project Avalonia` to desktop run and publish commands. A browser host requires the .NET 10 WebAssembly workload.

Installing a new template package does not convert a game created with an older single-project template. The paths below apply to the two-project layout.

## Usage

### WinForms (Windows only)

```bash
dotnet new gondwana-winforms -n MyGame
cd MyGame
dotnet run --project WinForms
```

The `WinForms/` folder contains the platform project.

- `MyGame.WinForms.csproj` — targets `net10.0-windows` with WinForms support
- `Program.cs` — `[STAThread]` WinForms entry point
- `GameWindow.cs` — `Form` wired to the engine lifecycle (`OnLoad` → host, `OnShown` → `InitializeAsync`, `OnFormClosed` → `Dispose`)
- `GameHost.cs` — `WinFormsGameHost` subclass (or `WinFormsGpuGameHost` with `--Backbuffer gpu`) with lifecycle overrides that delegate to the shared game

### Avalonia (Windows, macOS, Linux)

```bash
dotnet new gondwana-avalonia -n MyGame
cd MyGame
dotnet run --project Avalonia
```

The `Avalonia/` folder contains the platform project.

- `MyGame.Avalonia.csproj` — targets `net10.0` with the Gondwana and `Avalonia.Desktop` packages pre-referenced
- `Program.cs` — Avalonia `AppBuilder` entry point using `UsePlatformDetect()`
- `App.cs` — `Application` subclass that creates the main window on startup
- `GameWindow.cs` — `Window` wired to the engine lifecycle (`OnOpened` → host + `InitializeAsync`, `OnClosed` → `Dispose`)
- `GameHost.cs` — `AvaloniaBitmapGameHost` subclass (or `AvaloniaGpuGameHost` with `--Backbuffer gpu`) with lifecycle overrides that delegate to the shared game

### Choosing a desktop backbuffer

The WinForms and Avalonia templates accept a `--Backbuffer` parameter to choose the rendering backend:

| Value | Description |
|---|---|
| `bitmap` | CPU-based bitmap backbuffer using SkiaSharp **(default)**. Available for WinForms on Windows and Avalonia on Windows, macOS, and Linux. |
| `gpu` | GPU-accelerated OpenGL backbuffer. Requires an OpenGL-capable desktop target. |

```bash
# GPU-accelerated WinForms project
dotnet new gondwana-winforms -n MyGame --Backbuffer gpu

# GPU-accelerated Avalonia project
dotnet new gondwana-avalonia -n MyGame --Backbuffer gpu
```

Omitting `--Backbuffer` is equivalent to passing `--Backbuffer bitmap`.

When `--Backbuffer gpu` is used:
- `GameWindow.cs` uses `WinFormGpuRenderSurfaceControl` / `AvaloniaGpuRenderSurfaceControl` instead of the bitmap variant.
- `GameHost.cs` derives from `WinFormsGpuGameHost` / `AvaloniaGpuGameHost` instead of `WinFormsGameHost` / `AvaloniaBitmapGameHost`.

### Blazor WebAssembly (browser-based)

When `gondwana new` includes Blazor or you run `gondwana add blazor`, the CLI validates the selected .NET 10 SDK and offers to install missing `wasm-tools`. Use `--skip-workload` to skip the workload check. Direct `dotnet new gondwana-blazor` usage still requires manual workload setup.

New Blazor projects require a **.NET 10 SDK (10.0.100 or later in the 10.0 line)**.
Use the latest serviced .NET 10 SDK and its `wasm-tools` workload. Run these
commands from a directory where you want to create your game.

```bash
dotnet new gondwana-blazor -n MyGame
cd MyGame
dotnet --version                             # must select 10.0.x
dotnet workload install wasm-tools            # installed for the selected SDK
dotnet workload list                          # must list wasm-tools
dotnet restore
dotnet build
dotnet run --project Blazor                   # serve locally and run in your browser
```

Build and publish for browser:

```bash
dotnet publish Blazor/MyGame.Blazor.csproj -f net10.0-browser -c Release
# Output: Blazor/bin/Release/net10.0-browser/publish/wwwroot/
```

The `Blazor/` folder contains the WebAssembly project, which uses Gondwana's GPU-backed WebGL renderer.

- `MyGame.Blazor.csproj` — targets `net10.0-browser` with Blazor WebAssembly and Gondwana packages
- `Program.cs` — Blazor WebAssembly entry point with audio module import
- `App.razor` — Root Blazor Router component
- `Pages/Index.razor` — Main page (routed to "/") containing the game
- `GameRenderSurface.razor` — responsive GPU canvas, stable logical-resolution setup, and loading/error overlay; change `LogicalWidth`/`LogicalHeight` here
- `GameHost.cs` — `BlazorGpuGameHost` subclass that passes downloaded content to the shared game
- `wwwroot/index.html` — pre-WASM HTML loading indicator
- `wwwroot/css/startup.css` — responsive layout plus shared pre-WASM and Blazor loader styles

### Responsive presentation and loading

The scaffold defaults to an **800×600 logical game size**, configurable via
`LogicalWidth` and `LogicalHeight` in `GameRenderSurface.razor`. The
component keeps those values together for browser sizing and the one-time
`ConfigureLogicalResolution` call. CSS fits the entire canvas into phone,
landscape, and desktop viewports without upscaling beyond the desktop size.
It includes a `100vh` fallback and `100dvh` for changing mobile browser chrome.
Once the logical size has been established, browser resize/rotation uses the
existing presentation and pointer/touch coordinate transforms without changing
game-space dimensions. To customize the fit behavior, edit `PresentationStyle`;
omit `ConfigureLogicalResolution` for applications needing variable resolution.

The `index.html` loader appears **before** .NET/WebAssembly starts. A matching
`GameRenderSurface.razor` overlay covers application initialization; an
initialization failure shows an error instead of a permanent loading animation.
Both phases use `wwwroot/css/startup.css` loaded before Blazor. Customize the
game title and mark in `index.html` and `GameRenderSurface.razor`, and adjust
the colors/animation in the stylesheet. These HTML/CSS screens are separate
from an in-engine `SplashScreen`.

The Blazor template intentionally uses WebGL as the default and expected browser rendering backend. Gondwana retains the CPU bitmap Blazor renderer as a compatibility and diagnostic path, but it is not exposed as a normal template option.

**Note:** The `gondwana-audio.js` file is automatically included via the `Gondwana.Audio.Browser` NuGet package.

Do not manually copy that file or exclude NuGet `contentFiles`. If native startup
reports `DllNotFoundException: libSkiaSharp`, check the generated target framework,
`dotnet --version`, any ancestor `global.json`, and the workload selected by that
SDK. Check `Blazor/obj/project.assets.json` for `SkiaSharp.NativeAssets.WebAssembly`,
then clean, restore and rebuild. A .NET 10 SDK with `wasm-tools` is the tested
configuration for this template; an installed SDK 8 workload does not substitute
for the SDK 10 workload. See Microsoft's
[WebAssembly build tools guidance](https://learn.microsoft.com/aspnet/core/blazor/webassembly-build-tools-and-aot?view=aspnetcore-10.0).

The runtime libraries, template packaging project, WinForms template and Avalonia
template now target .NET 10. Desktop targets do not require the WebAssembly
native-link toolchain; the browser template still requires a matching `wasm-tools` workload.

Audio uses the common `Engine.Managers.AudioResources` API with a platform backend:

- WinForms hosts configure `Gondwana.Audio.NAudio` before `LoadAssets`; the backend is a transitive dependency, so no extra package or initialization is required.
- Blazor `Program.cs` imports the audio module and calls `Engine.Instance.UseBrowserAudio()`. Load URI assets with `LoadFromUri`, placing files under `wwwroot/assets`, and start playback from a user gesture handler. Browser autoplay policy and codec support apply.
- Cross-platform Avalonia (`net10.0`) has no default desktop audio backend. Configure a compatible backend before loading audio. `gondwana add audio` and `gondwana add midi` explain the limitation without retargeting the project. NAudio and the current MIDI implementation require Windows targets.

## Continuous gameplay updates

All three templates include an opt-in example in `OnEngineInitialized` and matching cleanup in `UnhookEvents`. Subscribe to `Engine.SimulationUpdating` for time-based gameplay; its `double deltaSeconds` argument is elapsed simulation time in seconds (fixed-step in timer-driven browser mode). Do not measure your own wall-clock delta for each simulation callback. Input events and the existing background and frame events remain available for their respective purposes.

## Runtime collection APIs

Generated games use the same owner APIs as the demos: create/remove sprites through
`Engine.Managers.Sprites`, start/stop animation through `TileAnimator`, add/remove regions
through `Tilesheet`, and edit tile properties through `layer[x, y]`. Collection inspection
is read-only; native definition DTOs remain editable. See [Tile Animation](https://github.com/Isthimius/Gondwana/wiki/Tile-Animation)
for callback semantics and frame-sequence editing.

## Documentation

-   **[Source Code](https://github.com/isthimius/Gondwana)**
-   **[Architecture & Guides](https://github.com/isthimius/Gondwana/wiki)**
-   **[API Reference (Doxygen)](https://isthimius.github.io/Gondwana/api/)**
-   **[Release History](https://github.com/Isthimius/Gondwana/blob/master/Tooling/Gondwana.Templates/CHANGELOG.md)**

## Related Packages

-   `Gondwana` --- Core engine
-   `Gondwana.Audio.Browser` --- Browser-based audio playback support
-   `Gondwana.Audio.NAudio` --- Windows audio backend, configured automatically by the WinForms host
-   `Gondwana.Audio.Midi` --- Windows MIDI support layered on the NAudio backend
-   `Gondwana.Avalonia` --- Avalonia rendering and input adapters
-   `Gondwana.Avalonia.Hosting` --- Avalonia-specific game host that integrates rendering and input into the Gondwana lifecycle
-   `Gondwana.Blazor` --- Blazor WebAssembly rendering and input adapters, including the GPU-backed WebGL path and bitmap compatibility renderer
-   `Gondwana.Blazor.Hosting` --- Blazor-specific game host that integrates rendering and input into the Gondwana lifecycle
-   `Gondwana.Hosting` --- Standard platform-agnostic scaffolding for initializing and running Gondwana games
-   `Gondwana.Input.SDL2` --- SDL2-based input handling
-   `Gondwana.Video` --- Video playback support
-   `Gondwana.Video.Widgets` --- Optional interactive video Widgets with opt-in dragging (desktop only)
-   `Gondwana.Widgets` --- UI widget library for creating in-game menus, HUDs, and overlays
-   `Gondwana.WinForms` --- WinForms rendering and input adapters
-   `Gondwana.WinForms.Hosting` --- WinForms-specific game host that integrates rendering and input into the Gondwana lifecycle
-   `Gondwana.Cli` --- Command-line interface for scaffolding and managing Gondwana projects

## License

MIT

Runtime registries are available at `Engine.Instance.Managers` (or `Engine.Managers` in a
host): `Scenes`, `Animations`, `Assets`, `Timers` and `RenderSurfaces`. Constructors and
individual disposal retain automatic registration behavior; persistence uses serializers.
Independent tooling uses manager/serializer `.Instance` without initializing Engine.
See the [runtime ownership guide](https://github.com/Isthimius/Gondwana/wiki/Engine-Architecture-Overview#runtime-objects-managers-serializers-and-engine) and [2.7.0 API mappings](https://github.com/Isthimius/Gondwana/wiki/Migrating-to-Gondwana-2.7.0#migrating-global-static-apis).
