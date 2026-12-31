# Changelog

All notable changes to this project will be documented in this file.

As of: 2026-12-31 17:31:13 UTC.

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
<li><a href="#documentation">Documentation</a></li>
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
<li><a href="#performance">Performance</a></li>
<li><a href="#refactoring-1">Refactoring</a></li>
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
<li><a href="#refactoring-2">Refactoring</a></li>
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
<li><a href="#refactoring-3">Refactoring</a></li>
<li><a href="#tests">Tests</a></li>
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
<li><a href="#fixed-4">Fixed</a></li>
<li><a href="#refactoring-4">Refactoring</a></li>
<li><a href="#other-changes-1">Other Changes</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v252---july-26-2026">v2.5.2</a></summary>
<ul>
<li><a href="#added-5">Added</a></li>
<li><a href="#fixed-5">Fixed</a></li>
<li><a href="#refactoring-5">Refactoring</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v251---july-19-2026">v2.5.1</a></summary>
<ul>
<li><a href="#added-6">Added</a></li>
<li><a href="#documentation-2">Documentation</a></li>
<li><a href="#maintenance-3">Maintenance</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v250---july-09-2026">v2.5.0</a></summary>
<ul>
<li><a href="#added-7">Added</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v243---june-16-2026">v2.4.3</a></summary>
<ul>
<li><a href="#fixed-6">Fixed</a></li>
<li><a href="#other-changes-2">Other Changes</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v242---june-11-2026">v2.4.2</a></summary>
<ul>
<li><a href="#added-8">Added</a></li>
</ul>
</details>
</li>
<li><a href="#v241---june-09-2026">v2.4.1</a></li>
<li>
<details>
<summary><a href="#v240---june-09-2026">v2.4.0</a></summary>
<ul>
<li><a href="#refactoring-6">Refactoring</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v230---may-20-2026">v2.3.0</a></summary>
<ul>
<li><a href="#added-9">Added</a></li>
<li><a href="#changed">Changed</a></li>
<li><a href="#fixed-7">Fixed</a></li>
</ul>
</details>
</li>
<li>
<details>
<summary><a href="#v201---march-07-2026">v2.0.1</a></summary>
<ul>
<li><a href="#packaging">Packaging</a></li>
<li><a href="#dependencies">Dependencies</a></li>
<li><a href="#fixed-8">Fixed</a></li>
</ul>
</details>
</li>
</ul>
</details>
<!-- generated-changelog-toc:end -->

# v2.8.0 - December 31, 2026

> **WARNING: This release contains breaking changes.**

## Added

