# Changelog

## Historical implementation notes

> Retained from the manually maintained changelog before automated release-note generation.

- Discover adjacent loose and packed GTS/GANI/GSPR definitions with deterministic loose-first resolution, authored fallback, and current-scene sprite materialization ([#438](https://github.com/Isthimius/Gondwana/pull/438)).

- Add the standalone runtime Scene Viewer with saved GSCN dependency loading, GPU rendering, camera controls, and shared GSCN editor integration.

# [Unreleased]



## Added
- Add visual sprite placement and editing ([#564](https://github.com/Isthimius/Gondwana/pull/564))
- Add shared multimedia asset previews ([#623](https://github.com/Isthimius/Gondwana/pull/623))



## Refactoring
- Introduce EngineSerializers facade ([#630](https://github.com/Isthimius/Gondwana/pull/630))



## Build
- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))



## Maintenance
- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))



## Refactor
- Consolidate runtime registry ownership into managers ([#632](https://github.com/Isthimius/Gondwana/pull/632))
- Separate sprite definitions from scene placements ([#644](https://github.com/Isthimius/Gondwana/pull/644))

# v2.6.2 - November 03, 2026



## Added
- Support multiple definitions per asset file ([#452](https://github.com/Isthimius/Gondwana/pull/452))
- Persist sprite animation assignments and preserve Cycle clone flags ([#453](https://github.com/Isthimius/Gondwana/pull/453))
- Launch packed scenes from temporary snapshots ([#490](https://github.com/Isthimius/Gondwana/pull/490))
- Embed gondwana branding in winforms tools ([#500](https://github.com/Isthimius/Gondwana/pull/500))



## Fixed
- Stabilize packed authentication and integrations ([#487](https://github.com/Isthimius/Gondwana/pull/487))



## Documentation
- Clarify XML documentation across Gondwana tooling ([#491](https://github.com/Isthimius/Gondwana/pull/491))

# v2.6.1 - October 08, 2026



## Other Changes
- Add xml comments to public and protected memebers
