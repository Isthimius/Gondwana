# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-21 10:19:51 UTC.

<!-- generated-changelog-toc:start -->
<details>
<summary>Release ToC</summary>
<ul>
<li>
<details>
<summary><a href="#unreleased">Unreleased</a></summary>
<ul>
<li><a href="#refactoring">Refactoring</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v270---december-20-2026">v2.7.0</a></summary>
<ul>
<li><a href="#refactoring-1">Refactoring</a></li>
<li><a href="#documentation">Documentation</a></li>
<li><a href="#build">Build</a></li>
<li><a href="#maintenance">Maintenance</a></li>
</ul>
</details>
</li>
<li><a href="#v262---november-03-2026">v2.6.2</a></li>
<li>
<details>
<summary><a href="#v261---october-08-2026">v2.6.1</a></summary>
<ul>
<li><a href="#refactoring-2">Refactoring</a></li>
<li><a href="#maintenance-1">Maintenance</a></li>
<li><a href="#other-changes">Other Changes</a></li>
</ul>
</details>
</li>
<li><a href="#v260---september-17-2026">v2.6.0</a></li>
<li>
<details>
<summary><a href="#v260---september-17-2026-1">v2.6.0</a></summary>
<ul>
<li><a href="#added">Added</a></li>
<li><a href="#fixed">Fixed</a></li>
</ul>
</details>
</li>
</ul>
</details>
<!-- generated-changelog-toc:end -->

# [Unreleased]



## Refactoring
- Use engine fixed tile colliders in the Zelda prototype ([#696](https://github.com/Isthimius/Gondwana/pull/696))

# v2.7.0 - December 20, 2026


> **WARNING: This release contains breaking changes.**


## Refactoring
- **[BREAKING]** Remove EngineState and legacy snapshot serialization ([#629](https://github.com/Isthimius/Gondwana/pull/629))



## Documentation
- Audit nested README accuracy and correct documentation drift ([#552](https://github.com/Isthimius/Gondwana/pull/552))



## Build
- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))



## Maintenance
- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))

# v2.6.2 - November 03, 2026

# v2.6.1 - October 08, 2026



## Refactoring
- Decouple gamepad discovery and polling cadence ([#441](https://github.com/Isthimius/Gondwana/pull/441))



## Maintenance
- Add formatting and analyzer enforcement ([#398](https://github.com/Isthimius/Gondwana/pull/398))



## Other Changes
- Add xml comments to public and protected memebers

# v2.6.0 - September 17, 2026

# v2.6.0 - September 17, 2026



## Added
- Add side scroller and zelda prototypes ([#289](https://github.com/Isthimius/Gondwana/pull/289))



## Fixed
- Correct view coordinate conversion on GPU path to address occasional tearing ([#290](https://github.com/Isthimius/Gondwana/pull/290))
