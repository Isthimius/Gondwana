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
<li><a href="#refactoring">Refactoring</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v270---december-20-2026">v2.7.0</a></summary>
<ul>
<li><a href="#added-1">Added</a></li>
<li><a href="#refactoring-1">Refactoring</a></li>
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
<li><a href="#documentation">Documentation</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v261---october-08-2026">v2.6.1</a></summary>
<ul>
<li><a href="#added-3">Added</a></li>
<li><a href="#other-changes">Other Changes</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v260---september-17-2026">v2.6.0</a></summary>
<ul>
<li><a href="#maintenance-1">Maintenance</a></li>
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

## Refactoring

- **[BREAKING]** Require manifest packages for plugin discovery ([#699](https://github.com/Isthimius/Gondwana/pull/699))

# v2.7.0 - December 20, 2026

## Added

- Add studio icon assets ([#546](https://github.com/Isthimius/Gondwana/pull/546))
- Add shared breakout demos for desktop and web ([#554](https://github.com/Isthimius/Gondwana/pull/554))
- Add manifest-based plugin packaging and discovery (#471, phase 1) ([#568](https://github.com/Isthimius/Gondwana/pull/568))
- Add plugin manager UI and activation preferences (#471, phase 2) ([#570](https://github.com/Isthimius/Gondwana/pull/570))
- Add plugin installation, updates, and removal (#471, phase 3) ([#571](https://github.com/Isthimius/Gondwana/pull/571))
- Add CLI process runner and bundled distribution ([#616](https://github.com/Isthimius/Gondwana/pull/616))
- Add dockable CLI command console ([#617](https://github.com/Isthimius/Gondwana/pull/617))
- Add catalog-driven console completion and history ([#618](https://github.com/Isthimius/Gondwana/pull/618))
- Add metadata-driven command builder ([#619](https://github.com/Isthimius/Gondwana/pull/619))
- Integrate command console with document safety and resource actions ([#620](https://github.com/Isthimius/Gondwana/pull/620))
- Harden and polish the command console ([#621](https://github.com/Isthimius/Gondwana/pull/621))
- Add the GVID editor plugin and standalone video tool ([#677](https://github.com/Isthimius/Gondwana/pull/677))

## Refactoring

- Rename studio projects and namespaces ([#577](https://github.com/Isthimius/Gondwana/pull/577))
- Harden document editing and history recovery ([#673](https://github.com/Isthimius/Gondwana/pull/673))
- Consolidate document lifecycle and keep GANI Apply responsive ([#674](https://github.com/Isthimius/Gondwana/pull/674))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))
- Centralize versioning and upgrade NuGet packages ([#605](https://github.com/Isthimius/Gondwana/pull/605))

# v2.6.2 - November 03, 2026

## Added

- Improve document and workspace session handling ([#489](https://github.com/Isthimius/Gondwana/pull/489))
- Color output lines by severity ([#523](https://github.com/Isthimius/Gondwana/pull/523))
- Order inspector fields and improve composite editors ([#539](https://github.com/Isthimius/Gondwana/pull/539))

## Documentation

- Clarify XML documentation across Gondwana tooling ([#491](https://github.com/Isthimius/Gondwana/pull/491))

# v2.6.1 - October 08, 2026

## Added

- Compose the standalone WinForms authoring editors ([#383](https://github.com/Isthimius/Gondwana/pull/383))
  - Retain plugin infrastructure and shell Output state while removing obsolete duplicate editor models and services with the deprecated Avalonia Studio prototype.
- Add Project Diagnostics reference plugin ([#388](https://github.com/Isthimius/Gondwana/pull/388))
  - Resolve shared Studio plugin contract assemblies from the host before private dependencies, preserving interface identity; allow explicit discovery directories for host integration tests.
- Add external asset import pipeline for tmx/tsx, Godot assets, Aesprite ([#390](https://github.com/Isthimius/Gondwana/pull/390))

## Other Changes

- Add xml comments to public and protected memebers

# v2.6.0 - September 17, 2026

## Maintenance

- Rename tooling projects and files ([#262](https://github.com/Isthimius/Gondwana/pull/262))
