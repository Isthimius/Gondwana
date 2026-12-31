# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-31 17:31:28 UTC.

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
<li><a href="#documentation">Documentation</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v261---october-08-2026">v2.6.1</a></summary>
<ul>
<li><a href="#added-3">Added</a></li>
<li><a href="#fixed-3">Fixed</a></li>
<li><a href="#maintenance-1">Maintenance</a></li>
<li><a href="#other-changes-1">Other Changes</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v260---september-17-2026">v2.6.0</a></summary>
<ul>
<li><a href="#added-4">Added</a></li>
<li><a href="#documentation-1">Documentation</a></li>
<li><a href="#maintenance-2">Maintenance</a></li>
</ul>
</details>
</li>
<li><a href="#v252---july-26-2026">v2.5.2</a></li>
<li><a href="#v251---july-19-2026">v2.5.1</a></li>
<li><a href="#v250---july-09-2026">v2.5.0</a></li>
<li><a href="#v243---june-16-2026">v2.4.3</a></li>
<li><a href="#v242---june-11-2026">v2.4.2</a></li>
<li><a href="#v241---june-09-2026">v2.4.1</a></li>
<li><a href="#v240---june-09-2026">v2.4.0</a></li>
<li>
<details>
<summary><a href="#v230---may-20-2026">v2.3.0</a></summary>
<ul>
<li><a href="#documentation-2">Documentation</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v210---april-20-2026">v2.1.0</a></summary>
<ul>
<li><a href="#other-changes-2">Other Changes</a></li>
</ul>
</details>
</li>
</ul>
</details>
<!-- generated-changelog-toc:end -->

# v2.8.0 - December 31, 2026

## Added

