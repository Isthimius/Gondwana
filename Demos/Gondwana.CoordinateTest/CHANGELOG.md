# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-31 17:31:20 UTC.

<!-- generated-changelog-toc:start -->
<details>
<summary>Release ToC</summary>
<ul>
<li>
<details>
<summary><a href="#v280---december-31-2026">v2.8.0</a></summary>
<ul>
<li><a href="#fixed">Fixed</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v270---december-20-2026">v2.7.0</a></summary>
<ul>
<li><a href="#refactoring">Refactoring</a></li>
<li><a href="#build">Build</a></li>
<li><a href="#maintenance">Maintenance</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v261---october-08-2026">v2.6.1</a></summary>
<ul>
<li><a href="#added">Added</a></li>
<li><a href="#maintenance-1">Maintenance</a></li>
<li><a href="#other-changes">Other Changes</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v260---september-17-2026">v2.6.0</a></summary>
<ul>
<li><a href="#added-1">Added</a></li>
<li><a href="#fixed-1">Fixed</a></li>
</ul>
</details>
</li>
</ul>
</details>
<!-- generated-changelog-toc:end -->

# v2.8.0 - December 31, 2026

## Fixed

- Resolve non-graphics build warnings and reconcile API and health diagnostics ([#714](https://github.com/Isthimius/Gondwana/pull/714))

# v2.7.0 - December 20, 2026

> **WARNING: This release contains breaking changes.**

## Refactoring

- **[BREAKING]** Remove EngineState and legacy snapshot serialization ([#629](https://github.com/Isthimius/Gondwana/pull/629))
- **[BREAKING]** Encapsulate mutable runtime collections ([#631](https://github.com/Isthimius/Gondwana/pull/631))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))

# v2.6.1 - October 08, 2026

## Added

- Expose runtime telemetry and reusable ProfilerWidget diagnostics ([#440](https://github.com/Isthimius/Gondwana/pull/440))

## Maintenance

- Add formatting and analyzer enforcement ([#398](https://github.com/Isthimius/Gondwana/pull/398))

## Other Changes

- Add xml comments to public and protected memebers

# v2.6.0 - September 17, 2026

## Added

- Add oblique left coordinate system ([#256](https://github.com/Isthimius/Gondwana/pull/256))
- Implement SceneLayer wrapping ([#359](https://github.com/Isthimius/Gondwana/pull/359))

## Fixed

- Fix hex partial coordinate movement bug ([#251](https://github.com/Isthimius/Gondwana/pull/251))
