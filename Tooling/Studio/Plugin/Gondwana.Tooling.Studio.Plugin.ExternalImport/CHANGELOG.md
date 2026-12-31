# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-31 17:31:26 UTC.

<!-- generated-changelog-toc:start -->
<details>
<summary>Release ToC</summary>
<ul>
<li>
<details>
<summary><a href="#v280---december-31-2026">v2.8.0</a></summary>
<ul>
<li><a href="#added">Added</a></li>
<li><a href="#fixed">Fixed</a></li>
<li><a href="#refactoring">Refactoring</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v270---december-20-2026">v2.7.0</a></summary>
<ul>
<li><a href="#added-1">Added</a></li>
<li><a href="#fixed-1">Fixed</a></li>
<li><a href="#refactoring-1">Refactoring</a></li>
<li><a href="#build">Build</a></li>
<li><a href="#maintenance">Maintenance</a></li>
<li><a href="#other-changes">Other Changes</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v262---november-03-2026">v2.6.2</a></summary>
<ul>
<li><a href="#added-2">Added</a></li>
<li><a href="#documentation">Documentation</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v261---october-08-2026">v2.6.1</a></summary>
<ul>
<li><a href="#added-3">Added</a></li>
<li><a href="#other-changes-1">Other Changes</a></li>
</ul>
</details>
</li>
</ul>
</details>
<!-- generated-changelog-toc:end -->

# v2.8.0 - December 31, 2026

> **WARNING: This release contains breaking changes.**

## Added

- Share theme-aware message colors across diagnostics, previews and commands ([#723](https://github.com/Isthimius/Gondwana/pull/723))

## Fixed

- Clarify GAF deletion, size Cancel correctly and color importer diagnostics ([#722](https://github.com/Isthimius/Gondwana/pull/722))

## Refactoring

- **[BREAKING]** Require manifest packages for plugin discovery ([#699](https://github.com/Isthimius/Gondwana/pull/699))

# v2.7.0 - December 20, 2026

## Added

- Import godot 4 tile scenes ([#543](https://github.com/Isthimius/Gondwana/pull/543))
- Add manifest-based plugin packaging and discovery (#471, phase 1) ([#568](https://github.com/Isthimius/Gondwana/pull/568))
- Add plugin installation, updates, and removal (#471, phase 3) ([#571](https://github.com/Isthimius/Gondwana/pull/571))
- Convert Godot 3 and 4 sprite animation state machines ([#667](https://github.com/Isthimius/Gondwana/pull/667))

## Fixed

- Support multi-source GSCN drops and persistent scene tile IDs ([#670](https://github.com/Isthimius/Gondwana/pull/670))

## Refactoring

- Rename studio projects and namespaces ([#577](https://github.com/Isthimius/Gondwana/pull/577))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))
- Centralize versioning and upgrade NuGet packages ([#605](https://github.com/Isthimius/Gondwana/pull/605))

## Other Changes

- Prepare Oxygen icon assets and attribution infrastructure ([#603](https://github.com/Isthimius/Gondwana/pull/603))

# v2.6.2 - November 03, 2026

## Added

- Support multiple definitions per asset file ([#452](https://github.com/Isthimius/Gondwana/pull/452))
- Order inspector fields and improve composite editors ([#539](https://github.com/Isthimius/Gondwana/pull/539))

## Documentation

- Clarify XML documentation across Gondwana tooling ([#491](https://github.com/Isthimius/Gondwana/pull/491))

# v2.6.1 - October 08, 2026

## Added

- Add external asset import pipeline for tmx/tsx, Godot assets, Aesprite ([#390](https://github.com/Isthimius/Gondwana/pull/390))
- Support Godot 3 TileSet resources ([#416](https://github.com/Isthimius/Gondwana/pull/416))

## Other Changes

- Add xml comments to public and protected memebers
