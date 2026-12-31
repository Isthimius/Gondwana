# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-31 17:31:17 UTC.

<!-- generated-changelog-toc:start -->
<details>
<summary>Release ToC</summary>
<ul>
<li><a href="#v280---december-31-2026">v2.8.0</a></li>
<li>
<details>
<summary><a href="#v270---december-20-2026">v2.7.0</a></summary>
<ul>
<li><a href="#added">Added</a></li>
<li><a href="#fixed">Fixed</a></li>
<li><a href="#refactoring">Refactoring</a></li>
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
<li><a href="#fixed-1">Fixed</a></li>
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
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v252---july-26-2026">v2.5.2</a></summary>
<ul>
<li><a href="#refactoring-3">Refactoring</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v251---july-19-2026">v2.5.1</a></summary>
<ul>
<li><a href="#added-4">Added</a></li>
<li><a href="#documentation">Documentation</a></li>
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
</ul>
</details>
<!-- generated-changelog-toc:end -->

# v2.8.0 - December 31, 2026

# v2.7.0 - December 20, 2026

> **WARNING: This release contains breaking changes.**

## Added

- Add Slider.Blazor WebAssembly host ([#585](https://github.com/Isthimius/Gondwana/pull/585))

## Fixed

- Make text box key repeat timing deterministic ([#694](https://github.com/Isthimius/Gondwana/pull/694))

## Refactoring

- **[BREAKING]** Encapsulate mutable runtime collections ([#631](https://github.com/Isthimius/Gondwana/pull/631))
- **[BREAKING]** Consolidate runtime registry ownership into managers ([#632](https://github.com/Isthimius/Gondwana/pull/632))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))
- Centralize versioning and upgrade NuGet packages ([#605](https://github.com/Isthimius/Gondwana/pull/605))

# v2.6.2 - November 03, 2026

## Added

- Generalize Spot mouse/touch gameplay handling ([#448](https://github.com/Isthimius/Gondwana/pull/448))

# v2.6.1 - October 08, 2026

## Added

- Add optional draggable VideoWidget bridge ([#397](https://github.com/Isthimius/Gondwana/pull/397))
- Add scrollable list boxes with mouse wheel support ([#403](https://github.com/Isthimius/Gondwana/pull/403))
- Add scrollable labels and Spot help ([#405](https://github.com/Isthimius/Gondwana/pull/405))
- Add tab control widget ([#433](https://github.com/Isthimius/Gondwana/pull/433))
- Expose runtime telemetry and reusable ProfilerWidget diagnostics ([#440](https://github.com/Isthimius/Gondwana/pull/440))

## Fixed

- Add initial TextBox key repeat delay ([#411](https://github.com/Isthimius/Gondwana/pull/411))

## Refactoring

- Use MenuBarWidget and GPU-only rendering ([#401](https://github.com/Isthimius/Gondwana/pull/401))
- Share game core and rebuild Blazor host ([#407](https://github.com/Isthimius/Gondwana/pull/407))

## Maintenance

- Add formatting and analyzer enforcement ([#398](https://github.com/Isthimius/Gondwana/pull/398))

## Other Changes

- Add xml comments to public and protected memebers

# v2.6.0 - September 17, 2026

## Added

- Add hyperlink widget and container refactor ([#252](https://github.com/Isthimius/Gondwana/pull/252))
- Add menubar and dropdown menu widgets ([#255](https://github.com/Isthimius/Gondwana/pull/255))
- Add spaceduel demo ([#263](https://github.com/Isthimius/Gondwana/pull/263))
- Add popup and toast overlays ([#281](https://github.com/Isthimius/Gondwana/pull/281))
- Add guarded api history rebuild and validation ([#325](https://github.com/Isthimius/Gondwana/pull/325))
- Decouple backbuffer resolution from adapter presentation ([#335](https://github.com/Isthimius/Gondwana/pull/335))
- Finish core HUD widgets for #116 ([#344](https://github.com/Isthimius/Gondwana/pull/344))
- Add interactive widget controls ([#346](https://github.com/Isthimius/Gondwana/pull/346))
- Implement SceneLayer wrapping ([#359](https://github.com/Isthimius/Gondwana/pull/359))
- Add nested menus and keyboard accelerators ([#365](https://github.com/Isthimius/Gondwana/pull/365))
- Complete menu navigation and commands ([#367](https://github.com/Isthimius/Gondwana/pull/367))

## Refactoring

- Tighten touch and mouse polling behavior ([#249](https://github.com/Isthimius/Gondwana/pull/249))

# v2.5.2 - July 26, 2026

## Refactoring

- Simplify widget inheritance structure

# v2.5.1 - July 19, 2026

## Added

- Implement and refine SplashScreen widget
- Implement widget input handling and routing

## Documentation

- Add XML documentation to all undocumented public and protected members

## Maintenance

- Standardize README and csproj across projects ([#236](https://github.com/Isthimius/Gondwana/pull/236))

# v2.5.0 - July 09, 2026

## Added

- Move SplashScreen and add Gondwana.Widgets
- Add base classes for draggable widgets
