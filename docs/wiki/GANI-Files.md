**Animations & State Machines** is Gondwana’s `.gani` format. A file can contain animation cycles, sprite state machines, or both. Tiles play cycles directly. Sprites can play cycles directly or bind a state machine that selects cycles as their state changes.

Game code accesses this serializer through `Engine.Instance.Serializers.Animations`.
The direct `.Instance` examples below also support independent authoring tools without
engine initialization. Both paths expose the same stateless serializer.

## Runtime and authoring boundaries

Each cycle’s `TilesheetSources` and the document’s `AnimationSources` locate definitions for editors. They are optional authoring metadata,
not instructions to load runtime dependencies. The application must register the required
runtime resources before materialization; logical identities and required runtime properties
are still validated and resolved normally.

- `AnimationDefinitionValidator.ValidateRuntime(definition)` checks runtime structure only.
- `ValidateAuthoring(definition)` checks optional source identities, kinds, and loose/packed locations.
- `Validate(definition)` and `AnimationDefinitionSerializer.Instance.ValidateDocument(document)` combine both.
  Structural validators do not open files; contextual checks remain in tooling.

Direct and document materialization and `LoadAllCycles` use runtime validation. Runtime
convenience loaders for loose files, streams, and typed GAF entries tolerate representable
invalid optional source entries, including null entries. Authoring `FromJson`,
`FromDocumentJson`, `Load`, `LoadDocument`, and `LoadAll` retain their strict collection
structure checks. Both paths reject malformed JSON and invalid document envelopes;
materialization still rejects missing runtime dependencies and invalid runtime data.

```csharp
var definition = AnimationDefinitionSerializer.Instance.FromCycle(
    cycle,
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

One physical `.gani` file holds animation cycles in `Definitions` and can also hold sprite state machines in `StateMachines`. A machine-only document can reference cycles from another GANI.
Cycles and machines each have their own set of non-empty, case-insensitive keys. A cycle and a machine may share a key.
The document location (loose path, or GAF path plus typed entry name) is independent
of that logical identity.

```json
{
  "Definitions": [
    { "Key": "first" },
    { "Key": "second" }
  ]
}
```

This illustrates the envelope and identities; supply the normal format-specific fields
shown below for complete definitions. The same envelope is stored as the bytes of a
single `AssetTypes.AnimationDefinition` GAF entry. GAF remains a typed binary container;
loading or saving a document does not create entries for individual members.

```csharp
var selected = AnimationDefinitionSerializer.Instance.Load("content.gani", "second");
var definitions = AnimationDefinitionSerializer.Instance.LoadAll("content.gani");
var document = AnimationDefinitionSerializer.Instance.LoadDocument("content.gani");
AnimationDefinitionSerializer.Instance.SaveDocument("copy.gani", document);
// For cycles without state machines or shared external references:
AnimationDefinitionSerializer.Instance.SaveAll("cycles.gani", definitions);

