# Changelog

Slider.Blazor

As of: 2026-12-31 17:31:24 UTC.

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
<li><a href="#maintenance">Maintenance</a></li>
</ul>
</details>
</li>
</ul>
</details>
<!-- generated-changelog-toc:end -->

# v2.8.0 - December 31, 2026

## Added

- Generate a shared game and starter scene, then add hosts with the CLI ([#716](https://github.com/Isthimius/Gondwana/pull/716))

## Fixed

- Resolve non-graphics build warnings and reconcile API and health diagnostics ([#714](https://github.com/Isthimius/Gondwana/pull/714))

## Refactoring

- Move Spot!, Slider and Maze Chase to Gondwana.Games.sln ([#712](https://github.com/Isthimius/Gondwana/pull/712))
- Group projects and tests by game and role ([#715](https://github.com/Isthimius/Gondwana/pull/715))

# v2.7.0 - December 20, 2026

## Added

- Add Slider.Blazor WebAssembly host ([#585](https://github.com/Isthimius/Gondwana/pull/585))
  - Initial .NET 10 Blazor WebAssembly / WebGL host referencing Slider.Shared.
  - Browser image selection, compatible save/load, local high scores, audio, input and resize.

## Fixed

- Update Blazor and Avalonia dependencies and align Windows OpenGL startup ([#693](https://github.com/Isthimius/Gondwana/pull/693))

## Maintenance

- Align Blazor projects and tests with .NET 10 ([#586](https://github.com/Isthimius/Gondwana/pull/586))
- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))
- Centralize versioning and upgrade NuGet packages ([#605](https://github.com/Isthimius/Gondwana/pull/605))
