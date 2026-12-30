A `.gscn` file is a **Gondwana Scene definition**. It stores the scene, its layers, tile data and [sprite placements](#visual-sprite-placement). Each placement references a reusable GSPR template. Runtime ownership links and tilesheet objects stay out of the file.

Game code accesses this serializer through `Engine.Instance.Serializers.Scenes`.
The direct `.Instance` examples below also support independent authoring tools without
engine initialization. Both paths expose the same stateless serializer.

## Runtime and authoring boundaries

`TilesheetSources`, `AnimationSources` and `SpriteSources` locate definitions for editors. They are optional authoring metadata,
not instructions to load runtime dependencies. The application must register the required
runtime resources before materialization; logical identities and required runtime properties
are still validated and resolved normally.

- `SceneDefinitionValidator.ValidateRuntime(definition)` checks runtime structure only.
- `ValidateAuthoring(definition)` checks optional source identities, kinds, and loose/packed locations.
- `Validate(definition)` and `SceneDefinitionSerializer.Instance.ValidateDocument(document)` combine both.
  Structural validators do not open files; contextual checks remain in tooling.

Direct and document materialization and `LoadAllScenes` use runtime validation. Runtime
convenience loaders for loose files, streams, and typed GAF entries tolerate representable
invalid optional source entries, including null entries. Authoring `FromJson`,
`FromDocumentJson`, `Load`, `LoadDocument`, and `LoadAll` retain their strict collection
structure checks. Both paths reject malformed JSON and invalid document envelopes;
materialization still rejects missing runtime dependencies and invalid runtime data.

```csharp
var definition = SceneDefinitionSerializer.Instance.FromScene(
    scene,
    includeAuthoringReferences: false);
```

Existing capture overloads still reconstruct known authoring references by default.
The `false` overload skips authoring-only provenance comparisons and dependency traversal.
Runtime `Save` and `ToJson` overloads accept the same flag and preserve logical references.
`trackProvenance: false` on runtime materialization/loading overloads skips optional fidelity
baselines; existing overloads retain tracking. Neither option removes required runtime data.

Definition-to-definition saves preserve unused authoring references. Runtime capture only
represents runtime content and may reconstruct references for dependencies actually in use;
keep the original authoring definition when unused palette entries must survive. See
[serialization boundaries](Native-Content-Serialization#definition-serialization-boundaries)
for comparison semantics, physical resolution, and loading order.

## Definition documents and logical members

One physical `.gscn` file contains a document object with a `Definitions` array.
Every member has a unique, non-empty, case-sensitive `ID`. The document location
(loose path, or GAF path plus typed entry name) is independent of that logical identity.

```json
{
  "Definitions": [
    { "ID": "first" },
    { "ID": "second" }
  ]
}
```

This illustrates the envelope and identities; supply the normal format-specific fields
shown below for complete definitions. The same envelope is stored as the bytes of a
single `AssetTypes.SceneDefinition` GAF entry. GAF remains a typed binary container;
loading or saving a document does not create entries for individual members.

```csharp
var selected = SceneDefinitionSerializer.Instance.Load("content.gscn", "second");
var definitions = SceneDefinitionSerializer.Instance.LoadAll("content.gscn");
var document = SceneDefinitionSerializer.Instance.LoadDocument("content.gscn");
SceneDefinitionSerializer.Instance.SaveDocument("copy.gscn", document);
SceneDefinitionSerializer.Instance.SaveAll("copy.gscn", definitions);

var packed = SceneDefinitionSerializer.Instance.Load(assetsFile, "content.gscn", "second");
var packedMembers = SceneDefinitionSerializer.Instance.LoadAll(assetsFile, "content.gscn");
```

`LoadDocument`, `LoadAll`, and member-selecting `Load` also accept readable streams and
leave them open. Anonymous streams do not claim physical-source provenance.
`ValidateDocument` reports structural and per-member validation errors, qualified by
logical identity. Parsing rejects null member lists, null members, duplicate identities,
and mixed singleton/envelope objects. Authoring drafts may be structurally valid but
incomplete; runtime materialization runs the format validator.

Existing singleton JSON without an envelope continues to load. `Load(path)` and other
singleton convenience APIs require exactly one member and fail clearly on empty or
multi-member documents. `Save(path, definition)` writes a canonical one-member envelope.
`ToJson(definition)` retains the single-definition JSON projection for existing callers;
use `ToDocumentJson(document)` for canonical document JSON. Singleton JSON examples
below remain supported and can also be placed inside the envelope.

The editor's **Definition** toolbar selects, adds, duplicates, removes, and renames roots.
Rename opens the same popup used by the GTS and GANI editors.
Saving writes every member, and Save As rebases references for every member without
modifying unrelated content. At least one member remains in an editable session.

Use `SceneDefinitionSerializer.Instance.LoadAllScenes` to materialize every member.

Load-all operations roll back newly created runtime content if a member fails.
For physical packaging, export, move, and deletion workflows, see [Assets Files](Assets-Files). These operations preserve logical member identities; [Reference Relocation](Reference-Relocation) describes scope and safety guarantees.

The shared [Import definition workflow](Studio-and-Desktop-Tools#import-into-an-open-document) appends independent members to an open document without changing the source file.

The format is designed to be usable by both the runtime and scene-editing tooling.

## On this page

- [The serialization model](#the-serialization-model)
- [What a GSCN definition stores](#what-a-gscn-definition-stores)
- [Frames and tilesheets](#frames-and-tilesheets)
- [Animations and GANI](#animations-and-gani)
- [Authoring dependency sources](#authoring-dependency-sources)
- [Navigation overrides](#navigation-overrides)
- [Navigation profiles](#navigation-profiles)
- [Collision settings](#collision-settings)
- [Loading and saving](#loading-and-saving)
- [Sparse tile definitions](#sparse-tile-definitions)
- [Provenance](#provenance)
- [Validation](#validation)
- [Standalone GSCN editor](#standalone-gscn-editor)
- [Visual sprite placement](#visual-sprite-placement)
- [Runtime Scene Viewer](#runtime-scene-viewer)

## The serialization model

Gondwana keeps the portable definition separate from the runtime object graph:

```text
.gscn JSON
    |
    v
SceneDefinition
    |
    v
runtime Scene
    |
    +-- SceneLayer
           |
           +-- SceneLayerTile
           +-- Sprite (from a registered template)
```

The main types live under:

```csharp
Gondwana.Scenes.GSCN
```

and include:

| Type | Responsibility |
| --- | --- |
| `SceneDefinition` | Root scene definition |
| `SceneLayerDefinition` | One tile-grid layer |
| `SceneLayerTileDefinition` | Persistent state for one grid cell |
| `SpritePlacementDefinition` | Template key, placement and instance overrides |
| `SceneFrameDefinition` | Lightweight tilesheet/frame reference |
| `SceneCollisionProfileDefinition` | Named scene collision profile |
| `SceneNavigationProfileDefinition` | Named terrain rules for sprites in this scene |
| `NavigationTerrainRuleDefinition` | A terrain name and its blocked state or entry cost |
| `SceneDefinitionSerializer` | JSON, file, stream, runtime conversion, and materialization |
| `SceneDefinitionValidator` | Structural authoring diagnostics |
| `SceneDefinitionSource` | Definition provenance |

This separation avoids persisting runtime relationships such as:

```text
SceneLayer -> Scene
SceneLayerTile -> SceneLayer
```

Those references are reconstructed when a runtime scene is materialized.

## What a GSCN definition stores

At the root, `SceneDefinition` stores:

- the scene `ID`
- collision group names
- collision profiles
- named navigation profiles shared across all layers
- authoring-time GTS source locations
- authoring-time GANI source locations
- authoring-time GSPR template source locations
- layer definitions
- source/provenance metadata

Each `SceneLayerDefinition` stores persistent layer configuration including:

- `ID`
- coordinate system
- column and row counts
- tile width and height
- Z-order
- parallax
- visibility
- horizontal and vertical wrapping
- grid/collision debug-display flags
- world-space origin
- default tile collision profile
- tile entries and the `TileIdSeed` for grid-derived IDs
- ordered sprite placements

Each `SceneLayerTileDefinition` can store:

- grid coordinates `X` and `Y`
- persistent tile `Id`
- nickname
- visibility
- current frame reference and `Transform` orientation
- animator enablement
- optional GANI animation key
- whether that assigned animation starts when the scene is materialized
- fog enablement
- optional `Navigation` overrides
- collision adjustment
- collision type
- frame-following collision flags
- collision profile name

Runtime-only objects such as refresh queues, collider registries, coordinate-system instances, and ownership back-references are rebuilt rather than serialized.

## Frames and tilesheets

A GSCN does not embed a runtime `Tilesheet`.

A tile frame is represented by a lightweight reference:

```json
"Frame": {
  "Tilesheet": "Terrain",
  "RegionName": "default",
  "XTile": 2,
  "YTile": 1
}
```

The referenced tilesheet must be registered before the scene is materialized.

When GSCN tiles reference GANI animations, register those cycles before scene
materialization. Applications explicitly load the required content in dependency order:

```text
GAF/media -> Tilesheets/GTS -> Cycles and machines/GANI -> Sprite templates/GSPR -> Scenes/GSCN
```

## Animations and GANI

GSCN refers to animations by logical key. It does **not** embed a runtime
`Cycle`, `Animator`, current frame index, playback direction, timer state, or
the GANI definition itself.

A scene tile can store:

```json
"EnableAnimator": true,
"AnimationKey": "actor.walk",
"StartAnimation": true
```

The fields have separate jobs:

| Field | Meaning |
| --- | --- |
| `EnableAnimator` | Keep an animator on the tile even if no animation is assigned. |
| `AnimationKey` | Assign the registered GANI/cycle with this logical key. |
| `StartAnimation` | Start the assigned animation when the runtime scene is materialized. |

An `AnimationKey` implicitly creates the runtime animator, so a hand-authored
definition does not need to set `EnableAnimator` merely to assign an animation.
`EnableAnimator` remains useful for the existing case where a tile should have an
animator but no initial cycle.

`StartAnimation: true` requires an `AnimationKey`. The structural validator
checks that relationship, but it does not consult the runtime cycle registry.
Actual key resolution happens during scene materialization.

The referenced animation must therefore already be registered:

```text
.gts
  |
  v
.gani
  |
  v
.gscn
```

If the key is not registered, materialization fails with an
`InvalidDataException` instead of embedding or reconstructing an animation from
the scene file.

## Authoring dependency sources

Logical runtime references deliberately do not contain filesystem paths. Tooling
nevertheless needs to reopen the GTS, GANI and GSPR definitions used to author a scene.

`SceneDefinition` therefore carries three authoring-only collections:

```csharp
List<SceneTilesheetSourceDefinition> TilesheetSources
List<SceneAnimationSourceDefinition> AnimationSources
List<SceneSpriteSourceDefinition> SpriteSources
```

A tilesheet source maps a logical tilesheet name to either a loose `.gts` path
or a packed GAF definition entry. An animation source does the same for a logical
`AnimationKey` and GANI definition. A sprite source links a `TemplateKey` to an exact GSPR member.

For example:

```json
"TilesheetSources": [
  {
    "Tilesheet": "Terrain",
    "Kind": "LooseDefinitionFile",
    "GtsPath": "../tiles/terrain.gts"
  }
],
"AnimationSources": [
  {
    "AnimationKey": "world.water",
    "Kind": "LooseDefinitionFile",
    "GaniPath": "../animations/water.gani"
  }
]
```

`SceneDefinitionSerializer.Instance.FromScene()` records GTS, GANI and GSPR source locations for
referenced runtime dependencies when their definitions match the recorded provenance.
The serializer records each assigned cycle once per key. Dependencies without
matching provenance retain their logical references without a physical source path.
`Save(path, scene)` stores source paths relative to the destination GSCN; a direct
`FromScene()` result may contain absolute paths.

These values are for **authoring and tooling only**. `ToScene()` still resolves
frames through the registered tilesheet name and animations through the registered
cycle key. Placements use registered sprite templates. These collections never trigger filesystem loads during materialization.

Loose paths are preferably relative to the containing GSCN. The standalone editor
rebases them on Save As. The shared scene editor previews packed GTS/GANI sources
and their packed images, preserving explicit packed provenance even when loose
duplicates exist. Studio can also open and save the GSCN document itself inside
a GAF; see [packed definition documents](Gondwana-Studio#packed-definition-documents).

In either GTS or GANI source pane, **Add from GAF…** selects an exact typed entry
and a logical member from a GAF/ZIP package. The shared picker validates the
selection, supports encrypted packages and **Reload / retry**, and rejects
conflicting logical names. Studio and standalone editors use the same controls.

The metadata is optional for runtime compatibility. Older GSCN documents with only
logical references remain valid.

## Navigation overrides

A placement can override any of its [GTS navigation defaults](GTS-Files#navigation-defaults).
Gondwana takes the first supplied value for each property in this order.

1. The scene cell's `Navigation` object.
2. The current frame's `Navigation` object.
3. The frame's region defaults.
4. The engine defaults of walkable, cost 1, no named terrain and all sides open.

For example, this sparse cell blocks a passage even without any assigned artwork.

```json
{
  "X": 7,
  "Y": 3,
  "Navigation": { "Walkable": false }
}
```

Assigning a frame to the cell later supplies its terrain and traversal cost. The placement
stays blocked until you change or clear its `Walkable` override. At runtime,
`SceneLayerTile.Navigation` holds only the overrides and
`SceneLayerTile.EffectiveNavigation` reads the combined settings. Saving a scene
preserves that distinction.

See [[Navigation in Studio]] for painting, previewing routes and checking reachability
and [[Pathfinding]] for the runtime API.

## Navigation profiles

A scene member can define `NavigationProfiles` alongside `Layers`. For example, add this array to the scene definition to let swimmers cross water while infantry walks around it.

```json
{
  "NavigationProfiles": [
    {
      "Name": "Infantry",
      "Rules": [{ "Terrain": "Water", "Blocked": true }]
    },
    {
      "Name": "Swimmer",
      "Rules": [{ "Terrain": "Water", "Cost": 1.5 }]
    }
  ]
}
```

`Blocked` defaults to false. `Cost` defaults to one and replaces the base entry cost for a matching terrain. A blocked rule prevents entry regardless of cost. Unlisted terrain keeps the cell's base cost. A cell marked unwalkable stays closed to all units.

Gondwana creates the scene's registry before loading sprite placements. Profiles belong to a single scene definition, even when several definitions share a file. Scene capture saves terrain rules only. Supply any `AdjustCost` callback from game code. See [[Navigation Profiles]] for the runtime APIs and [[Navigation in Studio]] for the editor.

## Collision settings

A scene tile's explicit collision behavior is stored with `CollisionType`:

| Value | Meaning |
| --- | --- |
| `None` | No tile collision |
| `Blocking` | Solid collision |
| `Trigger` | Non-blocking trigger/overlap collision |

`CollisionsEnabled` is **not** duplicated in GSCN. Runtime `Tile.CollisionsEnabled` is derived from the effective `CollisionType`.

A tile may instead follow collision metadata from its current GTS frame:

```json
"AdjustCollisionAreaByFrame": true,
"CollisionTypeByFrame": true
```

When these flags are enabled, frame-derived values have final authority. During GSCN materialization Gondwana applies explicit collision values first, then enables the `*ByFrame` flags so the current frame can supply the effective values.

A `CollisionProfileName` controls the scene collision group/mask role. It does not by itself enable collision.

## Collision groups and profiles in Studio

Open **Scene properties → Collision**. Each scene definition has its own custom
groups and profiles. The editor also shows the built-in values, even in a new
scene. Built-in names are fixed. Editing a built-in profile changes its rules
in this scene only. **Restore built-in settings** removes that change.

To create a sensor for enemies, add `Enemies` to **CollisionGroups**. In
**CollisionProfiles**, add `EnemySensor`, select `Enemies` as its **Collision
group**, and check `Actors` under **Collides with**. With no checks, the
profile targets no groups. **All groups** includes groups added later.
Clearing it restores the individual selections.

For `EnemySensor` and `Actor` to interact, edit `Actor` in this scene and
check `Enemies` under **Collides with**. Keep its other selections.
The row now reads **Actor · Built-in · overridden**. Both profiles must
allow the other’s group. The profile controls filtering. Set collision
enablement and collision type separately.

Select the profile on a layer, tile, or sprite placement. **Use layer default**
clears a tile’s assignment. **Use sprite manager default** explicitly clears
the placement’s profile. The reset arrow restores the template’s profile.
A standalone GSPR suggests built-in profiles and accepts custom names.
Validation identifies placements whose profile is missing from the scene.

Renaming a group updates profile rules. Renaming a profile updates explicit
assignments. Reassign any placements that inherit the old name from a shared
template first. Studio blocks removal of names still in use and shows where
to reassign them. **Cancel** discards the dialog’s edits. **Undo** reverses
a confirmed edit and its reference changes together.

Save the GSCN or its entry in a GAF, close the tab, and reopen it from the
Working Directory to check the saved rules. If two placements share an
`Actor` template and only one was assigned `EnemySensor`, the other still
inherits `Actor`. Reset the first and save again to remove its assignment
while keeping the scene’s custom group and profile.

## Loading and saving

Save a runtime scene:

```csharp
using Gondwana.Scenes.GSCN;

SceneDefinitionSerializer.Instance.Save(
    "Content/Scenes/level1.gscn",
    scene);
```

Load and materialize a runtime scene:

```csharp
Scene scene = SceneDefinitionSerializer.Instance.LoadScene(
    "Content/Scenes/level1.gscn");
```

If tooling only needs the definition model:

```csharp
SceneDefinition definition =
    SceneDefinitionSerializer.Instance.Load(
        "Content/Scenes/level1.gscn");
```

Convert without writing a file:

```csharp
SceneDefinition definition =
    SceneDefinitionSerializer.Instance.FromScene(scene);

string json =
    SceneDefinitionSerializer.Instance.ToJson(definition);
```

A GSCN definition can also be stored in an `AssetsFile` using:

```csharp
AssetTypes.SceneDefinition
```

and loaded through the serializer's assets-file overload.

## Sparse tile definitions

A hand-authored or tool-generated GSCN does not have to write an entry for every grid cell.

For example, a 100 × 100 layer may contain definitions only for cells that differ from their defaults.

When materialized, omitted cells remain ordinary default `SceneLayerTile` instances.

Runtime-to-GSCN conversion currently writes every cell so a runtime snapshot preserves the complete persistent tile state.

## Provenance

`SceneDefinition.Source` records where the definition came from.

`SceneDefinitionSourceKind` supports:

| Kind | Meaning |
| --- | --- |
| `None` | No source is known |
| `LooseDefinitionFile` | Loaded from a loose `.gscn` file |
| `PackedDefinitionFile` | Loaded from a `.gscn` entry in an `AssetsFile` |
| `Generated` | Generated from runtime state or tooling |

Provenance describes the definition's origin. It is not a substitute for scene identity; `SceneDefinition.ID` remains the runtime scene identity.

## Validation

Tooling can validate a definition without constructing a runtime scene:

```csharp
IReadOnlyList<string> errors =
    SceneDefinitionValidator.Validate(definition);
```

Validation checks include:

- duplicate collision groups and profiles
- empty or duplicate navigation profile names, repeated or empty terrain names within a profile, and invalid rule costs
- explicit sprite overrides referencing unknown navigation profiles
- unknown collision-profile group references
- invalid grid or tile dimensions
- duplicate layer IDs
- duplicate or out-of-range tile coordinates
- invalid collision values
- non-finite navigation costs, costs outside 1 through `NavigationGrid.MaximumTraversalCost` and unknown direction flags
- missing frame tilesheet/region information
- invalid frame coordinates
- empty animation keys
- `StartAnimation` without an `AnimationKey`

This makes the definition model suitable for scene tooling: editors can inspect and validate GSCN data before loading runtime rendering or collision infrastructure.

## Standalone GSCN editor

`Tooling/Studio/Gondwana.Tooling.Studio.Scenes.WinForms` provides the standalone Windows GSCN
editor. Gondwana Studio hosts the same public `SceneEditorControl`.

Each scene editor owns an inner DockPanelSuite workspace with:

- Scene structure
- Scene preview
- Tilesheets
- Animations
- Sprites
- Selection preview
- Paint source preview
- [Navigation](Navigation-in-Studio) previews routes and reachable cells for the selected profile.
- [Navigation Profiles](Navigation-in-Studio#compare-two-profiles) edits the scene's terrain rules.
- **Scene properties** shows the active scene definition, including its ID, collision groups, and collision profiles.
- **Scene Layer properties** shows the active layer, including its grid, parallax, and content collections.
- **Tile properties** shows the selected cell. This pane becomes **Sprite properties** when you select a sprite placement.
- Validation

The outer application treats the entire editor as one document. Inner panes can be
split or tabbed only inside that editor. Layouts persist per editor and entry application; the View menu can restore hidden
panes or reset the default layout.

The preview is definition-driven: it does not boot a `GameHost` or register a
runtime `Scene`. It reuses Gondwana's `SceneLayer` coordinate-conversion math
to position the authoring data and composes loaded GTS images by layer Z-order.

The Scene preview uses the same zoom interaction as the GTS editor: **Ctrl+mouse
wheel** and the **− / +** toolbar controls zoom in 1.25× steps, the selector
provides common fixed percentages plus **Fit**, and scrollbars appear when the
zoomed scene exceeds the viewport. A checked **Grid** toolbar button controls
preview grid-line visibility without hiding the selected-tile outline.
The white scene status overlay remains at the bottom center of the viewport while
scrolling and allows pointer input through to the canvas.

Every grid cell has a persistent GUID from the moment you create its layer. Unpainted cells derive their IDs from a saved layer seed and their coordinates. Painting a cell preserves the ID shown in Tile properties. If you move an entry in the Tiles collection, its grid-derived ID follows the destination cell. An explicitly assigned custom ID moves with the entry.

Selecting a grid cell does not create a
tile entry; editing a property or assigning GTS/GANI content does. **Erase selection**
removes explicit entries from the selected cells.

### Selected cells and animation browsing

Selection preview shares the scene's projection cache and defers image rebuilding
while hidden; showing the pane refreshes its current selection.
Its Play/Pause choice persists across new selections, including intervening static
or empty cells and multi-cell selections.

**Animations** groups physical GANI sources (loose documents or packed entries),
then their animation keys. Select a key to see its frames in cycle order in a
single horizontal strip below the tree. Drag keys to assign cycles; drag frame
thumbnails to assign individual frames.

**Selection preview** shows the selected scene-grid cell, with identifying text beneath
the image. An assigned animation cycles with Play/Pause controls; a static cell
shows its frame. Fit and fixed zoom options are available. A multiple-cell
selection is composited as a static image, preserving grid projection, transforms,
and overhang; it never runs partial animations.

**Paint source preview** shows the GTS frame or GANI cycle currently chosen for
painting. It follows the active source browser independently of the selected scene
cells, with its own Play/Pause and Fit/1x/2x/4x zoom controls and identifying caption.
It appears below Tilesheets by default. A blue **Scene selection** header identifies
the selected-cell preview; an amber **Paint source** header identifies the paint
preview. Distinct icons and text keep their roles clear without relying on color.
Existing saved layouts retain the selected-cell pane’s position; use the View menu
to show either preview or reset the editor layout. Each preview remembers its own
Play/Pause choice. Pane tabs fit their titles when enough width is available.

The **Tile properties** `Frame` and `AnimationKey` dropdowns show a thumbnail beside
each choice and retain that image-and-text display after selection. `Frame` lists
frames from the scene's associated GTS sources; choosing one clears `AnimationKey`
and `StartAnimation`. `AnimationKey` lists valid loaded keys and updates the frame
to the cycle's first frame while preserving the existing animator flags. Both
include **(none)**; unresolved current values stay visible for diagnosis.
The toolbar wraps as the pane narrows. Property edits continue to affect only the active cell; selection
commands and drops onto Selection preview apply to the whole selection. Browsing and preview
playback do not edit the scene or change runtime playback settings.

### Dragging resources onto a scene

Select a visible layer in **Scene Structure**, then drop an individual GTS frame
or a GANI animation onto the highlighted cell in **Scene Preview**. Use the
scene's **Tilesheets** or **Animations** tree in Studio or the
standalone scene editor. In Studio, you can also drag from a saved GTS Image pane,
from GANI's Tilesheets pane, or from the **Drag animation** handle in a saved
GANI Preview pane. Arrange or float the document tabs so both panes are visible.
The handle uses the selected GANI definition.

To add sources without painting a tile, drop a GTS file onto **Tilesheets** or a GANI file onto **Animations** from the Working Directory. Studio also accepts exact packed entries. For a file containing several tilesheets or cycles, Ctrl-click individual entries, Shift-click a range, or press Ctrl+A for all, then choose **Add**. Each entry shows the corresponding tilesheet or cycle icon. One Undo removes all sources added by that drop. Drag the horizontal divider in **Animations** to adjust the space available for the source tree and frame strip.

Each drop onto **Scene preview** assigns one cell and keeps the current editing tool.
Dropping onto the separate **Selection preview** pane assigns every selected cell as one
undoable edit, including source registration. A frame drop
preserves any existing animation settings. An animation drop assigns its first
frame and enables and starts the animator. Both preserve the cell's collision,
transform, visibility, and other placement properties.

The editor checks the saved source on release and reuses or registers its exact
loose file or packed entry. An animation's explicit GTS dependencies take
precedence over scene sources of the same name. If it has no explicit source for
a frame, the scene must already declare that GTS member. One Undo or Redo
includes the cell assignment and any source added by the drop. Check
**Validation** for a rejected source.

### Visual map editing

The shared Scene Preview toolbar in Studio and the standalone editor provides:

- **Select**: click an active cell, or drag an inclusive rectangle in layer grid coordinates.
- **Paint / Erase**: hold the left button to brush across cells; each stroke is one Undo step.
- **Rectangle Paint / Rectangle Erase**: drag either direction to preview projected cell outlines; release to commit the whole rectangle as one Undo step.
- **Fill**: click to replace the connected region matching the initial cell's assignment. The operation commits on release; dragging does not change its starting cell.

Their popup tooltips are **Select tiles**, **Draw**, **Erase**, **Draw block**,
**Erase block**, and **Flood fill**, respectively.

Select a visible layer in Scene Structure before editing. Paint, Rectangle Paint,
Fill, and Apply to selection use the **last-selected source kind**: either a valid
GTS frame or GANI animation. The source label identifies that choice. Missing or
unresolved sources reject painting; tools never add dependencies automatically.
Frame assignment retains the exact tilesheet, region and frame coordinates.
Animation assignment sets the cycle key, enables and starts the animator, and
assigns its first preview frame. Assigning a static GTS frame clears `AnimationKey`
so an existing animation cannot override the new frame. These replacement rules
also apply to source-pane assignment commands and resource drops, including when
the static frame already matches the animation's initial frame. Unrelated tile
properties remain unchanged.

Fill compares frame identity and authored AnimationKey, EnableAnimator and
StartAnimation, not collision, transform, visibility, fog, ID or nickname. Cells
with different placement metadata can be filled together while retaining their
own metadata. Empty cells and metadata-only cells with no assignment match.
Square-derived layouts use four grid neighbors; flat-top hex columns and
pointed-top hex rows use their six edge-sharing staggered neighbors. Filling is
bounded by the selected layer and does not wrap.

**Paint source preview** contains the icon-only **Apply Paint source to Scene
selection** button. It assigns the active GTS frame or GANI cycle to every
highlighted cell, including empty cells and a single-cell selection. It is
disabled when no valid paint source is selected.

The **Tilesheets** and **Animations** panes each provide the same operation through
an icon-and-text **Assign** button. Tilesheets enables Assign only when its frame
is the active paint source; Animations enables Assign only when its animation key
is the active paint source. A physical GANI file node is not a paintable cycle.
Press Enter on an animation member or use **Assign** to apply it to the full selection. Double-clicking a source file, animation member, or tilesheet region opens that source in its editor. Double-clicking a frame thumbnail still assigns the frame.

The icon-only **Erase selection** button stays in **Selection preview**. It removes
all authored tile data from every selected cell, including static frames, assigned
animations, and other tile settings. **Tile properties** retains both Apply and
Erase. Each action is one Undo operation, and the selected rectangle is preserved
through editing and undo/redo.

**Bulk Update**, in **Tile properties**, opens a resizable dialog for multi-cell selections. The button is
disabled for a single selected cell or a selection containing no authored tiles.
Drag the divider to adjust the property checklist and value editor, or maximize
the dialog. Instructions and buttons adapt to the displayed text size.
Check each property to apply and enter its value. Mixed properties show a blank
value labeled `(mixed)` until explicitly set. Unchecked properties, tile IDs,
nicknames and empty cells are preserved. Tile property fields continue to edit only
the active cell; the active-cell notice is visible only for multi-cell selections.
Choosing a loaded `AnimationKey` in Tile Properties or Bulk Update also sets
`Frame` to that animation's first frame. A confirmed bulk edit is one Undo operation.

The transform commands in **Tile properties** still affect the active cell only.
All of these buttons have popup help explaining the action and its scope.

With the preview focused, **Arrow keys** move the active cell and **Shift+Arrow**
extends a grid rectangle, bounded by the layer. **Escape** cancels a pending
gesture or collapses an expanded selection. Property editors and source inputs
retain their own keyboard behavior. Ctrl+Z, Ctrl+Y and Ctrl+Shift+Z use the existing
document history routing. Capture loss, tool/layer/member changes and disposal
cancel pending gestures; Save cancels a pending gesture before saving.

Selection and previews never materialize tiles. Erasing removes the full explicit
tile definition. Undo restores each cell's previous metadata or sparse absence;
unchanged operations add no history. Area operations affecting more than 10,000
cells require confirmation before mutation and may consume substantial history
memory or evict older entries. Large edits run synchronously; cancel at the
confirmation or before releasing a rectangle gesture.

All seven coordinate projections use the existing preview mapping and cell
outlines, including zoom, scroll offsets and layer origins. Rectangles describe
grid membership, not overlapping screen-space image bounds. Copy/paste, Select
All, line tools and custom patterns are not provided. Cross-editor drag-and-drop
(#525) and external content monitoring (#465) remain separate work.

When a scene lacks source metadata, add the GTS, GANI or GSPR source explicitly.
Opening the scene does not bind nearby files by logical name.

## In short

1. GSCN is the portable definition format for Gondwana scenes.
2. Each layer owns its grid cells and sprite placements. Placements reference reusable templates by `TemplateKey`.
3. Frames reference registered tilesheets by logical name, region, and coordinates.
4. Animations reference registered GANI/cycle definitions by logical `AnimationKey`.
5. Optional `TilesheetSources`, `AnimationSources` and `SpriteSources` locate authoring definitions without changing runtime resolution.
6. Assignment and automatic start are separate; GSCN does not embed animator runtime state.
7. For scene tiles, `CollisionType` determines `CollisionsEnabled`. Sprite templates can set a separate override.
8. `*ByFrame` flags allow a scene tile to follow GTS frame collision metadata.
9. Applications register required tilesheets, cycles, machines and sprite templates before materializing scenes.
10. The runtime, Studio and the standalone editor use the same definition model.

## Visual sprite placement

Each layer owns an ordered `Sprites` collection. Every placement supplies a nonblank GSPR `TemplateKey` and optional explicit overrides. GSPR owns the reusable sprite configuration; GSCN owns its scene placement. The enclosing layer supplies the destination. Leave the GUID out to generate a new instance. Coordinates use the layer’s fractional grid units.

```json
{
  "Definitions": [{
    "ID": "Dungeon",
    "SpriteSources": [{ "TemplateKey": "Goblin", "Kind": "LooseDefinitionFile", "GsprPath": "actors.gspr" }],
    "Layers": [{
      "ID": "Actors", "Columns": 12, "Rows": 12, "TileWidth": 32, "TileHeight": 32,
      "Sprites": [
        { "Nickname": "Guard", "TemplateKey": "Goblin", "Position": { "X": 5, "Y": 8 } },
        { "TemplateKey": "Goblin", "Overrides": { "Visible": false, "Rotation": 0, "AnimationKey": null, "StartAnimation": false } }
      ]
    }]
  }]
}
```

A missing override inherits the template’s value at instantiation. Explicit false, zero, an empty size, or a null optional resource persists as an authored choice even if the template currently agrees.

### Sprite navigation overrides

Double-click a placement and expand **Navigation** in **Sprite properties**. The **NavigationProfileName** dropdown lists the scene's profiles. Choose **(No profile)** to use base grid rules for this sprite. **Reset to template** restores the GSPR assignment.

| Placement JSON | Result |
| --- | --- |
| `{ "TemplateKey": "Guard" }` | Inherits the GSPR template's profile name. |
| `{ "TemplateKey": "Guard", "Overrides": { "NavigationProfileName": "Swimmer" } }` | Selects the scene's Swimmer profile for this guard. |
| `{ "TemplateKey": "Guard", "Overrides": { "NavigationProfileName": null } }` | Clears the profile for this guard. |

Run `gondwana scene validate worlds.gscn` or `gondwana assets validate game.gaf --pack` to check inherited names after the templates resolve. Standalone sprite validation has no scene registry to check. If the effective name is missing from the scene, add the profile or change the assignment before loading the scene. See the [CLI cheatsheet](Gondwana-CLI-Cheatsheet#native-definition-inspection) for input options.

### Sprite state overrides

Select a placed sprite and open **Sprites → Placement states…**. The machine and starting state can each inherit the template setting. Choose a different machine or switch to local states for this instance. **Use default state** explicitly requests the machine default or first local state. Save and reopen the GSCN to inspect the override. Other placements of the same template retain their own settings.

Each placement inherits the template's machine, starting state and playback setting. To place a second rooster already walking while the first starts idle, override just the state on the second placement.

```json
{
  "TemplateKey": "rooster",
  "Nickname": "patrol",
  "Overrides": { "CurrentState": "Walk" }
}
```

Set `Overrides.AnimationStateMachineKey` to another registered machine to use its default state, or also specify a valid `CurrentState`. An explicit `null` machine key clears the inherited binding. A placement can then supply its own `ValidStates` list. An omitted list inherits the template's local names and an empty list clears them. An explicit `null` starting state selects the effective machine default or first local state. Override `StartAnimation` to control initial playback independently.

Capturing a running scene saves each sprite's accepted logical state. Reopening starts in that state using the authored startup setting. A transition clip, elapsed time and temporary frame are playback details. Scene-layer tiles continue to use their ordinary animator and selected cycle.

### Sprites pane

The GSCN editor's **Sprites** pane lists the template members associated with the selected scene definition, with thumbnails, exact loose/GAF identities, and placement counts across all layers. Missing or ambiguous sources remain visible with diagnostics. **Add GSPR…** and **Add from GAF…** select logical members and persist their associations through the normal scene Save and Undo workflow. An unused association is valid. Re-adding the same exact source is a no-op; a different source with the same case-insensitive template key reports a conflict. **Remove** is disabled while any placement uses that key. Removing an instance retains its source association.

You can also drag a GSPR file from the Working Directory onto the list or preview in **Sprites**. A file containing one template adds it immediately. For multiple templates, select the entries with the sprite icon and choose **Add**. Ctrl-click, Shift-click, and Ctrl+A work as in the Tilesheets and Animations panes. One Undo removes the entire addition. Use **Place** when you want to create an instance on a layer.

Use **Change source…** on a template to select a replacement GSPR or GAF entry
with the same key. Placements and their overrides stay intact. Undo restores the
previous source. The three source collections in **Scene properties** are
read-only. You can copy a path there and manage associations in **Tilesheets**,
**Animations**, or **Sprites**.

Select a template to inspect its static or animated preview using Fit/zoom and Play/Pause. Preview selection and playback do not dirty the scene. Double-click a GSPR file to open the document. Double-click a template, or use **Open source**, to open its exact document and logical member. Studio reuses an existing tab. The standalone Scene editor launches Studio for exact loose and packed source editing.

Select the destination layer and use **Place**, then click the destination in **Scene preview**; **Escape** cancels. A placement ghost follows the pointer. Dragging a template row or a GSPR editor's **Drag template** into Scene preview also creates an instance. Placement snaps to the layer grid, with **Alt** allowing fractional coordinates. Each instance has a fresh ID, and adding a missing source association together with its placement is one Undo action.

### Instance editing

**Scene structure** lists placements beneath their owning layers, including hidden or unresolved instances. Canvas and tree instance selection stay synchronized, and selecting an instance selects its layer. The instance context menu provides **Properties**, **Duplicate placement**, **Remove placement**, and **Select template source**. A duplicate receives independent overrides and a fresh ID at a one-cell offset in each grid direction.

Double-click a placement to focus its **Sprite properties** pane. Edits to the nickname, position, layer, or sprite settings enter scene history immediately. **Reset to template** restores the selected setting from GSPR. Open template edits refresh inherited previews. The scene history owns source associations, placement edits, and undo.

Load the required GTS artwork and GANI cycles, register the GSPR templates, then load the GSCN. Optional `SpriteSources` use `TemplateKey`, with `GsprPath` for a loose source or `AssetsFilePath` and `AssetEntryName` for a packed source. The logical key selects the exact GSPR member. Overridden resources can use the scene’s direct artwork and animation sources.

`FromScene` captures sprites on the scene’s layers. Each sprite must retain its exact registered originating template; capture calculates instance overrides against that template's current defaults. Capture fails with a sprite/layer diagnostic if a sprite has no template or the original template was removed or replaced. Capture preserves current representable values and omits elapsed playback, movement velocity, callbacks and other gameplay state.

Every saved placement must reference a template. Older placement records containing an embedded `Configuration` are rejected on load, including records that also contain a template key. Move those sprite settings into a GSPR definition and reference its key before loading the scene. Scene loading and saving do not generate GSPR files automatically.

## Runtime Scene Viewer

The reusable GSCN editor provides **View Scene** on its preview toolbar, both in standalone Scene tooling and in Gondwana Studio. It launches `Gondwana.Tooling.Studio.SceneViewer.WinForms` in a separate process, isolating Engine singleton state from the authoring application.

Build the Viewer in the editor's configuration, or deploy its complete output beside the editor, in a `SceneViewer` subfolder, or in the sibling Viewer application directory. The launcher skips incomplete apphost copies left by older builds; the executable, managed assembly, dependency manifest and runtime configuration must be present together. A missing complete installation reports an error instead of silently launching a broken copy.

```powershell
Gondwana.Tooling.Studio.SceneViewer.WinForms.exe --scene "Content\Scenes\level1.gscn"
```

The viewer resolves the saved GSCN's GTS and GANI dependencies (including GANI tilesheet sources) from local definitions with explicit authored source fallback, registers runtime content, and calls `SceneDefinitionSerializer.Instance.ToScene`. It also resolves the GTS frames and GANI cycles used by the selected GSPR templates and scene placements. Gondwana owns animation playback, frame transforms and associated geometry, layer projection, wrapping, parallax, and rendering. The viewer uses the current WinForms GPU host lifecycle.

WASD or arrows move the camera continuously; Shift accelerates; the mouse wheel changes runtime viewport zoom; Home resets position/zoom; Esc closes. The resizable window uses normal runtime presentation scaling.

Scene Viewer reads saved GSPR files. A new or dirty loose GSCN needs a successful save before launch. Studio can launch a packed GSCN from a temporary snapshot. **Scene Preview** remains lightweight, editable, definition-driven, and Engine-free, with representative/static animation frames. It is not replaced by the viewer.

For a loose scene, the Viewer content root defaults to the directory containing the opened GSCN. For a packed scene, Studio supplies the original content directory alongside the temporary snapshot. It scans that directory non-recursively for loose GTS/GANI/GSPR files and typed definitions in adjacent GAFs. Logical GTS names and GANI keys resolve with **loose definition > packed definition > explicit source fallback**. GANI → GTS and GSPR → GTS follow the same policy. Fallback paths are relative to the containing definition or archive.

When several packed tilesheets share a name, the Viewer checks the archive path and GTS entry saved in the scene, animation, or sprite template. If that address identifies exactly one candidate, the Viewer uses it. References that supply only the tilesheet name share that selection regardless of placement order. A loose override still takes precedence. Unresolved ties and conflicting references to different sources for one tilesheet produce diagnostics listing the sources.

Scene Viewer resolves the exact GSPR member for each referenced template key. An explicit source can point outside the scene directory. Without an explicit source, the viewer searches neighboring GSPR files and typed GAF entries and reports ambiguous keys.