var packed = AnimationDefinitionSerializer.Instance.Load(assetsFile, "content.gani", "second");
var packedMembers = AnimationDefinitionSerializer.Instance.LoadAll(assetsFile, "content.gani");
```

`LoadDocument`, `LoadAll`, and member-selecting `Load` also accept readable streams and
leave them open. Anonymous streams do not claim physical-source provenance.
`ValidateDocument` reports structural and per-member validation errors, qualified by
logical identity. Parsing rejects null member lists, null members, duplicate identities,
and mixed singleton/envelope objects. Authoring drafts may be structurally valid but
incomplete; runtime materialization runs the format validator.

Existing singleton JSON without an envelope continues to load. `Load(path)` and other
singleton cycle APIs require exactly one cycle when no key is supplied. `LoadAll` returns only cycles, even if the document also contains machines. `Save(path, definition)` writes a canonical one-member envelope.
`ToJson(definition)` retains the single-definition JSON projection for existing callers;
use `ToDocumentJson(document)` for canonical document JSON. Singleton JSON examples
below remain supported and can also be placed inside the envelope.

The editor's **Definition** toolbar selects, adds, duplicates, removes, and renames roots.
Saving writes every member, and Save As rebases references for every member without
modifying unrelated content. At least one member remains in an editable session.

Use `AnimationDefinitionSerializer.Instance.LoadAllCycles` to register cycles and then machines.
It returns only the cycles, so a machine-only document returns an empty list even after successful registration. Retrieve a machine with `AnimationManager.Instance.GetStateMachine(key)`. `LoadCycle` alone does not register machines.

Load-all operations roll back newly created runtime content if a member fails.
For physical packaging, export, move, and deletion workflows, see [Assets Files](Assets-Files). These operations preserve logical member identities; [Reference Relocation](Reference-Relocation) describes scope and safety guarantees.

The shared [Import definition workflow](Studio-and-Desktop-Tools#import-into-an-open-document) appends independent members to an open document without changing the source file.

Each frame may specify `DurationSeconds`, a finite positive display duration.
Omitting it (or using null) retains the cycle's `ThrottleTime`. Timing belongs
to a sequence occurrence, so the same image can appear twice with different
durations. Runtime playback and Studio preview use the currently displayed
frame's duration, including the return leg of ping-pong playback. Select a frame
in Studio to edit **DurationSeconds** in the **Frame** pane; clear it (null) to use
**Throttle time**. Duration overrides must be positive decimal seconds. Throttle time
accepts non-negative decimal seconds and an empty edit becomes 0 (never null).

For cycles with explicit frame durations, `TotalCycleTime` sums display durations
(counting interior ping-pong frames twice). Simple cycles include the final
frame's display duration. Cycles without overrides retain their historical total
time calculation, including Simple's transition-time convention. A zero legacy
`ThrottleTime` still stops playback safely; explicit overrides must be positive.

Each member of `Definitions` describes one reusable cycle. The optional `StateMachines` collection shares the same document envelope.

The format lives under:

```text
Gondwana.Drawing.Animation.GANI
```

and follows the same definition-file approach used by GTS and GSCN.

---

## Contents

- [What GANI represents](#what-gani-represents)
- [Relationship to GTS](#relationship-to-gts)
- [Relationship to GSCN](#relationship-to-gscn)
- [Definition model](#definition-model)
- [Example](#example)
- [Loading and saving](#loading-and-saving)
- [Runtime materialization](#runtime-materialization)
- [Cycle completion](#cycle-completion)
- [Optional sprite state machines](#optional-sprite-state-machines)
- [Validation](#validation)
- [Packed GANI definitions](#packed-gani-definitions)
- [Provenance](#provenance)
- [Tooling model](#tooling-model)
- [Where to read next](#where-to-read-next)

---

## What GANI represents

At runtime Gondwana animation is built from:

```text
Tilesheet
   |
   v
Frame
   |
   v
FrameSequence
   |
   v
Cycle
   |
   v
Animator
```

GANI represents the reusable definition portion of that pipeline:

```text
.gts / registered tilesheet frames
            |
            v
     AnimationDefinition
            |
            v
          Cycle
            |
            v
         Animator
```

A GANI file does **not** store per-object playback state such as:

- which tile or sprite is currently using the animation
- the current frame index of an animator
- whether one specific animator is paused
- animator events
- the owning `Tile`

Those remain runtime concerns.

Each animation definition corresponds to one reusable `Cycle`. Each state-machine definition describes a reusable `AnimationStateMachine`. A bound sprite maintains its own current state and parameter values.

---

## Relationship to GTS

GANI depends on tilesheet frames.

It does not embed a `Tilesheet` or copy GTS image/region metadata into the animation file. Each animation frame stores a lightweight runtime reference:

```text
Tilesheet logical name
Region name
X tile
Y tile
```

For example:

```json
{
  "Tilesheet": "world",
  "RegionName": "water",
  "XTile": 1,
  "YTile": 0
}
```

The corresponding tilesheet must be registered before the GANI definition is materialized into a runtime `Cycle`.

For authoring tools, GANI can also record where that logical tilesheet definition came from through `TilesheetSources`. A loose source can point to a relative `.gts` path, while the model also has a packed form for a GTS entry inside a Gondwana assets file:

```json
"TilesheetSources": [
  {
    "Tilesheet": "world",
    "Kind": "LooseDefinitionFile",
    "GtsPath": "../tiles/world.gts"
  }
]
```

`AnimationDefinitionSerializer.Instance.FromCycle()` records a GTS source location for each
distinct referenced tilesheet whose runtime definition matches its recorded
provenance. Tilesheets without matching provenance are referenced by logical name
only. `Save(path, cycle)` stores source paths relative to the destination GANI file.

These source entries are **authoring/dependency metadata**. They help editors reopen the correct GTS definitions, but runtime materialization does not load those files. `AnimationDefinitionSerializer.Instance.ToCycle(...)` still resolves frame references through `TilesheetRegistry`.

Relative source paths are interpreted from the containing GANI file.

That gives Gondwana a clear dependency direction:

```text
.gts
 |
 v
