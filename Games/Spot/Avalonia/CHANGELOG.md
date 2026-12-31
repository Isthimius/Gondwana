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
<li><a href="#fixed">Fixed</a></li>
<li><a href="#refactoring">Refactoring</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v270---december-20-2026">v2.7.0</a></summary>
<ul>
<li><a href="#added">Added</a></li>
<li><a href="#fixed-1">Fixed</a></li>
<li><a href="#refactoring-1">Refactoring</a></li>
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
<li><a href="#refactoring-2">Refactoring</a></li>
<li><a href="#maintenance-1">Maintenance</a></li>
<li><a href="#other-changes">Other Changes</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v260---september-17-2026">v2.6.0</a></summary>
<ul>
<li><a href="#refactoring-3">Refactoring</a></li>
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

## Added

- Add shared breakout demos for desktop and web ([#554](https://github.com/Isthimius/Gondwana/pull/554))

## Fixed

- Update Blazor and Avalonia dependencies and align Windows OpenGL startup ([#693](https://github.com/Isthimius/Gondwana/pull/693))

## Refactoring

- **[BREAKING]** Remove EngineState and legacy snapshot serialization ([#629](https://github.com/Isthimius/Gondwana/pull/629))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))

# v2.6.2 - November 03, 2026

# v2.6.1 - October 08, 2026

## Refactoring

- Expose shared core to Avalonia demo ([#409](https://github.com/Isthimius/Gondwana/pull/409))
- Normalize spot hosts and share asset packaging ([#413](https://github.com/Isthimius/Gondwana/pull/413))

## Maintenance

- Add formatting and analyzer enforcement ([#398](https://github.com/Isthimius/Gondwana/pull/398))

## Other Changes

- Add xml comments to public and protected memebers

# v2.6.0 - September 17, 2026

## Refactoring

- Separate portable contracts from platform backends ([#352](https://github.com/Isthimius/Gondwana/pull/352))
