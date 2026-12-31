# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-31 17:31:25 UTC.

<!-- generated-changelog-toc:start -->
<details>
<summary>Release ToC</summary>
<ul>
<li>
<details>
<summary><a href="#v280---december-31-2026">v2.8.0</a></summary>
<ul>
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
<li><a href="#refactoring-1">Refactoring</a></li>
<li><a href="#documentation">Documentation</a></li>
<li><a href="#build">Build</a></li>
<li><a href="#maintenance-1">Maintenance</a></li>
</ul>
</details>
</li>
<li><a href="#v262---november-03-2026">v2.6.2</a></li>
<li>
<details>
<summary><a href="#v261---october-08-2026">v2.6.1</a></summary>
<ul>
<li><a href="#added">Added</a></li>
<li><a href="#refactoring-2">Refactoring</a></li>
<li><a href="#maintenance-2">Maintenance</a></li>
<li><a href="#other-changes">Other Changes</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v260---september-17-2026">v2.6.0</a></summary>
<ul>
<li><a href="#added-1">Added</a></li>
<li><a href="#fixed-1">Fixed</a></li>
<li><a href="#other-changes-1">Other Changes</a></li>
</ul>
</details>
</li>
</ul>
</details>
<!-- generated-changelog-toc:end -->

# v2.8.0 - December 31, 2026

## Fixed

- Resolve non-graphics build warnings and reconcile API and health diagnostics ([#714](https://github.com/Isthimius/Gondwana/pull/714))

## Refactoring

- Move Spot!, Slider and Maze Chase to Gondwana.Games.sln ([#712](https://github.com/Isthimius/Gondwana/pull/712))
- Group projects and tests by game and role ([#715](https://github.com/Isthimius/Gondwana/pull/715))

## Maintenance

- Clean up compiler, analyzer and CLI packaging warnings ([#707](https://github.com/Isthimius/Gondwana/pull/707))

# v2.7.0 - December 20, 2026

> **WARNING: This release contains breaking changes.**

## Refactoring

- **[BREAKING]** Remove EngineState and legacy snapshot serialization ([#629](https://github.com/Isthimius/Gondwana/pull/629))
- **[BREAKING]** Consolidate runtime registry ownership into managers ([#632](https://github.com/Isthimius/Gondwana/pull/632))

## Documentation

- Audit nested README accuracy and correct documentation drift ([#552](https://github.com/Isthimius/Gondwana/pull/552))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))

# v2.6.2 - November 03, 2026

# v2.6.1 - October 08, 2026

## Added

- Add scrollable labels and Spot help ([#405](https://github.com/Isthimius/Gondwana/pull/405))
- Add asynchronous browser console logging ([#408](https://github.com/Isthimius/Gondwana/pull/408))
- Expose runtime telemetry and reusable ProfilerWidget diagnostics ([#440](https://github.com/Isthimius/Gondwana/pull/440))

## Refactoring

- Use MenuBarWidget and GPU-only rendering ([#401](https://github.com/Isthimius/Gondwana/pull/401))
- Simplify SpotGameHost structure ([#406](https://github.com/Isthimius/Gondwana/pull/406))
- Share game core and rebuild Blazor host ([#407](https://github.com/Isthimius/Gondwana/pull/407))
- Normalize spot hosts and share asset packaging ([#413](https://github.com/Isthimius/Gondwana/pull/413))

## Maintenance

- Add formatting and analyzer enforcement ([#398](https://github.com/Isthimius/Gondwana/pull/398))
- Expose MSAA in frame diagnostics ([#404](https://github.com/Isthimius/Gondwana/pull/404))

## Other Changes

- Add xml comments to public and protected memebers

# v2.6.0 - September 17, 2026

## Added

- Finish core HUD widgets for #116 ([#344](https://github.com/Isthimius/Gondwana/pull/344))
- Add standalone gts editor ([#357](https://github.com/Isthimius/Gondwana/pull/357))

## Fixed

- Support custom logger dependency injection ([#270](https://github.com/Isthimius/Gondwana/pull/270))

## Other Changes

- Fix link to Gondwana Game Engine in README ([#271](https://github.com/Isthimius/Gondwana/pull/271))
