# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-31 17:31:14 UTC.

<!-- generated-changelog-toc:start -->
<details>
<summary>Release ToC</summary>
<ul>
<li>
<details>
<summary><a href="#v280---december-31-2026">v2.8.0</a></summary>
<ul>
<li><a href="#fixed">Fixed</a></li>
<li><a href="#refactoring">Refactoring</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v270---december-20-2026">v2.7.0</a></summary>
<ul>
<li><a href="#added">Added</a></li>
<li><a href="#fixed-1">Fixed</a></li>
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
<li><a href="#added-1">Added</a></li>
<li><a href="#maintenance-1">Maintenance</a></li>
<li><a href="#other-changes">Other Changes</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v260---september-17-2026">v2.6.0</a></summary>
<ul>
<li><a href="#added-2">Added</a></li>
<li><a href="#fixed-2">Fixed</a></li>
<li><a href="#refactoring-1">Refactoring</a></li>
</ul>
</details>
</li>
<li><a href="#v252---july-26-2026">v2.5.2</a></li>
<li>
<details>
<summary><a href="#v251---july-19-2026">v2.5.1</a></summary>
<ul>
<li><a href="#added-3">Added</a></li>
<li><a href="#maintenance-2">Maintenance</a></li>
</ul>
</details>
</li>
<li><a href="#v250---july-09-2026">v2.5.0</a></li>
<li><a href="#v243---june-16-2026">v2.4.3</a></li>
<li>
<details>
<summary><a href="#v242---june-11-2026">v2.4.2</a></summary>
<ul>
<li><a href="#added-4">Added</a></li>
</ul>
</details>
</li>
<li><a href="#v241---june-09-2026">v2.4.1</a></li>
<li><a href="#v240---june-09-2026">v2.4.0</a></li>
<li>
<details>
<summary><a href="#v230---may-20-2026">v2.3.0</a></summary>
<ul>
<li><a href="#added-5">Added</a></li>
<li><a href="#fixed-3">Fixed</a></li>
</ul>
</details>
</li>
</ul>
</details>
<!-- generated-changelog-toc:end -->

# v2.8.0 - December 31, 2026

> **WARNING: This release contains breaking changes.**

## Fixed

- Resolve non-graphics build warnings and reconcile API and health diagnostics ([#714](https://github.com/Isthimius/Gondwana/pull/714))

## Refactoring

- **[BREAKING]** Retire legacy CPS and gamepad APIs and move LoadedContent ([#749](https://github.com/Isthimius/Gondwana/pull/749))

# v2.7.0 - December 20, 2026

## Added

- Add shared breakout demos for desktop and web ([#554](https://github.com/Isthimius/Gondwana/pull/554))

## Fixed

- Update Blazor and Avalonia dependencies and align Windows OpenGL startup ([#693](https://github.com/Isthimius/Gondwana/pull/693))

## Documentation

- Audit nested README accuracy and correct documentation drift ([#552](https://github.com/Isthimius/Gondwana/pull/552))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))

# v2.6.2 - November 03, 2026

# v2.6.1 - October 08, 2026

## Added

- Implement triple buffering and rendering hot path optimizations ([#430](https://github.com/Isthimius/Gondwana/pull/430))
- Expose runtime telemetry and reusable ProfilerWidget diagnostics ([#440](https://github.com/Isthimius/Gondwana/pull/440))

## Maintenance

- Add formatting and analyzer enforcement ([#398](https://github.com/Isthimius/Gondwana/pull/398))

## Other Changes

- Add xml comments to public and protected memebers

# v2.6.0 - September 17, 2026

## Added

- Add guarded api history rebuild and validation ([#325](https://github.com/Isthimius/Gondwana/pull/325))
- Decouple backbuffer resolution from adapter presentation ([#335](https://github.com/Isthimius/Gondwana/pull/335))

## Fixed

- Improve bitmap render adapters ([#291](https://github.com/Isthimius/Gondwana/pull/291))

## Refactoring

- Tighten touch and mouse polling behavior ([#249](https://github.com/Isthimius/Gondwana/pull/249))

# v2.5.2 - July 26, 2026

# v2.5.1 - July 19, 2026

## Added

- Implement widget input handling and routing

## Maintenance

- Standardize README and csproj across projects ([#236](https://github.com/Isthimius/Gondwana/pull/236))

# v2.5.0 - July 09, 2026

# v2.4.3 - June 16, 2026

# v2.4.2 - June 11, 2026

## Added

- Add support for .gts files and tilesheets

# v2.4.1 - June 09, 2026

# v2.4.0 - June 09, 2026

# v2.3.0 - May 20, 2026

## Added
- Introduce the Avalonia rendering adapter and GPU render-surface control
- Add poll-driven touch input with gesture recognition

## Fixed
- Correct render destination handling and dispose per-frame GL render targets
- Make the touch queue thread-safe and clarify adapter disposal ownership
- Correct gesture recognition and touch-event polling behavior
