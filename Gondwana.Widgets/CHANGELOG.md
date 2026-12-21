# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-21 10:19:48 UTC.

<!-- generated-changelog-toc:start -->
<details>
<summary>Release ToC</summary>
<ul>
<li><a href="#unreleased">Unreleased</a></li>
<li>
<details>
<summary><a href="#v270---december-20-2026">v2.7.0</a></summary>
<ul>
<li><a href="#fixed">Fixed</a></li>
<li><a href="#build">Build</a></li>
<li><a href="#maintenance">Maintenance</a></li>
<li><a href="#refactor">Refactor</a></li>
</ul>
</details>
</li>
<li><a href="#v262---november-03-2026">v2.6.2</a></li>
<li>
<details>
<summary><a href="#v261---october-08-2026">v2.6.1</a></summary>
<ul>
<li><a href="#added">Added</a></li>
<li><a href="#fixed-1">Fixed</a></li>
<li><a href="#refactoring">Refactoring</a></li>
<li><a href="#maintenance-1">Maintenance</a></li>
<li><a href="#other-changes">Other Changes</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v260---september-17-2026">v2.6.0</a></summary>
<ul>
<li><a href="#added-1">Added</a></li>
<li><a href="#fixed-2">Fixed</a></li>
<li><a href="#refactoring-1">Refactoring</a></li>
<li><a href="#documentation">Documentation</a></li>
<li><a href="#ci">CI</a></li>
<li><a href="#maintenance-2">Maintenance</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v252---july-26-2026">v2.5.2</a></summary>
<ul>
<li><a href="#refactoring-2">Refactoring</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v251---july-19-2026">v2.5.1</a></summary>
<ul>
<li><a href="#added-2">Added</a></li>
<li><a href="#documentation-1">Documentation</a></li>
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
</ul>
</details>
<!-- generated-changelog-toc:end -->


# [Unreleased]

# v2.7.0 - December 20, 2026


> **WARNING: This release contains breaking changes.**


## Fixed
- Make text box key repeat timing deterministic ([#694](https://github.com/Isthimius/Gondwana/pull/694))



## Build
- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))



## Maintenance
- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))
- Centralize versioning and upgrade NuGet packages ([#605](https://github.com/Isthimius/Gondwana/pull/605))



## Refactor
- **[BREAKING]** Encapsulate mutable runtime collections ([#631](https://github.com/Isthimius/Gondwana/pull/631))
- **[BREAKING]** Consolidate runtime registry ownership into managers ([#632](https://github.com/Isthimius/Gondwana/pull/632))

# v2.6.2 - November 03, 2026

# v2.6.1 - October 08, 2026



## Added
- Add scrollable list boxes with mouse wheel support ([#403](https://github.com/Isthimius/Gondwana/pull/403))
- Add scrollable labels and Spot help ([#405](https://github.com/Isthimius/Gondwana/pull/405))
- Add tab control widget ([#433](https://github.com/Isthimius/Gondwana/pull/433))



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
- Finish core HUD widgets for #116 ([#344](https://github.com/Isthimius/Gondwana/pull/344))
- Add interactive widget controls ([#346](https://github.com/Isthimius/Gondwana/pull/346))
- Implement SceneLayer wrapping ([#359](https://github.com/Isthimius/Gondwana/pull/359))
- Add nested menus and keyboard accelerators ([#365](https://github.com/Isthimius/Gondwana/pull/365))
- Complete menu navigation and commands ([#367](https://github.com/Isthimius/Gondwana/pull/367))



## Fixed
- Repair Linux API history encoding and pin Doxygen ([#328](https://github.com/Isthimius/Gondwana/pull/328))



## Refactoring
- Tighten touch and mouse polling behavior ([#249](https://github.com/Isthimius/Gondwana/pull/249))



## Documentation
- Add release notes and gitlab and bitbucket mirrors ([#327](https://github.com/Isthimius/Gondwana/pull/327))
- Clarify skia and skia sharp license ([#330](https://github.com/Isthimius/Gondwana/pull/330))



## CI
- Add gitlab mirror workflow ([#326](https://github.com/Isthimius/Gondwana/pull/326))



## Maintenance
- Remove one-time job ([#329](https://github.com/Isthimius/Gondwana/pull/329))

# v2.5.2 - July 26, 2026



## Refactoring
- Simplify widget inheritance structure




# v2.5.1 - July 19, 2026



## Added
- Implement and refine SplashScreen widget
- Implement widget input handling and routing



## Documentation
- Add XML documentation to all undocumented public and protected members




# v2.5.0 - July 09, 2026



## Added
- Move SplashScreen and add Gondwana.Widgets
- Add base classes for draggable widgets



