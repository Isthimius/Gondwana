# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-31 17:31:30 UTC.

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
<li><a href="#maintenance">Maintenance</a></li>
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
<li><a href="#documentation">Documentation</a></li>
<li><a href="#build">Build</a></li>
<li><a href="#maintenance-1">Maintenance</a></li>
<li><a href="#other-changes">Other Changes</a></li>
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
<li><a href="#documentation-1">Documentation</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v261---october-08-2026">v2.6.1</a></summary>
<ul>
<li><a href="#added-3">Added</a></li>
<li><a href="#fixed-3">Fixed</a></li>
<li><a href="#maintenance-2">Maintenance</a></li>
<li><a href="#other-changes-1">Other Changes</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v260---september-17-2026">v2.6.0</a></summary>
<ul>
<li><a href="#added-4">Added</a></li>
<li><a href="#maintenance-3">Maintenance</a></li>
</ul>
</details>
</li>
</ul>
</details>
<!-- generated-changelog-toc:end -->

# v2.8.0 - December 31, 2026

## Added

- Add weighted A* pathfinding for scene layers and grids ([#744](https://github.com/Isthimius/Gondwana/pull/744))
- Add scene profiles, sprite defaults and Studio previews ([#748](https://github.com/Isthimius/Gondwana/pull/748))

## Fixed

- Resolve non-graphics build warnings and reconcile API and health diagnostics ([#714](https://github.com/Isthimius/Gondwana/pull/714))
- Draw overhanging tiles in depth order and outline their footprints ([#719](https://github.com/Isthimius/Gondwana/pull/719))

## Maintenance

- Clean up compiler, analyzer and CLI packaging warnings ([#707](https://github.com/Isthimius/Gondwana/pull/707))

# v2.7.0 - December 20, 2026

> **WARNING: This release contains breaking changes.**

## Added

- Add shared breakout demos for desktop and web ([#554](https://github.com/Isthimius/Gondwana/pull/554))
- Add typed resource drag-and-drop foundation ([#561](https://github.com/Isthimius/Gondwana/pull/561))
- Embedded icons and GTS rename dialogs ([#556](https://github.com/Isthimius/Gondwana/pull/556))
- Shared source monitoring and loose-save version protection (#465 phase 1) ([#588](https://github.com/Isthimius/Gondwana/pull/588))
- Monitor document sources and resolve conflicts ([#595](https://github.com/Isthimius/Gondwana/pull/595))
- Complete standalone source monitoring and conflict resolution (#465) ([#596](https://github.com/Isthimius/Gondwana/pull/596))
- Refine editor UI, asset previews and document navigation ([#622](https://github.com/Isthimius/Gondwana/pull/622))
- Enhance scene editing and asset previews ([#628](https://github.com/Isthimius/Gondwana/pull/628))
- Streamline GSPR authoring and unify resource browsers ([#645](https://github.com/Isthimius/Gondwana/pull/645))
- Improve file workflows, sprite editing, and theme readability ([#650](https://github.com/Isthimius/Gondwana/pull/650))
- Improve authoring UX and workspace responsiveness ([#653](https://github.com/Isthimius/Gondwana/pull/653))
- **[BREAKING]** Add template-backed scene sprite authoring and previews ([#655](https://github.com/Isthimius/Gondwana/pull/655))
- Open source documents from editor trees ([#659](https://github.com/Isthimius/Gondwana/pull/659))
- **[BREAKING]** Remove next-cycle chaining and polish Studio state machine authoring ([#668](https://github.com/Isthimius/Gondwana/pull/668))

## Fixed

- Refine menu and icon sizing ([#608](https://github.com/Isthimius/Gondwana/pull/608))

## Refactoring

- Rename studio projects and namespaces ([#577](https://github.com/Isthimius/Gondwana/pull/577))
- **[BREAKING]** Remove EngineState and legacy snapshot serialization ([#629](https://github.com/Isthimius/Gondwana/pull/629))
- **[BREAKING]** Introduce EngineSerializers facade ([#630](https://github.com/Isthimius/Gondwana/pull/630))
- Harden document editing and history recovery ([#673](https://github.com/Isthimius/Gondwana/pull/673))
- Consolidate document lifecycle and keep GANI Apply responsive ([#674](https://github.com/Isthimius/Gondwana/pull/674))

## Documentation

- Audit nested README accuracy and correct documentation drift ([#552](https://github.com/Isthimius/Gondwana/pull/552))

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
- Support portable reference relocation and atomic persistence ([#455](https://github.com/Isthimius/Gondwana/pull/455))
- Restore saved authoring workspace sessions ([#481](https://github.com/Isthimius/Gondwana/pull/481))
- Open, edit, and safely save packed definitions (Step 3) ([#485](https://github.com/Isthimius/Gondwana/pull/485))
- Embed gondwana branding in winforms tools ([#500](https://github.com/Isthimius/Gondwana/pull/500))
- Add shared selectable themes to editors ([#505](https://github.com/Isthimius/Gondwana/pull/505))
- Share Small / Medium / Large navigation sizing ([#506](https://github.com/Isthimius/Gondwana/pull/506))
- Add dependency explorer and cross-document navigation ([#515](https://github.com/Isthimius/Gondwana/pull/515))
- Add shared undo/redo foundation for GTS and GSCN ([#519](https://github.com/Isthimius/Gondwana/pull/519))
- Group gts region geometry in property inspector ([#520](https://github.com/Isthimius/Gondwana/pull/520))
- Extend shared undo/redo to GANI, GSPR, and GSND ([#521](https://github.com/Isthimius/Gondwana/pull/521))
- Add image metadata and mask color editing ([#538](https://github.com/Isthimius/Gondwana/pull/538))
- Order inspector fields and improve composite editors ([#539](https://github.com/Isthimius/Gondwana/pull/539))

## Fixed

- Resolve packed assets in authoring previews ([#483](https://github.com/Isthimius/Gondwana/pull/483))
- Stabilize packed authentication and integrations ([#487](https://github.com/Isthimius/Gondwana/pull/487))
- Sync zoom selectors with preview magnification ([#502](https://github.com/Isthimius/Gondwana/pull/502))
- Add property-grid help descriptions ([#504](https://github.com/Isthimius/Gondwana/pull/504))
- Correct toolbar dpi scaling and glyph resolution ([#530](https://github.com/Isthimius/Gondwana/pull/530))

## Refactoring

- Group scene, audio, and sprite properties ([#510](https://github.com/Isthimius/Gondwana/pull/510))

## Documentation

- Clarify XML documentation across Gondwana tooling ([#491](https://github.com/Isthimius/Gondwana/pull/491))

# v2.6.1 - October 08, 2026

## Added

- Integrate GAF sources into the GTS editor ([#375](https://github.com/Isthimius/Gondwana/pull/375))
  - Browse, select, preview, and validate images stored in Gondwana `.gaf` / `.zip` asset packages without extracting them.
  - Create GTS definitions directly from packed image entries and persist logical GAF references.
- Add editor-local docking to GTS, GAF, and GANI ([#378](https://github.com/Isthimius/Gondwana/pull/378))
- Compose the standalone WinForms authoring editors ([#383](https://github.com/Isthimius/Gondwana/pull/383))
  - Refactor the tilesheet editor and project-source browser into hostable WinForms controls for future Gondwana Studio composition.
  - Keep DockPanelSuite document/window behavior in thin standalone-app wrappers.
- Persist WinForms docking layouts ([#385](https://github.com/Isthimius/Gondwana/pull/385))

## Fixed

- Restore closed panes in standalone editors ([#382](https://github.com/Isthimius/Gondwana/pull/382))

## Maintenance

- Add formatting and analyzer enforcement ([#398](https://github.com/Isthimius/Gondwana/pull/398))

## Other Changes

- Add xml comments to public and protected memebers

# v2.6.0 - September 17, 2026

## Added

- Add collision adjustment and persistence ([#257](https://github.com/Isthimius/Gondwana/pull/257))
- Add standalone gts editor ([#357](https://github.com/Isthimius/Gondwana/pull/357))
- Add image resize and border controls ([#358](https://github.com/Isthimius/Gondwana/pull/358))

## Maintenance

- Rename tooling projects and files ([#262](https://github.com/Isthimius/Gondwana/pull/262))
