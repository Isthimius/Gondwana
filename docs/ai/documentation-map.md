# Gondwana Documentation Map for AI Assistants

The public wiki is Gondwana's primary human-facing documentation:

https://github.com/Isthimius/Gondwana/wiki

Generated API reference:

https://isthimius.github.io/Gondwana/api/ (stable). Current `master`: https://isthimius.github.io/Gondwana/api/latest/. Historical releases are available through the API version selector.

Use the wiki for mental models, terminology, intended usage, and architectural explanations. Use current source and tests to verify exact present-day behavior and signatures.

The page titles below match the wiki's current organization. Navigate or search the wiki by title rather than guessing from general game-engine terminology.

## Introduction and Architecture

Start with:

- **Home**
- **Make Your First Game in 1 Hour**
- **Engine Architecture Overview**
- **Gondwana Engine Lifecycle**
- **Gondwana CLI Cheatsheet**

Use these first when the question is broad: project structure, engine lifecycle, what owns what, or how a Gondwana game is normally assembled.

## Core Concepts

Relevant pages include:

- **Assets Files**
- **Tilesheets**
  - **.gts Files**
- **Scenes and SceneLayers**
  - **GSCN Files** for layer-owned placements, inline sprites and overrides
  - **Coordinate Spaces**
  - **Coordinate Systems**
- **Sprites**
  - **SpriteTemplate**
  - **GSPR Files** for reusable template definitions and registration
- **Views, Cameras, and Viewports**
  - **Parallax and Multi-View Rendering**
  - **Using Views and Cameras**
- **DirectDrawing**
  - **Particles**
  - **ImageInstanceLayer**
  - **Widgets**
    - **Creating Your Own Custom Widget**
- **Game State Files**
- **Logging**

Use these for ownership, coordinate semantics, scene composition, asset/frame behavior, drawing primitives, widgets, and game-facing APIs.

## Rendering

Relevant pages include:

- **Backbuffers**
  - **Dirty Regions and Refresh Queues**
- **Rendering Pipeline**
  - **GL Rendering Path**
  - **Bitmap Rendering Path**

When a rendering question crosses multiple areas, also consult **Coordinate Spaces**, **Views, Cameras, and Viewports**, and **Understanding Skia Rendering in Gondwana**.

Do not assume the CPU bitmap and GPU paths use the same invalidation or presentation strategy.

## Collection ownership and animation

- **Engine Architecture Overview** — independent managers, facade properties and static API migration.
- **Timers and Engine Timing** — TimerManager ownership, clock domains and callback replacement.
- **Assets Files** — registered versus detached archive ownership.

- **Tile Animation** — active membership, callback ordering, canonical cycles versus playback
  clones, and copy-on-write frame editing.
- **Sprites** — snapshot inspection, deferred removal, movement and disposal callbacks.
- **SpriteTemplate** — manager-owned template registration, scene-independent defaults, and independent sprite creation.
- **Scenes and SceneLayers**
  - **GSCN Files** for layer-owned placements, inline sprites and overrides, **Tilesheets**, **Collision Detection**, **Rendering Pipeline** —
  live views, cached snapshots and supported owner mutation APIs.
- [Runtime collection inventory](runtime-collection-inventory.md) — source-level review,
  synchronization and performance considerations.

## Systems

Relevant pages include:

- **Audio**
  - **Audio - NAudio**
  - **Audio - Browser Audio**

- **Movement and Controllers**
  - **Moving Sprites and Direct Drawings**
- **Input Handling**
  - **Understanding Gondwana Input**
  - **Keyboard Input Quick Start**
  - **Mouse Input Quick Start**
  - **Gamepad Input Quick Start**
  - **Touch Input Quick Start**
- **Collision Detection**
- **Timing and Ticks**
- **Engine Configuration**
  - **Configuration Settings**

For behavior-sensitive work, pair these pages with searches in `Testing/Gondwana.Tests/`.

## Advanced Topics

Relevant pages include:

- **Native Content Serialization** — includes native definition boundaries, runtime/authoring validation, capture options, and provenance independent of snapshots
- **Understanding Skia Rendering in Gondwana**
- **Custom Platform Adapters and Render Surfaces**
- **Performance Tuning**
- **Debugging and Instrumentation**
- **Adding a New Deployable Project**
- **GitHub Automation and Workflows**
- **Tooling Scripts**

Use these for implementation and operational details that sit below ordinary game-facing usage.

## Choosing Between Wiki, API Reference, and Source

Use the **wiki** when you need to answer:

- Why is the engine structured this way?
- Which abstraction should a game developer use?
- Which coordinate space is intended here?
- What is the normal workflow?

Use the **generated API reference** when you need a quick inventory of public members or XML-documentation output.

Use **current source and tests** when you need to answer:

- What does this property or method do on this branch right now?
- In what order are these operations performed?
- Is this behavior inherited, cached, copied, or recomputed?
- What regression behavior is guaranteed?
- Does this roadmap or wiki statement already exist in code?

If a public-facing answer depends on an exact API signature, verify it against current source even if the wiki shows an example.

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
