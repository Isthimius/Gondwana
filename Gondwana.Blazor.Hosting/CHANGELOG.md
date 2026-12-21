# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-21 10:19:47 UTC.

<!-- generated-changelog-toc:start -->
<details>
<summary>Release ToC</summary>
<ul>
<li><a href="#unreleased">Unreleased</a></li>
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
<li><a href="#added">Added</a></li>
<li><a href="#maintenance-1">Maintenance</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v260---september-17-2026">v2.6.0</a></summary>
<ul>
<li><a href="#added-1">Added</a></li>
<li><a href="#fixed">Fixed</a></li>
<li><a href="#documentation-1">Documentation</a></li>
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
<li><a href="#added-2">Added</a></li>
<li><a href="#documentation-2">Documentation</a></li>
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
<li>
<details>
<summary><a href="#v243---june-16-2026">v2.4.3</a></summary>
<ul>
<li><a href="#fixed-1">Fixed</a></li>
<li><a href="#added-4">Added</a></li>
</ul>
</details>
</li>
</ul>
</details>
<!-- generated-changelog-toc:end -->


# [Unreleased]

# v2.7.0 - December 20, 2026



## Documentation
- Audit nested README accuracy and correct documentation drift ([#552](https://github.com/Isthimius/Gondwana/pull/552))



## Build
- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))



## Maintenance
- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))

# v2.6.2 - November 03, 2026

# v2.6.1 - October 08, 2026



## Added
- Add asynchronous browser console logging ([#408](https://github.com/Isthimius/Gondwana/pull/408))



## Maintenance
- Add formatting and analyzer enforcement ([#398](https://github.com/Isthimius/Gondwana/pull/398))

# v2.6.0 - September 17, 2026



## Added
- Add WebGL GPU rendering path ([#307](https://github.com/Isthimius/Gondwana/pull/307))
- Add guarded api history rebuild and validation ([#325](https://github.com/Isthimius/Gondwana/pull/325))



## Fixed
- Repair Linux API history encoding and pin Doxygen ([#328](https://github.com/Isthimius/Gondwana/pull/328))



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



## Added
- Add Spot.Blazor WebAssembly demo
- Move SplashScreen and add Gondwana.Widgets
- Add base classes for draggable widgets




# v2.4.3 - June 16, 2026



## Fixed
- Restore SpotAvalonia desktop splash and about dialog



## Added
- Add Gondwana.Blazor.Hosting project with BlazorGameHost base class
- BlazorGameHost wires keyboard, mouse, and touch adapters for the Blazor render surface
- Timer-driven engine loop via PeriodicTimer for browser/WASM targets
- Standard background-thread engine loop for non-browser (Blazor Server) targets


