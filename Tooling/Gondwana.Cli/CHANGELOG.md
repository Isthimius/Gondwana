# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-31 17:31:27 UTC.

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
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v261---october-08-2026">v2.6.1</a></summary>
<ul>
<li><a href="#added-3">Added</a></li>
<li><a href="#fixed-3">Fixed</a></li>
<li><a href="#refactoring-2">Refactoring</a></li>
<li><a href="#maintenance-2">Maintenance</a></li>
<li><a href="#other-changes">Other Changes</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v260---september-17-2026">v2.6.0</a></summary>
<ul>
<li><a href="#added-4">Added</a></li>
<li><a href="#refactoring-3">Refactoring</a></li>
</ul>
</details>
</li>
<li><a href="#v252---july-26-2026">v2.5.2</a></li>
<li>
<details>
<summary><a href="#v251---july-19-2026">v2.5.1</a></summary>
<ul>
<li><a href="#maintenance-3">Maintenance</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v250---july-09-2026">v2.5.0</a></summary>
<ul>
<li><a href="#added-5">Added</a></li>
<li><a href="#fixed-4">Fixed</a></li>
<li><a href="#refactoring-4">Refactoring</a></li>
<li><a href="#maintenance-4">Maintenance</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v243---june-16-2026">v2.4.3</a></summary>
<ul>
<li><a href="#fixed-5">Fixed</a></li>
</ul>
</details>
</li>
<li><a href="#v242---june-11-2026">v2.4.2</a></li>
<li><a href="#v241---june-09-2026">v2.4.1</a></li>
<li>
<details>
<summary><a href="#v240---june-09-2026">v2.4.0</a></summary>
<ul>
<li><a href="#fixed-6">Fixed</a></li>
<li><a href="#other-changes-1">Other Changes</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v230---may-20-2026">v2.3.0</a></summary>
<ul>
<li><a href="#added-6">Added</a></li>
<li><a href="#changed">Changed</a></li>
<li><a href="#fixed-7">Fixed</a></li>
</ul>
</details>
</li>
</ul>
</details>
<!-- generated-changelog-toc:end -->

# v2.8.0 - December 31, 2026

## Added

