# GSPR sprite templates

A GSPR document defines one or more reusable sprite templates. Each member has a unique logical `Key`. The sprite manager compares keys without regard to case. A template has no scene, layer, position or instance ID.

```json
{
  "Definitions": [
    { "Key": "Goblin", "Visible": true, "RenderSize": "32, 48" },
    { "Key": "Pickup", "Visible": true, "EnableFog": true }
  ]
}
```

The configuration fields correspond to [[SpriteTemplate]]. An omitted frame leaves the artwork unassigned. An empty render size uses the normal sizing policy of the destination layer and frame. Visibility defaults to false. Nullable collision fields preserve frame-derived settings, and the destination scene resolves the collision profile during instantiation.

## Loading, capturing and saving

```csharp
var serializers = Engine.Instance.Serializers;
var definitions = serializers.Sprites.LoadAll("actors.gspr");
var templates = serializers.Sprites.LoadAllTemplates("actors.gspr");
var guard = SpriteManager.Instance.CreateSprite(templates[0], layer, new Vector2(5, 10), "guard");
serializers.Sprites.SaveAll("updated.gspr", templates);
```

Use `LoadTemplate(path, key)` for a selected member or `ToTemplate(definition)` for an existing DTO. These APIs register the result with `SpriteManager`. A duplicate registration fails. A failed batch removes the registrations made by that batch. `FromTemplate` and `FromTemplates` capture reusable configuration. Authored documents support `LoadDocument`, `SaveDocument`, `ToDocumentJson`, and `FromDocumentJson`. Loose files, readable streams, and typed GAF entries support logical member selection.

Load artwork and animation cycles before materializing the templates that refer to them. Templates can be registered before creating any scene. Optional `TilesheetSources` and `AnimationSources` identify loose or packed documents for authoring tools. Runtime validation checks the logical configuration. Authoring validation also checks source metadata. Capture accepts `includeAuthoringReferences`, and materialization accepts `trackProvenance`. Each loaded template tracks its own member identity and source fidelity.

## Navigation profile default

Select a template in the GSPR editor and enter a name under **Properties → Navigation → NavigationProfileName**. Leave the field blank for the grid's ordinary terrain rules.

```json
{
  "Definitions": [
    { "Key": "Guard", "Visible": true, "NavigationProfileName": "Infantry" }
  ]
}
```