.gani
```

Changing the source GTS can therefore update the frames available to animations without duplicating tilesheet definitions inside every animation file.

---

## Relationship to GSCN

GSCN scene tiles can assign a reusable GANI animation by logical key:

```json
"AnimationKey": "actor.walk",
"StartAnimation": true
```

The scene file stores only the key and whether the assignment should begin playing
when the scene is materialized. It does not copy the GANI frames or serialize the
runtime `Cycle`/`Animator` graph.

The complete definition dependency direction is therefore:

```text
.gts
 |
 v
.gani
 |
 v
.gscn
```

When materializing a GSCN that contains an `AnimationKey`, the corresponding GANI
cycle must already be registered. Load the required animations before materializing the scene.

## Definition model

The root type is:

```csharp
AnimationDefinition
```

Its persistent fields are:

| Property | Meaning |
| --- | --- |
| `Key` | Global animation/cycle key |
| `ThrottleTime` | Seconds between frame transitions |
| `CycleType` | `Simple`, `Repeating`, or `PingPong` |
| `HideTileOnCycleEnd` | Runtime cycle behavior flag |
| `TilesheetSources` | Optional authoring-time locations for logical GTS dependencies |
| `Frames` | Ordered lightweight GTS frame references |
| `Source` | Definition provenance |

The serializer ignores unknown properties inside a cycle definition and omits them on save.

Each `AnimationTilesheetSourceDefinition` contains:

| Property | Meaning |
| --- | --- |
| `Tilesheet` | Logical tilesheet name matched by animation frames |
| `Kind` | `LooseDefinitionFile` or `PackedDefinitionFile` |
| `GtsPath` | Loose GTS path, preferably relative to the GANI file |
| `AssetsFilePath` | Assets-file path for a packed GTS source |
| `AssetEntryName` | Packed GTS entry name |

Each `AnimationFrameDefinition` contains:

| Property | Meaning |
| --- | --- |
| `Tilesheet` | Registered tilesheet name |
| `RegionName` | Region within that tilesheet |
| `XTile` | Zero-based frame column |
| `YTile` | Zero-based frame row |

The definition deliberately does not persist `FrameSequence`'s current playback index or internal direction state.

---

## Example

A repeating water animation could be written as:

```json
{
  "Key": "world.water",
  "ThrottleTime": 0.18,
  "CycleType": "Repeating",
  "HideTileOnCycleEnd": false,
  "TilesheetSources": [
    {
      "Tilesheet": "world",
      "Kind": "LooseDefinitionFile",
      "GtsPath": "../tiles/world.gts"
    }
  ],
  "Frames": [
    {
      "Tilesheet": "world",
      "RegionName": "water",
      "XTile": 0,
      "YTile": 0
    },
    {
      "Tilesheet": "world",
      "RegionName": "water",
      "XTile": 1,
      "YTile": 0
    },
    {
      "Tilesheet": "world",
      "RegionName": "water",
      "XTile": 2,
      "YTile": 0
    }
  ]
}
```

The file contains no `$id`, `$ref`, embedded `Tilesheet`, or runtime `Animator` object graph.

---

## Loading and saving

Load a definition without creating a runtime cycle:

```csharp
using Gondwana.Drawing.Animation.GANI;

AnimationDefinition definition =
    AnimationDefinitionSerializer.Instance.Load("animations/water.gani");
```

Save a definition:

```csharp
AnimationDefinitionSerializer.Instance.Save(
    "animations/water.gani",
    definition);
```

A runtime `Cycle` can also be converted directly:

```csharp
AnimationDefinition definition =
    AnimationDefinitionSerializer.Instance.FromCycle(cycle);

AnimationDefinitionSerializer.Instance.Save(
    "animations/water.gani",
    cycle);
```

For in-memory workflows:

```csharp
string json =
    AnimationDefinitionSerializer.Instance.ToJson(definition);

AnimationDefinition restored =
    AnimationDefinitionSerializer.Instance.FromJson(json);
```

These methods use the GANI definition serializer settings.

---

## Runtime materialization

Referenced tilesheets must already be registered.

Then:

```csharp
Cycle cycle =
    AnimationDefinitionSerializer.Instance.LoadCycle(
        "animations/water.gani");
```

or:

```csharp
Cycle cycle =
    AnimationDefinitionSerializer.Instance.ToCycle(definition);
