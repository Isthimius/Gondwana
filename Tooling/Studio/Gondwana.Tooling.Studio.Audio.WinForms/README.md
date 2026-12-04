# Gondwana Audio (WinForms)

The standalone shell opens loose definition documents. To open and save a definition
inside a GAF, use [Gondwana Studio](../Gondwana.Tooling.Studio.WinForms/README.md#editing-packed-definitions),
which hosts this same editor. Packed documents retain all logical members and their
source references; Save updates the typed archive entry, while Save As adopts a loose copy.

Standalone .NET 10 Windows editor for Gondwana `.gsnd` audio definitions.

Run from the repository root:

```console
dotnet run --project Tooling/Studio/Gondwana.Tooling.Studio.Audio.WinForms -c Release
```

## Design

The editor is definition-driven. It edits `AudioDefinition` directly and does not
boot a `GameHost` or require a configured playback backend simply to author GSND.

`AudioEditorControl` is a public, hostable WinForms surface. The standalone
application places that control inside a DockPanelSuite document; Gondwana Studio already hosts the same control without copying editor logic.

## Workflow

- **File → New** creates an empty GSND definition.
- **File → Open GSND** opens one or more `.gsnd` documents.
- **Add file** adds a loose audio source and assigns a unique default key.
- **Add URI** adds a URI-backed audio source.
- The resource Properties pane edits key, source metadata, volume, pan, playback
  speed, and looping.
- Validation uses `AudioDefinitionValidator`.
- **Ctrl+S**, **Ctrl+Shift+S**, and **Ctrl+W** save, save as, and close.
- Loose file and GAF references are rebased relative to the GSND file when possible.

**Add from GAF…** browses GAF/ZIP packages for entries stored as `AssetTypes.Audio`.
Select the exact entry, including its internal path. Extensionless entries require
their source extension (for example `.wav`). The picker validates the entry before
adding `AssetsFilePath`, `AssetEntryName`, and `SourceExtension`; Save As rebases
the archive path. The shared picker supports password prompts and **Reload / retry**.
Studio supplies its shared catalog and credentials; standalone credentials remain
in memory for the editor session. Loose files and URI sources remain available.

## Editor-local docking

Each `AudioEditorControl` owns an inner DockPanelSuite workspace containing
**Audio resources**, **Properties**, **Validation**, and **Preview**. Panes can split or tab
inside that editor only. Floating and auto-hide are disabled by the shared
`EditorDockWorkspace` helper.

Closing a pane hides it without closing the GSND document. Use **View** to restore
an individual pane, or choose **Show all audio panes**. **View → Working directory**
restores the outer workspace. A restored inner pane returns to its previous
split/tab group for the current document.

Layouts persist per editor type and entry application. The standalone application's
Working directory and each whole GSND editor remain outer docked windows/documents.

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

## Audio preview

Select an audio resource and use the **Preview** pane to audition it in both the
standalone GSND editor and Studio. This is the same independent NAudio player
used by GAF previews: Play loads audio/duration, Pause/Resume retains position,
Stop releases playback, and sliders seek and adjust audition volume. None of
these actions changes the document's authored settings or dirty state.

Loose files and exact typed packed entries resolve relative to the GSND's
physical file/archive directory. Protected dependencies use the existing
credential workflow. Extensionless packed entries use `SourceExtension`.
Authored volume, pan and speed are applied; looping is not automatically enabled.
The backend's registered formats are supported (WAV, MP3, Ogg/Vorbis variants,
MIDI, WMA and M4A by default, subject to Windows decoder availability).
MIDI (`.mid`/`.midi`, including extensionless entries with those format hints)
uses Gondwana.Audio.Midi's embedded General MIDI SoundFont. Rests are preserved
and playback ends at the authored duration. Seeking pauses playback and runs
off the UI thread; backward MIDI seeks reconstruct synthesizer state and may
take longer. A retired player's pending seek finishes paused before cleanup.

No resource is played or remote URI fetched merely by selecting it. Explicit
Play of a URI reports the NAudio backend's unsupported-URI message inline.
Loading/playback errors are nonmodal. Playback handles, decoders, streams and
backend-owned temporary files are released on Stop, replacement, hiding,
document deactivation or close. Audio resources are limited to 256 MiB.
No global audio manager configuration or engine initialization is required.
