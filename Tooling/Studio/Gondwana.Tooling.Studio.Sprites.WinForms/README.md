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

## Editing templates

Each GSPR member has a unique template key. Use the definition selector to add, duplicate, rename, remove or import members. Select a template to edit rendering and collision defaults, assign an optional GTS frame, and choose a GANI animation and startup setting. A new template is initially invisible and uses automatic sizing.

The preview uses local geometry and authoring resources and can display a template before a scene exists. Validation checks template configuration and declared physical references. Game code registers the template through SpriteManager when it loads the GSPR.

## Docking and Studio

Five panes show templates, preview, tilesheets, properties and validation. The Tilesheets pane uses the same source tree, resizable divider, virtual frame thumbnails and source toolbar as GANI and GSCN. Select a region to browse frames; double-click a frame to assign it to the current template.

The shell's Working directory pane uses the existing `shell` profile. View > Reset application layout resets the outer shell. Inner layout uses `EditorDockWorkspace("gspr")`; shared DockLayoutStore and DockLayoutPersistence save arrangement and visibility per application. Corrupt/missing preference files fall back to defaults. Preferences never live in GSPR files or beside the executable. Saved documents can be reopened by the separate workspace-session preference.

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

Drop a GTS file from the Working Directory onto **Tilesheets** to add its source without assigning a frame. Drop a GTS frame or GANI animation on the active template or its preview. The GSPR records the assignment and its source in one undo step. To instantiate a template in Studio, drag its row onto the selected layer in the GSCN editor. Each drop adds an independent GSCN placement.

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