```

Materialization:

1. validates the definition
2. resolves each logical frame reference through `TilesheetRegistry`
3. builds a runtime `FrameSequence`
4. creates/registers the `Cycle`

A missing tilesheet, missing region, or out-of-range frame coordinate fails with an `InvalidDataException` rather than silently substituting another frame.

`TilesheetSources` is not consulted by runtime materialization. A stale or unavailable authoring path does not replace the normal registry-based runtime dependency model.

---

## Cycle completion

A standalone Simple cycle finishes on its last frame. Repeating and PingPong cycles keep playing. A sprite that should return from `attack` to `idle` can declare an **OnCycleEnd** transition between those states. For a plain tile, handle `Animator.Stopped` and start the desired cycle when `StopReason` is `Completed`.

---

## Optional sprite state machines

In Studio or the standalone GANI tool, open **State machines** alongside **Animations**. Select a machine or choose **+ Machine**. Its **Machine key** and **Default state** appear directly under the toolbar. The two toolbar buttons follow the selected machine, state, or parameter. Right-click **States** or **Parameters** to add a child, or right-click an individual state or parameter to remove it. Drag the vertical divider in the tree to resize the name and dropdown columns, or focus the tree and press **Ctrl+Left** or **Ctrl+Right**. The horizontal divider below the tree controls the height of the lower editor. Expand the machine’s **States** group to see its states with a **Cycle (optional)** dropdown on each row. Selecting a state previews that specific state, including when another state shares its cycle.

- The state tree, **Parameters**, and **Conditions** list names alphabetically, ignoring case. Conditions use the parameter name.
- Use **+ State** to create a state. Double-click its name or press **F2** to edit it inline. Press **F4** to open its cycle dropdown. The outlined node marks a state, and the play icon identifies an animation cycle. Choose the blank entry to clear the assignment. With a state selected, **− State** or **Delete** removes it and its incoming and outgoing transitions in one undoable edit. Its cycle and frames stay available in **Animations**.
- Set the **Default state** at the top. Removing the state currently playing switches the machine preview to its default. Removing the default makes the first remaining state alphabetically the new default. Every machine needs at least one state.
- Expand the sibling **Parameters** group. **+ Parameter** adds a Boolean input. Double-click its name or press **F2** to rename it. Every parameter needs a type. Use the dropdown beside its name (or press **F4**) to choose **Boolean** (toggle switch), **Number** (number sign), or **Trigger** (lightning bolt). **− Parameter** lists any transitions whose conditions still use the input. Remove those conditions to enable the removal. The sliders icon marks parameter names in the tree and the choices under **Transitions → Conditions**.
- On **Transitions**, select an edge or add one. Set its **From**, **To**, **Timing**, and **Priority** inline. Use the up and down arrows to break ties between eligible transitions of equal priority. Under **Transition clips**, the arrows set the playback order of the Simple cycles. **Conditions** pairs each input with a comparison and, for numeric inputs, a value.

To remove an entire machine, select its gear row in the tree and click **− Machine** on the pane toolbar. The GANI must retain at least one local animation or state machine.

**Apply** records the pending machine and transition edits as one undoable change. Preview uses the last successfully applied parameters and conditions. After **Apply**, new parameters appear in the Preview toolbar immediately. **Revert** restores the machine’s applied settings. Saving or selecting another machine also applies valid edits. If validation fails, the editor shows the error and keeps the draft available for correction.

**Add transition** chooses an unused pair of different states, starting with the default state as the source. The button disables when every such pair is in use. If you edit two transitions to have the same **From** and **To**, saving identifies the duplicate. Change one endpoint or remove one copy, click **Apply**, and save again.

Before applying, **Edit → Undo** restores the last applied machine. A valid draft can be redone. While typing, **Ctrl+Z** first undoes text in the active field. Closing a modified GANI offers the choice to save, discard, or cancel, including when the current draft is incomplete.

The **Timing** selector controls when an edge can run. **Conditional** (the default) evaluates declared conditions and leaves an edge with no conditions available for direct state requests. **Automatic** also allows an unconditional edge on update. **OnCycleEnd** requires the source state to play a Simple cycle and waits for its natural completion and any declared conditions. A manual stop does not complete the cycle. An edge with no transition clips enters its destination immediately. Cycles used exclusively by transitions appear beneath the state rows. Click one to inspect the clip directly in the docked **Preview**, or select the machine to start at its default state. Use **Set state** or evaluate a parameter to try a transition. Selecting a cycle from **Animations** hides the machine controls. To associate another cycle, drag its node from **Animations**, hover over the **State machines** tab, and drop on the target machine. For example, dropping `adventurer.run` fills an unmapped `run` state or adds a new one. An occupied name gets a numeric suffix. Repeating a drop has no effect. A GANI can contain only machines and reference cycles from another GANI.

A document can declare a named machine alongside its cycles. This complete example uses `rooster.walk` and `rooster.rise` from previously registered cycles.

```json
{
  "Definitions": [],
  "StateMachines": [{
    "Key": "rooster.movement",
    "DefaultState": "Idle",
    "States": [
      { "Name": "Idle" },
      { "Name": "Walk", "AnimationKey": "rooster.walk" }
    ],
    "Parameters": [{ "Name": "moving", "Kind": "Boolean" }],
    "Transitions": [{
      "From": "Idle", "To": "Walk",
      "AnimationKeys": ["rooster.rise"],
      "Conditions": [{ "Parameter": "moving", "Comparison": "IsTrue" }]
    }]
  }]
}
```

`LoadAllCycles` materializes the document’s cycles first and then registers its machines. It accepts a loose filename, readable stream, or typed GAF entry. State names are unique within their machine and keys are case-insensitive. State mappings can use local or previously registered cycles. Each transition clip must be a playable `Simple` cycle.

```csharp
AnimationDefinitionSerializer.Instance.LoadAllCycles("movement.gani");
var movement = AnimationManager.Instance.GetStateMachine("rooster.movement");
rooster.BindStateMachine(movement);
rooster.StateMachine!.SetBoolean("moving", true);
```

A machine takes effect when bound to a `Sprite`. Fixed `SceneLayerTile` cells and unbound sprites continue to play cycles with the base `Tile` animator. Game code can construct the same machine, cycles and sprite entirely in memory. [Code-first example](Tile-Animation#code-first-sprite-state-machines)

Use `LoadDocument` and `SaveDocument` to edit or relocate the complete document. The cycle-only `Save` and `SaveAll` APIs reject writes that would discard machine definitions. The Studio and standalone cycle editors preserve machine data when editing cycles.

## Validation

Definitions can be checked without creating runtime objects:

```csharp
IReadOnlyList<string> errors =
    AnimationDefinitionValidator.Validate(definition);
