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
<li><a href="#added">Added</a></li>
<li><a href="#fixed">Fixed</a></li>
<li><a href="#refactoring-1">Refactoring</a></li>
<li><a href="#documentation">Documentation</a></li>
<li><a href="#ci">CI</a></li>
<li><a href="#maintenance-2">Maintenance</a></li>
</ul>
</details>
</li>
<li><a href="#v252---july-26-2026">v2.5.2</a></li>
<li>
<details>
<summary><a href="#v251---july-19-2026">v2.5.1</a></summary>
<ul>
<li><a href="#added-1">Added</a></li>
<li><a href="#documentation-1">Documentation</a></li>
</ul>
</details>
</li>
<li><a href="#v250---july-09-2026">v2.5.0</a></li>
<li>
<details>
<summary><a href="#v243---june-16-2026">v2.4.3</a></summary>
<ul>
<li><a href="#added-2">Added</a></li>
</ul>
</details>
</li>
<li><a href="#v242---june-11-2026">v2.4.2</a></li>
<li><a href="#v241---june-09-2026">v2.4.1</a></li>
<li><a href="#v240---june-09-2026">v2.4.0</a></li>
<li>
<details>
<summary><a href="#v230---may-20-2026">v2.3.0</a></summary>
<ul>
<li><a href="#added-3">Added</a></li>
<li><a href="#fixed-1">Fixed</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v210---april-20-2026">v2.1.0</a></summary>
<ul>
<li><a href="#added-4">Added</a></li>
<li><a href="#changed">Changed</a></li>
<li><a href="#documentation-2">Documentation</a></li>
<li><a href="#packaging">Packaging</a></li>
</ul>
</details>
</li>
</ul>
</details>
<!-- generated-changelog-toc:end -->


# [Unreleased]

# v2.7.0 - December 20, 2026



## Build
- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))



## Maintenance
- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))
- Centralize versioning and upgrade NuGet packages ([#605](https://github.com/Isthimius/Gondwana/pull/605))

# v2.6.2 - November 03, 2026

# v2.6.1 - October 08, 2026



## Refactoring
- Decouple gamepad discovery and polling cadence ([#441](https://github.com/Isthimius/Gondwana/pull/441))



## Maintenance
- Add formatting and analyzer enforcement ([#398](https://github.com/Isthimius/Gondwana/pull/398))



## Other Changes
- Add xml comments to public and protected memebers

# v2.6.0 - September 17, 2026



## Added
- Add guarded api history rebuild and validation ([#325](https://github.com/Isthimius/Gondwana/pull/325))



## Fixed
- Improve bitmap render adapters ([#291](https://github.com/Isthimius/Gondwana/pull/291))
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




# v2.5.1 - July 19, 2026



## Added
- Implement widget input handling and routing



## Documentation
- Add XML documentation to all undocumented public and protected members




# v2.5.0 - July 09, 2026




# v2.4.3 - June 16, 2026



## Added
- Add missing sounds and improve New Game dialog




# v2.4.2 - June 11, 2026




# v2.4.1 - June 09, 2026




# v2.4.0 - June 09, 2026




# v2.3.0 - May 20, 2026

## Added
- Add `GpuBackbuffer`, `WinFormGpuRenderSurfaceControl`, and the corresponding adapter
- Move GPU rendering to the GL thread
- Expose target FPS and VSync controls and report measured GPU FPS
- Bring the GPU and bitmap render-surface control/adapter pairs to feature parity

## Fixed
- Forward inner GL-control mouse events through the outer render-surface control
- Correct resize, zero-size, fallback-surface, disposal, and frame-invalidation behavior on the GPU path
- Prevent GPU-path flicker and throttle invalidation to one pending request per frame
- Make `SpriteManager` iteration thread-safe
# v2.1.0 - April 20, 2026

## Added
- Add `WinFormsKeyboardAdapter.GetKeyFromString` for case-insensitive conversion from configured key names

## Changed
- Route WinForms engine extensions through the instance-based `Engine.Input` APIs
- Move SDL2 gamepad integration into the dedicated Gondwana.Input.SDL2 package

## Documentation
- Expand XML documentation for WinForms keyboard, mouse, gamepad, audio, and rendering adapters

## Packaging
- Add package-specific NuGet metadata, README, and icons
