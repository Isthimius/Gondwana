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
- **Make Your First Game in 30 Minutes**
- **Migrating to Gondwana 2.7.0**
- **Engine Architecture Overview**
- **Architecture Diagrams**
- **Game Hosts and Application Startup**
- **Gondwana Engine Lifecycle**
- **Gondwana CLI Cheatsheet**
- **Using Gondwana with ChatGPT and Codex**

Use these first when the question is broad: project structure, engine lifecycle, what owns what, or how a Gondwana game is normally assembled.

## Core Concepts

Relevant pages include:

- **Assets Files**
- **Reference Relocation**
- **Tilesheets**
  - **GTS Files**
- **Scenes and SceneLayers**
  - **GSCN Files** for layer-owned GSPR template placements and overrides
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
  - **Direct Lighting and Darkness**
- **Widgets Overview**
  - **Creating Your Own Custom Widget**
- **Game State Files**
- **Logging**

Use these for ownership, coordinate semantics, scene composition, asset/frame behavior, drawing primitives, widgets, and game-facing APIs.

## Rendering

Relevant pages include:

- **Rendering Order and Z-Order**
- **Backbuffers**
  - **Dirty Regions and Refresh Queues**
- **Rendering Pipeline**
  - **GL Rendering Path**
  - **WebGL Rendering Path**
  - **Bitmap Rendering Path**

When a rendering question crosses multiple areas, also consult **Coordinate Spaces**, **Views, Cameras, and Viewports**, and **Understanding Skia Rendering in Gondwana**.

Do not assume the CPU bitmap and GPU paths use the same invalidation or presentation strategy.

## Collection ownership and animation

- **Engine Architecture Overview** — runtime ownership, game loop, rendering and manager access.
- **Migrating to Gondwana 2.7.0** — replacements for global static APIs.
- **Timers and Engine Timing** — TimerManager ownership, clock domains and callback replacement.
- **Assets Files** — registered versus detached archive ownership.

- **Tile Animation** — active membership, callback ordering, canonical cycles versus playback
  clones, and copy-on-write frame editing.
- **Sprites** — snapshot inspection, deferred removal, movement and disposal callbacks.
- **SpriteTemplate** — manager-owned template registration, scene-independent defaults, and independent sprite creation.
- **Scenes and SceneLayers**
  - **GSCN Files** for layer-owned GSPR template placements and overrides, **Tilesheets**, **Collision Detection**, **Rendering Pipeline** —
  live views, cached snapshots and supported owner mutation APIs.
- [Runtime collection inventory](runtime-collection-inventory.md) — source-level review,
  synchronization and performance considerations.

## Systems

Relevant pages include:

- **Tile Animation**
  - **GANI Files** for animations and sprite state machines
- **Audio**
  - **GSND Files**
  - **Audio - NAudio**
  - **Audio - Browser Audio**

- [Pathfinding](../wiki/Pathfinding.md) for grid searches, movement budgets and distance fields
  - [Navigation Profiles](../wiki/Navigation-Profiles.md) for scene rules, sprite defaults and per-trip overrides
- **Movement and Controllers**
  - **Moving Sprites and Direct Drawings**
- **Input Handling**
  - **Understanding Gondwana Input**
  - **Keyboard Input Quick Start**
  - **Mouse Input Quick Start**
  - **Gamepad Input Quick Start**
  - **Touch Input Quick Start**
- **Collision Detection**
  - **Collision Groups and Profiles**
- **Timers and Engine Timing**
- **Using the Effects System**
- **Engine Configuration**
  - **Configuration Settings**

For behavior-sensitive work, pair these pages with searches in `Testing/Gondwana.Tests/`.

## Studio and Desktop Tools

- **Studio and Desktop Tools**
- **Gondwana Studio** for editing assets and previewing video definitions
- [Navigation in Studio](../wiki/Navigation-in-Studio.md) for terrain defaults, the profile matrix, painting overrides and comparing routes
- **Studio Plugin Packages**
- **Standalone Desktop Tools**
- **External Asset Importing**

## Advanced Topics

Relevant pages include:

- **Native Content Serialization** — includes native definition boundaries, runtime/authoring validation, capture options, and provenance independent of snapshots
- **Understanding Skia Rendering in Gondwana**
- **Custom Platform Adapters and Render Surfaces**
- **Performance Tuning**
- **Debugging and Instrumentation**
- **Runtime Telemetry**
- **Adding a New Deployable Project**
- **How to Release Gondwana**
- **GitHub Automation and Workflows**
- **Tooling Scripts**
- **Gondwana MCP Service — Setup, Deployment, and Maintenance Guide**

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
(`Tilesheets`, `Animations`, `Scenes`, `Sprites`, `Audio`, `Video`). Managers own live resources.
Independent authoring code uses each definition serializer's `.Instance` directly; serializer
access does not require engine initialization. See [Native Content Serialization](https://github.com/Isthimius/Gondwana/wiki/Native-Content-Serialization).

## Architecture diagram routes

- [Architecture Diagrams](../wiki/Architecture-Diagrams.md) — human-facing gallery of all active diagrams.
- [PlantUML sources](../../Solution%20Items/documentation/) — authoritative top-level `.puml` files; `old/` is historical.
- [Generated SVGs](../wiki/diagrams/) — render with the existing `Tooling/scripts/plantuml-wiki/render.py`; do not hand-edit.
- [Runtime registry ownership](../../Solution%20Items/documentation/runtime-registry-ownership-diagram.puml) — independent manager singletons, membership and scene-local ownership.
- [Native content serialization](../../Solution%20Items/documentation/native-content-serialization-diagram.puml) — serializers, definitions, runtime objects and loose/packed storage.
- [DirectDrawing hierarchy](../../Solution%20Items/documentation/direct-drawing-class-diagram.puml) — drawing interfaces, composition, movement and darkness overlays.

The source-gated diagram workflow regenerates SVGs on feature branches; wiki-sync publishes them after merge. Use current code and tests to validate diagram relationships.
