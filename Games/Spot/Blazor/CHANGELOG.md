# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-31 17:31:24 UTC.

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
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v270---december-20-2026">v2.7.0</a></summary>
<ul>
<li><a href="#fixed-1">Fixed</a></li>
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
<li><a href="#maintenance-1">Maintenance</a></li>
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
<li><a href="#other-changes-1">Other Changes</a></li>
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

## Refactoring

- Move Spot!, Slider and Maze Chase to Gondwana.Games.sln ([#712](https://github.com/Isthimius/Gondwana/pull/712))
- Group projects and tests by game and role ([#715](https://github.com/Isthimius/Gondwana/pull/715))

# v2.7.0 - December 20, 2026

## Fixed

- Validate plugin bundles and consolidate demo checks ([#587](https://github.com/Isthimius/Gondwana/pull/587))
- Update Blazor and Avalonia dependencies and align Windows OpenGL startup ([#693](https://github.com/Isthimius/Gondwana/pull/693))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Align Blazor projects and tests with .NET 10 ([#586](https://github.com/Isthimius/Gondwana/pull/586))
- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))
- Centralize versioning and upgrade NuGet packages ([#605](https://github.com/Isthimius/Gondwana/pull/605))

# v2.6.2 - November 03, 2026

## Added

- Generalize Spot responsive sizing and template startup experience ([#447](https://github.com/Isthimius/Gondwana/pull/447))

## Fixed

- Fit browser game to available viewport ([#444](https://github.com/Isthimius/Gondwana/pull/444))
- Handle touch taps on the game board ([#445](https://github.com/Isthimius/Gondwana/pull/445))
- Validate .NET 10 Blazor templates with clean NuGet consumers ([#534](https://github.com/Isthimius/Gondwana/pull/534))

# v2.6.1 - October 08, 2026

## Added

- Add asynchronous browser console logging ([#408](https://github.com/Isthimius/Gondwana/pull/408))
- Add tiled island sample assets ([#422](https://github.com/Isthimius/Gondwana/pull/422))
- Expose runtime telemetry and reusable ProfilerWidget diagnostics ([#440](https://github.com/Isthimius/Gondwana/pull/440))

## Refactoring

- Share game core and rebuild Blazor host ([#407](https://github.com/Isthimius/Gondwana/pull/407))
- Normalize spot hosts and share asset packaging ([#413](https://github.com/Isthimius/Gondwana/pull/413))

## Maintenance

- Add formatting and analyzer enforcement ([#398](https://github.com/Isthimius/Gondwana/pull/398))
- Expose MSAA in frame diagnostics ([#404](https://github.com/Isthimius/Gondwana/pull/404))

## Other Changes

- Add xml comments to public and protected memebers

# v2.6.0 - September 17, 2026

## Added

- Add WebGL GPU rendering path ([#307](https://github.com/Isthimius/Gondwana/pull/307))

## Refactoring

- Separate portable contracts from platform backends ([#352](https://github.com/Isthimius/Gondwana/pull/352))

## Other Changes

- Attach Spot.Blazor debugger