- Generate a shared game and starter scene, then add hosts with the CLI ([#716](https://github.com/Isthimius/Gondwana/pull/716))
- Create multiple game hosts with gondwana new ([#718](https://github.com/Isthimius/Gondwana/pull/718))
- Add GAF pack workflows and Keepocaplypse ([#741](https://github.com/Isthimius/Gondwana/pull/741))
- Add scene profiles, sprite defaults and Studio previews ([#748](https://github.com/Isthimius/Gondwana/pull/748))

## Fixed

- Resolve non-graphics build warnings and reconcile API and health diagnostics ([#714](https://github.com/Isthimius/Gondwana/pull/714))

## Maintenance

- Clean up compiler, analyzer and CLI packaging warnings ([#707](https://github.com/Isthimius/Gondwana/pull/707))

# v2.7.0 - December 20, 2026

> **WARNING: This release contains breaking changes.**

## Added

- Expose external asset importers ([#610](https://github.com/Isthimius/Gondwana/pull/610))
- Add individual asset management and reference inspection ([#612](https://github.com/Isthimius/Gondwana/pull/612))
- Inspect and validate native definition documents ([#613](https://github.com/Isthimius/Gondwana/pull/613))
- Add project-wide content diagnostics ([#614](https://github.com/Isthimius/Gondwana/pull/614))
- Add machine-readable command catalog ([#615](https://github.com/Isthimius/Gondwana/pull/615))
- Add dockable CLI command console ([#617](https://github.com/Isthimius/Gondwana/pull/617))
- Add catalog-driven console completion and history ([#618](https://github.com/Isthimius/Gondwana/pull/618))
- Integrate command console with document safety and resource actions ([#620](https://github.com/Isthimius/Gondwana/pull/620))
- Harden and polish the command console ([#621](https://github.com/Isthimius/Gondwana/pull/621))
- Refine editor UI, asset previews and document navigation ([#622](https://github.com/Isthimius/Gondwana/pull/622))
- Improve dependency explorer drag-and-drop and archive discovery ([#651](https://github.com/Isthimius/Gondwana/pull/651))
- Improve scene sprite editing and animation source selection ([#658](https://github.com/Isthimius/Gondwana/pull/658))
- Persist sprite state bindings and placement overrides ([#665](https://github.com/Isthimius/Gondwana/pull/665))
- Convert Godot 3 and 4 sprite animation state machines ([#667](https://github.com/Isthimius/Gondwana/pull/667))
- **[BREAKING]** Remove next-cycle chaining and polish Studio state machine authoring ([#668](https://github.com/Isthimius/Gondwana/pull/668))
- Integrate GVID with GAF and Working Directory and check changelog registration ([#678](https://github.com/Isthimius/Gondwana/pull/678))

## Fixed

- Pin NuGet versions and document the Gondwana 2.7.0 upgrade ([#692](https://github.com/Isthimius/Gondwana/pull/692))

## Refactoring

- Rename studio projects and namespaces ([#577](https://github.com/Isthimius/Gondwana/pull/577))
- **[BREAKING]** Introduce EngineSerializers facade ([#630](https://github.com/Isthimius/Gondwana/pull/630))
- **[BREAKING]** Separate sprite definitions from scene placements ([#644](https://github.com/Isthimius/Gondwana/pull/644))
- **[BREAKING]** Remove the GAF cursor asset type ([#660](https://github.com/Isthimius/Gondwana/pull/660))
- **[BREAKING]** Share GANI external sources across definitions and polish editor UX ([#661](https://github.com/Isthimius/Gondwana/pull/661))

## Documentation

- Audit nested README accuracy and correct documentation drift ([#552](https://github.com/Isthimius/Gondwana/pull/552))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))

# v2.6.2 - November 03, 2026

## Added

- Generalize Spot responsive sizing and template startup experience ([#447](https://github.com/Isthimius/Gondwana/pull/447))
- Support multiple definitions per asset file ([#452](https://github.com/Isthimius/Gondwana/pull/452))
- Pack semantic dependencies in native definitions ([#456](https://github.com/Isthimius/Gondwana/pull/456))
- Add semantic asset unpack and selective export ([#458](https://github.com/Isthimius/Gondwana/pull/458))
- Add semantic asset imports and packing support ([#459](https://github.com/Isthimius/Gondwana/pull/459))
- Add reference-aware asset moves and renames ([#460](https://github.com/Isthimius/Gondwana/pull/460))
- Add reference-aware asset deletion ([#461](https://github.com/Isthimius/Gondwana/pull/461))
- Add prerelease and exact-version template installation ([#537](https://github.com/Isthimius/Gondwana/pull/537))
- Show installed version in template listing ([#540](https://github.com/Isthimius/Gondwana/pull/540))
- Preflight blazor scaffolding prerequisites ([#541](https://github.com/Isthimius/Gondwana/pull/541))

## Fixed

- Improve Butler authentication guidance for itch deployments ([#446](https://github.com/Isthimius/Gondwana/pull/446))
- Validate .NET 10 Blazor templates with clean NuGet consumers ([#534](https://github.com/Isthimius/Gondwana/pull/534))

## Refactoring

- Consolidate asset tooling workflows and docs ([#462](https://github.com/Isthimius/Gondwana/pull/462))

# v2.6.1 - October 08, 2026

## Added

- Add optional draggable VideoWidget bridge ([#397](https://github.com/Isthimius/Gondwana/pull/397))

## Fixed

- Stabilize native playback and GAF integration ([#391](https://github.com/Isthimius/Gondwana/pull/391))

## Refactoring

- Share game core and rebuild Blazor host ([#407](https://github.com/Isthimius/Gondwana/pull/407))

## Maintenance

- Add formatting and analyzer enforcement ([#398](https://github.com/Isthimius/Gondwana/pull/398))

## Other Changes

- Add xml comments to public and protected memebers

# v2.6.0 - September 17, 2026

## Added

- Add WebGL GPU rendering path ([#307](https://github.com/Isthimius/Gondwana/pull/307))
- Align blazor tooling with webgl workflow ([#311](https://github.com/Isthimius/Gondwana/pull/311))
- Add guarded api history rebuild and validation ([#325](https://github.com/Isthimius/Gondwana/pull/325))
- Add project health, package management, asset validation, and serving ([#332](https://github.com/Isthimius/Gondwana/pull/332))

## Refactoring

- Unify blazor detection, workload checks, and return values ([#250](https://github.com/Isthimius/Gondwana/pull/250))
- Separate portable contracts from platform backends ([#352](https://github.com/Isthimius/Gondwana/pull/352))

# v2.5.2 - July 26, 2026

# v2.5.1 - July 19, 2026

## Maintenance

- Standardize README and csproj across projects ([#236](https://github.com/Isthimius/Gondwana/pull/236))

# v2.5.0 - July 09, 2026

## Added

- Add Spot.Blazor WebAssembly demo
- Gondwana run blazor auto-launches the browser when the dev server is ready
- Enhance blazor deploy with destination mirrors

## Fixed

- Handle .slnx solutions created by .NET 9+ SDK
- Gondwana new always creates .sln (not .slnx) regardless of SDK version

## Refactoring

- Clean up blazor template and README

## Maintenance

- Clean up Blazor-only WebAssembly references ([#232](https://github.com/Isthimius/Gondwana/pull/232))

# v2.4.3 - June 16, 2026

## Fixed

- Fix browser run serving directory listing instead of game
- Restore SpotAvalonia desktop splash and about dialog

# v2.4.2 - June 11, 2026

# v2.4.1 - June 09, 2026

# v2.4.0 - June 09, 2026

## Fixed

- Locate correct index.html serve root for gondwana run
- Handle index under wwwroot in run serve

## Other Changes

- Fix `gondwana publish` desktop argument handling (`MSB1001 --project`) and align docs
- Automate butler installation via itch.io broth CDN
- Debugging gondwana doctor error
- Improve `gondwana doctor` dependency reporting for LibVLC and Gondwana Templates
- Align generated GameHost filename with derived host class name

# v2.3.0 - May 20, 2026

## Added
- Introduce Gondwana CLI as a .NET global tool with doctor, project scaffolding, template, asset, and project-information commands
- Add WinForms, Avalonia, and Blazor scaffolding with selectable backbuffers
- Add commands for running and publishing Blazor projects and deploying builds, including itch.io deployment
- Add single-file desktop publishing
- Add asset-pack overwrite/append modes, password-based encryption, and optional loader generation
- Add `gondwana help`, the top-level `gondwana pack` shorthand, and `gondwana doctor --fix`
- Expand doctor checks to cover Git, Nerdbank.GitVersioning, Gondwana CLI, templates, SkiaSharp, VLC, and browser workloads

## Changed
- Reuse an existing solution when scaffolding projects, or create a holding solution when none exists
- Report generated project, solution, and publish-output locations

## Fixed
- Harden asset command argument handling, path traversal checks, identifier generation, and process exit-code handling
- Correct template and dependency detection across Windows and non-Windows hosts
- Correct Blazor run/publish output handling and tighten deployment validation
- Improve project-file and solution discovery
- Refresh `PATH` correctly after dependency installation and correct the git-cliff package identifier
