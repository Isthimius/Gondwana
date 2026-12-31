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
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v270---december-20-2026">v2.7.0</a></summary>
<ul>
<li><a href="#added-1">Added</a></li>
<li><a href="#fixed-1">Fixed</a></li>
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
<li><a href="#added-2">Added</a></li>
<li><a href="#fixed-2">Fixed</a></li>
<li><a href="#refactoring-1">Refactoring</a></li>
<li><a href="#documentation">Documentation</a></li>
</ul>
</details>
</li>
</ul>
</details>
<!-- generated-changelog-toc:end -->

# v2.8.0 - December 31, 2026

## Added

- Add or move loose files into GAFs ([#724](https://github.com/Isthimius/Gondwana/pull/724))
- Add GAF pack workflows and Keepocaplypse ([#741](https://github.com/Isthimius/Gondwana/pull/741))
- Add per-folder GAF packing, unpacking and entry rename ([#743](https://github.com/Isthimius/Gondwana/pull/743))
- Add scene profiles, sprite defaults and Studio previews ([#748](https://github.com/Isthimius/Gondwana/pull/748))

## Fixed

- Resolve non-graphics build warnings and reconcile API and health diagnostics ([#714](https://github.com/Isthimius/Gondwana/pull/714))

# v2.7.0 - December 20, 2026

> **WARNING: This release contains breaking changes.**

## Added

- Add typed resource drag-and-drop foundation ([#561](https://github.com/Isthimius/Gondwana/pull/561))
- Support GTS and GANI resource drag-and-drop ([#562](https://github.com/Isthimius/Gondwana/pull/562))
- Complete cross-editor drag-and-drop for authoring resources ([#563](https://github.com/Isthimius/Gondwana/pull/563))
- Add visual sprite placement and editing ([#564](https://github.com/Isthimius/Gondwana/pull/564))
- Shared source monitoring and loose-save version protection (#465 phase 1) ([#588](https://github.com/Isthimius/Gondwana/pull/588))
- Monitor document sources and resolve conflicts ([#595](https://github.com/Isthimius/Gondwana/pull/595))
- Complete standalone source monitoring and conflict resolution (#465) ([#596](https://github.com/Isthimius/Gondwana/pull/596))
- Add project-wide content diagnostics ([#614](https://github.com/Isthimius/Gondwana/pull/614))
- Refine editor UI, asset previews and document navigation ([#622](https://github.com/Isthimius/Gondwana/pull/622))
- Add shared multimedia asset previews ([#623](https://github.com/Isthimius/Gondwana/pull/623))
- Improve dependency explorer drag-and-drop and archive discovery ([#651](https://github.com/Isthimius/Gondwana/pull/651))
- Improve authoring UX and workspace responsiveness ([#653](https://github.com/Isthimius/Gondwana/pull/653))
- **[BREAKING]** Add template-backed scene sprite authoring and previews ([#655](https://github.com/Isthimius/Gondwana/pull/655))
- Improve scene sprite editing and animation source selection ([#658](https://github.com/Isthimius/Gondwana/pull/658))
- Open source documents from editor trees ([#659](https://github.com/Isthimius/Gondwana/pull/659))
- Add scene collision editors and improve inspectors and dependency browsing ([#662](https://github.com/Isthimius/Gondwana/pull/662))
- Persist sprite state bindings and placement overrides ([#665](https://github.com/Isthimius/Gondwana/pull/665))
- Author and preview sprite state machines ([#666](https://github.com/Isthimius/Gondwana/pull/666))
- **[BREAKING]** Remove next-cycle chaining and polish Studio state machine authoring ([#668](https://github.com/Isthimius/Gondwana/pull/668))
- Add the GVID editor plugin and standalone video tool ([#677](https://github.com/Isthimius/Gondwana/pull/677))
- Integrate GVID with GAF and Working Directory and check changelog registration ([#678](https://github.com/Isthimius/Gondwana/pull/678))

## Fixed

- Prevent redundant asset reloads during scene edits ([#611](https://github.com/Isthimius/Gondwana/pull/611))
- Support multi-source GSCN drops and persistent scene tile IDs ([#670](https://github.com/Isthimius/Gondwana/pull/670))

## Refactoring

- Rename studio projects and namespaces ([#577](https://github.com/Isthimius/Gondwana/pull/577))
- **[BREAKING]** Introduce EngineSerializers facade ([#630](https://github.com/Isthimius/Gondwana/pull/630))
- **[BREAKING]** Separate sprite definitions from scene placements ([#644](https://github.com/Isthimius/Gondwana/pull/644))
- **[BREAKING]** Remove the GAF cursor asset type ([#660](https://github.com/Isthimius/Gondwana/pull/660))
- **[BREAKING]** Share GANI external sources across definitions and polish editor UX ([#661](https://github.com/Isthimius/Gondwana/pull/661))
- Harden document editing and history recovery ([#673](https://github.com/Isthimius/Gondwana/pull/673))
- Consolidate document lifecycle and keep GANI Apply responsive ([#674](https://github.com/Isthimius/Gondwana/pull/674))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))
- Centralize versioning and upgrade NuGet packages ([#605](https://github.com/Isthimius/Gondwana/pull/605))

# v2.6.2 - November 03, 2026

## Added

- Add semantic asset imports and packing support ([#459](https://github.com/Isthimius/Gondwana/pull/459))
- Add reference-aware asset moves and renames ([#460](https://github.com/Isthimius/Gondwana/pull/460))
- Add reference-aware asset deletion ([#461](https://github.com/Isthimius/Gondwana/pull/461))
- Open, edit, and safely save packed definitions (Step 3) ([#485](https://github.com/Isthimius/Gondwana/pull/485))
- Complete GAF dependency pickers across native editors ([#514](https://github.com/Isthimius/Gondwana/pull/514))
- Add dependency explorer and cross-document navigation ([#515](https://github.com/Isthimius/Gondwana/pull/515))
- Add shared undo/redo foundation for GTS and GSCN ([#519](https://github.com/Isthimius/Gondwana/pull/519))
- Extend shared undo/redo to GANI, GSPR, and GSND ([#521](https://github.com/Isthimius/Gondwana/pull/521))
- Complete shared undo/redo with GAF history ([#524](https://github.com/Isthimius/Gondwana/pull/524))

## Fixed

- Resolve packed assets in authoring previews ([#483](https://github.com/Isthimius/Gondwana/pull/483))
- Stabilize packed authentication and integrations ([#487](https://github.com/Isthimius/Gondwana/pull/487))

## Refactoring

- Consolidate asset tooling workflows and docs ([#462](https://github.com/Isthimius/Gondwana/pull/462))

## Documentation

- Clarify XML documentation across Gondwana tooling ([#491](https://github.com/Isthimius/Gondwana/pull/491))