- Share theme-aware message colors across diagnostics, previews and commands ([#723](https://github.com/Isthimius/Gondwana/pull/723))
- Add or move loose files into GAFs ([#724](https://github.com/Isthimius/Gondwana/pull/724))
- Add GAF pack workflows and Keepocaplypse ([#741](https://github.com/Isthimius/Gondwana/pull/741))
- Add per-folder GAF packing, unpacking and entry rename ([#743](https://github.com/Isthimius/Gondwana/pull/743))

## Fixed

- Resolve non-graphics build warnings and reconcile API and health diagnostics ([#714](https://github.com/Isthimius/Gondwana/pull/714))
- Clarify GAF deletion, size Cancel correctly and color importer diagnostics ([#722](https://github.com/Isthimius/Gondwana/pull/722))

# v2.7.0 - December 20, 2026

> **WARNING: This release contains breaking changes.**

## Added

- Complete standalone source monitoring and conflict resolution (#465) ([#596](https://github.com/Isthimius/Gondwana/pull/596))
- Refine editor UI, asset previews and document navigation ([#622](https://github.com/Isthimius/Gondwana/pull/622))
- Add shared multimedia asset previews ([#623](https://github.com/Isthimius/Gondwana/pull/623))
- Improve file workflows, sprite editing, and theme readability ([#650](https://github.com/Isthimius/Gondwana/pull/650))
- Improve authoring UX and workspace responsiveness ([#653](https://github.com/Isthimius/Gondwana/pull/653))
- Improve scene sprite editing and animation source selection ([#658](https://github.com/Isthimius/Gondwana/pull/658))
- Add scene collision editors and improve inspectors and dependency browsing ([#662](https://github.com/Isthimius/Gondwana/pull/662))
- **[BREAKING]** Remove next-cycle chaining and polish Studio state machine authoring ([#668](https://github.com/Isthimius/Gondwana/pull/668))
- Integrate GVID with GAF and Working Directory and check changelog registration ([#678](https://github.com/Isthimius/Gondwana/pull/678))

## Fixed

- Refine menu and icon sizing ([#608](https://github.com/Isthimius/Gondwana/pull/608))

## Refactoring

- Rename studio projects and namespaces ([#577](https://github.com/Isthimius/Gondwana/pull/577))
- **[BREAKING]** Remove EngineState and legacy snapshot serialization ([#629](https://github.com/Isthimius/Gondwana/pull/629))
- **[BREAKING]** Consolidate runtime registry ownership into managers ([#632](https://github.com/Isthimius/Gondwana/pull/632))
- **[BREAKING]** Remove the GAF cursor asset type ([#660](https://github.com/Isthimius/Gondwana/pull/660))
- Harden document editing and history recovery ([#673](https://github.com/Isthimius/Gondwana/pull/673))
- Consolidate document lifecycle and keep GANI Apply responsive ([#674](https://github.com/Isthimius/Gondwana/pull/674))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))
- Centralize versioning and upgrade NuGet packages ([#605](https://github.com/Isthimius/Gondwana/pull/605))

## Other Changes

- Prepare Oxygen icon assets and attribution infrastructure ([#603](https://github.com/Isthimius/Gondwana/pull/603))

# v2.6.2 - November 03, 2026

## Added

- Add semantic asset imports and packing support ([#459](https://github.com/Isthimius/Gondwana/pull/459))
- Add reference-aware asset moves and renames ([#460](https://github.com/Isthimius/Gondwana/pull/460))
- Add reference-aware asset deletion ([#461](https://github.com/Isthimius/Gondwana/pull/461))
- Restore saved authoring workspace sessions ([#481](https://github.com/Isthimius/Gondwana/pull/481))
- Open, edit, and safely save packed definitions (Step 3) ([#485](https://github.com/Isthimius/Gondwana/pull/485))
- Embed gondwana branding in winforms tools ([#500](https://github.com/Isthimius/Gondwana/pull/500))
- Add shared selectable themes to editors ([#505](https://github.com/Isthimius/Gondwana/pull/505))
- Share Small / Medium / Large navigation sizing ([#506](https://github.com/Isthimius/Gondwana/pull/506))
- Complete shared undo/redo with GAF history ([#524](https://github.com/Isthimius/Gondwana/pull/524))

## Fixed

- Stabilize packed authentication and integrations ([#487](https://github.com/Isthimius/Gondwana/pull/487))
- Correct toolbar dpi scaling and glyph resolution ([#530](https://github.com/Isthimius/Gondwana/pull/530))

## Refactoring

- Consolidate asset tooling workflows and docs ([#462](https://github.com/Isthimius/Gondwana/pull/462))

## Documentation

- Clarify XML documentation across Gondwana tooling ([#491](https://github.com/Isthimius/Gondwana/pull/491))

# v2.6.1 - October 08, 2026

## Added

- Modernize Assets editor workspace ([#370](https://github.com/Isthimius/Gondwana/pull/370))
- Integrate GAF sources into the GTS editor ([#375](https://github.com/Isthimius/Gondwana/pull/375))
- Add editor-local docking to GTS, GAF, and GANI ([#378](https://github.com/Isthimius/Gondwana/pull/378))
- Compose the standalone WinForms authoring editors ([#383](https://github.com/Isthimius/Gondwana/pull/383))
  - Expose dirty/change notifications and host-routed saves; support path-adopting SaveTo with encryption and explicit package ownership for Studio.
  - Refactor the asset editor and workspace browser into hostable WinForms controls for reuse by Gondwana Studio.
  - Keep DockPanelSuite document/window ownership in the standalone application shell.
- Persist WinForms docking layouts ([#385](https://github.com/Isthimius/Gondwana/pull/385))

## Fixed

- Restore closed panes in standalone editors ([#382](https://github.com/Isthimius/Gondwana/pull/382))

## Maintenance

- Add formatting and analyzer enforcement ([#398](https://github.com/Isthimius/Gondwana/pull/398))

## Other Changes

- Add xml comments to public and protected memebers

# v2.6.0 - September 17, 2026

## Added

- Add guarded api history rebuild and validation ([#325](https://github.com/Isthimius/Gondwana/pull/325))

## Documentation

- Expand Assets WinForms tooling README ([#364](https://github.com/Isthimius/Gondwana/pull/364))

## Maintenance

- Rename tooling projects and files ([#262](https://github.com/Isthimius/Gondwana/pull/262))

# v2.5.2 - July 26, 2026

# v2.5.1 - July 19, 2026

# v2.5.0 - July 09, 2026

# v2.4.3 - June 16, 2026

# v2.4.2 - June 11, 2026

# v2.4.1 - June 09, 2026

# v2.4.0 - June 09, 2026

# v2.3.0 - May 20, 2026

## Documentation
- Update the README for the current installation guidance and SVG asset support

# v2.1.0 - April 20, 2026

## Other Changes
- Moving Gondwana.Assets.WinForms to actual new directory
- Per project README files
