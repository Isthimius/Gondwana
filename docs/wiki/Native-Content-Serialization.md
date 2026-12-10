# Native content serialization

Gondwana persists content through native definitions. `Engine` owns orchestration and
lifecycle; managers and registries own live resources; applications own gameplay saves.

| Format | Content | Runtime capture and materialization |
| --- | --- | --- |
| GAF | Typed asset archive, including media and definitions | `AssetsFile` creation, loading, entry streams, and saving |
| GTS | Tilesheet media and region layout | `TilesheetDefinitionSerializer`, `TilesheetRegistry` |
| GANI | Animation frames, timing, and next-cycle links | `AnimationDefinitionSerializer` |
| GSCN | Scene layers, tiles, and collision definitions | `SceneDefinitionSerializer` |
| GSPR | Reusable sprite template defaults, artwork, animation and collisions | `SpriteDefinitionSerializer` |
| GSND | Audio sources and portable playback settings | `AudioDefinitionSerializer`, `AudioResourceManager` |

## Content flow

[![Native content serialization](diagrams/native-content-serialization-diagram.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/native-content-serialization-diagram.svg)

[View full-size SVG](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/native-content-serialization-diagram.svg) · [PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/native-content-serialization-diagram.puml)

The arrows distinguish runtime conversion, logical dependency resolution, and physical storage. GAF is a container for definitions and media, while the same native definitions serve game code and authoring tools.

## Serializer access

Game code uses `Engine.Instance.Serializers`. Managers own live resources; serializers
convert and persist native definitions. The facade exposes the actual stateless singleton
serializers and has no lifecycle or disposal responsibilities.

```csharp
var serializers = Engine.Instance.Serializers;
var tilesheet = serializers.Tilesheets.LoadTilesheet("content/terrain.gts");
var cycle = serializers.Animations.LoadCycle("content/walk.gani");
var template = serializers.Sprites.LoadTemplate("content/player.gspr");
var scene = serializers.Scenes.LoadScene("content/level.gscn");
```

Independent authoring tools use `SceneDefinitionSerializer.Instance` (and the corresponding
singleton for each format). Obtaining serializers and manipulating definitions does not
require Engine initialization. GTS runtime conveniences delegate to TilesheetRegistry;
its existing ownership, member selection, provenance and rollback rules remain unchanged.
There is no new GTS stream materializer or GAF serializer.

The invocation syntax is a breaking change. Before:

```csharp
SceneDefinitionSerializer.Save(path, scene);
```

After:

```csharp
SceneDefinitionSerializer.Instance.Save(path, scene);
// Game code can use the same instance through the facade:
Engine.Instance.Serializers.Scenes.Save(path, scene);
```

## Definition serialization boundaries

Native definition serializers separate content from runtime orchestration:

| Information | Purpose and owner |
|---|---|
| Runtime definition data | Object properties, geometry, frames, collisions, playback settings |
| Logical dependencies | Registered tilesheet/region names, cycle keys, sprite template keys |
| Required physical dependencies | GTS image media; GSND file, packed, or URI media |
| Optional authoring metadata | GANI/GSCN/GSPR source collections used by palettes and tooling |
| Definition provenance | Actual input location, member identity, and optional fidelity baselines |
| Document infrastructure | Envelope parsing, member selection, identity checks, atomic persistence and rebasing |

Gondwana Core understands optional authoring metadata, but materialization does not depend
on its validity. GANI/GSCN/GSPR expose `ValidateRuntime` and `ValidateAuthoring`; `Validate`
and `ValidateDocument` remain comprehensive for Studio, CLI validation, and importers.
Runtime convenience loaders use the same JSON serializer and envelope parser with narrowly
relaxed optional-source null-entry checks. Strict authoring parsing remains available through
the existing definition-loading methods. Malformed JSON, invalid runtime data, and invalid
document structure are never suppressed. Source existence checks stay in contextual tooling.

Capture overloads on `FromCycle`, `FromScene`, and `FromTemplate`, and their runtime `Save` and
`ToJson` conveniences, accept `includeAuthoringReferences: false`. This skips source-fidelity
comparisons and authoring dependency traversal without changing the runtime object or its
logical dependencies. Defaults preserve prior capture behavior. GTS and GSND do not expose
this flag because their physical media references are required.

Runtime loading/materialization overloads accept `trackProvenance: false`. The lightweight
actual-load context remains available for media resolution, while complete definition and
runtime fidelity snapshots are omitted. Existing overloads retain tracking. Anonymous inputs
never acquire a path-based source simply because serialized `Source` metadata claims one.
Without tracking, later runtime captures cannot reconstruct the original definition location;
capture still exports current representable content without claiming a physical origin. Explicit media
base directories and actual load locations retain precedence over editable `Source` metadata.

Three comparisons have different meanings:

- **Runtime equivalence** ignores known optional authoring collections and self-origin metadata.
  It retains logical identities and required media; relative media is interpreted against its
  actual source directory or archive. It does not authorize reusing a physical source.
- **Complete definition equivalence** includes persisted authoring information. Load stamps
  use it to detect edits made between loading and materializing a definition.
- **Source fidelity** conservatively compares the complete captured representation, including
  reconstructed authoring dependencies, before reusing a physical source. Runtime mutations,
  generated identities, edited definitions, member identity, and anonymous-source safeguards remain.

Definition → definition preserves unused authoring references. Runtime → definition captures
only runtime-representable state, with optional references reconstructed from used dependencies.
A runtime scene is not a Studio palette container; retain the authoring definition for full
editing round trips. Relocation and rebasing operate on complete definitions independently of
materialization and do not establish new source-fidelity evidence.

Applications remain responsible for loading dependencies: archives/media and tilesheets first,
then animations (including next-cycle dependencies), sprite templates, and scenes. Multi-definition
materializers retain their existing rollback rules. GAF remains the same typed asset container;
its compression, encryption, entry addressing, and asset-type values are unchanged.

## Materialization and collection ownership

Serializers use the existing owners to register and roll back runtime content. GANI
materialization resolves canonical cycles internally, while game-facing
`Engine.Instance.Managers.Animations.GetCycle` continues to return playback clones. Failed single or multi-cycle
materialization restores the prior canonical object references and case-insensitive keys.
GSPR registers templates with per-member provenance. Failed registration removes the exact templates added by the operation. GSCN materialization creates ordinary sprites on their enclosing layers. If a placement fails, the serializer removes already-created placements, their colliders and animation memberships, and the scenes it created.

## Runtime-generated content

Ordinary C# runtime objects can be exported without an editor. For existing runtime
variables `tilesheet`, `cycle`, `scene`, and `template`:

```csharp
Engine.Instance.Serializers.Tilesheets.Save("content/terrain.gts", tilesheet);
Engine.Instance.Serializers.Animations.Save("content/walk.gani", cycle);
Engine.Instance.Serializers.Scenes.Save("content/level.gscn", scene);
Engine.Instance.Serializers.Sprites.Save("content/player.gspr", template);
Engine.Instance.Serializers.Audio.Save("content/audio.gsnd", Engine.Instance.Managers.AudioResources);
```

A source-less runtime tilesheet bitmap is written as a PNG beside its GTS file.
GSND runtime saving copies audio from anonymous stream-backed archives into a media
directory beside the definition, preserving its playback settings without inventing
an archive identity. Other file, packed, and URI sources retain their normal references.

These calls capture current representable properties, including modifications made
since loading. They do not capture elapsed animation time, movement progress, callbacks,
timers, arbitrary metadata, or application logic. Native materializers construct ordinary
runtime objects through their supported constructors and managers, which initialize
registries, colliders, movement controllers, event bindings, and invalidation.

## Explicit dependency loading

Load required dependencies before materializing the objects that reference them:

```csharp
var tilesheet = Engine.Instance.Serializers.Tilesheets.LoadTilesheet("content/terrain.gts");
var cycle = Engine.Instance.Serializers.Animations.LoadCycle("content/walk.gani");
var template = Engine.Instance.Serializers.Sprites.LoadTemplate("content/player.gspr");
var scene = Engine.Instance.Serializers.Scenes.LoadScene("content/level.gscn");
var audio = Engine.Instance.Serializers.Audio.LoadIntoManager("content/audio.gsnd");
```

Load any required GAF archives before their consumers. A single animation's different
`NextCycleKey` must already be registered. For linked animations within one document,
`LoadAllCycles` / `ToAllCycles` materialize the group and resolve its links, including
circular chains, with rollback on failure. Every GSCN sprite placement references a GSPR template key. GSCN resolves that key against SpriteManager, applies explicit overrides, and attaches the sprite to the enclosing layer. Supplied placement IDs must be unique across all scenes in the document. Capturing a live scene requires each sprite's exact originating template to remain registered; capture fails if a sprite cannot be represented by that contract.

Physical authoring references do not request recursive runtime loading. Each application
chooses its content and loading order. Initialization loads engine configuration and
adapters; application startup code explicitly loads content through the native APIs.

## Loose and packed documents

Each definition serializer supports loose paths, readable streams, and typed GAF entries.
A document may contain multiple logical members. Use the document or `LoadAll` APIs for
collections, or specify a logical member identity when selecting one member. Loading a
multi-member document without a selection through a single-member API fails clearly.

Logical references identify registered content: tilesheet names and regions, animation
keys, and scene/layer IDs. Physical references identify files or typed archive entries.
They serve different purposes. Media paths resolve against the actual source directory
or archive, not arbitrary process working directories. Anonymous streams have no durable
physical identity; a claimed `Source` value does not establish one.

GAF remains the existing archive format, with its existing entry categories, media,
compression, and encryption. Applications explicitly manage archives and credentials.
Saving a definition does not automatically package it or its dependencies into a GAF.

## Provenance and authoring fidelity

Definition provenance belongs to the materialized object or logical group and records
actual physical source, member identity, and optional fidelity baselines. Native exports,
Studio, dependency-reference capture, and authoring tools use it independently of engine
lifecycle. Runtime equivalence does not prove that a physical source remains unchanged.

Canonical documents omit redundant self-origin paths. Loaders reconstruct actual source
context; dependency paths remain document-relative where possible. The serializers and
editors prepare atomic definition saves against the final destination.
[Reference relocation](Reference-Relocation) transforms dependency locations without
moving files or changing logical identities. A transformed document has no load stamp;
saving and reloading it establishes its new physical provenance.

For full authoring round trips, retain and edit the definition/document. Capturing a runtime
object reconstructs only the content it represents and the dependencies it actually uses;
unused editor palettes and authoring references are not runtime state.

## Runtime metadata and gameplay saves

`Engine.Instance.ValueBag` is runtime-only application metadata with the existing
`TypedValueBag` typed-key semantics. Managed engine disposal clears it after resource
cleanup. It is never automatically persisted. Scene and layer metadata bags retain their
existing behavior.

Applications define save-game DTOs and reconstruction rules. See [[Game State Files]] for
an application-owned save model and the distinction between content and gameplay progress.

## Managers during materialization

Serializers use independent managers without constructing Engine. Parsing definition DTOs does
not register runtime objects; materializing scenes/cycles retains automatic registration. GANI
canonical lookup and exact-instance rollback use AnimationManager. GSPR registers templates with SpriteManager. GSCN uses SceneManager for scenes and SpriteManager for placements. GTS/GSND and provenance enumerate AssetManager's registered archives.
Physical archive identity, named/anonymous streams and detached authoring ownership remain intact.

Game startup explicitly registers dependencies before loading a scene. See [[Engine Architecture Overview]] for the object/manager/serializer boundary.
