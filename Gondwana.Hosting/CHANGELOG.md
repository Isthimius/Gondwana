# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-31 17:31:16 UTC.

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
<li><a href="#documentation">Documentation</a></li>
<li><a href="#build">Build</a></li>
<li><a href="#maintenance">Maintenance</a></li>
</ul>
</details>
</li>
<li><a href="#v262---november-03-2026">v2.6.2</a></li>
<li>
<details>
<summary><a href="#v261---october-08-2026">v2.6.1</a></summary>
<ul>
<li><a href="#refactoring-1">Refactoring</a></li>
<li><a href="#maintenance-1">Maintenance</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v260---september-17-2026">v2.6.0</a></summary>
<ul>
<li><a href="#added-1">Added</a></li>
<li><a href="#refactoring-2">Refactoring</a></li>
</ul>
</details>
</li>
<li><a href="#v252---july-26-2026">v2.5.2</a></li>
<li>
<details>
<summary><a href="#v251---july-19-2026">v2.5.1</a></summary>
<ul>
<li><a href="#added-2">Added</a></li>
<li><a href="#maintenance-2">Maintenance</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v250---july-09-2026">v2.5.0</a></summary>
<ul>
<li><a href="#added-3">Added</a></li>
</ul>
</details>
</li>
<li><a href="#v243---june-16-2026">v2.4.3</a></li>
<li><a href="#v242---june-11-2026">v2.4.2</a></li>
<li><a href="#v241---june-09-2026">v2.4.1</a></li>
<li>
<details>
<summary><a href="#v240---june-09-2026">v2.4.0</a></summary>
<ul>
<li><a href="#refactoring-3">Refactoring</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v230---may-20-2026">v2.3.0</a></summary>
<ul>
<li><a href="#added-4">Added</a></li>
<li><a href="#fixed">Fixed</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v210---april-20-2026">v2.1.0</a></summary>
<ul>
<li><a href="#other-changes">Other Changes</a></li>
</ul>
</details>
</li>
</ul>
</details>
<!-- generated-changelog-toc:end -->

# v2.8.0 - December 31, 2026

> **WARNING: This release contains breaking changes.**

## Added

- Add GAF pack workflows and Keepocaplypse ([#741](https://github.com/Isthimius/Gondwana/pull/741))

## Refactoring

- **[BREAKING]** Retire legacy CPS and gamepad APIs and move LoadedContent ([#749](https://github.com/Isthimius/Gondwana/pull/749))

# v2.7.0 - December 20, 2026

## Documentation

- Audit nested README accuracy and correct documentation drift ([#552](https://github.com/Isthimius/Gondwana/pull/552))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))
- Centralize versioning and upgrade NuGet packages ([#605](https://github.com/Isthimius/Gondwana/pull/605))

# v2.6.2 - November 03, 2026

# v2.6.1 - October 08, 2026

## Refactoring

- Share game core and rebuild Blazor host ([#407](https://github.com/Isthimius/Gondwana/pull/407))

## Maintenance

- Add formatting and analyzer enforcement ([#398](https://github.com/Isthimius/Gondwana/pull/398))

# v2.6.0 - September 17, 2026

## Added

- Add guarded api history rebuild and validation ([#325](https://github.com/Isthimius/Gondwana/pull/325))

## Refactoring

- Separate portable contracts from platform backends ([#352](https://github.com/Isthimius/Gondwana/pull/352))

# v2.5.2 - July 26, 2026

# v2.5.1 - July 19, 2026

## Added

- Implement widget input handling and routing

## Maintenance

- Standardize README and csproj across projects ([#236](https://github.com/Isthimius/Gondwana/pull/236))

# v2.5.0 - July 09, 2026

## Added

- Move SplashScreen and add Gondwana.Widgets
- Add base classes for draggable widgets
- Improve template structure and logging

# v2.4.3 - June 16, 2026

# v2.4.2 - June 11, 2026

# v2.4.1 - June 09, 2026

# v2.4.0 - June 09, 2026

## Refactoring

- Improve Tilesheet and region handling

# v2.3.0 - May 20, 2026

## Added
- Integrate touch adapters with the game-host lifecycle
- Add a platform-agnostic splash overlay with a post-fade-in callback

## Fixed
- Set the `Scene` before `InitializationComplete` is raised
- Warn when splash images are missing or invalid and cache decoded splash images safely
- Delay startup visuals and music until the splash completes

# v2.1.0 - April 20, 2026

## Other Changes
- GameHost for standard implementation
- Moving assets to folder; minor cleanup; adding reference to Engine instance in GameHostBase
- SpotGame events
- Copying README; solution org
- Project settings and files for NuGet publication
- Per project README files