- Load packed definitions in dependency order ([#721](https://github.com/Isthimius/Gondwana/pull/721))
- Add GAF pack workflows and Keepocaplypse ([#741](https://github.com/Isthimius/Gondwana/pull/741))
- Add weighted A* pathfinding for scene layers and grids ([#744](https://github.com/Isthimius/Gondwana/pull/744))
- Add scene profiles, sprite defaults and Studio previews ([#748](https://github.com/Isthimius/Gondwana/pull/748))

## Fixed

- Resolve non-graphics build warnings and reconcile API and health diagnostics ([#714](https://github.com/Isthimius/Gondwana/pull/714))

## Refactoring

- **[BREAKING]** Retire legacy CPS and gamepad APIs and move LoadedContent ([#749](https://github.com/Isthimius/Gondwana/pull/749))

## Documentation

- Resolve four Doxygen warnings in constructors and word reveal ([#706](https://github.com/Isthimius/Gondwana/pull/706))

## Maintenance

- Clean up compiler, analyzer and CLI packaging warnings ([#707](https://github.com/Isthimius/Gondwana/pull/707))

# v2.7.0 - December 20, 2026

> **WARNING: This release contains breaking changes.**

## Added

- Add visual sprite placement and editing ([#564](https://github.com/Isthimius/Gondwana/pull/564))
- Shared source monitoring and loose-save version protection (#465 phase 1) ([#588](https://github.com/Isthimius/Gondwana/pull/588))
- Add SimulationUpdating event with simulation delta ([#602](https://github.com/Isthimius/Gondwana/pull/602))
- Add retained-mode geometric direct drawings ([#607](https://github.com/Isthimius/Gondwana/pull/607))
- Add shared multimedia asset previews ([#623](https://github.com/Isthimius/Gondwana/pull/623))
- Introduce reusable SpriteTemplate ([#643](https://github.com/Isthimius/Gondwana/pull/643))
- Improve authoring UX and workspace responsiveness ([#653](https://github.com/Isthimius/Gondwana/pull/653))
- **[BREAKING]** Add template-backed scene sprite authoring and previews ([#655](https://github.com/Isthimius/Gondwana/pull/655))
- Improve scene sprite editing and animation source selection ([#658](https://github.com/Isthimius/Gondwana/pull/658))
- Add scene collision editors and improve inspectors and dependency browsing ([#662](https://github.com/Isthimius/Gondwana/pull/662))
- Add GANI state machines and per-sprite playback ([#664](https://github.com/Isthimius/Gondwana/pull/664))
- Persist sprite state bindings and placement overrides ([#665](https://github.com/Isthimius/Gondwana/pull/665))
- Author and preview sprite state machines ([#666](https://github.com/Isthimius/Gondwana/pull/666))
- Convert Godot 3 and 4 sprite animation state machines ([#667](https://github.com/Isthimius/Gondwana/pull/667))
- **[BREAKING]** Remove next-cycle chaining and polish Studio state machine authoring ([#668](https://github.com/Isthimius/Gondwana/pull/668))
- Add GVID definitions and playback defaults ([#676](https://github.com/Isthimius/Gondwana/pull/676))
- Integrate GVID with GAF and Working Directory and check changelog registration ([#678](https://github.com/Isthimius/Gondwana/pull/678))

## Fixed

- Preserve DirectDrawing bounds until rendering ([#600](https://github.com/Isthimius/Gondwana/pull/600))
- Scale tile overhang with scene layer grid size ([#609](https://github.com/Isthimius/Gondwana/pull/609))
- Correct TextBlock reveal and layout state ([#639](https://github.com/Isthimius/Gondwana/pull/639))
- Scale collision insets to prevent Scene Viewer black screens ([#646](https://github.com/Isthimius/Gondwana/pull/646))
- Support multi-source GSCN drops and persistent scene tile IDs ([#670](https://github.com/Isthimius/Gondwana/pull/670))

## Performance

- Index fixed tile colliders and add layer resolution control ([#688](https://github.com/Isthimius/Gondwana/pull/688))
- Reuse static tile strips on GPU surfaces and reduce mixed-layer sorting ([#690](https://github.com/Isthimius/Gondwana/pull/690))
- Skip unchanged properties and redundant GPU refresh work ([#687](https://github.com/Isthimius/Gondwana/pull/687))

## Refactoring

- Modernize slider demo with gpu rendering ([#579](https://github.com/Isthimius/Gondwana/pull/579))
- Organize RenderSurfaceHost into partial classes ([#606](https://github.com/Isthimius/Gondwana/pull/606))
- Separate runtime serialization from authoring concerns ([#626](https://github.com/Isthimius/Gondwana/pull/626))
- **[BREAKING]** Remove EngineState and legacy snapshot serialization ([#629](https://github.com/Isthimius/Gondwana/pull/629))
  - **Breaking:** Remove `EngineState`, `Engine.State`, snapshot options/parts, legacy runtime-object JSON restoration, and configured `StateFileMount`/`StateFiles` startup loading. Use native GAF/GTS/GANI/GSCN/GSPR/GSND APIs for content and application-owned gameplay saves. Engine metadata is now `Engine.ValueBag`; disposal retains runtime cleanup and clears the bag. GSND runtime saving retains anonymous-archive audio export as loose media. Pre-removal implementation: tag `archive/engine-state`.
- **[BREAKING]** Introduce EngineSerializers facade ([#630](https://github.com/Isthimius/Gondwana/pull/630))
  - **Breaking:** Native definition serializer operations now use `.Instance` instead of static invocation. `Engine.Instance.Serializers` exposes the same five stateless serializers; GTS runtime loading conveniences delegate to the existing registry. Native formats and resource ownership are unchanged.
- **[BREAKING]** Encapsulate mutable runtime collections ([#631](https://github.com/Isthimius/Gondwana/pull/631))
- **[BREAKING]** Consolidate runtime registry ownership into managers ([#632](https://github.com/Isthimius/Gondwana/pull/632))
- Extract SceneLayer rendering queries ([#633](https://github.com/Isthimius/Gondwana/pull/633))
- Extract DirectDrawingBase animation partial ([#634](https://github.com/Isthimius/Gondwana/pull/634))
- Share color pulse implementation ([#635](https://github.com/Isthimius/Gondwana/pull/635))
- Extract rectangle image-fill rendering ([#636](https://github.com/Isthimius/Gondwana/pull/636))
- Organize TextBlock layout and reveal partials ([#637](https://github.com/Isthimius/Gondwana/pull/637))
- Share darkness overlay implementation ([#638](https://github.com/Isthimius/Gondwana/pull/638))
- **[BREAKING]** Separate sprite definitions from scene placements ([#644](https://github.com/Isthimius/Gondwana/pull/644))
- **[BREAKING]** Remove the GAF cursor asset type ([#660](https://github.com/Isthimius/Gondwana/pull/660))
- **[BREAKING]** Share GANI external sources across definitions and polish editor UX ([#661](https://github.com/Isthimius/Gondwana/pull/661))

## Build

- Migrate solution and tooling to .net 10 ([#573](https://github.com/Isthimius/Gondwana/pull/573))

## Maintenance

- Standardize C# code generation formatting ([#597](https://github.com/Isthimius/Gondwana/pull/597))
- Centralize versioning and upgrade NuGet packages ([#605](https://github.com/Isthimius/Gondwana/pull/605))

# v2.6.2 - November 03, 2026

## Added

- Support multiple definitions per asset file ([#452](https://github.com/Isthimius/Gondwana/pull/452))
- Persist sprite animation assignments and preserve Cycle clone flags ([#453](https://github.com/Isthimius/Gondwana/pull/453))
- Support portable reference relocation and atomic persistence ([#455](https://github.com/Isthimius/Gondwana/pull/455))
- Add semantic asset unpack and selective export ([#458](https://github.com/Isthimius/Gondwana/pull/458))
- Preserve source provenance for runtime dependencies ([#479](https://github.com/Isthimius/Gondwana/pull/479))
- Open, edit, and safely save packed definitions (Step 3) ([#485](https://github.com/Isthimius/Gondwana/pull/485))

## Fixed

- Handle touch taps on the game board ([#445](https://github.com/Isthimius/Gondwana/pull/445))
- Add property-grid help descriptions ([#504](https://github.com/Isthimius/Gondwana/pull/504))

## Refactoring

- Group scene, audio, and sprite properties ([#510](https://github.com/Isthimius/Gondwana/pull/510))

## Documentation

- Correct LinearDamping XML documentation ([#478](https://github.com/Isthimius/Gondwana/pull/478))

# v2.6.1 - October 08, 2026

## Added

- Add GSCN format and EngineState integration ([#372](https://github.com/Isthimius/Gondwana/pull/372))
- Add GANI format and EngineState integration ([#373](https://github.com/Isthimius/Gondwana/pull/373))
- Add GSND sound definitions and tooling ([#380](https://github.com/Isthimius/Gondwana/pull/380))
- Add GSCN scene editor ([#381](https://github.com/Isthimius/Gondwana/pull/381))
- Compose the standalone WinForms authoring editors ([#383](https://github.com/Isthimius/Gondwana/pull/383))
  - Allow authoring hosts to load detached asset packages without registering runtime assets; clean up packages after failed loads.
- Add GSPR sprite definitions and shared authoring tools ([#386](https://github.com/Isthimius/Gondwana/pull/386))
- Add external asset import pipeline for tmx/tsx, Godot assets, Aesprite ([#390](https://github.com/Isthimius/Gondwana/pull/390))
- Load GAF asset files from streams ([#392](https://github.com/Isthimius/Gondwana/pull/392))
- Add optional draggable VideoWidget bridge ([#397](https://github.com/Isthimius/Gondwana/pull/397))
- Add scrollable list boxes with mouse wheel support ([#403](https://github.com/Isthimius/Gondwana/pull/403))
- Add scrollable labels and Spot help ([#405](https://github.com/Isthimius/Gondwana/pull/405))
- Add asynchronous browser console logging ([#408](https://github.com/Isthimius/Gondwana/pull/408))
- Native scene tile transforms, GSCN tooling and Tiled import ([#417](https://github.com/Isthimius/Gondwana/pull/417))
- Persist packed definition files in engine state ([#427](https://github.com/Isthimius/Gondwana/pull/427))
- Add standalone runtime Scene Viewer to Studio ([#428](https://github.com/Isthimius/Gondwana/pull/428))
- Implement triple buffering and rendering hot path optimizations ([#430](https://github.com/Isthimius/Gondwana/pull/430))
- Add configurable camera follow anchors ([#431](https://github.com/Isthimius/Gondwana/pull/431))
- Expose runtime telemetry and reusable ProfilerWidget diagnostics ([#440](https://github.com/Isthimius/Gondwana/pull/440))
  - Add `Engine.Profiler` for opt-in CPU timing summaries, bounded history, neutral render measurements, and collection leases consumed by `ProfilerWidget` and the saved-scene Scene Viewer F3 diagnostics overlay.
  - Mark `CyclesPerSecond`, `FramesPerSecond`, `CPSCalculated`, `SamplingTimeForCPS`, and `SamplingTimeForCPSTicks` as warning-only obsolete (`GOND0001`); use `Engine.Profiler` for new diagnostics.

## Fixed

- Recreate GPU surface when MSAA changes ([#402](https://github.com/Isthimius/Gondwana/pull/402))

## Refactoring

- Use MenuBarWidget and GPU-only rendering ([#401](https://github.com/Isthimius/Gondwana/pull/401))
- Share game core and rebuild Blazor host ([#407](https://github.com/Isthimius/Gondwana/pull/407))
- Decouple gamepad discovery and polling cadence ([#441](https://github.com/Isthimius/Gondwana/pull/441))

## Tests

- Cover repeated GTS source selection ([#377](https://github.com/Isthimius/Gondwana/pull/377))

## Maintenance

- Add formatting and analyzer enforcement ([#398](https://github.com/Isthimius/Gondwana/pull/398))
- Expose MSAA in frame diagnostics ([#404](https://github.com/Isthimius/Gondwana/pull/404))

## Other Changes

- Add xml comments to public and protected memebers

# v2.6.0 - September 17, 2026

## Added

- Add hyperlink widget and container refactor ([#252](https://github.com/Isthimius/Gondwana/pull/252))
- Add oblique left coordinate system ([#256](https://github.com/Isthimius/Gondwana/pull/256))
- Add collision adjustment and persistence ([#257](https://github.com/Isthimius/Gondwana/pull/257))
- Add self-contained platformer demo ([#258](https://github.com/Isthimius/Gondwana/pull/258))
- Add spaceduel demo ([#263](https://github.com/Isthimius/Gondwana/pull/263))
- Add collision configuration support for Frame and .gts files ([#264](https://github.com/Isthimius/Gondwana/pull/264))
- Add effect subsystem ([#280](https://github.com/Isthimius/Gondwana/pull/280))
- Add popup and toast overlays ([#281](https://github.com/Isthimius/Gondwana/pull/281))
- Add direct light rendering ([#282](https://github.com/Isthimius/Gondwana/pull/282))
- Add side scroller and zelda prototypes ([#289](https://github.com/Isthimius/Gondwana/pull/289))
- Add DirectSceneLayerDarknessOverlay ([#293](https://github.com/Isthimius/Gondwana/pull/293))
- Add WebGL GPU rendering path ([#307](https://github.com/Isthimius/Gondwana/pull/307))
- Add guarded api history rebuild and validation ([#325](https://github.com/Isthimius/Gondwana/pull/325))
- Add project health, package management, asset validation, and serving ([#332](https://github.com/Isthimius/Gondwana/pull/332))
- Decouple backbuffer resolution from adapter presentation ([#335](https://github.com/Isthimius/Gondwana/pull/335))
- Finish core HUD widgets for #116 ([#344](https://github.com/Isthimius/Gondwana/pull/344))
- Add interactive widget controls ([#346](https://github.com/Isthimius/Gondwana/pull/346))
- Implement SceneLayer wrapping ([#359](https://github.com/Isthimius/Gondwana/pull/359))
- Add nested menus and keyboard accelerators ([#365](https://github.com/Isthimius/Gondwana/pull/365))

## Fixed

- Fix hex partial coordinate movement bug ([#251](https://github.com/Isthimius/Gondwana/pull/251))
- Fix zoom calculations and movement timing ([#253](https://github.com/Isthimius/Gondwana/pull/253))
- Fix sprite cloning composition ([#259](https://github.com/Isthimius/Gondwana/pull/259))
- Persist engine config changes ([#260](https://github.com/Isthimius/Gondwana/pull/260))
- Handle image instance layer updates ([#261](https://github.com/Isthimius/Gondwana/pull/261))
- Support custom logger dependency injection ([#270](https://github.com/Isthimius/Gondwana/pull/270))
- Correct view coordinate conversion on GPU path to address occasional tearing ([#290](https://github.com/Isthimius/Gondwana/pull/290))
- Resolve timer edge case ([#295](https://github.com/Isthimius/Gondwana/pull/295))
- Harden engine initialization safety ([#336](https://github.com/Isthimius/Gondwana/pull/336))
- Warm effects manager on first update ([#337](https://github.com/Isthimius/Gondwana/pull/337))
- Prevent engine dispose self-deadlock ([#338](https://github.com/Isthimius/Gondwana/pull/338))

## Refactoring

- Tighten touch and mouse polling behavior ([#249](https://github.com/Isthimius/Gondwana/pull/249))
- Use fixed-step simulation timing ([#305](https://github.com/Isthimius/Gondwana/pull/305))
- Move sprite rotation into Sprite.Draw ([#345](https://github.com/Isthimius/Gondwana/pull/345))
- Separate portable contracts from platform backends ([#352](https://github.com/Isthimius/Gondwana/pull/352))

## Other Changes

- Standardizing CollisionAdjust and Overlap values

# v2.5.2 - July 26, 2026

## Added

- Add CollisionAdjust to improve collision handling

## Fixed

- Resolve collision behavior and movement checks
- Only show collision boxes for collidable tiles

## Refactoring

- Simplify widget inheritance structure

# v2.5.1 - July 19, 2026

## Added

- Add oblique coordinate system support
- Implement and refine SplashScreen widget
- Implement widget input handling and routing

## Documentation

- Add XML documentation to all undocumented public and protected members

## Maintenance

- Standardize README and csproj across projects ([#236](https://github.com/Isthimius/Gondwana/pull/236))

# v2.5.0 - July 09, 2026

## Added

- Add Spot.Blazor WebAssembly demo
- Move SplashScreen and add Gondwana.Widgets
- Add tilesheet provenance document models
- Add base classes for draggable widgets

# v2.4.3 - June 16, 2026

## Fixed

- Remove Blazor WebAssembly SDK imports, stabilize global.json SDK pin, and fix gondwana run wasm

## Other Changes

- Hotfix for Spot serialization runtime error; also working version bump
- Adding option to EngineState serialization to either include TilesheetDefinitions in save file, or as individual gts files.

# v2.4.2 - June 11, 2026

## Added

- Add support for .gts files and tilesheets

# v2.4.1 - June 09, 2026

# v2.4.0 - June 09, 2026

## Refactoring

- Improve Tilesheet and region handling
- Enhance TilesheetRegion structure

# v2.3.0 - May 20, 2026

## Added
- Add the GPU backbuffer and GL-thread rendering path with configurable target FPS, VSync, MSAA, and measured GPU FPS
- Add timer-driven engine execution through `Engine.StartTimerDriven` and `Engine.Tick` for browser hosts
- Add poll-driven touch input, gesture events, and adapter integration through `EngineInputSystems`
- Add engine/Studio plugin infrastructure and runtime loaders for animation, scene, and tilesheet assets
- Add plugin pre-frame, post-frame, and post-scene canvas hooks
- Add first-class SVG assets through `AssetTypes.Svg`, `SvgResource`, and `DirectSvg`
- Add a platform-agnostic splash overlay
- Add collision response helpers that cancel velocity only along blocked axes

## Changed
- Bypass dirty-rectangle accumulation on the GPU path and always render the full GPU surface
- Make `Frame.DurationSeconds` immutable after construction

## Fixed
- Make `SpriteManager`, `RefreshQueue`, and render-surface host access safe across engine and GL threads
- Fall back safely when an MSAA sample count is unsupported or an SKSurface cannot be created
- Correct touch throttling, queue draining, gesture behavior, and adapter disposal ownership
- Resolve Studio integration and runtime asset-loader issues
- Correct SVG bitmap ownership and avoid redundant bitmap copies
- Ensure post-scene canvas hooks invalidate CPU backbuffers and are skipped when no views exist

# v2.0.1 - March 07, 2026

## Packaging
- Set the core package and assembly version to 2.0.1
- Add complete NuGet metadata, a package README and icon, Source Link, symbol packages, and XML documentation output

## Dependencies
- Update SkiaSharp and Microsoft.Extensions dependencies

## Fixed
- Fix for smooth movement
- Fix for startup mis-rendering; removing RecreateBackbufferOnResize
- Fixed TargetFPS not updating
- Fix for SpriteManager _lastTick; fixes "fast" movement
- Fix for the diagsquare
- Fixed DirectDrawing refresh issue
- Fix for tile selection bug; still getting weird culling cutting off when zoomed in
- Fix for dirty rectangle shift bug on camera move
- Fix for tile select; now works with Zoom and Camera shift; still debugging rendering to adapter ui
- Fix for WorldPxToScreenPx; more testing and debugging
- Fixed the ghosting / smearing
- Fix for intermittent null exception on Engine Dispose
- Fix for arrow keys being seen by the KeyboardAdapter
- Fix sprite smearing in all movement instances
- Fixed mismatch in clipping between world space and screen space
- Fix for tile transparency
- Fix for occasional race condition in KeyboardEventPoller
- Fix for full-screen refresh clipping
- Fix for collision drawing
- Fix for drawing DirectDrawings with no visible SceneLayers
- Fix for DirectDrawing follow sprite
- Fix for occasional ghosting when drawing outside of SceneLayer grid range; issue was not with rendering to Backbuffer, rather it was the presentation of the dirty rectangle on the Backbuffer to the UI adapter Canvas
- Fixing build; Collision refactoring
