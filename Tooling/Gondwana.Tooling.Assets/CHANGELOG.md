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
<li><a href="#feat">Feat</a></li>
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
- Add typed resource drag-and-drop foundation ([#561](https://github.com/Isthimius/Gondwana/pull/561))
- Support GTS and GANI resource drag-and-drop ([#562](https://github.com/Isthimius/Gondwana/pull/562))
- Complete cross-editor drag-and-drop for authoring resources ([#563](https://github.com/Isthimius/Gondwana/pull/563))
- Add visual sprite placement and editing ([#564](https://github.com/Isthimius/Gondwana/pull/564))
- Add project-wide content diagnostics ([#614](https://github.com/Isthimius/Gondwana/pull/614))
- Refine editor UI, asset previews and document navigation ([#622](https://github.com/Isthimius/Gondwana/pull/622))
- Add shared multimedia asset previews ([#623](https://github.com/Isthimius/Gondwana/pull/623))
- Improve dependency explorer drag-and-drop and archive discovery ([#651](https://github.com/Isthimius/Gondwana/pull/651))
- Improve authoring UX and workspace responsiveness ([#653](https://github.com/Isthimius/Gondwana/pull/653))
- Improve scene sprite editing and animation source selection ([#658](https://github.com/Isthimius/Gondwana/pull/658))
- Open source documents from editor trees ([#659](https://github.com/Isthimius/Gondwana/pull/659))
- Add scene collision editors and improve inspectors and dependency browsing ([#662](https://github.com/Isthimius/Gondwana/pull/662))
- Persist sprite state bindings and placement overrides ([#665](https://github.com/Isthimius/Gondwana/pull/665))
- Author and preview sprite state machines ([#666](https://github.com/Isthimius/Gondwana/pull/666))
- **[BREAKING]** Remove next-cycle chaining and polish Studio state machine authoring ([#668](https://github.com/Isthimius/Gondwana/pull/668))
- Add the GVID editor plugin and standalone video tool ([#677](https://github.com/Isthimius/Gondwana/pull/677))



## Fixed
- Prevent redundant asset reloads during scene edits ([#611](https://github.com/Isthimius/Gondwana/pull/611))
- Support multi-source GSCN drops and persistent scene tile IDs ([#670](https://github.com/Isthimius/Gondwana/pull/670))



## Refactoring
- **[BREAKING]** Introduce EngineSerializers facade ([#630](https://github.com/Isthimius/Gondwana/pull/630))
- **[BREAKING]** Remove the GAF cursor asset type ([#660](https://github.com/Isthimius/Gondwana/pull/660))
- **[BREAKING]** Share GANI external sources across definitions and polish editor UX ([#661](https://github.com/Isthimius/Gondwana/pull/661))
- Harden document editing and history recovery ([#673](https://github.com/Isthimius/Gondwana/pull/673))
- Consolidate document lifecycle and keep GANI Apply responsive ([#674](https://github.com/Isthimius/Gondwana/pull/674))



## Build
- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))



## Maintenance
- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))
- Centralize versioning and upgrade NuGet packages ([#605](https://github.com/Isthimius/Gondwana/pull/605))



## Feat
- **[BREAKING]** Add template-backed scene sprite authoring and previews ([#655](https://github.com/Isthimius/Gondwana/pull/655))



## Refactor
- **[BREAKING]** Separate sprite definitions from scene placements ([#644](https://github.com/Isthimius/Gondwana/pull/644))
