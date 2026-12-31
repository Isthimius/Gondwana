# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-31 17:31:15 UTC.

<!-- generated-changelog-toc:start -->
<details>
<summary>Release ToC</summary>
<ul>
<li>
<details>
<summary><a href="#v280---december-31-2026">v2.8.0</a></summary>
<ul>
<li><a href="#added">Added</a></li>
<li><a href="#fixed">Fixed</a></li>
<li><a href="#refactoring">Refactoring</a></li>
<li><a href="#maintenance">Maintenance</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v270---december-20-2026">v2.7.0</a></summary>
<ul>
<li><a href="#added-1">Added</a></li>
<li><a href="#fixed-1">Fixed</a></li>
<li><a href="#documentation">Documentation</a></li>
<li><a href="#build">Build</a></li>
<li><a href="#maintenance-1">Maintenance</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v262---november-03-2026">v2.6.2</a></summary>
<ul>
<li><a href="#fixed-2">Fixed</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v261---october-08-2026">v2.6.1</a></summary>
<ul>
<li><a href="#added-2">Added</a></li>
<li><a href="#refactoring-1">Refactoring</a></li>
<li><a href="#maintenance-2">Maintenance</a></li>
<li><a href="#other-changes">Other Changes</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v260---september-17-2026">v2.6.0</a></summary>
<ul>
<li><a href="#added-3">Added</a></li>
<li><a href="#refactoring-2">Refactoring</a></li>
</ul>
</details>
</li>
<li><a href="#v252---july-26-2026">v2.5.2</a></li>
<li>
<details>
<summary><a href="#v251---july-19-2026">v2.5.1</a></summary>
<ul>
<li><a href="#added-4">Added</a></li>
<li><a href="#documentation-1">Documentation</a></li>
<li><a href="#maintenance-3">Maintenance</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v250---july-09-2026">v2.5.0</a></summary>
<ul>
<li><a href="#added-5">Added</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v243---june-16-2026">v2.4.3</a></summary>
<ul>
<li><a href="#added-6">Added</a></li>
<li><a href="#fixed-3">Fixed</a></li>
</ul>
</details>
</li>
</ul>
</details>
<!-- generated-changelog-toc:end -->

# v2.8.0 - December 31, 2026

> **WARNING: This release contains breaking changes.**

## Added

- Generate a shared game and starter scene, then add hosts with the CLI ([#716](https://github.com/Isthimius/Gondwana/pull/716))

## Fixed

- Resolve non-graphics build warnings and reconcile API and health diagnostics ([#714](https://github.com/Isthimius/Gondwana/pull/714))

## Refactoring

- Move Spot!, Slider and Maze Chase to Gondwana.Games.sln ([#712](https://github.com/Isthimius/Gondwana/pull/712))
- Group projects and tests by game and role ([#715](https://github.com/Isthimius/Gondwana/pull/715))
- **[BREAKING]** Retire legacy CPS and gamepad APIs and move LoadedContent ([#749](https://github.com/Isthimius/Gondwana/pull/749))

## Maintenance

- Clean up compiler, analyzer and CLI packaging warnings ([#707](https://github.com/Isthimius/Gondwana/pull/707))

# v2.7.0 - December 20, 2026

## Added

- Add Slider.Blazor WebAssembly host ([#585](https://github.com/Isthimius/Gondwana/pull/585))

## Fixed

- Update Blazor and Avalonia dependencies and align Windows OpenGL startup ([#693](https://github.com/Isthimius/Gondwana/pull/693))

## Documentation

- Refresh Blazor README ([#574](https://github.com/Isthimius/Gondwana/pull/574))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Align Blazor projects and tests with .NET 10 ([#586](https://github.com/Isthimius/Gondwana/pull/586))
- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))

# v2.6.2 - November 03, 2026

## Fixed

- Validate .NET 10 Blazor templates with clean NuGet consumers ([#534](https://github.com/Isthimius/Gondwana/pull/534))

# v2.6.1 - October 08, 2026

## Added

- Add asynchronous browser console logging ([#408](https://github.com/Isthimius/Gondwana/pull/408))
- Expose runtime telemetry and reusable ProfilerWidget diagnostics ([#440](https://github.com/Isthimius/Gondwana/pull/440))

## Refactoring

- Share game core and rebuild Blazor host ([#407](https://github.com/Isthimius/Gondwana/pull/407))

## Maintenance

- Add formatting and analyzer enforcement ([#398](https://github.com/Isthimius/Gondwana/pull/398))

## Other Changes

- Add xml comments to public and protected memebers

# v2.6.0 - September 17, 2026

## Added

- Add WebGL GPU rendering path ([#307](https://github.com/Isthimius/Gondwana/pull/307))
- Add guarded api history rebuild and validation ([#325](https://github.com/Isthimius/Gondwana/pull/325))
- Decouple backbuffer resolution from adapter presentation ([#335](https://github.com/Isthimius/Gondwana/pull/335))

## Refactoring

- Tighten touch and mouse polling behavior ([#249](https://github.com/Isthimius/Gondwana/pull/249))

# v2.5.2 - July 26, 2026

# v2.5.1 - July 19, 2026

## Added

- Implement widget input handling and routing

## Documentation

- Add XML documentation to all undocumented public and protected members

## Maintenance

- Standardize README and csproj across projects ([#236](https://github.com/Isthimius/Gondwana/pull/236))

# v2.5.0 - July 09, 2026

## Added

- Add Spot.Blazor WebAssembly demo
- Gondwana run blazor auto-launches the browser when the dev server is ready

# v2.4.3 - June 16, 2026

## Added

- Add Gondwana.Blazor project with Blazor WebAssembly rendering and input support
- Add BlazorBitmapRenderSurfaceAdapter and BlazorBitmapRenderSurfaceComponent (canvas-based)
- Add BlazorKeyboardAdapter with BlazorKey enum mapping browser KeyboardEvent.code values
- Add BlazorMouseAdapter for pointer/mouse input
- Add BlazorTouchAdapter for touch input
- Add EngineExtensions for InitializeBlazorKeyboardAdapter, Mouse, Touch
- Add gondwana-blazor.js JS module for canvas putImageData rendering

## Fixed

- Restore SpotAvalonia desktop splash and about dialog
