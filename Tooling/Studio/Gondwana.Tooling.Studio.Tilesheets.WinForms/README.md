# Gondwana Tilesheets (WinForms)

The standalone shell opens loose definition documents. To open and save a definition
inside a GAF, use [Gondwana Studio](../Gondwana.Tooling.Studio.WinForms/README.md#editing-packed-definitions),
which hosts this same editor. Packed documents retain all logical members and their
source references; Save updates the typed archive entry, while Save As adopts a loose copy.

Image decoding and package access are shared with the other authoring editors
through [Gondwana.Tooling.Assets](../../Gondwana.Tooling.Assets/README.md).
**Reload image** refreshes changed packed images without altering their references.

Standalone .NET 10 Windows editor for `.gts` definitions backed by loose images or image entries in Gondwana asset packages (`.gaf` / `.zip`). Open this project in
Visual Studio, or run from the repository root:

```console
dotnet run --project Tooling/Studio/Gondwana.Tooling.Studio.Tilesheets.WinForms -c Release
```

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
painting and fill operations remain outside the current history.

GTS history covers definition add/duplicate/remove/rename/import, image references,
mask and scalar properties, region geometry and removal, collision and navigation
overrides, and frame-metadata pruning. Undo restores existing instances and sparse-frame absence.


## Navigation

Open **Region → Navigation** for defaults, then select an individual frame and open
**Frame → Navigation** for overrides. Leave a field blank to inherit the value shown
in its help text. Changing one property leaves all others independent.

- **Terrain** names the surface for movement profiles. **Walkable** controls access.
- **TraversalCost** sets the base cost of entering a cell. Use 1 through `NavigationGrid.MaximumTraversalCost`.
- **Entry** and **Exit** accept compass sides, including multiple values such as `N, S`.
  A one-way passage heading east uses entry `W` and exit `E`. Use `All` to allow every side.

For a river that blocks infantry but permits swimmers, keep **Walkable** true and
set **Terrain** to `Water`. Save the tilesheet, then use **View → Navigation Profiles**
in the [scene editor](../Gondwana.Tooling.Studio.Scenes.WinForms/README.md#navigation)
to block water for infantry and preview each unit's route. The
[GTS reference](../../../docs/wiki/GTS-Files.md#navigation-defaults) includes a bridge example.

## Workflow

- Save the GTS, then use **Drag tilesheet** in the Preview toolbar to add the
  selected definition to another editor's Tilesheets sources. Source imports do
  not assign a frame. Dropping on a frame-assignment target uses the currently
  selected region and frame; a definition with no valid frame remains a source-only
  drag. Loose paths, exact GAF entries, and logical definition names are retained.
- **File → Open working directory** selects the workspace; **F5** refreshes it.
  Subdirectories load on expansion. Referenced images appear beneath their GTS,
  even when names differ. A “same name” child is only a browsing hint.
- Select a GTS to open it. Double-click a loose image (or use its context menu) to
  create a definition. The image context menu also replaces the active document's image.
- Asset packages (`.gaf` / `.zip`) appear in the same project-source tree. Expand a
  package to browse entries stored as `AssetTypes.Image`. Double-click a packed image
  to create a GTS from it, or use the context menu to assign it to the active GTS.
  The preview reads the image directly from `AssetsFile`; it is not extracted to disk.
- The preview toolbar also exposes **GAF image…** for choosing an asset package and
  image entry directly. **Reload image** invalidates the package cache before re-reading
  a packed source.
- Documents and the **Project sources** workspace can be docked, floated, resized and rearranged.
  **View → Project sources** restores the outer workspace if hidden. The same **View**
  menu can restore any hidden pane in the active GTS editor, or **Show all tilesheet panes**.
- **Definition**, **Region**, and **Frame** are stacked in the side inspector,
  all visible together. Drag the horizontal dividers to resize each section;
  each property list scrolls independently.
  Values commit on Enter or focus change. Invalid numeric text stays in the
  property editor instead of reaching the model.
- Under **Definition → Mask**, expand **Color** to edit **Red**, **Green**, **Blue**,
  and **Alpha** together. The usual color dialog edits RGB while preserving Alpha.
  Click the dropper inside the Color row, then click a pixel in **Preview** or **Image** to
  copy its original RGBA values as one undoable edit. Picking follows zoom and
  scrolling, ignores overlays and the transparency checkerboard, and works with
  loose or packed images even when the current mask hides that pixel. While picking,
  **Preview** shows the original frame without the mask, preserving any transparency
  already in the image. Picking or cancelling restores the normal masked preview. Press
  **Escape**, right-click the image, or click the dropper again to cancel.
- Select a region from the region list; use **+ Region** / **− Region** to manage
  regions and the **Name** property to rename them. Every geometry edge is editable.
- Click a frame in any region, or use the **Frame X / Y** navigator, to inspect a derived
  coordinate. The frame inspector's XTile/YTile values are read-only.
  Collision adjustment mode and collision type have independent inheritance choices.
  Clicking another region selects that region automatically. For overlapping grids,
  the currently selected region takes precedence. Margin/padding pixels are not frames.
  Edit text/numbers in the value column and press Enter or leave the field to commit;
  use the drop-down for booleans and collision choices. The edited field stays selected.
- **Preview** shows just the selected frame on a transparency checkerboard and updates
  with frame, region, definition, and property changes. It starts below **Image** and
  can be docked, hidden, and restored from **View** like the other panes.
  Preview has its own Fit, zoom presets, +/−, and Ctrl+wheel zoom controls, plus
  independent frame, selected-frame, padding, overhang, and collision overlay toggles.
  Fit includes outward overlays and follows pane resizing. Overlay colors are shared
  with Image; changing zoom or overlay visibility does not edit the GTS document.
- Choose 25%, 50%, 100%, 200%, 400%, or Fit; +/- also change zoom. Scrollbars preserve
  image coordinates. Hold **Ctrl** and scroll the mouse wheel over the image viewport
  to zoom in/out using the same steps as +/−. Without Ctrl, the wheel scrolls normally.
  **Overlays** toggles the individual overlays.
  Each row has a color swatch and **...** button that opens a color picker.
  Colors apply immediately to all open documents and persist in
  `Gondwana.Tooling.Studio.Tilesheets.WinForms.settings.json` beside the executable.
  The file is created on the first color change and stores colors as `#RRGGBB`.
  Selected-region and selected-frame colors can be customized separately.
  Invalid settings fall back to defaults with a warning in the status panel;
  a failed settings write reports an error and leaves the previous color in place.
- **Ctrl+S**, **Ctrl+Shift+S**, and **Ctrl+W** save, save as, and close. Closing a
  dirty document or the app prompts to save, discard, or cancel.

## Preservation contract

`Editing/TilesheetDocument.cs` holds the complete `TilesheetDefinition`. The UI
mutates individual properties; it does not reconstruct definitions from controls.
Opening, inspecting frames, or selecting a region never materializes missing frame
records or changes inheritance. Explicit overrides equal to region defaults remain
explicit. Provenance is informational and follows the existing serializer policy.

Geometry changes keep frame metadata keyed to its original coordinates. Metadata
outside the new grid remains in the model and produces validator errors. Restore
the geometry to recover it, or explicitly confirm **Prune invalid frames** to delete
it. No metadata is automatically moved or discarded.

Saving uses `TilesheetDefinitionSerializer` on a full snapshot, then replaces the
destination with the completed temporary file. A failed save leaves the in-memory
document dirty. Save As rebases image references (including preserved packed file
references) to maintain their targets. Ordinary Save preserves existing relative
path spelling; absolute image paths are made relative where possible. Editor state
is never serialized. Unknown JSON fields outside the current model follow the
official serializer's behavior and are not retained.

The shared `TilesheetDefinitionValidator` owns layout and collision validation.
The document adds loose-file existence/source checks and the UI adds decoding
diagnostics and image dimensions. Errors and warnings appear below the image.
Saving invalid data requires an explicit **Save anyway** decision.

## Preview and first-pass limits

- WinForms/GDI+ handles rendering. Skia is used only to decode the same image
  formats as the runtime and apply its mask helper. No Engine, GameHost, Scene,
  SceneLayer, runtime tilesheet, or registry is created by the editor.
- Color-key preview follows the current runtime's RGB tolerance matching. Mask
  Alpha is preserved and editable, although the runtime ignores it when matching.
  PremultiplyAlpha is preserved independently; GDI+ composites transparency for
  display rather than simulating the engine's complete rendering pipeline.
- The Overhang outline marks the logical footprint inside the full source frame.
  For a 128 × 200 frame with 72 pixels of top overhang, the outline covers the
  bottom 128 × 128 pixels. Frame extraction still includes all 200 rows.
  Collision overlays use `CollisionAdjust.ApplyTo` and show geometry even for `None` types.
- At extreme grid densities, the preview samples cells to keep painting bounded.
  The selected cell is always drawn and every frame remains accessible by X/Y.
- Packed image sources are previewed and validated through `AssetsFile` using
  `AssetsFilePath` + `AssetEntryName`. Saving keeps the logical package reference
  and rebases the package path relative to the GTS destination where possible; it does
  not extract or duplicate the image. The standalone tool can prompt for an encrypted
  package password, but that password is tooling state and is never written into GTS.
- Native file dialogs, window chrome and scrollbar parts follow the Windows theme.
  Editor surfaces and docking use the dark theme.
- No undo/redo, external-file watching, animations, tile maps, or mouse-based
  resizing/collision editing in this pass. Use directory refresh and Reload image.

## Reusable controls and Studio integration

The standalone executable is intentionally a host around reusable editor controls:

```text
MainForm / DockPanelSuite
    |
    +-- TilesheetWorkspaceControl
    |
    +-- EditorDocument (thin DockContent wrapper)
            |
            +-- TilesheetEditorControl
                    |
                    +-- TilesheetDocument
```

`TilesheetEditorControl` and `TilesheetWorkspaceControl` are public WinForms
`UserControl` types. `EditorDocument` contains standalone docking/close-prompt
behavior only. Gondwana Studio already hosts those controls inside its own document/tool-window model instead of copying the standalone forms.

`AssetPackageCatalog` is a non-visual package/image service that can be shared by
multiple hosted controls. The GTS standalone app shares one catalog between its
workspace and open editors; Studio hosts the same editors alongside the GAF editor.

## Validation and maintenance

The UI-independent editing files and scalar property adapters are linked into
`Testing/Gondwana.Tests`. `TilesheetEditorDocumentTests` covers complete semantic
round trips, inherited vs explicit values, packed-field preservation, Save As
rebasing, failed/invalid saves, geometry changes, mask removal, and runtime geometry
parity. Run the repository's normal Release build and full regression suite.

For Windows UI verification, open two documents, modify properties, exercise each
zoom and scroll position, dock/float the workspace, and cancel a dirty close.
Verify that selecting an inherited frame does not mark a document dirty, and that
disabling its inheritance does mark it dirty even if the value equals the default.

Windows interaction regressions also run in CI and can be run locally:

```console
dotnet test Testing/Gondwana.Tooling.Studio.Tilesheets.WinForms.Tests -c Release
```

These tests open all five Zelda sample definitions, click frames across their regions,
and exercise actual PropertyGrid textbox commits, focus changes and dropdown choices
for both existing GTS documents and definitions created from images.

## Editor-local docking

TilesheetEditorControl remains a reusable WinForms UserControl. Each instance owns an
inner DockPanelSuite surface with these panes: Image, Preview, Definition, Region, Frame, and Validation.
The standalone application still hosts the entire editor as **one outer document**;
the working-directory browser and other documents belong to the outer DockPanel.
An embedding host does not need to create or manage the internal panes.

The default layout follows the previous editor arrangement. Panes can be docked,
tabbed, and split inside their own editor. All inner panes use document-style
groups with tabs at the top, including panes initially placed at the sides or
bottom. Floating and auto-hide are disabled for inner panes.
Closing a pane using its close button hides it without closing the document.
Use **View** to restore an individual pane in the active GTS document, or choose
**Show all tilesheet panes**. A restored pane returns to its previous split/tab
group for that open document. Layouts, including hidden panes, persist per editor type and entry application.

The small helper in Tooling/Studio/Shared/WinForms/EditorDockWorkspace.cs is source-linked
by the standalone WinForms tooling projects, so they do not depend on one another. It owns the
inner dock contents (including hidden panes) and theme, and disposes them with the
editor. Existing editor-specific model, image, preview, and event cleanup remains
in each editor. Hosts should dispose the whole editor when closing its document.

Nested docking, ownership, hide/dispose/reopen, and GAF filter/save coverage runs
in Testing/Gondwana.Tooling.Studio.Tilesheets.WinForms.Tests as part of the existing
Windows CI job; GANI's existing interactions remain in its animation test project.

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
