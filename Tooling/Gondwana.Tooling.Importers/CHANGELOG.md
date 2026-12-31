# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-31 17:31:26 UTC.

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
<li><a href="#documentation">Documentation</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v261---october-08-2026">v2.6.1</a></summary>
<ul>
<li><a href="#added-2">Added</a></li>
<li><a href="#maintenance-1">Maintenance</a></li>
<li><a href="#other-changes">Other Changes</a></li>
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

- Rename studio projects and namespaces ([#577](https://github.com/Isthimius/Gondwana/pull/577))
- **[BREAKING]** Introduce EngineSerializers facade ([#630](https://github.com/Isthimius/Gondwana/pull/630))
- **[BREAKING]** Separate sprite definitions from scene placements ([#644](https://github.com/Isthimius/Gondwana/pull/644))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))
- Centralize versioning and upgrade NuGet packages ([#605](https://github.com/Isthimius/Gondwana/pull/605))

# v2.6.2 - November 03, 2026

## Added

- Support multiple definitions per asset file ([#452](https://github.com/Isthimius/Gondwana/pull/452))
- Import grouped godot tilesets and atlas regions ([#526](https://github.com/Isthimius/Gondwana/pull/526))
- Group tmx tilesets into a shared gts document ([#532](https://github.com/Isthimius/Gondwana/pull/532))

## Documentation

- Clarify XML documentation across Gondwana tooling ([#491](https://github.com/Isthimius/Gondwana/pull/491))

# v2.6.1 - October 08, 2026

## Added

- Add external asset import pipeline for tmx/tsx, Godot assets, Aesprite ([#390](https://github.com/Isthimius/Gondwana/pull/390))
- Support Godot 3 TileSet resources ([#416](https://github.com/Isthimius/Gondwana/pull/416))
- Native scene tile transforms, GSCN tooling and Tiled import ([#417](https://github.com/Isthimius/Gondwana/pull/417))

## Maintenance

- Add formatting and analyzer enforcement ([#398](https://github.com/Isthimius/Gondwana/pull/398))

## Other Changes

- Add xml comments to public and protected memebers
