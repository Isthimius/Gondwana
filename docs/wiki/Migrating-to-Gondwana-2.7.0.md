**If a .NET 8 game suddenly fails to restore with `NU1202`, pin all of its Gondwana packages to `[2.6.2]` first.** You can keep shipping that build while you plan the .NET 10 migration.

## Why an unchanged game can break

The 2.6.2 WinForms and Avalonia templates generated .NET 8 projects with `Version="2.*"`. A fresh restore can now select 2.7.0 or another later 2.x release from your feeds. NuGet then reports that the selected packages require .NET 10. Installing a newer SDK alone leaves the project's target framework unchanged.

Starting with 2.7.0, each template package pins all direct Gondwana dependencies to its own version, including the prerelease suffix when present. In [NuGet version syntax](https://learn.microsoft.com/nuget/concepts/package-versioning#version-ranges), `[2.7.0]` requires that exact version. A bare `2.7.0` sets a minimum. **Updating the installed templates only affects new projects.**

## Keep an existing game on 2.6.2

1. Commit or back up the game, package configuration, lock files, and assets, including any `.gaf` archives.
2. Keep the current target framework. Replace `2.*` on **every** direct `Gondwana` and `Gondwana.*` reference with `[2.6.2]`. Check shared libraries and each host. If versions come from a shared property, a `VersionOverride`, or `Directory.Packages.props`, edit the effective version there. A central version can affect other projects.
3. Restore and build each project using the [checks below](#verify-the-result). Confirm the resolved versions are all 2.6.2.

For example, these are two of the references in a WinForms project.

```xml
<PackageReference Include="Gondwana" Version="[2.6.2]" />
<PackageReference Include="Gondwana.WinForms.Hosting" Version="[2.6.2]" />
```

If you maintain an older 2.6.x game, use the last working version available for the whole set of packages. You can make these edits without installing the 2.7 CLI.

## Move to 2.7.0

Work on a branch. Use a feed that contains **all** the matching packages. The examples target the 2.7.0 release. For a prerelease or local build, substitute its full version throughout.

1. Install the .NET 10 SDK on developer machines and CI. Check `dotnet --version` in the project directory and update any SDK selection in `global.json`. For browser builds, run `dotnet workload install wasm-tools` with that SDK.
2. Retarget shared game code and each host. The published 2.6.2 Blazor template already targets .NET 10.
3. Set **all** direct Gondwana references to `Version="[2.7.0]"`. Keep third-party packages on their own version numbers. The table shows the versions used by the 2.7.0 templates.

| Project | Target framework | Other packages to check |
| --- | --- | --- |
| Shared game library | `net10.0` | Check each host that references the library. |
| WinForms | `net10.0-windows` | Keep `UseWindowsForms` enabled. |
| Avalonia | `net10.0` | Replace `Avalonia.Desktop` `11.*` with `11.3.14`. If you reference `Avalonia.Themes.Fluent`, use the same patch. |
| Blazor WebAssembly | `net10.0-browser` | Replace both `10.*` references with the same tested patch. The template uses `10.0.16` for `Microsoft.AspNetCore.Components.WebAssembly` and `Microsoft.AspNetCore.Components.WebAssembly.DevServer`. |

### Existing Avalonia GPU games on Windows

If your game uses `AvaloniaGpuRenderSurfaceControl`, check `BuildAvaloniaApp()` in `Program.cs`. Older templates used Avalonia's default Windows renderer, which can leave the game window blank and log `could not create a GRGlInterface`. Match the [Spot host](https://github.com/Isthimius/Gondwana/blob/master/Games/Spot.Avalonia/Program.cs) by adding the following options after `.UsePlatformDetect()` and before `.LogToTrace()`. Bitmap games can keep the defaults.

```csharp
.With(
    new Win32PlatformOptions
    {
        RenderingMode = [Win32RenderingMode.Wgl, Win32RenderingMode.AngleEgl],
        CompositionMode = [Win32CompositionMode.RedirectionSurface]
    })
```

### Optional CLI and template updates

For a globally installed CLI and the new project templates, run the following. Use `dotnet tool install` in place of `update` for a first install.

```sh
dotnet tool update --global Gondwana.Cli --version 2.7.0
dotnet new install Gondwana.Templates@2.7.0 --force
```

If you pinned the game to `[2.6.2]` above, the 2.7 CLI can perform the Gondwana version edits. Preview each affected project before applying the changes.

```sh
gondwana upgrade --project MyGame.csproj --version 2.7.0 --dry-run
gondwana upgrade --project MyGame.csproj --version 2.7.0
```

The CLI preserves existing brackets and leaves plain versions plain. Replace floating versions such as `2.*` manually first. The command only changes package versions. You still need to retarget, migrate code and content, restore, and build.

## Check code and content before saving in Studio

Try a copy of your game assets first. A successful build cannot detect a changed animation sequence or missing sprite placement.

| If your game uses… | Migration action |
| --- | --- |
| `EngineState`, `Engine.State`, or `StateFiles` | Export needed progress using the old build. Store progress in a [game-owned save model](Game-State-Files). `Engine.Instance.ValueBag` holds runtime metadata only. |
| Standalone serializers or runtime registries | Use [native content serializers](Native-Content-Serialization) through `Engine.Instance.Serializers` and runtime managers through `Engine.Instance.Managers`. See the [API mappings](#migrating-global-static-apis) and update imports. |
| Sprite definitions or inline scene sprites | Put reusable configuration in [GSPR sprite templates](GSPR-Files). Reference the `TemplateKey` from each [GSCN placement](GSCN-Files) and keep position and instance overrides in the scene. Load the templates before the scene. |
| Animation chaining | Replace `NextCycleKey` with explicit playback logic or sprite state transitions. Put external `AnimationSources` at the [GANI document](GANI-Files) level. Test the transitions in play. |
| GAF cursor entries | Extract `Cursor_` entries using the old CLI or a ZIP tool and repack them as `Misc`. Update any custom asset type map as described in [Assets Files](Assets-Files). |

### Migrating global static APIs

If your game calls the global methods on runtime types, use the corresponding manager in 2.7.0. The examples below use `var managers = Engine.Instance.Managers;`. Tools can access the [same managers directly](Engine-Architecture-Overview#runtime-objects-managers-serializers-and-engine) without starting the engine.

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

Keep calls to `new Scene()`, `Scene.Empty`, `new Cycle(...)`, `Cycle.Clone()`, animator playback methods and individual disposal. `AssetsFile.LoadOrCreate`, `Load` and `Validate` are also available. Use `managers.Assets.LoadOrCreate(...)` for a registered archive or pass `register: false` to the corresponding `AssetsFile` factory for an independently owned archive.

### Studio builds after 2.7.0

If you build Studio from current `master`, deploy [plugin packages](Studio-Plugin-Packages#package-layout-and-manifest) with a `plugin.json` in each package directory. The 2.7.0 release also discovered loose plugin DLLs. Current Studio uses the `Gondwana.Tooling.Studio.WinForms` settings directory, so check plugin activation, layout and workspace preferences after switching builds. This change does not modify your authored assets.

## Verify the result

Replace `MyGame.csproj` with your project path. If you use locked restore, regenerate the lock file deliberately and review its diff before enabling locked mode again.

```sh
dotnet restore MyGame.csproj --force-evaluate
dotnet list MyGame.csproj package
dotnet build MyGame.csproj -c Release --no-restore
```

Compare the requested and resolved Gondwana versions across hosts. For 2.7, run `gondwana check --project MyGame.csproj` and `gondwana assets diagnostics --scope ./assets` with your actual assets path. Open a copy in Studio, load a representative level in each host, and test save/load, sprite placement, and animation playback before replacing the originals.
