# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-21 10:19:53 UTC.

<!-- generated-changelog-toc:start -->
<details>
<summary>Release ToC</summary>
<ul>
<li><a href="#unreleased">Unreleased</a></li>
<li>
<details>
<summary><a href="#v270---december-20-2026">v2.7.0</a></summary>
<ul>
<li><a href="#added">Added</a></li>
<li><a href="#fixed">Fixed</a></li>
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

# v2.7.0 - December 20, 2026


> **WARNING: This release contains breaking changes.**


## Added
- Import godot 4 tile scenes ([#543](https://github.com/Isthimius/Gondwana/pull/543))
- Support oversized Tiled tiles and offsets ([#544](https://github.com/Isthimius/Gondwana/pull/544))
- Support embedded Tiled atlases and Aseprite reference layers ([#559](https://github.com/Isthimius/Gondwana/pull/559))
- Convert Tiled chunked maps into finite GSCN layers ([#565](https://github.com/Isthimius/Gondwana/pull/565))
- Preserve single-rectangle Tiled tile collisions in GTS/GSCN ([#566](https://github.com/Isthimius/Gondwana/pull/566))
- Convert Godot 3 and 4 sprite animation state machines ([#667](https://github.com/Isthimius/Gondwana/pull/667))
- Import Godot AnimatedSprite and AnimatedSprite2D actors ([#679](https://github.com/Isthimius/Gondwana/pull/679))



## Fixed
- Assign persistent GUIDs to imported scene tiles ([#669](https://github.com/Isthimius/Gondwana/pull/669))
- Support multi-source GSCN drops and persistent scene tile IDs ([#670](https://github.com/Isthimius/Gondwana/pull/670))
- Preserve SpriteFrames alongside auxiliary Godot AnimationPlayer tracks ([#683](https://github.com/Isthimius/Gondwana/pull/683))



## Refactoring
- **[BREAKING]** Introduce EngineSerializers facade ([#630](https://github.com/Isthimius/Gondwana/pull/630))



## Build
- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))



## Maintenance
- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))
- Centralize versioning and upgrade NuGet packages ([#605](https://github.com/Isthimius/Gondwana/pull/605))



## Refactor
- **[BREAKING]** Separate sprite definitions from scene placements ([#644](https://github.com/Isthimius/Gondwana/pull/644))