```

Structural validation includes:

- non-empty animation key
- finite, non-negative throttle time
- valid `CycleType`
- at least one frame
- non-empty tilesheet and region names
- non-negative frame coordinates
- null frame entries
- duplicate or malformed tilesheet-source entries

Tilesheet existence and actual region bounds are checked during materialization, because those checks require the referenced runtime tilesheets.

---

## Packed GANI definitions

A GANI document can also be stored in a Gondwana assets file using:

```csharp
AssetTypes.AnimationDefinition
```

Load a packed definition with:

```csharp
AnimationDefinition definition =
    AnimationDefinitionSerializer.Instance.Load(
        assetsFile,
        "animations/world.water.gani");
```

Or materialize it directly:

```csharp
Cycle cycle =
    AnimationDefinitionSerializer.Instance.LoadCycle(
        assetsFile,
        "animations/world.water.gani");
```

Referenced tilesheets still need to be registered before runtime materialization.

---

## Provenance

`AnimationDefinition.Source` records where the definition came from.

`AnimationDefinitionSourceKind` supports:

| Kind | Meaning |
| --- | --- |
| `None` | No source is known |
| `LooseDefinitionFile` | Loaded from a loose `.gani` file |
| `PackedDefinitionFile` | Loaded from a GANI entry in an `AssetsFile` |
| `Generated` | Generated from a runtime cycle or tooling |

Provenance describes the definition's origin. The animation's runtime identity is still `AnimationDefinition.Key`.

---

## Tooling model

GANI supports both programmatic runtime persistence and authoring workflows.

The **Animations & State Machines** editor uses `AnimationDefinition` for cycles and `AnimationStateMachineDefinition` for machines. The **Animations** pane shows the cycles in the file.

```text
Animation
├── Key / timing / cycle type
├── Frames
│   ├── GTS frame reference
│   ├── GTS frame reference
│   └── ...
└── Preview
```

The editor can validate and save the definition without needing to serialize a live `Animator`.

### Animation and frame inspectors

The **Animation** pane edits the selected cycle’s timing and playback properties.
In the **Animations** tab beside **Tilesheets**, single-click a member under
`filename.gani (self)` to select its definition. Double-click a local animation or press **F2** to rename it. References to that local cycle in the same GANI follow the rename in one undoable edit. Double-click an external GANI
member to open its source.

On the **Animations** toolbar, **Add cycle** (+) is available on the **(self)** row and its local cycles. **Remove cycle** (−) acts on the selected local cycle. You can also right-click **(self)** to add a cycle or right-click a local cycle to remove it. A GANI must keep at least one local cycle or state machine.

Use **Add GANI…** or **Add from GAF…** to attach external animation sources. **Remove gani reference** unlinks the selected external cycle, or all references under the selected source-file row.
The physical GANI document owns a single top-level `AnimationSources` collection
shared by **all** definitions in that file; selecting, adding or deleting a cycle does
not copy or remove these external references.

Selecting a cycle in either **Animations** or **State machines** starts its preview at the first frame with the authored timing and cycle type.
The **Animation frames** pane highlights the frame on screen and scrolls to keep it visible.
Pause playback or let the cycle finish to use **Add**, **Remove**, **Up**, and **Down** on a local cycle.
When a state machine switches clips, the list follows the new clip. Pausing on a cycle in the open GANI selects it for editing and preserves the highlighted frame. To edit an external cycle, open its source GANI.

The docked **Frame** pane shows “Pause to inspect the current frame” during playback from either pane.
Pause, step, or let playback finish to inspect the highlighted frame. You can edit its duration when the preview shows the selected local definition.
Frames from external GANI files show read-only timing and source properties. The inspector’s fields
are grouped under Definition, Region, Coordinates, Geometry, Collision and Mask,
using the same categories as the GTS inspectors. Expand compound values to inspect
individual coordinates, edge insets or mask RGBA components. All inherited GTS values
remain read-only, and the collision source labels still distinguish inherited region
defaults from independent frame overrides. In the **Frame** pane, the selected
animation-sequence frame additionally exposes editable, nullable **DurationSeconds**;
clear it to inherit the animation's **Throttle time**. Edit source metadata in GTS.

The **Preview** toolbar's **Overlays** menu uses the same frame legend and color
picker as GTS. Toggle frame bounds, the selected frame, padding, overhang, and
effective collision bounds independently. They follow source-frame selection and
animation playback, including each GTS frame's collision override or region default.
**Fit** includes visible outward geometry. Overlays show source-scale metadata;
sprite placement size and rotation are defined in GSPR or GSCN. Visibility is local
to the preview and colors use the shared overlay preferences, without changing the
animation or adding an undo step.

### Dragging frames into an animation

Select the desired GANI definition and drag an individual frame from **Tilesheets** into **Animation frames**. In Studio, drop a loose or packed GTS definition from the Working Directory onto **Tilesheets** to add the selected logical source without inserting a frame. In Studio, you can also drag from the **Image** pane of an open GTS document. Arrange the two document tabs side by side or float one so both panes are visible. Save the GTS first so the drag refers to the saved definition and frame.

The insertion line shows where the frame will go. Drop below the last row to append. The new frame uses the animation's default duration. The editor checks the exact GTS member, region and coordinates, then records the source if needed. A loose source keeps its file reference, and a packed source keeps its full GAF entry name. Undo and redo apply to both the frame and any source it added. If the source cannot be used or the same logical name is already registered from another location, check the **Validation** pane for the reason.

The WinForms GANI editor persists loose and packed GTS dependencies in `TilesheetSources` and reloads them automatically when a GANI document is reopened. **Add from GAF…** in the Tilesheets pane selects an exact typed entry and logical member; its packed images feed the existing frame tree and previews, including images in the same archive. The shared picker supports password prompts and **Reload / retry**, and rejects conflicting logical source names. If a frame has no recorded source, add its GTS explicitly. The editor does not search neighboring files for matching names.

Saving or **Save As** rebases loose dependency and archive paths relative to the new GANI location when both files are on the same filesystem root, preserving exact entry and logical member identities.

Gondwana Studio and the standalone **Animations & State Machines** tool share the same editor.

---

## Where to read next

- [[Tile Animation]] — runtime `FrameSequence`, `Cycle`, and `Animator` behavior
- [[.gts Files|GTS-Files]] — tilesheet/frame definitions referenced by GANI
- [[Tilesheets]] — runtime tilesheet model
- [[Game State Files]] — application-owned gameplay saves
- [[Native Content Serialization]] — native definition capture and materialization
