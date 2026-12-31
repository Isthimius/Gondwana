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
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v270---december-20-2026">v2.7.0</a></summary>
<ul>
<li><a href="#documentation">Documentation</a></li>
<li><a href="#build">Build</a></li>
<li><a href="#maintenance">Maintenance</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v262---november-03-2026">v2.6.2</a></summary>
<ul>
<li><a href="#added-1">Added</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v261---october-08-2026">v2.6.1</a></summary>
<ul>
<li><a href="#added-2">Added</a></li>
<li><a href="#maintenance-1">Maintenance</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v260---september-17-2026">v2.6.0</a></summary>
<ul>
<li><a href="#added-3">Added</a></li>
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
<li><a href="#maintenance-2">Maintenance</a></li>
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
<li><a href="#fixed-1">Fixed</a></li>
</ul>
</details>
</li>
</ul>
</details>
<!-- generated-changelog-toc:end -->

# v2.8.0 - December 31, 2026

## Added

- Generate a shared game and starter scene, then add hosts with the CLI ([#716](https://github.com/Isthimius/Gondwana/pull/716))

## Fixed

- Resolve non-graphics build warnings and reconcile API and health diagnostics ([#714](https://github.com/Isthimius/Gondwana/pull/714))

# v2.7.0 - December 20, 2026

## Documentation

- Audit nested README accuracy and correct documentation drift ([#552](https://github.com/Isthimius/Gondwana/pull/552))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))

# v2.6.2 - November 03, 2026

## Added

- Generalize Spot responsive sizing and template startup experience ([#447](https://github.com/Isthimius/Gondwana/pull/447))

# v2.6.1 - October 08, 2026

## Added

- Add asynchronous browser console logging ([#408](https://github.com/Isthimius/Gondwana/pull/408))

## Maintenance

- Add formatting and analyzer enforcement ([#398](https://github.com/Isthimius/Gondwana/pull/398))

# v2.6.0 - September 17, 2026

## Added

- Add WebGL GPU rendering path ([#307](https://github.com/Isthimius/Gondwana/pull/307))
- Add guarded api history rebuild and validation ([#325](https://github.com/Isthimius/Gondwana/pull/325))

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
- Move SplashScreen and add Gondwana.Widgets
- Add base classes for draggable widgets

# v2.4.3 - June 16, 2026

## Added

- Add Gondwana.Blazor.Hosting project with BlazorGameHost base class
- BlazorGameHost wires keyboard, mouse, and touch adapters for the Blazor render surface
- Timer-driven engine loop via PeriodicTimer for browser/WASM targets
- Standard background-thread engine loop for non-browser (Blazor Server) targets

## Fixed

- Restore SpotAvalonia desktop splash and about dialog
