# Changelog

Gondwana Torchlight Dungeon

As of: 2026-12-31 17:31:22 UTC.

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
<li><a href="#added">Added</a></li>
<li><a href="#build">Build</a></li>
<li><a href="#maintenance">Maintenance</a></li>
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

## Added

- Add torchlight dungeon lighting showcase ([#553](https://github.com/Isthimius/Gondwana/pull/553))
  - Add a GPU WinForms demo for view darkness, tracked radial lights, independent torch flicker, moving reveal regions, and camera-follow in a top-down dungeon.
  - Include procedural pixel art, walkable rooms with collision walls, and runtime lighting toggles for side-by-side testing.
  - Add a B-key comparison between view-bound and SceneLayer-bound tracked darkness overlays.
  - Show a live GPU presentation FPS counter in the HUD using the runtime profiler.
  - Add mouse wheel and Z/X/C camera zoom controls, preserving the player-centered follow camera.
  - Make the WinForms window resizable and maximizable with aspect-preserving GPU presentation scaling.
- Add shared breakout demos for desktop and web ([#554](https://github.com/Isthimius/Gondwana/pull/554))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))
