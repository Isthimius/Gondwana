# Changelog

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
<li><a href="#fixed-3">Fixed</a></li>
<li><a href="#tests">Tests</a></li>
<li><a href="#maintenance-1">Maintenance</a></li>
<li><a href="#other-changes-1">Other Changes</a></li>
</ul>
</details>
</li>
</ul>
</details>
<!-- generated-changelog-toc:end -->

# v2.8.0 - December 31, 2026

## Added

- Share theme-aware message colors across diagnostics, previews and commands ([#723](https://github.com/Isthimius/Gondwana/pull/723))

## Fixed

- Resolve non-graphics build warnings and reconcile API and health diagnostics ([#714](https://github.com/Isthimius/Gondwana/pull/714))

## Refactoring

- Stop inferring scene and animation sources from neighboring files ([#702](https://github.com/Isthimius/Gondwana/pull/702))

# v2.7.0 - December 20, 2026

> **WARNING: This release contains breaking changes.**

## Added

- Add typed resource drag-and-drop foundation ([#561](https://github.com/Isthimius/Gondwana/pull/561))
- Support GTS and GANI resource drag-and-drop ([#562](https://github.com/Isthimius/Gondwana/pull/562))
- Complete cross-editor drag-and-drop for authoring resources ([#563](https://github.com/Isthimius/Gondwana/pull/563))
- Shared source monitoring and loose-save version protection (#465 phase 1) ([#588](https://github.com/Isthimius/Gondwana/pull/588))
- Monitor document sources and resolve conflicts ([#595](https://github.com/Isthimius/Gondwana/pull/595))
- Complete standalone source monitoring and conflict resolution (#465) ([#596](https://github.com/Isthimius/Gondwana/pull/596))
- Refine editor UI, asset previews and document navigation ([#622](https://github.com/Isthimius/Gondwana/pull/622))
- Add shared multimedia asset previews ([#623](https://github.com/Isthimius/Gondwana/pull/623))
- Polish animation editing and resource transfer ([#625](https://github.com/Isthimius/Gondwana/pull/625))
- Enhance scene editing and asset previews ([#628](https://github.com/Isthimius/Gondwana/pull/628))
- Streamline GSPR authoring and unify resource browsers ([#645](https://github.com/Isthimius/Gondwana/pull/645))
- Improve file workflows, sprite editing, and theme readability ([#650](https://github.com/Isthimius/Gondwana/pull/650))
- Improve authoring UX and workspace responsiveness ([#653](https://github.com/Isthimius/Gondwana/pull/653))
- **[BREAKING]** Add template-backed scene sprite authoring and previews ([#655](https://github.com/Isthimius/Gondwana/pull/655))
- Improve scene sprite editing and animation source selection ([#658](https://github.com/Isthimius/Gondwana/pull/658))
- Open source documents from editor trees ([#659](https://github.com/Isthimius/Gondwana/pull/659))
- Add GANI state machines and per-sprite playback ([#664](https://github.com/Isthimius/Gondwana/pull/664))
- Author and preview sprite state machines ([#666](https://github.com/Isthimius/Gondwana/pull/666))
- Convert Godot 3 and 4 sprite animation state machines ([#667](https://github.com/Isthimius/Gondwana/pull/667))
- **[BREAKING]** Remove next-cycle chaining and polish Studio state machine authoring ([#668](https://github.com/Isthimius/Gondwana/pull/668))

## Fixed

- Refine menu and icon sizing ([#608](https://github.com/Isthimius/Gondwana/pull/608))

## Refactoring

- Rename studio projects and namespaces ([#577](https://github.com/Isthimius/Gondwana/pull/577))
- **[BREAKING]** Remove EngineState and legacy snapshot serialization ([#629](https://github.com/Isthimius/Gondwana/pull/629))
- **[BREAKING]** Introduce EngineSerializers facade ([#630](https://github.com/Isthimius/Gondwana/pull/630))
- **[BREAKING]** Share GANI external sources across definitions and polish editor UX ([#661](https://github.com/Isthimius/Gondwana/pull/661))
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
- Show file-type icons on document tabs ([#494](https://github.com/Isthimius/Gondwana/pull/494))
- Show source-sized animation frame thumbnails ([#499](https://github.com/Isthimius/Gondwana/pull/499))
- Embed gondwana branding in winforms tools ([#500](https://github.com/Isthimius/Gondwana/pull/500))
- Add shared selectable themes to editors ([#505](https://github.com/Isthimius/Gondwana/pull/505))
- Share Small / Medium / Large navigation sizing ([#506](https://github.com/Isthimius/Gondwana/pull/506))
- Complete GAF dependency pickers across native editors ([#514](https://github.com/Isthimius/Gondwana/pull/514))
- Add dependency explorer and cross-document navigation ([#515](https://github.com/Isthimius/Gondwana/pull/515))
- Extend shared undo/redo to GANI, GSPR, and GSND ([#521](https://github.com/Isthimius/Gondwana/pull/521))

## Fixed

- Resolve packed assets in authoring previews ([#483](https://github.com/Isthimius/Gondwana/pull/483))
- Stabilize packed authentication and integrations ([#487](https://github.com/Isthimius/Gondwana/pull/487))
- Add property-grid help descriptions ([#504](https://github.com/Isthimius/Gondwana/pull/504))
- Correct toolbar dpi scaling and glyph resolution ([#530](https://github.com/Isthimius/Gondwana/pull/530))

## Documentation

- Clarify XML documentation across Gondwana tooling ([#491](https://github.com/Isthimius/Gondwana/pull/491))

# v2.6.1 - October 08, 2026

## Added

- Add WinForms GANI editor ([#374](https://github.com/Isthimius/Gondwana/pull/374))
  - Standalone dark-themed DockPanelSuite GANI editor.
  - Hostable `AnimationEditorControl` separated from the application shell.
  - New/open/save/save-as and dirty-document workflows.
  - Multi-GTS source browser with lazy region/row/frame expansion.
  - GANI frame append, remove and reorder operations.
  - Animation property editing for key, timing, cycle behavior and next-cycle identity.
  - Live nearest-neighbor animation preview with play, restart, step and zoom controls.
  - Structural validation plus loaded-GTS resolution warnings.
- Add editor-local docking to GTS, GAF, and GANI ([#378](https://github.com/Isthimius/Gondwana/pull/378))
- Persist WinForms docking layouts ([#385](https://github.com/Isthimius/Gondwana/pull/385))
- Add external asset import pipeline for tmx/tsx, Godot assets, Aesprite ([#390](https://github.com/Isthimius/Gondwana/pull/390))

## Fixed

- Restore closed panes in standalone editors ([#382](https://github.com/Isthimius/Gondwana/pull/382))

## Tests

- Cover repeated GTS source selection ([#377](https://github.com/Isthimius/Gondwana/pull/377))

## Maintenance

- Add formatting and analyzer enforcement ([#398](https://github.com/Isthimius/Gondwana/pull/398))

## Other Changes

- Add xml comments to public and protected memebers
