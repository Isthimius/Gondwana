# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-31 17:31:27 UTC.

<!-- generated-changelog-toc:start -->
<details>
<summary>Release ToC</summary>
<ul>
<li>
<details>
<summary><a href="#v280---december-31-2026">v2.8.0</a></summary>
<ul>
<li><a href="#added">Added</a></li>
<li><a href="#refactoring">Refactoring</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v270---december-20-2026">v2.7.0</a></summary>
<ul>
<li><a href="#added-1">Added</a></li>
<li><a href="#fixed">Fixed</a></li>
<li><a href="#refactoring-1">Refactoring</a></li>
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
<li><a href="#added-2">Added</a></li>
<li><a href="#fixed-1">Fixed</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v261---october-08-2026">v2.6.1</a></summary>
<ul>
<li><a href="#added-3">Added</a></li>
<li><a href="#refactoring-2">Refactoring</a></li>
<li><a href="#other-changes">Other Changes</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v260---september-17-2026">v2.6.0</a></summary>
<ul>
<li><a href="#added-4">Added</a></li>
<li><a href="#refactoring-3">Refactoring</a></li>
</ul>
</details>
</li>
<li><a href="#v252---july-26-2026">v2.5.2</a></li>
<li>
<details>
<summary><a href="#v251---july-19-2026">v2.5.1</a></summary>
<ul>
<li><a href="#added-5">Added</a></li>
<li><a href="#fixed-2">Fixed</a></li>
<li><a href="#refactoring-4">Refactoring</a></li>
<li><a href="#maintenance-1">Maintenance</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v250---july-09-2026">v2.5.0</a></summary>
<ul>
<li><a href="#added-6">Added</a></li>
<li><a href="#fixed-3">Fixed</a></li>
<li><a href="#refactoring-5">Refactoring</a></li>
<li><a href="#maintenance-2">Maintenance</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v243---june-16-2026">v2.4.3</a></summary>
<ul>
<li><a href="#fixed-4">Fixed</a></li>
</ul>
</details>
</li>
<li><a href="#v242---june-11-2026">v2.4.2</a></li>
<li><a href="#v241---june-09-2026">v2.4.1</a></li>
<li>
<details>
<summary><a href="#v240---june-09-2026">v2.4.0</a></summary>
<ul>
<li><a href="#other-changes-1">Other Changes</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v230---may-20-2026">v2.3.0</a></summary>
<ul>
<li><a href="#added-7">Added</a></li>
<li><a href="#fixed-5">Fixed</a></li>
<li><a href="#documentation-1">Documentation</a></li>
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
- Create multiple game hosts with gondwana new ([#718](https://github.com/Isthimius/Gondwana/pull/718))
- Load packed definitions in dependency order ([#721](https://github.com/Isthimius/Gondwana/pull/721))
- Add GAF pack workflows and Keepocaplypse ([#741](https://github.com/Isthimius/Gondwana/pull/741))

## Refactoring

- **[BREAKING]** Retire legacy CPS and gamepad APIs and move LoadedContent ([#749](https://github.com/Isthimius/Gondwana/pull/749))

# v2.7.0 - December 20, 2026

> **WARNING: This release contains breaking changes.**

## Added

- Add torchlight dungeon lighting showcase ([#553](https://github.com/Isthimius/Gondwana/pull/553))
- Add native touch input support ([#581](https://github.com/Isthimius/Gondwana/pull/581))
- Add SimulationUpdating event with simulation delta ([#602](https://github.com/Isthimius/Gondwana/pull/602))

## Fixed

- Align browser assets and startup flow and update "First Game" article ([#575](https://github.com/Isthimius/Gondwana/pull/575))
- Pin NuGet versions and document the Gondwana 2.7.0 upgrade ([#692](https://github.com/Isthimius/Gondwana/pull/692))
- Update Blazor and Avalonia dependencies and align Windows OpenGL startup ([#693](https://github.com/Isthimius/Gondwana/pull/693))

## Refactoring

- **[BREAKING]** Encapsulate mutable runtime collections ([#631](https://github.com/Isthimius/Gondwana/pull/631))
- **[BREAKING]** Consolidate runtime registry ownership into managers ([#632](https://github.com/Isthimius/Gondwana/pull/632))

## Documentation

- Audit nested README accuracy and correct documentation drift ([#552](https://github.com/Isthimius/Gondwana/pull/552))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))

# v2.6.2 - November 03, 2026

## Added

- Generalize Spot responsive sizing and template startup experience ([#447](https://github.com/Isthimius/Gondwana/pull/447))
- Preflight blazor scaffolding prerequisites ([#541](https://github.com/Isthimius/Gondwana/pull/541))

## Fixed

- Validate .NET 10 Blazor templates with clean NuGet consumers ([#534](https://github.com/Isthimius/Gondwana/pull/534))

# v2.6.1 - October 08, 2026

## Added

- Add optional draggable VideoWidget bridge ([#397](https://github.com/Isthimius/Gondwana/pull/397))

## Refactoring

- Share game core and rebuild Blazor host ([#407](https://github.com/Isthimius/Gondwana/pull/407))

## Other Changes

- Add xml comments to public and protected memebers

# v2.6.0 - September 17, 2026

## Added

- Add WebGL GPU rendering path ([#307](https://github.com/Isthimius/Gondwana/pull/307))
- Align blazor tooling with webgl workflow ([#311](https://github.com/Isthimius/Gondwana/pull/311))
- Add guarded api history rebuild and validation ([#325](https://github.com/Isthimius/Gondwana/pull/325))

## Refactoring

- Separate portable contracts from platform backends ([#352](https://github.com/Isthimius/Gondwana/pull/352))

# v2.5.2 - July 26, 2026

# v2.5.1 - July 19, 2026

## Added

- Add oblique coordinate system support

## Fixed

- Add transparent icon to VS New Project tiles

## Refactoring

- Clean up winforms template structure

## Maintenance

- Standardize README and csproj across projects ([#236](https://github.com/Isthimius/Gondwana/pull/236))

# v2.5.0 - July 09, 2026

## Added

- Improve template structure and logging

## Fixed

- Sync MyGameHost templates with updated GameHostBase hook API

## Refactoring

- Clean up blazor template and README

## Maintenance

- Clean up Blazor-only WebAssembly references ([#232](https://github.com/Isthimius/Gondwana/pull/232))

# v2.4.3 - June 16, 2026

## Fixed

- Remove Blazor WebAssembly SDK imports, stabilize global.json SDK pin, and fix browser run docs
- Restore SpotAvalonia desktop splash and about dialog

# v2.4.2 - June 11, 2026

# v2.4.1 - June 09, 2026

# v2.4.0 - June 09, 2026

## Other Changes

- Align generated GameHost filename with derived host class name

# v2.3.0 - May 20, 2026

## Added
- Introduce the Gondwana project-template package
- Add Avalonia and Blazor templates with selectable bitmap or GPU backbuffers
- Integrate touch adapters with generated game hosts

## Fixed
- Use compatible 2.x package references in generated projects
- Remove redundant conditional imports and correct browser-specific guards and JavaScript wiring
- Update stale first-game documentation links

## Documentation
- Link templates to the wiki-based first-game tutorial and CLI workflow
