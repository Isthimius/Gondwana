# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-31 17:31:29 UTC.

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
<li><a href="#documentation">Documentation</a></li>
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
<li><a href="#documentation-1">Documentation</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v261---october-08-2026">v2.6.1</a></summary>
<ul>
<li><a href="#added-3">Added</a></li>
<li><a href="#documentation-2">Documentation</a></li>
<li><a href="#maintenance-1">Maintenance</a></li>
<li><a href="#other-changes-1">Other Changes</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v260---september-17-2026">v2.6.0</a></summary>
<ul>
<li><a href="#fixed-3">Fixed</a></li>
<li><a href="#maintenance-2">Maintenance</a></li>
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
- Add or move loose files into GAFs ([#724](https://github.com/Isthimius/Gondwana/pull/724))
- Add GAF pack workflows and Keepocaplypse ([#741](https://github.com/Isthimius/Gondwana/pull/741))
- Add per-folder GAF packing, unpacking and entry rename ([#743](https://github.com/Isthimius/Gondwana/pull/743))
- Add weighted A* pathfinding for scene layers and grids ([#744](https://github.com/Isthimius/Gondwana/pull/744))
- Add scene profiles, sprite defaults and Studio previews ([#748](https://github.com/Isthimius/Gondwana/pull/748))

## Fixed

- Resolve non-graphics build warnings and reconcile API and health diagnostics ([#714](https://github.com/Isthimius/Gondwana/pull/714))
- Clarify GAF deletion, size Cancel correctly and color importer diagnostics ([#722](https://github.com/Isthimius/Gondwana/pull/722))

## Refactoring

- **[BREAKING]** Require manifest packages for plugin discovery ([#699](https://github.com/Isthimius/Gondwana/pull/699))
- Use current application settings and workspace sessions ([#698](https://github.com/Isthimius/Gondwana/pull/698))

# v2.7.0 - December 20, 2026

> **WARNING: This release contains breaking changes.**

## Added

- Add studio icon assets ([#546](https://github.com/Isthimius/Gondwana/pull/546))
- Add shared breakout demos for desktop and web ([#554](https://github.com/Isthimius/Gondwana/pull/554))
- Embedded icons and GTS rename dialogs ([#556](https://github.com/Isthimius/Gondwana/pull/556))
- Complete cross-editor drag-and-drop for authoring resources ([#563](https://github.com/Isthimius/Gondwana/pull/563))
- Add visual sprite placement and editing ([#564](https://github.com/Isthimius/Gondwana/pull/564))
- Add manifest-based plugin packaging and discovery (#471, phase 1) ([#568](https://github.com/Isthimius/Gondwana/pull/568))
- Add plugin manager UI and activation preferences (#471, phase 2) ([#570](https://github.com/Isthimius/Gondwana/pull/570))
- Add plugin installation, updates, and removal (#471, phase 3) ([#571](https://github.com/Isthimius/Gondwana/pull/571))
- Monitor document sources and resolve conflicts ([#595](https://github.com/Isthimius/Gondwana/pull/595))
- Complete standalone source monitoring and conflict resolution (#465) ([#596](https://github.com/Isthimius/Gondwana/pull/596))
- Add CLI process runner and bundled distribution ([#616](https://github.com/Isthimius/Gondwana/pull/616))
- Add dockable CLI command console ([#617](https://github.com/Isthimius/Gondwana/pull/617))
- Add catalog-driven console completion and history ([#618](https://github.com/Isthimius/Gondwana/pull/618))
- Add metadata-driven command builder ([#619](https://github.com/Isthimius/Gondwana/pull/619))
- Integrate command console with document safety and resource actions ([#620](https://github.com/Isthimius/Gondwana/pull/620))
- Harden and polish the command console ([#621](https://github.com/Isthimius/Gondwana/pull/621))
- Refine editor UI, asset previews and document navigation ([#622](https://github.com/Isthimius/Gondwana/pull/622))
- Add shared multimedia asset previews ([#623](https://github.com/Isthimius/Gondwana/pull/623))
- Streamline GSPR authoring and unify resource browsers ([#645](https://github.com/Isthimius/Gondwana/pull/645))
- Improve file workflows, sprite editing, and theme readability ([#650](https://github.com/Isthimius/Gondwana/pull/650))
- Improve dependency explorer drag-and-drop and archive discovery ([#651](https://github.com/Isthimius/Gondwana/pull/651))
- Improve authoring UX and workspace responsiveness ([#653](https://github.com/Isthimius/Gondwana/pull/653))
- **[BREAKING]** Add template-backed scene sprite authoring and previews ([#655](https://github.com/Isthimius/Gondwana/pull/655))
- Improve scene sprite editing and animation source selection ([#658](https://github.com/Isthimius/Gondwana/pull/658))
- Open source documents from editor trees ([#659](https://github.com/Isthimius/Gondwana/pull/659))
- Add scene collision editors and improve inspectors and dependency browsing ([#662](https://github.com/Isthimius/Gondwana/pull/662))
- **[BREAKING]** Remove next-cycle chaining and polish Studio state machine authoring ([#668](https://github.com/Isthimius/Gondwana/pull/668))
- Let document plugins monitor and reload preview sources ([#675](https://github.com/Isthimius/Gondwana/pull/675))
- Integrate GVID with GAF and Working Directory and check changelog registration ([#678](https://github.com/Isthimius/Gondwana/pull/678))

## Fixed

- Refine menu and icon sizing ([#608](https://github.com/Isthimius/Gondwana/pull/608))
- Prevent redundant asset reloads during scene edits ([#611](https://github.com/Isthimius/Gondwana/pull/611))
- Support multi-source GSCN drops and persistent scene tile IDs ([#670](https://github.com/Isthimius/Gondwana/pull/670))
- Pin NuGet versions and document the Gondwana 2.7.0 upgrade ([#692](https://github.com/Isthimius/Gondwana/pull/692))

## Refactoring

- Rename studio projects and namespaces ([#577](https://github.com/Isthimius/Gondwana/pull/577))
- **[BREAKING]** Separate sprite definitions from scene placements ([#644](https://github.com/Isthimius/Gondwana/pull/644))
- **[BREAKING]** Share GANI external sources across definitions and polish editor UX ([#661](https://github.com/Isthimius/Gondwana/pull/661))
- Harden document editing and history recovery ([#673](https://github.com/Isthimius/Gondwana/pull/673))
- Consolidate document lifecycle and keep GANI Apply responsive ([#674](https://github.com/Isthimius/Gondwana/pull/674))

## Documentation

- Streamline the Studio WinForms README ([#567](https://github.com/Isthimius/Gondwana/pull/567))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))
- Centralize versioning and upgrade NuGet packages ([#605](https://github.com/Isthimius/Gondwana/pull/605))

## Other Changes

- Prepare Oxygen icon assets and attribution infrastructure ([#603](https://github.com/Isthimius/Gondwana/pull/603))

# v2.6.2 - November 03, 2026

## Added

- Add reference-aware asset moves and renames ([#460](https://github.com/Isthimius/Gondwana/pull/460))
- Add reference-aware asset deletion ([#461](https://github.com/Isthimius/Gondwana/pull/461))
- Group working-directory files and add context menus ([#477](https://github.com/Isthimius/Gondwana/pull/477))
- Display packed assets in Working Directory (Step 1) ([#480](https://github.com/Isthimius/Gondwana/pull/480))
- Restore saved authoring workspace sessions ([#481](https://github.com/Isthimius/Gondwana/pull/481))
- Open, edit, and safely save packed definitions (Step 3) ([#485](https://github.com/Isthimius/Gondwana/pull/485))
- Improve document and workspace session handling ([#489](https://github.com/Isthimius/Gondwana/pull/489))
- Group packed assets and persist icon sizing ([#493](https://github.com/Isthimius/Gondwana/pull/493))
- Show file-type icons on document tabs ([#494](https://github.com/Isthimius/Gondwana/pull/494))
- Select active document in working directory tree ([#496](https://github.com/Isthimius/Gondwana/pull/496))
- Embed gondwana branding in winforms tools ([#500](https://github.com/Isthimius/Gondwana/pull/500))
- Add shared selectable themes to editors ([#505](https://github.com/Isthimius/Gondwana/pull/505))
- Share Small / Medium / Large navigation sizing ([#506](https://github.com/Isthimius/Gondwana/pull/506))
- Add global command toolbar with Save All and validation ([#507](https://github.com/Isthimius/Gondwana/pull/507))
- Complete GAF dependency pickers across native editors ([#514](https://github.com/Isthimius/Gondwana/pull/514))
- Add dependency explorer and cross-document navigation ([#515](https://github.com/Isthimius/Gondwana/pull/515))
- Add type-folder document creation ([#518](https://github.com/Isthimius/Gondwana/pull/518))
- Add shared undo/redo foundation for GTS and GSCN ([#519](https://github.com/Isthimius/Gondwana/pull/519))
- Extend shared undo/redo to GANI, GSPR, and GSND ([#521](https://github.com/Isthimius/Gondwana/pull/521))
- Color output lines by severity ([#523](https://github.com/Isthimius/Gondwana/pull/523))
- Complete shared undo/redo with GAF history ([#524](https://github.com/Isthimius/Gondwana/pull/524))

## Fixed

- Resolve packed assets in authoring previews ([#483](https://github.com/Isthimius/Gondwana/pull/483))
- Stabilize packed authentication and integrations ([#487](https://github.com/Isthimius/Gondwana/pull/487))
- 48px toolbar buttons with hover tooltips ([#508](https://github.com/Isthimius/Gondwana/pull/508))
- Make dependency query scope an explicit reversible toggle ([#516](https://github.com/Isthimius/Gondwana/pull/516))
- Size dependency summary for wrapped text ([#522](https://github.com/Isthimius/Gondwana/pull/522))
- Correct toolbar dpi scaling and glyph resolution ([#530](https://github.com/Isthimius/Gondwana/pull/530))

## Documentation

- Clarify XML documentation across Gondwana tooling ([#491](https://github.com/Isthimius/Gondwana/pull/491))

# v2.6.1 - October 08, 2026

## Added

- Compose the standalone WinForms authoring editors ([#383](https://github.com/Isthimius/Gondwana/pull/383))
  - Host the real GAF/GTS/GANI/GSND/GSCN editor controls as individual Studio documents with editor-local docking.
  - Add combined file commands, lazy working-directory browsing, dirty/close handling, Save As path tracking, and View pane recovery.
  - Remove duplicate Studio editors and the deprecated Avalonia Studio prototype; retain shell/plugin infrastructure.
  - Add Windows composition tests covering nested ownership, saving, cancellation, encrypted assets, and disposal.
- Persist WinForms docking layouts ([#385](https://github.com/Isthimius/Gondwana/pull/385))
- Add GSPR sprite definitions and shared authoring tools ([#386](https://github.com/Isthimius/Gondwana/pull/386))
- Add Project Diagnostics reference plugin ([#388](https://github.com/Isthimius/Gondwana/pull/388))
  - Support the optional Project Diagnostics reference plugin, including real discovery, lifecycle and docking integration tests; share the WinForms plugin contract with external load contexts.
- Add external asset import pipeline for tmx/tsx, Godot assets, Aesprite ([#390](https://github.com/Isthimius/Gondwana/pull/390))
- Persist and restore the project folder within Gondwana Studio ([#415](https://github.com/Isthimius/Gondwana/pull/415))
- Support Godot 3 TileSet resources ([#416](https://github.com/Isthimius/Gondwana/pull/416))
- Add standalone runtime Scene Viewer to Studio ([#428](https://github.com/Isthimius/Gondwana/pull/428))

## Documentation

- Credit DockPanel Suite creator ([#412](https://github.com/Isthimius/Gondwana/pull/412))

## Maintenance

- Add formatting and analyzer enforcement ([#398](https://github.com/Isthimius/Gondwana/pull/398))

## Other Changes

- Add xml comments to public and protected memebers

# v2.6.0 - September 17, 2026

## Fixed

- Improve dark theme handling in Gondwana.Studio.WinForms ([#254](https://github.com/Isthimius/Gondwana/pull/254))

## Maintenance

- Rename tooling projects and files ([#262](https://github.com/Isthimius/Gondwana/pull/262))
