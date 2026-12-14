# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-14 03:20:38 UTC.

<!-- generated-changelog-toc:start -->
<details>
<summary>Release ToC</summary>
<ul>
<li>
<details>
<summary><a href="#unreleased">Unreleased</a></summary>
<ul>
<li><a href="#added">Added</a></li>
<li><a href="#refactoring">Refactoring</a></li>
<li><a href="#build">Build</a></li>
<li><a href="#maintenance">Maintenance</a></li>
<li><a href="#refactor">Refactor</a></li>
</ul>
</details>
</li>
</ul>
</details>
<!-- generated-changelog-toc:end -->

# [Unreleased]


> **WARNING: This release contains breaking changes.**


## Added
- Import godot 4 tile scenes ([#543](https://github.com/Isthimius/Gondwana/pull/543))
- Support oversized Tiled tiles and offsets ([#544](https://github.com/Isthimius/Gondwana/pull/544))
- Support embedded Tiled atlases and Aseprite reference layers ([#559](https://github.com/Isthimius/Gondwana/pull/559))
- Convert Tiled chunked maps into finite GSCN layers ([#565](https://github.com/Isthimius/Gondwana/pull/565))
- Preserve single-rectangle Tiled tile collisions in GTS/GSCN ([#566](https://github.com/Isthimius/Gondwana/pull/566))



## Refactoring
- **[BREAKING]** Introduce EngineSerializers facade ([#630](https://github.com/Isthimius/Gondwana/pull/630))



## Build
- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))



## Maintenance
- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))
- Centralize versioning and upgrade NuGet packages ([#605](https://github.com/Isthimius/Gondwana/pull/605))



## Refactor
- **[BREAKING]** Separate sprite definitions from scene placements ([#644](https://github.com/Isthimius/Gondwana/pull/644))
