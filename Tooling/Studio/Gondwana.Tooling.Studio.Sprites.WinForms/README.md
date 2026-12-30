# Gondwana Sprite editor

The standalone shell opens loose definition documents. To open and save a definition
inside a GAF, use [Gondwana Studio](../Gondwana.Tooling.Studio.WinForms/README.md#editing-packed-definitions),
which hosts this same editor. Packed documents retain all logical members and their
source references; Save updates the typed archive entry, while Save As adopts a loose copy.

A Windows WinForms authoring tool for `.gspr` template collections. One file may contain a player, several guards, projectiles, or any grouping chosen by the developer. It edits definitions, not running game instances.

## Launch and documents

```console
dotnet run --project Tooling/Studio/Gondwana.Tooling.Studio.Sprites.WinForms
```

Use File > New (Ctrl+N), Open (Ctrl+O), Save (Ctrl+S), Save As (Ctrl+Shift+S), and Close (Ctrl+W). Several documents can remain open at once. Modified documents show an asterisk and prompt before closing. Saving reports structural validation errors and uses a temporary file followed by replacement. Save As rebases relative GTS/GANI authoring paths.

Choose a working directory from File. The tree recognizes GSPR, GANI and GTS. Double-click GSPR to open it; double-click a dependency to add it to the active document, creating a document when necessary.

## Editing template states

Open **Animations → Sprite states…**. Choose **Local states** to enter names, or choose a loose GANI or a specific GAF entry and machine. A bound machine supplies the state list. Select the initial state or **Use default state**, then apply. The template preview identifies its starting state and mapped cycle. Save and reopen the GSPR to inspect the binding.

## Editing templates

Each GSPR member has a unique template key. The outer Definition toolbar selects, renames, adds, imports, duplicates and removes members; Rename opens a dialog. The selected definition is the editor selection. Use Properties to edit rendering, navigation and collision defaults. **Frame** and **AnimationKey** use the same image-and-text dropdowns as GSCN, including thumbnails beside the selected values. Frame lists the template's associated GTS frames; AnimationKey lists its loaded logical GANI keys. Loose and packed choices preserve their source/member identities, and unresolved assignments remain visible for diagnosis.

The Frame dropdown includes `(none)` to clear only the static frame. Assigning a frame preserves AnimationKey and StartAnimation. Animation keys compare without regard to case and distinguish the null `(none)` choice from an animation named `"(none)"`. Clearing AnimationKey also clears StartAnimation; assigning a key retains the authored startup preference. Browsing or cancelling a picker does not edit the document; accepted changes use the existing undo history. A new template is initially invisible and uses automatic sizing.

The preview uses local geometry and authoring resources and can display a template before a scene exists. Validation checks template configuration and declared physical references. Game code registers the template through SpriteManager when it loads the GSPR.

## Navigation profile

In **Properties → Navigation → NavigationProfileName**, type the default profile name
for new sprites or leave it blank for the grid's ordinary rules. Define the name in
each destination scene under **View → Navigation Profiles**. A scene placement can select
another profile or clear the inherited name. See the
[scene editor](../Gondwana.Tooling.Studio.Scenes.WinForms/README.md#navigation) to compare routes.

## Docking and Studio

Expand **AdjustCollisionArea** in Properties to edit the four collision insets
in Top, Right, Bottom, Left order. Positive insets shrink the box; negative
insets expand it. Inherited values display the initial frame's effective GTS
metadata, and changing an edge creates a template-specific override. Enter
`Inherit frame` in the parent value or reset the property to clear the override.
When **AdjustCollisionAreaByFrame** is true, the four edges display the preview
frame's effective insets and are read-only; existing template overrides remain
stored for use when frame-following is disabled.

Five panes show **Template preview**, **Tilesheets**, **Animations**, **Properties** and **Validation**. There is no separate Templates list. The Tilesheets pane uses the same source tree, resizable divider, virtual frame thumbnails and source toolbar as GANI and GSCN. Double-click a tilesheet or region to open its GTS editor. In Animations, double-click the GANI file or cycle to open that source. Select a region to browse frames; double-click a frame to assign it to the current template.

The Animations pane shares its physical source tree, logical members, adjustable horizontal divider and ordered frame thumbnails with GSCN. Use Add GANI, Add from GAF, or Remove; a loose-file import includes every GANI member, while packed picks and Working Directory drops select a member. Source imports never assign an animation. Drag an animation's frame thumbnail to assign that GTS frame.

Dropping a frame or animation onto **Template preview**, activating a tilesheet
frame, or choosing either property immediately previews that assignment. An
animation assignment plays its frame sequence unless the preview is paused, even
when StartAnimation is false;
an explicit frame assignment shows that frame even when an animation is configured
to start. The preview toolbar's **Play/Pause** button uses the same playback as the
GSCN Sprites pane, including frame durations, repeating/ping-pong cycles and
hide-at-end behavior. Play can preview an assigned animation without changing
StartAnimation. Pause remains selected across template changes and source reloads;
hidden previews and inactive documents suspend playback. Frame-aware overlays and
read-only collision insets follow each displayed frame when the corresponding
template settings are enabled. Playback does not change the authored Frame,
document dirty state or undo history. This preview choice is local to the editor. Undo/redo
restores the associated view, and switching templates returns to the template's
startup view. The saved Visible and StartAnimation settings retain their meaning.

TilesheetSources and AnimationSources belong to the selected SpriteDefinition. Switching definitions replaces both browsers and Properties without changing document contents. Removing a source retains any logical assignment for diagnosis. Imports, removal and assignments support undo/redo; source refresh and external dependency monitoring update previews and available animation keys.

Template preview's **Overlays** dropdown uses the GTS legend, visibility toggles, color swatches and color picker. Selected frame shows rotated render bounds; collision shows effective axis-aligned runtime bounds, including frame or template collision insets. Overhang shows the unrotated runtime footprint after subtracting the source frame's unscaled overhang from rendered bounds (the same metadata used for runtime sorting). Origin and anchor have independent visibility controls. Atlas regions, the frame grid, margins and padding have no world-space representation in this preview and are explicitly disabled. Zoom/Fit includes visible collision geometry. Overlay visibility is local to the preview; colors use the existing shared overlay preference file, separate from GSPR content. Asset previews retain their existing presentation.

The shell's Working directory pane uses the existing `shell` profile. View > Reset application layout resets the outer shell. Inner layout uses `EditorDockWorkspace("gspr")`; shared DockLayoutStore and DockLayoutPersistence save arrangement and visibility per application. Corrupt/missing layout files fall back to defaults. Older layouts containing the removed Templates pane recover through the shared layout loader; retained pane identifiers are unchanged and the new Animations pane receives a default placement. Docking preferences never live in GSPR files or beside the executable. Saved documents can be reopened by the separate workspace-session preference.

Studio references and hosts the same public `SpriteEditorControl`; it supplies its own outer shell. Studio and standalone GSPR layouts remain independent because the shared preference store scopes them by entry application.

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

## Undo and redo

**Edit > Undo** (**Ctrl+Z**) and **Edit > Redo** (**Ctrl+Y** or **Ctrl+Shift+Z**)
use the active document's shared history in both this application and Studio.
Trees, lists, canvases, non-editing property values, and drop-down-only selectors
support these shortcuts. Textboxes and property-grid fields with pending text
edits retain native text undo. Commit text before using keyboard document undo;
menu commands commit valid pending property edits first.

Definition/member edits, authoring properties, and resource/source-reference
changes are reversible. A grouped action is one step; selection, navigation,
playback, and previews are not edits. Each document retains 200 committed actions
by default. Undoing back to the last successful save clears its dirty marker;
undoing past that checkpoint makes it dirty again. New unsaved documents stay
dirty. Editing after undo discards the redo branch. Failed saves do not move the
checkpoint. Save and Save As preserve history and reference targets, including
GAF-backed definitions opened through Studio.

History edits authoring metadata. It does not modify external media, download URI
sources, undo committed archive/file operations, or alter other documents.
GAF Add/Import and Replace also have document-scoped history. Reviewed archive Rename/Move/Delete operations are not locally undoable; see [Studio's undo/redo contract](../Gondwana.Tooling.Studio.WinForms/README.md#undo-and-redo).

### Assigning resources by drag and drop

Drop a GTS file or **Drag tilesheet** selection onto **Tilesheets** to add its source
without assigning a frame. Drop a loose or packed GANI, including **Drag animation**,
onto **Animations** to import it without assigning it. Drop a GTS frame or GANI
animation on **Template preview** to assign it to the selected definition. The GSPR
records the assignment and its source in one undo step.

Use the centered **Drag template** handle with the GSPR icon on the Template preview
toolbar to instantiate the selected template on a GSCN layer. Save changes first
when dragging between standalone tool windows. Loose and packed source identities
and logical template keys are retained, and each drop adds an independent GSCN
placement. Studio's existing live-template revision checks remain in effect.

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
