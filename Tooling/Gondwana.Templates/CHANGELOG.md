# Changelog
All notable changes to this project will be documented in this file.


# [Unreleased]



## Added
- Add SimulationUpdating event with simulation delta ([#602](https://github.com/Isthimius/Gondwana/pull/602))



## Fixed
- Align browser assets and startup flow and update "First Game" article ([#575](https://github.com/Isthimius/Gondwana/pull/575))



## Documentation
- Audit nested README accuracy and correct documentation drift ([#552](https://github.com/Isthimius/Gondwana/pull/552))



## Build
- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))



## Maintenance
- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))



## Refactor
- Encapsulate mutable runtime collections ([#631](https://github.com/Isthimius/Gondwana/pull/631))
- Consolidate runtime registry ownership into managers ([#632](https://github.com/Isthimius/Gondwana/pull/632))

# v2.6.2 - November 03, 2026



## Added
- Preflight blazor scaffolding prerequisites ([#541](https://github.com/Isthimius/Gondwana/pull/541))

# v2.6.1 - October 08, 2026



## Refactoring
- Share game core and rebuild Blazor host ([#407](https://github.com/Isthimius/Gondwana/pull/407))



## Other Changes
- Add xml comments to public and protected memebers

# v2.6.0 - September 17, 2026



## Added
- Add WebGL GPU rendering path ([#307](https://github.com/Isthimius/Gondwana/pull/307))
- Align blazor tooling with webgl workflow ([#311](https://github.com/Isthimius/Gondwana/pull/311))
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
- Add oblique coordinate system support



## Fixed
- Add transparent icon to VS New Project tiles



## Refactoring
- Clean up winforms template structure




# v2.5.0 - July 09, 2026



## Added
- Improve template structure and logging



## Fixed
- Sync MyGameHost templates with updated GameHostBase hook API



## Refactoring
- Clean up blazor template and README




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
