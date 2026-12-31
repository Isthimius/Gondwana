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
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v270---december-20-2026">v2.7.0</a></summary>
<ul>
<li><a href="#refactoring-1">Refactoring</a></li>
<li><a href="#build">Build</a></li>
<li><a href="#maintenance">Maintenance</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v262---november-03-2026">v2.6.2</a></summary>
<ul>
<li><a href="#added">Added</a></li>
<li><a href="#fixed-1">Fixed</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v261---october-08-2026">v2.6.1</a></summary>
<ul>
<li><a href="#added-1">Added</a></li>
<li><a href="#refactoring-2">Refactoring</a></li>
<li><a href="#other-changes">Other Changes</a></li>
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

# v2.7.0 - December 20, 2026

> **WARNING: This release contains breaking changes.**

## Refactoring

- **[BREAKING]** Remove EngineState and legacy snapshot serialization ([#629](https://github.com/Isthimius/Gondwana/pull/629))
- **[BREAKING]** Encapsulate mutable runtime collections ([#631](https://github.com/Isthimius/Gondwana/pull/631))
- **[BREAKING]** Consolidate runtime registry ownership into managers ([#632](https://github.com/Isthimius/Gondwana/pull/632))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Align Blazor projects and tests with .NET 10 ([#586](https://github.com/Isthimius/Gondwana/pull/586))
- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))

# v2.6.2 - November 03, 2026

## Added

- Generalize Spot mouse/touch gameplay handling ([#448](https://github.com/Isthimius/Gondwana/pull/448))

## Fixed

- Handle touch taps on the game board ([#445](https://github.com/Isthimius/Gondwana/pull/445))

# v2.6.1 - October 08, 2026

## Added

- Add asynchronous browser console logging ([#408](https://github.com/Isthimius/Gondwana/pull/408))

## Refactoring

- Share game core and rebuild Blazor host ([#407](https://github.com/Isthimius/Gondwana/pull/407))
- Expose shared core to Avalonia demo ([#409](https://github.com/Isthimius/Gondwana/pull/409))
- Normalize spot hosts and share asset packaging ([#413](https://github.com/Isthimius/Gondwana/pull/413))

## Other Changes

- Add xml comments to public and protected memebers