The template stores just the name. Define `Infantry` in each destination scene where a guard uses it. In the GSCN editor, choose **View → Navigation Profiles** to edit the rules. A [placement override](GSCN-Files#sprite-navigation-overrides) selects a different profile or clears the choice for one sprite. See [[Navigation Profiles]] for how `NavigateTo` uses the assignment.

## Sprite state defaults

In Studio or the standalone GSPR tool, open **Animations → Sprite states…**. For an unbound template, choose **Local states** and enter one name per line. For a bound template, choose a loose GANI or a GAF entry and select the machine by key. The machine supplies the read-only state list. Select a starting state or **Use default state**. The template preview shows the state and mapped cycle. Save, reopen, and return to **Sprite states…** to verify the source and initial state.

A template with `AnimationStateMachineKey` uses the registered machine to resolve its states and animations. Register any external cycles, then the machine, then the template. A machine binding and a standalone `AnimationKey` are mutually exclusive.

The [GANI example](GANI-Files#optional-sprite-state-machines) leaves `Idle` without a cycle. Give the rooster a visible starting frame from `rooster.gts` so it appears before it starts moving.

```json
{
  "Definitions": [{
    "Key": "rooster",
    "Visible": true,
    "Frame": { "Tilesheet": "rooster", "RegionName": "default", "XTile": 0, "YTile": 0 },
    "TilesheetSources": [{ "Tilesheet": "rooster", "GtsPath": "rooster.gts" }],
    "AnimationStateMachineKey": "rooster.movement",
    "CurrentState": "Idle",
    "StartAnimation": true,
    "AnimationSources": [
      { "AnimationKey": "rooster.movement", "IsStateMachine": true, "GaniPath": "movement.gani" }
    ]
  }]
}
```

`IsStateMachine` selects a machine within the referenced GANI, including a typed entry inside a GAF. Its default is `false`, which selects a cycle. A cycle and a machine may share a logical key. Without a machine, `"ValidStates": ["Open", "Closed"]` supplies the local choices. Omit `CurrentState` to start in the machine default or the first local state. Templates that omit all three state fields use their existing animation settings.

### Loading hand-authored files in game code

You can write these JSON documents in a text editor or generate them with the Core serializers' `SaveDocument` methods. Load the files in dependency order. In this example, `movement.gani` contains the machine and the cycles it uses.

```csharp
TilesheetRegistry.Instance.LoadFromDefinitionFile("rooster.gts");
AnimationDefinitionSerializer.Instance.LoadAllCycles("movement.gani");
SpriteDefinitionSerializer.Instance.LoadAllTemplates("roosters.gspr");
using var farm = SceneDefinitionSerializer.Instance.LoadScene("farm.gscn");
```

If the machine uses cycles from another GANI, load that file after the tilesheets and before `movement.gani`. The same serializers accept an open `AssetsFile` and an entry name when loading from a GAF. At runtime the logical keys connect the definitions. The source paths are optional authoring metadata.

## Authoring in Studio and standalone GSPR

The same editor control provides five panes: **Template preview**, **Tilesheets**, **Animations**, **Properties**, and **Validation**. The outer Definition toolbar selects, renames (in a dialog), adds, imports, duplicates and removes definitions.

Both source collections belong to each individual SpriteDefinition. Switching the selected definition refreshes both source browsers and Properties without dirtying the document. The Animations pane shares GSCN's source tree, logical animation members, adjustable divider, ordered frame thumbnails and frame dragging. Add GANI imports loose document members; Add from GAF and Working Directory drops select a packed or loose member. Removing a source leaves its logical assignment visible for diagnosis. Source edits and assignments support undo/redo and dependency preview refresh.

The **Frame** and **AnimationKey** properties share GSCN's image-and-text dropdowns,
with thumbnails both in the list and beside the selected values. Frame offers the
selected definition's associated GTS frames; `(none)` clears only its static frame,
and assigning a frame preserves AnimationKey and StartAnimation.

Use **AnimationKey** to assign a key from the selected definition's imported
sources. Keys match without regard to case; missing assignments remain visible.
`(none)` clears the assignment and StartAnimation. A literal animation key named
`(none)` is displayed in quotes so it remains distinct. Assigning a non-null key
preserves the authored StartAnimation setting. Cancelling either dropdown leaves
the document unchanged; accepted edits support undo/redo and exact loose/packed
source resolution.

An explicit frame or animation assignment immediately updates **Template preview**
to show the assigned frame or animation's representative first frame, including
assignments from the source panes and property dropdowns. This inspection choice
does not change the saved startup flags. Undo/redo restores the associated view;
switching definitions returns to the selected template's startup view. Invisible
templates continue to respect their Visible setting.

The **Overlays** dropdown uses the GTS legend, visibility toggles, color swatches and persisted color preferences. It can show rotated rendered-frame bounds, effective axis-aligned collision geometry, the unrotated footprint after subtracting the frame's unscaled overhang (runtime sorting metadata), and independent origin and anchor indicators. Atlas regions, grid, margins and padding are explicitly marked not applicable. Overlay choices do not change GSPR content; asset previews keep their existing presentation. Retained docking IDs are unchanged, and old layouts with a Templates pane recover through the shared layout loader.

## Placing a template

The GSPR editor's **Tilesheets** pane accepts loose and packed GTS drops from the Working Directory as source imports, without assigning a frame. Drop loose or packed GANI onto **Animations** to import without assigning. Drop a GTS frame or GANI animation onto **Template preview** to assign it to the selected definition. Select and save the template, then use **Drag template** on its preview toolbar to drag it onto a layer in the GSCN scene preview, or add it to the scene editor’s **Sprites** pane and use **Place**, then click the destination. Each placement belongs to that scene layer. The scene stores its own overrides, coordinates, and optional ID and nickname. See [[GSCN Files|GSCN-Files#visual-sprite-placement]].

The old placed-sprite GSPR format and its live-sprite serializer APIs are no longer supported. Author reusable definitions in GSPR and compose scenes in GSCN.
