# Native content serialization

Gondwana persists content through native definitions. `Engine` owns orchestration and
lifecycle; managers and registries own live resources; applications own gameplay saves.

| Format | Content | Runtime capture and materialization |
| --- | --- | --- |
| GAF | Typed asset archive, including media and definitions | `AssetsFile` creation, loading, entry streams, and saving |
| GTS | Tilesheet media and region layout | `TilesheetDefinitionSerializer`, `TilesheetRegistry` |
| GANI | Animations & State Machines (cycles for tiles and sprites, state machines for sprites) | `AnimationDefinitionSerializer` |
| GSCN | Scene layers, tiles, sprite placements and collision definitions | `SceneDefinitionSerializer` |
| GSPR | Reusable sprite template defaults, artwork, animation and collisions | `SpriteDefinitionSerializer` |
| GSND | Audio sources and portable playback settings | `AudioDefinitionSerializer`, `AudioResourceManager` |
| [GVID](#video-definitions-gvid) | Named video clips, media sources and playback defaults | `VideoDefinitionSerializer` in Core, `VideoSource` in `Gondwana.Video` |

## Content flow

[![Native content serialization](diagrams/native-content-serialization-diagram.svg)](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/native-content-serialization-diagram.svg)

[View full-size SVG](https://github.com/Isthimius/Gondwana/blob/master/docs/wiki/diagrams/native-content-serialization-diagram.svg) · [PlantUML source](https://github.com/Isthimius/Gondwana/blob/master/Solution%20Items/documentation/native-content-serialization-diagram.puml)

The arrows distinguish runtime conversion, logical dependency resolution, and physical storage. GAF is a container for definitions and media, while the same native definitions serve game code and authoring tools.

## Load a complete archive

After opening the GAF, call `LoadAll` once on the engine thread. The game chooses the starting scene by its logical ID. A single GSCN can supply several scenes.

```csharp
var loaded = Engine.Instance.Serializers.LoadAll(archive);
var scene = loaded.Scenes["Main"];
```

The loader reads typed entries in the open archive. It registers GTS tilesheets, creates all GANI cycles across files before resolving state machines, registers GSPR templates, and creates GSCN scenes with their sprite placements. The result also exposes GSND definitions and GVID metadata. With an audio backend configured, the loader registers audio resources after the scenes succeed. Raw media remains accessible through the archive.

Keep the archive open while its resources are in use. Packed image and sound references to its own source path use the open archive, even with `register: false`. Register any other GAF that supplies packed sounds before calling `LoadAll`. Use `loaded.BaseDirectory` to resolve relative video paths.

Existing managers own the runtime objects. Loading a duplicate key fails, and a failed load rolls back its own new registrations. Set `trackProvenance: false` when no authoring round trip is needed.

Keep each required definition in the GAF or register the dependency before loading. For example, a scene that uses a tower tilesheet needs its GTS as well as the tower image. Optional authoring paths never cause a search for loose definitions. For games that should create only one level at a time, use the individual loaders below.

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

**Migrating to 2.7.0.** Replace the former static call `SceneDefinitionSerializer.Save(path, scene)` with either of the following instance calls.

```csharp
SceneDefinitionSerializer.Instance.Save(path, scene);
```

In game code, the engine exposes that same instance.

```csharp
Engine.Instance.Serializers.Scenes.Save(path, scene);
```

## Definition serialization boundaries

Native definition serializers separate content from runtime orchestration:

| Information | Purpose and owner |
|---|---|
| Runtime definition data | Object properties, geometry, frames, collisions, playback settings |
| Logical dependencies | Registered tilesheet/region names, cycle keys, sprite template keys |
| Required physical dependencies | GTS image media and GSND/GVID file, packed or URI media |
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
logical dependencies. Defaults preserve prior capture behavior. GTS, GSND and GVID do not expose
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
then animation cycles, sprite state machines, sprite templates, and scenes. Multi-definition
materializers retain their existing rollback rules. The [Maze Chase content loader](https://github.com/Isthimius/Gondwana/blob/master/Games/MazeChase/Shared/Content/MazeContent.cs) shows this order with a single Studio-editable GAF.

## Materialization and collection ownership

Serializers use the existing owners to register and roll back runtime content. GANI
materialization resolves canonical cycles internally, while game-facing
`Engine.Instance.Managers.Animations.GetCycle` continues to return playback clones. Failed single or multi-cycle
materialization restores the prior canonical object references and case-insensitive keys.
GSPR registers templates with per-member provenance. Failed registration removes the exact templates added by the operation. GSCN materialization creates ordinary sprites on their enclosing layers. If a placement fails, the serializer removes already-created placements, their colliders and animation memberships, and the scenes it created.

### Releasing unused sprite templates

A game that needs to release and reload a [pack](Assets-Files#optional-asset-pack-manifest) of sprite templates can opt into a single session before its first archive load. Run these operations on the engine thread. Before startup, use the thread that created the session. Keep each caller-owned GAF open while its assets are in use.

```csharp
var session = Engine.Instance.Serializers.CreatePackSession();
session.LoadPack(artwork);
session.LoadPack(actors);

// After all actors and their pending disposals have left SpriteManager
if (session.TryUnloadTemplates("castle.actors", out var reason))
{
    var reloaded = session.LoadPack(actors);
}
else
{
    Console.WriteLine(reason);
}
```

Load prerequisites first. Each call checks the new pack's manifest against the versions already in the session, then uses the existing archive loader. Release dependents first. Only a pack of GSPR templates, its manifest and any declared thumbnail or license qualifies. Other packs stay loaded through teardown. Templates may use artwork and animations supplied by those packs.

The session records the exact templates it loaded. It rejects a missing or replaced registration and checks every live sprite, including clones and sprites awaiting disposal, before removing any template in the pack. Removal unregisters the templates only. It leaves archives, media and other managers alone. An old template reference cannot create new sprites. Look up the new instance after reloading.

The engine counts archive load attempts before game callbacks can run. A direct `LoadAll` call, even for an unregistered GAF with no runtime objects, prevents any further pack operations in the session. The same applies after a failed `LoadAll`. A new session cannot adopt earlier registrations. For a game that loads its own GAF directly, complete any template changes before loading that game and keep the remaining packs through normal engine teardown.

The engine cannot inspect game code, cached template references, queued work or future key lookups. Keep the pack loaded if any of these might still need it. Individual definition serializers and code-built content do not declare pack dependencies. Use the session for every dependent pack and validate the combined game before running it.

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

Load any required GAF archives before their consumers. `LoadAllCycles` and `ToAllCycles` register a document’s cycles before resolving its sprite state machines. Load cycles from other documents first. A failed load rolls back its registrations. Every GSCN sprite placement references a GSPR template key. GSCN resolves that key against SpriteManager, applies explicit overrides, and attaches the sprite to the enclosing layer. Supplied placement IDs must be unique across all scenes in the document. Capturing a live scene requires each sprite's exact originating template to remain registered; capture fails if a sprite cannot be represented by that contract.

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

## Video definitions (GVID)

Each `.gvid` document contains named collections of clips. Definition keys are case-sensitive within the document, and clip keys are case-sensitive within a definition. Core can read and validate these settings without loading a video backend.

| `SourceKind` | Required fields |
| --- | --- |
| `LooseFile` | `FilePath` |
| `PackedAsset` | `AssetsFilePath` and the exact `AssetEntryName` of a `Video` entry |
| `Uri` | An absolute `SourceUri` supported by the backend |

For example, to prepare the `intro` clip in the `opening` definition for desktop playback, reference `Gondwana.Video` and use the following code.

```csharp
using System.Linq;
using Gondwana;
using Gondwana.Video;

var document = Engine.Instance.Serializers.Video.LoadDocument("content/movies.gvid");
var opening = document.Definitions.Single(item => item.Key == "opening");
var clip = opening.Resources.Single(item => item.Key == "intro");
var source = VideoSource.FromResource(clip, document.BaseDirectory!);
```

For packed metadata, use `LoadDocument(assets, "movies.gvid")`. The serializer reads the `VideoDefinition` entry. The encoded clip uses a separate `Video` entry. A file or named archive supplies the base directory for relative media paths. For an anonymous stream, pass the intended absolute directory to `FromResource` yourself.

Pass `source` to [DirectVideo](Assets-Files#playing-a-gaf-video-on-desktop) and call `Play()`. Opening the source applies the clip’s volume, playback speed and looping settings. For packed clips, `FromResource` reopens the archive from disk on each open and accepts a password lookup callback. Use `VideoSource.FromAsset` for raw media in an already open, memory-backed GAF.

`SaveDocument` writes metadata and rebases relative file and archive paths when the original base directory is known. It does not copy the media. See the [Studio video editor](Gondwana-Studio#video-editor) for authoring and preview.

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
