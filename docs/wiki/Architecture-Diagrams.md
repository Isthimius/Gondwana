# Architecture Diagrams

These diagrams are generated from the [authoritative PlantUML sources](https://github.com/Isthimius/Gondwana/tree/master/Solution%20Items/documentation). The checked-in SVG images display directly in the Wiki without an external rendering service. **Click any diagram** to open its full-size SVG on GitHub.

For a guided explanation, see [[Engine Architecture Overview]], [[Game Hosts and Application Startup]], and [[Rendering Pipeline]].

## Engine architecture

Runtime layering, platform adapters, and rendering responsibilities.

[![Engine architecture](diagrams/architecture-diagram.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/architecture-diagram.svg)

[View or edit the PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/architecture-diagram.puml)

## Project components

Runtime libraries, hosting projects, extensions, and tools.

[![Project components](diagrams/component-diagram.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/component-diagram.svg)

[View or edit the PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/component-diagram.puml)

## Core class relationships

Selected engine, scene, rendering, input, and drawing APIs.

[![Core class relationships](diagrams/core-class-diagram.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/core-class-diagram.svg)

[View or edit the PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/core-class-diagram.puml)

## Runtime registry ownership

All eleven independent managers, controlled membership, playback versus canonical cycles, and scene-local lifetime boundaries.

[![Runtime registry ownership](diagrams/runtime-registry-ownership-diagram.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/runtime-registry-ownership-diagram.svg)

[View full-size SVG](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/runtime-registry-ownership-diagram.svg) · [PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/runtime-registry-ownership-diagram.puml)

## Collision structure

Scene-owned groups and profiles, reusable template defaults, scene assignments, and runtime collision masks.

[![Collision structure](diagrams/collision-structure-diagram.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/collision-structure-diagram.svg)

[View full-size SVG](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/collision-structure-diagram.svg) · [PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/collision-structure-diagram.puml)

## Collision entity relationships

Relationships among Scenes, Groups, Profiles, Sprite Templates, Sprites, Scene Tiles, and Colliders.

[![Collision relationships](diagrams/collision-relationships-diagram.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/collision-relationships-diagram.svg)

[View full-size SVG](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/collision-relationships-diagram.svg) · [PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/collision-relationships-diagram.puml)

For explanations and examples, see [[Collision Groups and Profiles]].

## Native content serialization

The six [definition serializers](Native-Content-Serialization) handle GTS, GANI, GSCN, GSPR, GSND and GVID. The [GAF archive](Assets-Files) can package those documents with their media.

[![Native content serialization](diagrams/native-content-serialization-diagram.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/native-content-serialization-diagram.svg)

[View full-size SVG](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/native-content-serialization-diagram.svg) · [PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/native-content-serialization-diagram.puml)

## DirectDrawing hierarchy

Drawable interfaces, movement, composition, shared helpers, and the generic darkness-overlay hierarchy.

[![DirectDrawing hierarchy](diagrams/direct-drawing-class-diagram.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/direct-drawing-class-diagram.svg)

[View full-size SVG](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/direct-drawing-class-diagram.svg) · [PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/direct-drawing-class-diagram.puml)

## Platform hosting

Platform hosts, rendering adapters, and frame drivers.

[![Platform hosting](diagrams/platform-hosting-diagram.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/platform-hosting-diagram.svg)

[View or edit the PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/platform-hosting-diagram.puml)

## Rendering pipeline overview

Desktop bitmap, desktop GPU, and Blazor paths.

[![Rendering pipeline overview](diagrams/rendering-pipeline-flowchart.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/rendering-pipeline-flowchart.svg)

[View or edit the PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/rendering-pipeline-flowchart.puml)

## Rendering sequence

Engine phases, surface rendering/presentation, and browser paint.

[![Rendering sequence](diagrams/rendering-pipeline-sequence.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/rendering-pipeline-sequence.svg)

[View or edit the PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/rendering-pipeline-sequence.puml)

## Bitmap backbuffer

Dirty-area rendering, overlay composition, and presentation.

[![Bitmap backbuffer](diagrams/rendering-pipeline-flowchart-bitmap-backbuffer.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/rendering-pipeline-flowchart-bitmap-backbuffer.svg)

[View or edit the PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/rendering-pipeline-flowchart-bitmap-backbuffer.puml)

## Desktop GPU backbuffer

Immutable snapshot production, mailbox, and GL replay.

[![Desktop GPU backbuffer](diagrams/rendering-pipeline-flowchart-gpu-backbuffer.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/rendering-pipeline-flowchart-gpu-backbuffer.svg)

[View or edit the PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/rendering-pipeline-flowchart-gpu-backbuffer.puml)

## Maintenance

Edit `.puml` files under `Solution Items/documentation`, not the generated SVGs. The diagram workflow runs **only when a `.puml` file changes**, generates and checks the SVG images, and commits updates to the same feature branch. After merge, normal wiki-sync publishes these assets.
