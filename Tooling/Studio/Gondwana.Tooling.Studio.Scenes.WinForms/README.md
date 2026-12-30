# Gondwana Scenes (WinForms)

The standalone shell opens loose definition documents. To open and save a definition
inside a GAF, use [Gondwana Studio](../Gondwana.Tooling.Studio.WinForms/README.md#editing-packed-definitions),
which hosts this same editor. Packed documents retain all logical members and their
source references; Save updates the typed archive entry, while Save As adopts a loose copy.

Standalone .NET 10 Windows editor for Gondwana `.gscn` scene definitions.

Run from the repository root:

```console
dotnet run --project Tooling/Studio/Gondwana.Tooling.Studio.Scenes.WinForms -c Release
```

Select a layer in **Scene structure** and open **Properties → Content** to inspect its
tiles, sprites, or animation assignments. Tile and sprite members show the placement
nickname and ID. In **Sprites**, **TemplateKey** selects the GSPR template supplying
the instance defaults. The **Overrides** group edits this placement, and the property
grid's Reset command restores an inherited value. **Animations** lists the cycle
assigned to each animated tile or sprite on this layer, including template defaults.

## Undo and redo

**Edit > Undo** / **Ctrl+Z** and **Edit > Redo** / **Ctrl+Y** operate on the
active GTS or GSCN document in both Studio and the standalone editors.
Ctrl+Shift+Z also redoes. Textboxes and property-grid edit fields retain local
text-editing shortcuts; commit the value before using document history.
Selection, zoom, and preview-only visibility are not document edits.

Undoing back to the last successful save clears the dirty marker; undoing past
that save makes it dirty again. Save and Save As retain history and establish a
checkpoint only after success. New unsaved documents remain dirty. Editing after
Undo discards the redo branch. Each document retains up to 200 committed operations
by default; evicting history never makes an unreachable saved state clean.

History includes in-memory edits to loose and GAF-backed GTS/GSCN definitions.
GANI, GSPR, GSND, and GAF Add/Import/Replace now have independent document-scoped
histories in Studio and their standalone editors. Reviewed archive Rename/Move/Delete
operations and cross-file reference rewrites are not locally undoable. Scene
painting strokes and fill operations are grouped into document-scoped undo steps.

GSCN history covers members, layers, property and collection edits, source references,
and sparse tile frame/animation, transform, and collision edits. Undoing an edit that
created a tile removes that tile again. Bulk operations can use a grouped transaction;
Undo reverses the group in reverse order, and cancelling restores its starting state.


## Design

The editor is definition-driven. It edits `SceneDefinition` directly and does
not boot a `GameHost`, register an editor scene in the global runtime scene
collection, or require rendering/input hosts simply to author GSCN.

`SceneEditorControl` is a public, hostable WinForms `UserControl`. The
standalone application and Gondwana Studio host the same control.

The preview uses Gondwana's existing `SceneLayer` coordinate conversion math
through a tiny editor-owned projection layer. It therefore follows the engine's
orthogonal, isometric, hexagonal, and oblique grid transforms without turning
the editor document into a live runtime `Scene`.

## Standalone workflow

The application follows the same outer-document pattern as the other Gondwana
WinForms tools:

- **Working directory** is an outer docked tool window.
- Each open `.gscn` is one outer docked document.
- Double-clicking a GSCN opens it.
- Double-clicking a GTS or GANI adds it as an authoring source to the active
  scene document.
- **Ctrl+S**, **Ctrl+Shift+S**, and **Ctrl+W** save, Save As, and close.
- Unsaved documents prompt before closing.

The working-directory browser shows `.gscn`, `.gts`, and `.gani` files.

The Definition toolbar uses the same selector and command order as GTS and GANI.
**Rename** opens a dialog for the selected scene definition.

## Editor-local docking

Each `SceneEditorControl` owns a nested DockPanelSuite workspace with:

- **Scene structure** — scene/layer navigation, layer add/remove commands, and
  preview-only visibility checkboxes for individual layers or the entire scene.
- **Scene preview** — definition-driven composition and tile selection.
- **Navigation** — walkability, costs, reachability and route previews for the active layer and selected profile.
- **Navigation Profiles** — a matrix of terrain rules for the active scene.
- **Sprites** — template sources, previews and sprite placement.
- **Tilesheets** — the shared GANI/GSCN tilesheet and region browser, with a
  numbered thumbnail grid for frame selection and assignment.
- **Animations** — physical GANI sources, animation-key members, and a horizontal strip of the selected cycle’s frames.
- **Selection preview** — the selected grid cell’s frame or animation, or a static composite of a cell selection, identified by a blue Scene selection header.
- **Paint source preview** — the active tilesheet frame or animation used by painting, identified by an amber Paint source header.
- **Scene properties** shows the active scene definition, including its ID, collision settings, layers, and source references.
- **Scene Layer properties** shows the active layer, including its grid, parallax, and content collections. Selecting a sprite activates its owning layer.
- **Tile properties** shows the active grid cell. Selecting a sprite placement switches this same pane to **Sprite properties**.
- **Validation** — structural errors and authoring-source diagnostics.

These panes can be split or tabbed only inside their owning scene editor.
Floating and auto-hide are disabled by the shared `EditorDockWorkspace`.
Pane tabs fit their full titles when the available width permits, including
**Paint source preview**.

Closing a pane hides it rather than disposing it. Use **View** to restore any
individual pane in the active scene document, or choose **Show all scene panes**.
The same menu restores the outer **Working directory** window. Reopened inner
panes return to their previous split/tab group for the current document.

Layouts, including hidden panes, persist per editor type and entry application.

## Navigation

Open **View → Navigation Profiles**. Choose **Add profile…** for each unit type.
Each column holds one profile and each row names a terrain. Double-click a profile cell
or choose **Set rule…** to enter a terrain name and a cost of at least one, or check
**Blocked**. Use **Clear rule** to leave the cell blank and use the tile's base cost.
A tile marked unwalkable stays closed to all profiles.

**Rename…** updates explicit placement references in the scene. Reassign any placements
that inherit the name from a loaded template before renaming it. **Remove** requires
reassigning all known uses first. Editing the scene leaves external GSPR files alone.

Open **View → Navigation** and choose a **Profile** or **(No profile)** for the grid's base rules.
Choose **Select** in **Scene preview**, click a cell, and choose **Set start** in **Navigation**.
Repeat with **Set goal** for the destination. The pane shows step count and total cost.
**Show reachability** highlights cells isolated from the start. Change **Profile** to
compare routes without moving the endpoints or changing the document.

**Block**, **Allow** and **Set cost** paint one property at a time. Use **Apply to selection**
for a rectangle or **Use brush** for a drag stroke. One undo reverses the entire operation.
**Inherit defaults** removes the selected cells' navigation overrides and preserves artwork.
See [Navigation in Studio](https://github.com/Isthimius/Gondwana/wiki/Navigation-in-Studio)
for a worked example and the overlay legend.

## Sparse tile editing

GSCN supports sparse tile definitions. Merely selecting a grid cell does not add
a `SceneLayerTileDefinition`.

The editor creates a tile definition only when the user changes a tile property,
assigns a GTS frame, or assigns a GANI animation. **Erase selection** removes
explicit entries from the selected cells and returns them to GSCN defaults.

This keeps large mostly-empty layers compact.

## Tilesheets

**Add from GAF…** in either source pane selects an exact typed GTS or GANI entry
and a logical member from a GAF/ZIP package. It validates the selected definition
and rejects conflicting logical source names. Existing frame previews and
representative animation frames use the selected packed dependencies.

**Add GTS…** loads a loose `.gts` definition for authoring. Its logical
tilesheet name is stored separately from its source path.

The **Tilesheets** pane uses the same browser as GANI: a tilesheet/region tree
above a resizable thumbnail grid. Select a region to see its frame count, tile
size, and zero-based frame numbers. Thumbnails preserve aspect ratio, use
nearest-neighbor scaling, and show transparency over a checkerboard. Frames are
loaded on demand, including for large regions; missing artwork remains selectable.

Double-click a tilesheet or region in the tree to open its GTS editor at that selection. Select a thumbnail to choose the paint source. Double-click it (or press Enter),
or use **Assign**, to assign its logical tilesheet/region/X/Y reference to every
selected scene cell.
Drag a thumbnail to a scene or animation target using its exact loose or packed
source identity.
The GSCN runtime still resolves frame references through the tilesheet registry.

The default layout places Tilesheets below Scene structure to give the grid room.
Existing saved layouts are preserved; **View → Reset active editor layout** applies
the new default. Browsing, selection, and source reloads do not edit the document.

## Animation sources

**Add GANI…** loads a loose `.gani` definition and records its logical
animation key plus authoring path. Double-click a file to open it or a cycle to select that member in its source editor. Press Enter on a cycle or use
**Assign** to set every selected cell's `AnimationKey` and initial `Frame` to the first frame
of that animation. This replaces an existing frame assignment; if no GANI frame
is available, the existing frame is left intact.

Assigning an animation also sets `EnableAnimator` and `StartAnimation` to
`true` so the assigned cycle starts when the scene is materialized. Both flags
can still be changed independently in the tile properties.

The **Scene preview** uses the first GANI frame as a representative image. The
separate **Selection preview** pane cycles a single cell’s assigned animation with Play/Pause
and Fit/1x/2x/4x zoom. Static cells show their assigned frame. Captions identify the
layer, cell, and frame or animation. Selecting multiple cells shows the entire
selection as a static composite, including tile transforms and overhang.
Selection preview shares the scene's projection cache and defers image rebuilding
while hidden; showing the pane refreshes its current selection.
Its Play/Pause choice carries across animated, static, empty, and multi-cell
selections and through hiding and reopening the pane.

**Paint source preview** follows the active painting source from Tilesheets or
Animations, independently of the selected scene cells. It shows a static GTS frame
or plays the selected GANI cycle, with identifying text, its own Play/Pause button,
and Fit/1x/2x/4x zoom. It appears below Tilesheets by default. The two preview panes
have distinct titles, role labels, icons, and blue/amber header accents. Browsing
sources and controlling either preview does not edit the scene. Existing pane
arrangements are retained; the View menu can show either pane or reset the layout.
Each pane remembers its own Play/Pause choice independently.

Drag an animation key or a frame thumbnail onto **Scene preview** to assign one
cell, or onto **Selection preview** to assign every selected cell. Each drop, including any
new source registration, is one undo operation. Assigning a static GTS frame clears
`AnimationKey`, including when it matches the animation's existing first frame.
Animation drops assign the first frame and enable/start the
animator. The animation browser groups loose documents and packed entries by
physical source, then lists their animation keys. Its frame strip scrolls
horizontally; individual frames can also be dragged as GTS frame assignments.

In **Tile properties**, `Frame` and `AnimationKey` use thumbnail-and-text
dropdowns. The selected value keeps its thumbnail beside the text. `Frame`
offers frames from the scene's associated GTS sources; choosing a static frame
clears `AnimationKey` and `StartAnimation`. Choosing a loaded animation key
updates `Frame` to that animation's first frame while retaining the existing
animator flags. Both lists include **(none)**, and unresolved current values
remain visible for diagnosis. Loose and packed choices use the same source
resolution as the scene preview. Browsing or cancelling a dropdown makes no edit;
an accepted change affects only the active cell and can be undone.

The pane’s command toolbar wraps and grows vertically as the pane narrows. The
scene toolbar also wraps to keep the complete Paint source label visible.

Painting, rectangle painting, filling, source assignment, and **Apply to selection**
use the same replacement rules: GANI sets the animation key and first frame; GTS
sets the static frame and clears the animation key. Unrelated tile properties are
preserved, and each operation can be undone.

**Paint source preview** has the icon-only **Apply Paint source to Scene selection**
button. It uses the active GTS frame or GANI animation for every selected cell,
including empty cells and a single-cell selection. It is enabled only while a
valid paint source is selected.

**Tilesheets** and **Animations** each have an icon-and-text **Assign** button for
the same operation. Only the pane supplying the active paint source enables its
Assign button: a selected GTS frame for Tilesheets, or a selected animation key
for Animations. Selecting a physical GANI file does not select a paintable cycle.

**Selection preview** retains the icon-only **Erase selection** button. It removes
every selected cell's authored tile data, including static frames, assigned
animations, and other tile settings. **Tile properties** also retains its Apply
and Erase buttons. Each assignment or erase is one Undo operation, and the full
cell selection remains highlighted after editing and undo/redo.

**Bulk Update**, in **Tile properties**, edits checked properties on authored tiles in a multi-cell
selection. It is disabled for a single cell or a selection with no authored tiles.
Changing `AnimationKey` here also updates each affected tile's initial frame.
The active-cell notice appears only while multiple cells are selected.

The property fields and transforms in **Tile properties** still affect the
active cell only. Each toolbar button has popup help.

## Portable authoring dependencies

Runtime GSCN references remain logical:

```text
frame  -> Tilesheet + RegionName + XTile + YTile
GANI   -> AnimationKey
```

For tooling, the root definition also carries:

```text
TilesheetSources
AnimationSources
```

Those collections locate the corresponding GTS/GANI authoring files. Loose
paths are stored relative to the GSCN whenever possible and are rebased by
**Save As**. Packed GTS/GANI dependencies and their packed images are previewed
through the [shared authoring resolver](../../Gondwana.Tooling.Assets/README.md).
An animation's explicit tilesheet source is respected even if the scene declares
a different source with the same logical name. Missing packed dependencies produce
warnings instead of falling back to loose duplicates. Host-requested source reloads
refresh loaded definitions and images without changing source metadata or dirty state.

Add missing GTS and GANI sources explicitly. Opening a scene leaves undeclared
references unresolved, even if a matching file exists in the same directory.

## Preview

The preview composes visible layers by `ZOrder`, uses loaded GTS images for
explicit frame references, and uses the first frame of a loaded GANI for
animation-key tiles.

Use the checkboxes in **Scene structure** to temporarily show or hide each
layer. The scene-level checkbox toggles all layers; **Show all** and **Hide all**
in the structure toolbar work even when only some layers are checked.
Unchecked layers do not draw, contribute to preview bounds, or accept preview
tile clicks. The initial check state follows each layer's saved `Visible` value,
but these preview toggles do **not** modify `Visible`, mark the document dirty,
or affect a separately launched runtime Scene Viewer.

Clicking the preview chooses a tile in the currently selected SceneLayer. The
Tile properties pane and X/Y selector follow that selection.

The preview uses the same zoom interaction as the GTS editor:

- **Ctrl+mouse-wheel** zooms in/out in 1.25× steps.
- **−** and **+** in the preview toolbar use the same 1.25× step.
- The zoom selector provides 25%, 50%, 100%, 200%, 400%, and **Fit**.
- Horizontal and vertical scrollbars appear when the zoomed scene exceeds the
  preview viewport.
- **Grid** toggles preview grid lines without hiding the selected-tile outline.

The six editing tools show the tooltips **Select tiles**, **Draw**, **Erase**,
**Draw block**, **Erase block**, and **Flood fill**. The white status overlay sits
at the bottom center of the visible canvas and stays there while scrolling. It
does not intercept selection, wheel, or drag-and-drop input.

The preview is an authoring aid, not a replacement for runtime rendering. It
does not execute effects, collision simulation, camera/view behavior, runtime
animation timing, or a game loop.

## Validation

`SceneDefinitionValidator` handles structural GSCN validation. The editor adds
non-destructive authoring diagnostics for unresolved GTS/GANI sources and
preview limitations.

An invalid definition can still be explicitly saved after confirmation, matching
the other standalone Gondwana tooling.

## Studio reuse

Studio hosts `SceneEditorControl` directly. It does not reimplement scene editing or translate GSCN into an older Studio-specific scene model.

The outer Studio shell owns projects/documents/global tools. Each
`SceneEditorControl` owns its editor-local panes and GSCN authoring state.

## Dock layout preferences

DockPanelSuite layouts are saved per user under
`%LOCALAPPDATA%/Hidden Worlds Games/Gondwana/Tooling/<entry-application>/Docking/`.
Outer tool windows and each editor type (GAF, GTS, GANI, GSND, GSCN) have separate
profiles. Dock locations, tabs, splits, relative sizes, and hidden-pane visibility
survive restart. Studio and the standalone executables use independent profiles.
New documents use their editor type's last saved arrangement, regardless of file path.

Use **View → Reset application layout** to restore the outer tool arrangement, or
**View → Reset active editor layout** to restore the active editor type's defaults.
Individual View commands and **Show all … panes** recover hidden panes without resetting.
Reset does not change document data. Open sibling editors keep their current layouts;
the next newly opened editor uses the reset profile until another layout is changed.

These are UI preferences only: no Gondwana content files or gameplay saves are modified,
the dock XML stores no source-document paths or unsaved content. Document reopening
is handled by the separate workspace-session preference. Missing or corrupt preferences fall back to defaults without a dialog.
Available plugin tools in Studio use stable plugin identities; missing plugins are ignored.
Changes are saved after a short settling interval and flushed on disposal.

## Tile orientation

Use **Appearance > Transform** to choose one of the eight native orthogonal
orientations. The tile toolbar also offers **Rotate left 90 degrees**, **Rotate right
90 degrees**, **Flip horizontal**, and **Flip vertical**. Operations compose in placement
space; Erase selection removes the entire sparse placement for each selected cell.

Geometry shows source and effective size, overhang, and padding; Collision shows
the effective oriented adjustment, including frame overrides when following a
frame. Preview orients artwork and accounts for its overhang, while the gold
outline continues to mark the fixed grid cell. The scene, selection, and GAF
previews draw tiles within each layer from the highest footprint on screen to
the lowest, breaking ties by grid column. Painting the same cells in a different
order leaves the overlap unchanged. Source GTS thumbnails and source
atlas slicing are unchanged. GSCN stores the orientation per tile, with Identity
as the default for older documents.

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

## Sprite sources and placements

The **Sprites** pane sits beside **Tilesheets** and **Animations**. It lists the
GSPR template members associated with the selected scene definition, including
unresolved templates referenced by existing placements. Entries show the logical
template key, exact loose file or typed GAF entry, thumbnail, and placement count
across every layer. Missing, unreadable, and ambiguous sources remain visible with
diagnostics.

Use **Change source…** on a template to select a replacement GSPR or GAF entry
with the same key. Placements and their overrides stay intact. Undo restores the
previous source. The three source collections in **Scene properties** are
read-only. You can copy a path there and manage associations in **Tilesheets**,
**Animations**, or **Sprites**.

Use **Add GSPR…** or **Add from GAF…** to select source members. Adding a source is
an undoable edit to the scene's `SpriteSources` collection; Save persists it even
when no instance uses that template yet. Adding the same member from the same
source again is a no-op. A different source claiming the same case-insensitive
template key reports a conflict. **Remove** removes an unused association; its
tooltip explains when placements still use it. Removing a placement retains its
source for reuse.

Selecting a template shows its preview with Fit/zoom and animation Play/Pause.
These controls change only preview state. Double-click a GSPR file to open its document. **Open source**, or double-clicking a
template, opens the exact document and selects its member. Studio activates an
existing document tab when available. The standalone Scene editor launches Studio
for this command so packed and loose members use the same complete editing and
save workflow; an unavailable Studio installation is reported.

Select a destination layer, select a valid template, and click **Place**. Move the
pointer over **Scene preview** to position its ghost, then click to create one
instance. **Escape** cancels. Dragging a source row into Scene preview uses the
same placement rules. **Drag template** in an open GSPR editor also works in
Studio and between standalone tools; save changes before dragging between
applications. Default placement snaps to the layer grid; hold **Alt** for
fractional coordinates. Each placement receives a fresh ID. Importing an
unassociated template and placing it is one Undo action.

**Scene structure** lists each instance under its owning layer, including hidden
and unresolved instances. Selecting a visible sprite in Scene preview selects
its tree node and owning layer; selecting its node selects the same instance.
The instance context menu provides **Properties**, **Duplicate placement**,
**Remove placement**, and **Select template source**. Duplication keeps the same
template and copies instance overrides independently, with a fresh ID and a
one-cell offset in both grid directions.

Selecting a placement in **Scene structure**, **Sprites**, or **Scene preview**
displays that instance in **Sprite properties**.
Values are grouped under Identity, Placement, Source, Animation, Rendering,
Alignment, Navigation and Collision. Under **Navigation**, choose **NavigationProfileName**
to select a profile for this placement. **(No profile)** clears an inherited name, and
**Reset to template** restores the GSPR default.
Double-click a placement in Scene structure, Sprites, or Scene preview to focus
the same **Sprite properties** pane. Edits enter scene undo history immediately.
**Position** expands into fractional X and Y grid coordinates. Clearing either
coordinate restores zero. **NudgeX**, **NudgeY**, **ZOrder**, and **Rotation**
accept whole numbers. Clearing one restores its template value.
**AnimationKey** lists the template and scene animation keys. **(none)** selects
static artwork. **CollisionsEnabled** shows the effective Boolean value.
**Frame** uses a thumbnail-and-text dropdown of GTS frames associated with the
referenced template, with read-only expanded coordinates and region names. Choosing
**(none)** explicitly clears the instance's frame; right-click a property
(including an expanded frame or size field) and choose **Reset to template**
to restore inheritance instead. Reset remains visible but disabled for
properties that already inherit from the template. Overridden properties also
receive a subtle accent-tinted row background and a small curved-arrow reset
glyph at the right edge of their name cell; clicking the glyph restores that
property from the template with the same undoable action as the context menu.
**AdjustCollisionArea** expands into Top, Right, Bottom, and Left integer insets.
They are read-only while following the frame. Clearing an edge restores its default.
**Show Sprites** on Scene preview controls their display. Dragging a visible
sprite moves it on its owning layer. Placement edits, source associations,
removal, undo, redo, and save belong to GSCN. GSPR owns reusable configuration;
GSCN owns placements, exact template-source references, and instance overrides.

## Scene Preview and View Scene

**Scene Preview** remains lightweight, editable, and definition-driven. It does not run an Engine and uses a representative/static GANI frame where applicable.

**View Scene**, on the preview toolbar, launches the separate [Scene Viewer](../Gondwana.Tooling.Studio.SceneViewer.WinForms/README.md). It loads GSCN content (or a temporary snapshot) and its explicit dependencies into a real Gondwana Scene, with actual Engine rendering, runtime frame transformations, real GANI playback, and camera navigation. New or dirty **loose** scenes must be saved first; canceling the save prevents launch. Packed scenes instead launch a temporary snapshot of the current edits without saving or adopting the packed document.

The command is part of `SceneEditorControl`, so it also works when hosted in Studio. Hosts supply `SaveRequested` to reuse their normal save path. Build the viewer in the same configuration as the editor, or deploy its complete output under `SceneViewer/` beside the editor executable. See the viewer README for all supported layouts, controls, and template resolution.

## Workspace sessions

This standalone application remembers its working directory, saved documents,
tab order, and active document independently of Studio and the other editors.
**File > Restore workspace on startup** controls restoration. **Start empty on
next launch**, holding Shift at launch, or `--empty-workspace` bypasses it.
Unsaved contents and untitled documents are not recovered. Missing/invalid files
are skipped with a startup summary. See [workspace session restoration](../Gondwana.Tooling.Studio.WinForms/README.md#workspace-session-restoration)
for storage, close behavior, encrypted archives, and recovery details.

## Appearance

Choose **View → Theme → Dark, Dark Blue, or Light**. The choice is shared across Studio and all six standalone editors and takes effect on the next launch. Open documents remain untouched; restart normally after saving your work. See [shared tooling themes](../Shared/WinForms/Theming/README.md) for persistence, control coverage, and DockPanel Suite limitations.


## External source changes

The standalone host uses `EditorSourceMonitorController` from Shared.WinForms
with the shared `DocumentSourceMonitor` and existing persistence guards. Tabs show
`[reload]`, `[conflict]`, or `[preview]`; right-click for Reload from Disk, Keep My
Edits, Save As, dependency preview refresh, verification, or the session monitoring
toggle. Dirty reload requires discard approval; failed reload keeps edits/history.
Disabling watchers never disables save protection. Own saves use exact persisted
versions rather than time-based suppression.

See [Standalone Desktop Tools](../../../docs/wiki/Standalone-Desktop-Tools.md#external-content-changes)
for all six editors' behavior, archive copy semantics, and monitoring limitations.
