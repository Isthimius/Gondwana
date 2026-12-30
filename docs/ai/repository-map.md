# Gondwana Repository Map for AI Assistants

This is a navigation map, not an exhaustive architecture document. Use it to locate the likely owner of a behavior, then inspect current source and tests.

## Core Runtime

### `Gondwana/`

The primary engine package.

Start here for engine lifecycle, configuration, scenes, rendering, drawing, sprites, tilesheets, movement, collisions, input abstractions, timers, native content serialization, assets, logging, and other platform-neutral runtime behavior.

Important top-level entry points include `Engine`, `EngineDispatcher`, `EngineManagers` and
`EngineSerializers`. Managers expose independent singleton ownership; serializers own persistence.
See the [registry inventory](runtime-collection-inventory.md#registry-ownership-consolidation).

`Gondwana/Navigation` contains the pathfinder, terrain profiles and per-scene `NavigationProfileRegistry`. `Scenes/GSCN/SceneNavigationProfileDefinition.cs` converts saved terrain rules for the game and Studio. `Physics/Movement/MovementController.Path.cs` chooses the sprite's profile or a per-trip override. The GSCN editor's `NavigationProfilesPane.cs` edits rules and `NavigationPreview.cs` applies them to routes and reachable cells.

### `Gondwana.Hosting/`

Platform-neutral hosting and lifecycle orchestration.

Use this when a question concerns common game-host startup, shutdown, initialization order, or behavior shared by multiple platform hosts.

### `Gondwana.Widgets/`

Reusable engine-rendered UI and gameplay widgets.

Use this for HUD elements, splash screens, dialogs, widget lifecycle, focus, pointer/keyboard routing, dragging, and widget composition.

## Native serialization and materialization

| Format | Definition/document and runtime path | Assessment |
|---|---|---|
| GAF | `Assets/AssetsFile`, typed entry streams | Container semantics unchanged; named/anonymous source context remains distinct |
| GTS | `Drawing/Tilesheets/GTS`, `TilesheetFactory`, `TilesheetRegistry` | Images/layout are runtime requirements; optional provenance tracking, no artificial authoring split |
| GANI | `Drawing/Animation/GANI`, cycle registry | Runtime/authoring validators, runtime loaders, optional authoring capture and provenance |
| GSCN | `Scenes/GSCN`, scene/layer construction | Runtime/authoring validators, runtime loaders, optional authoring capture and provenance |
| GSPR | `Drawing/Sprites/GSPR`, `SpriteManager` | Scene-independent template registration, typed configuration, per-template provenance |
| GSND | `Audio/GSND`, `AudioResourceManager`, backend adapters | Required media/playback validation retained; optional provenance tracking |

`Serialization/DefinitionDocumentJson` owns envelope and member validation;
`AuthoringSourceValidation` checks loose/packed optional locations without filesystem access.
`DefinitionProvenance.MatchesSource` is conservative source fidelity; `MatchesRuntime` uses
`DefinitionRuntimeProjection` and is insufficient for physical-source preservation.
`DefinitionLoadStamp` distinguishes actual physical context from optional complete baselines.
`DefinitionDependencyProvenance` reconstructs used authoring references only when requested.
`DefinitionDocumentPersistence` and `DefinitionReferenceRelocator` own complete-document saving
and relocation independently of runtime materialization.

Authoring consumers retain strict parsing and combined validation: Studio/standalone document
models, `AuthoringResourceResolver`, Scene Viewer, CLI inspections, import plans, pack documents,
and plugin diagnostics. MCP remains a read-only repository/wiki service. These facilities
operate independently of engine orchestration and application save models.
See the [wiki serialization page](../wiki/Native-Content-Serialization.md#definition-serialization-boundaries)
and `RuntimeAuthoringSeparationTests` for behavior, fidelity, loading-order, and media contracts.

## Runtime collection boundaries

See [the collection inventory](runtime-collection-inventory.md) before changing runtime
membership. AnimationManager owns canonical cycles and active traversal; SpriteManager
owns immediate rollback and deferred removal. SceneManager, AssetManager and TimerManager
own global membership; RenderSurfaceHostRegistry is an independent singleton. SceneLayer grid storage and transformed membership are private. Render-host
inspection uses cached snapshots; tilesheet and collider inspection use live wrappers.
Native DTOs and detached query results remain editable.

## Platform Adapters and Hosts

### WinForms

- `Gondwana.WinForms/`
- `Gondwana.WinForms.Hosting/`

Use these for Windows-specific render surfaces, presentation, native input wiring, and `WinFormsGameHost`.

### Avalonia

- `Gondwana.Avalonia/`
- `Gondwana.Avalonia.Hosting/`

Use these for cross-platform desktop adapters, presentation/input integration, and `AvaloniaGameHost`.

### Blazor / WebAssembly

- `Gondwana.Blazor/`
- `Gondwana.Blazor.Hosting/`

Use these for browser rendering, JavaScript interop, WebAssembly input/presentation concerns, and `BlazorGameHost`.

Do not move platform-specific behavior into the core merely because more than one demo needs it. First determine whether it belongs in a shared host abstraction or a platform adapter.

## Optional Runtime Packages

- `Gondwana.Audio.NAudio/` — Windows NAudio backend, reader registration, Vorbis, pan, and playback speed.
- `Gondwana.Audio.Browser/` — browser implementation of the common audio contracts, with URI loading.
- `Gondwana.Audio.Midi/` — Windows MIDI and SoundFont support layered on the NAudio backend.
- `Gondwana.Input.SDL2/` — optional SDL2 gamepad input.
- `Gondwana.Video/` — video integration.
- `Gondwana.Video.Widgets/` — optional interactive `VideoWidget` bridge referencing Video and Widgets; neither base package depends on it.

Inspect package boundaries before introducing dependencies from core runtime code into an optional package.

## Games and demos

`Gondwana.Games.sln` contains Spot!, Slider and Maze Chase. Each title has a folder under `Games/` with `Shared/`, `Tests/` and one project folder per supported host. The [games](../../Games/) use published NuGet packages and the `Gondwana.Games` namespace prefix. The full `Gondwana.sln` also includes these projects.

`Demos/` contains current executable examples and game experiments, including Adventure.

Notable examples include:

- `Games/Spot/WinForms/` — primary Windows showcase and substantial game example.
- `Games/Spot/Avalonia/` — Avalonia variant.
- `Games/Spot/Blazor/` — browser/WebAssembly variant.
- `Demos/Gondwana.Platformer/` — platformer-oriented movement/collision example.
- `Demos/Gondwana.SpaceDuel/` — movement, rotation, combat, HUD, and space-game mechanics.
- `Demos/Gondwana.ParticleTest/` — particle behavior.
- `Demos/Gondwana.CoordinateTest/` — coordinate/projection behavior.
- `Demos/Gondwana.Flappy/` — small game/demo example.
- `Demos/WidgetsTest/` — widget examples.

Use demos as examples of public API composition, but verify engine behavior against current source and tests before treating a demo pattern as a contract.

## Tests

### `Testing/Gondwana.Tests/`

The baseline unit and integration test project for the engine and related packages.

When changing behavior:

1. Search for tests mentioning the affected type or subsystem.
2. Identify whether the existing test expresses a deliberate contract.
3. Add a focused regression test when fixing a bug or introducing behavior.
4. Avoid weakening a test merely to make a new implementation pass unless the requested behavior intentionally changes the contract.

## Tooling

### `Tooling/Gondwana.Cli/`

The `gondwana` command-line tool.

### `Tooling/Gondwana.Templates/`

`dotnet new` solutions pair a Shared project (gameplay and the Studio-editable GAF) with a WinForms, Avalonia or Blazor host. See the [template guide](../../Tooling/Gondwana.Templates/README.md) for generated file paths, lifecycle hooks and adding hosts to an existing game.

### Studio and asset tooling

- `Tooling/Gondwana.Tooling.Studio.Core/`
- `Tooling/Gondwana.Tooling.Studio.WinForms/`
- `Tooling/Gondwana.Tooling.Assets.WinForms/`
- `Tooling/Gondwana.Tooling.Animations.WinForms/`
- `Tooling/Gondwana.Tooling.Audio.WinForms/`
- `Tooling/Gondwana.Tooling.Scenes.WinForms/`
- `Tooling/Gondwana.Tooling.Sprites.WinForms/`
- `Tooling/Gondwana.Tooling.Tilesheets.WinForms/`
- `Tooling/scripts/`

The GSCN editor’s `SceneEditorControl.SelectionPreview.cs` composes selected cells through the shared `ScenePreviewRenderer` and uses `AnimationPreviewControl` for single-cell playback. `SceneEditorControl.PaintSourcePreview.cs` independently previews the active paint frame or animation, and supplies the two preview panes’ common playback/zoom controls and distinct role headers. `AnimationSourceBrowser` groups physical sources and animation keys above a horizontal frame strip. Resource drops share the existing authoring resolver and undo transaction path for both Scene preview and Selection preview.

The GSCN **Sprites** pane is implemented in `SceneEditorControl.SpriteSources.cs`; it manages per-scene saved GSPR associations and exact source/member navigation. `SceneEditorControl.SpriteSourcePreview.cs` reuses `SpritePreviewControl` and the shared `AnimationPreviewPlayback` timing/traversal for template previews. `SceneEditorControl.SpritePlacements.cs` owns one-shot placement and instance nodes under layers; `SceneEditorControl.Sprites.cs` retains source resolution, guarded drag/drop, and canvas visuals. `Editing/SceneDocument.Sprites.cs` owns undoable association, placement, and duplication operations. These editor changes use the existing `SpriteSources` schema and keep tile paint sources independent.

The standalone GTS/GAF/GANI/GSND/GSCN/GSPR WinForms editors are reusable authoring controls hosted directly by Studio.WinForms. Studio owns outer documents and global tools; every editor owns its inner docking surface. The internal Studio document adapter only binds lifecycle, saving, dirty state, and pane recovery to the existing editor APIs. Studio.Core contains plugin infrastructure and shell Output state, not format editors. The deprecated Studio Avalonia prototype has been removed. See `Tooling/Gondwana.Tooling.Studio.WinForms/README.md` and `Testing/Gondwana.Tooling.Studio.WinForms.Tests/` for composition and lifecycle coverage. Tooling is supplemental; runtime projects do not require Studio, a GameHost for authoring, or an editor-owned project format. Shared docking infrastructure persists layouts by editor and entry application.

## Repository-Level References

- `README.md` — current public overview, packages, features, demos, and design principles.
- `CHANGELOG.md` — release history; useful for understanding why something changed.
- `ROADMAP.md` — planned work; never treat an unchecked or described item as implemented without source evidence.
- `.github/workflows/` — authoritative automation and CI behavior.
- `Directory.Build.props` and `Directory.Build.targets` — shared build/package configuration.
- `global.json` and `version.json` — SDK/versioning configuration.
- `docs/` — generated/reference documentation assets plus this AI routing layer.

Native content conversion and persistence are available through `Engine.Instance.Serializers`
(`Tilesheets`, `Animations`, `Scenes`, `Sprites`, `Audio`). Managers own live resources.
Independent authoring code uses each definition serializer's `.Instance` directly; serializer
access does not require engine initialization. See [Native Content Serialization](https://github.com/Isthimius/Gondwana/wiki/Native-Content-Serialization).

## Architecture diagram routes

- [Architecture Diagrams](../wiki/Architecture-Diagrams.md) — human-facing gallery of all eleven active diagrams.
- [PlantUML sources](../../Solution%20Items/documentation/) — authoritative top-level `.puml` files; `old/` is historical.
- [Generated SVGs](../wiki/diagrams/) — render with the existing `Tooling/scripts/plantuml-wiki/render.py`; do not hand-edit.
- [Runtime registry ownership](../../Solution%20Items/documentation/runtime-registry-ownership-diagram.puml) — independent manager singletons, membership and scene-local ownership.
- [Native content serialization](../../Solution%20Items/documentation/native-content-serialization-diagram.puml) — serializers, definitions, runtime objects and loose/packed storage.
- [DirectDrawing hierarchy](../../Solution%20Items/documentation/direct-drawing-class-diagram.puml) — drawing interfaces, composition, movement and darkness overlays.

The source-gated diagram workflow regenerates SVGs on feature branches; wiki-sync publishes them after merge. Use current code and tests to validate diagram relationships.

GSCN layer sprite placements live in `Scenes/GSCN`. Every placement references a registered GSPR template by key and can supply explicit instance overrides. Scene capture requires the sprite's exact originating template to remain registered. Studio, the standalone editors and Scene Viewer consume the same definitions.
