# Gondwana Asset Files (WinForms)

Standalone .NET 10 Windows editor for Gondwana asset files (`.gaf` / `.zip`). It provides a
dark, dockable desktop workspace for creating, inspecting, importing, replacing, exporting,
renaming, and deleting assets stored through `AssetsFile`.

Open this project in Visual Studio, or run it from the repository root:

```console
dotnet run --project Tooling/Studio/Gondwana.Tooling.Studio.Assets.WinForms -c Release
```

This is development tooling, not a runtime dependency for a game.

To edit a native definition inside a GAF, use [Studio's Working Directory](../Gondwana.Tooling.Studio.WinForms/README.md#editing-packed-definitions).
Studio opens each typed entry in its corresponding editor and saves it back without
extraction. When the parent GAF and its definitions are open together, save the
parent's pending changes first. Conflicting entry changes require reload or Save As;
Studio never silently replaces another editor's unsaved work. The standalone GAF
editor continues to manage container entries through its import/replace/export tools.

## Workspace

The editor follows the same WinForms workspace model as the Gondwana Tilesheets editor:

- **File → Open working directory** selects the directory shown in the **Asset files**
  tree. **F5** refreshes it, and subdirectories load as they are expanded.
- Select a `.gaf` or `.zip` to open it. Loose files appear after the archives in
  each folder. Drag one onto an open archive to add or move it.
- **File → Open** can open several asset files at once.
- Every open asset file has its own document tab and independent filters, grid, status,
  and in-memory `AssetsFile` instance.
- Documents and the **Asset files** workspace can be docked, floated, resized, and
  rearranged. **View → Asset files** restores the outer workspace if it is hidden.
  The same **View** menu restores **Assets**, **Preview** or **Validation** in the active GAF editor.
  The shared application status bar follows the active document.
- The editor surfaces use the same VS2015-style dark docking theme as the Tilesheets
  tool. Native Windows file dialogs and window chrome continue to follow Windows.

## Inspect and validate a GAF

In **Assets**, native definition files start collapsed. Click the chevron or
press **Right** to expand a row and **Left** to collapse it. For example,
expand `minotaur.gani` to see `minotaur.still`, `minotaur.walk` and any state
machines. Expand a machine to see its states. Icons identify each kind of
definition. Child rows are for inspection. Select the file row for archive
operations. Media and README files have no child rows.

In Studio or the standalone editor, choose **View → Validation**. The pane
opens as a tab beside **Preview**. Drag it to dock elsewhere in the GAF document.
**Validate draft** is available only when the archive has unsaved changes.
**Validate saved** checks the file on disk. Both checks report duplicate keys
and unresolved references without changing the GAF.

Both checks follow explicit references to other GAFs and loose files. An amber
warning identifies each external dependency. Missing files, missing members,
ambiguous references and duplicate keys are errors. Select **Require self-contained
GAF** to check the archive in isolation. At runtime, load any external definitions
before their consumers. Validation leaves the runtime registries unchanged.

### Copy between archives

Right-click an external warning to review copying that dependency. You can also
select a file row in a saved GAF and drag it to another GAF's **Assets** pane,
or press **Ctrl+C** and then **Ctrl+V** in the destination grid. Save pending
source changes first. To drag between tabs, dock the two documents side by side.

**Include dependencies** and **Update matching references in the destination**
start checked. For example, copying `bee.gts` also copies its atlas and points
the destination's animations at the local tilesheet. The review lists the
affected entries. Identical entries can be reused. Conflicting content blocks
the copy. The source stays unchanged. Undo or redo the copy as one edit and
save the destination when ready.

To include usage notes, add a `README.md` as an ordinary `Misc` entry.
Standalone **Save As** keeps the original document open. Studio switches to the new path.

See [the standalone GAF editor](https://github.com/Isthimius/Gondwana/wiki/Standalone-Desktop-Tools#inspect-and-validate-a-gaf).

## Reusable controls and Studio integration

The standalone application shell no longer owns the asset-editing UI directly.
The reusable pieces are:

```text
MainForm / DockPanelSuite
    |
    +-- AssetWorkspaceControl
    |
    +-- AssetEditorDocument (thin DockContent wrapper)
            |
            +-- AssetEditorControl
                    |
                    +-- AssetsFile
```

`AssetEditorControl` and `AssetWorkspaceControl` are public WinForms
`UserControl` types. The DockPanelSuite document remains an application-shell
adapter and owns disposal of the `AssetsFile` in the standalone tool.

This mirrors the GTS/GANI direction so Gondwana Studio can host the same editing
surfaces rather than maintaining copied versions of the tools. Host-specific concerns
such as which files are already open and when a workspace should refresh are exposed
as callbacks instead of being hard-wired to `MainForm`.

## Asset-file workflow

- **New** creates a new `.gaf` (or `.zip`) asset file. New files can be created
  either unencrypted or password-protected and open immediately in their own document.
- **Open** loads one or more existing asset files. If the initial open fails, the editor
  prompts for a password and retries the file as an encrypted asset container.
- The **Assets** grid lists an asset-type icon, **Type**, uncompressed **Size**, and **Name**. Drag a column header to reorder the columns. Click **Type**, **Size** or **Name** to sort the files. Filenames use natural numeric order and sizes sort by bytes. Expanded definitions stay with their file.
- The dockable **Preview** shows selection metadata, raw images/icons, GTS images, audio/GSND and video playback, GANI animation, static GSCN scenes, and representative GSPR frames. Text is bounded; unsupported formats retain metadata. See asset previews below.
- Use the **Type** selector to show all entries or only one `AssetTypes` value.
  The **Search** box filters the current list by asset name as you type.
- **Add / Import** reviews file types and entry names. Choose **Add…** to keep the loose files or **Move…** to remove them after the archive and reference updates succeed.
- **Replace** fixes the destination to the selected type and name and offers the same choice. **Add…** here copies raw bytes without updating references.
- **Rename…** changes the filename in its current archive folder. Use the toolbar, right-click a file row or press **F2**.
- **Move…** changes the entry path or destination. Both commands show a preview of reference updates before writing to disk.
- **Export** writes one complete entry to a loose file. Native documents are rebased through the shared semantic export planner. Omitted dependencies stay packed. Save a dirty archive before exporting native definitions. In Studio, double-click a built-in definition file to open its packed editor after saving the archive. Double-clicking other file rows, including GVID, or any file row in the standalone editor exports the entry. The source archive and dirty state are unchanged.
- **Delete** reviews inbound references before committing removal; surviving references block deletion unless explicitly authorized.
- **Refresh** rebuilds that document's grid from its currently loaded asset file and
  reapplies the current type and search filters.
- **Save** persists the active asset file. **Save As** writes a complete copy to
  another `.gaf` or `.zip`, with an independent choice of password protection.
- **Ctrl+S**, **Ctrl+Shift+S**, and **Ctrl+W** save, save as, and close the active
  document.

The application status bar reports the active document's file path and filtered asset count, along with
the result of operations such as import, rename, export, and save.

## Asset types

Entries are stored using Gondwana's `AssetTypes` classification rather than being
inferred solely from file extensions. The editor exposes those types directly when
importing and when filtering the grid.

This allows an asset file to contain heterogeneous content while retaining the
runtime type information expected by Gondwana. For example, SVG content is stored
as an `Svg` asset entry rather than merely as an arbitrary file with an `.svg`
extension.

## Asset-file behavior

The editor works through Gondwana's `AssetsFile` API. Asset contents are read and
written as streams, so the tooling does not need format-specific editors for the
payload itself.

A few behaviors are worth noting:

- `.gaf` and `.zip` files are both offered by the file dialogs and workspace tree.
- Password protection is chosen when creating a file or when using **Save As**.
- Opening an encrypted file requires the correct password before entries can be
  enumerated.
- **Save As** copies every entry from the currently open asset file into the new
  destination; it does not merely copy the container file on disk.
- **Add** leaves unsaved edits. **Move…**, **Rename…** and **Delete** commit to disk after review and refresh the archive. Save the archive before disk operations. For renames and moves, close other authoring documents. For deletes, review the open documents listed in the preview.
- The shared control exposes `IsDirty` and `Changed`; document hosts own close/save routing. Save pending changes before closing the standalone editor.

## Current scope

This tool is intentionally an asset-container editor. It manages the assets inside a
Gondwana asset file but does not try to edit the contents of those assets. Image,
audio, SVG, tilesheet, and other payloads remain ordinary stored streams and should
be edited with their appropriate authoring tools before import.

The editor currently provides:

- asset-file creation and multi-file opening
- dockable/floating asset documents
- working-directory tree browsing
- optional password-protected containers
- multi-file import
- Gondwana asset-type assignment
- type filtering and name searching
- asset replacement and renaming
- individual asset export
- asset deletion
- Save and Save As

## Development and maintenance

The UI is implemented directly with WinForms and DockPanelSuite and uses the engine's
existing `Gondwana.Assets` model rather than maintaining a second asset-file
implementation. Changes to this tool should preserve compatibility with `AssetsFile`
and `AssetTypes` instead of introducing editor-only file semantics.

Run the project directly for Windows UI verification and exercise at least these paths
when changing asset-file behavior:

1. Choose a working directory containing multiple `.gaf` files and open several from
   the workspace tree.
2. Dock, float, close, and restore the **Asset files** workspace; rearrange multiple
   open asset documents.
3. Create both plain and password-protected asset files.
4. Drop a loose file from Studio and the standalone tree. Try **Cancel** and **Add**.
   On disposable test files, verify that **Move and replace** removes only the
   selected source after confirmation. Try a multi-file import and assign a type.
5. Filter by type and search by name independently in two open documents.
6. Replace, rename, export, and delete an entry.
7. Save, reopen, and verify the resulting entries.
8. Use **Save As** both with and without password protection and reopen the copy.

For broader regression coverage, also run the repository's normal Release build and
test suite.

## Documentation

- [Gondwana source repository](https://github.com/Isthimius/Gondwana)
- [Gondwana Wiki](https://github.com/Isthimius/Gondwana/wiki)
- [API Reference](https://isthimius.github.io/Gondwana/api/)

## License

MIT

## Editor-local docking

AssetEditorControl remains a reusable WinForms UserControl. Each instance owns an
inner DockPanelSuite surface with **Assets**, **Preview** and **Validation** panes.
The host application has one conventional status bar below its docking surface; it reports active-document operation results.
The standalone application still hosts the entire editor as **one outer document**;
the working-directory browser and other documents belong to the outer DockPanel.
An embedding host does not need to create or manage the internal panes.

All three panes use document-style groups with tabs at the top.
Floating and auto-hide are disabled for the inner panes. The status bar is not dockable.
Closing a pane using its close button hides it without closing the document.
Use **View** to restore any pane in the active GAF document, or choose
**Show all asset panes**. The application status bar remains visible independently of pane visibility.
Layouts, including hidden panes, persist per editor type and entry application.

The small helper in Tooling/Studio/Shared/WinForms/EditorDockWorkspace.cs is source-linked
by the standalone WinForms tooling projects, so they do not depend on one another. It owns the
inner dock contents (including hidden panes) and theme, and disposes them with the
editor. Existing editor-specific model, image, preview, and event cleanup remains
in each editor. Hosts should dispose the whole editor when closing its document.

Document hosts such as Studio can observe `IsDirty` / `Changed` and route the
toolbar through the asynchronous `SaveRequested` callback. When that callback is
set, direct synchronous `SaveTo(path)` is rejected so it cannot bypass the host's
archive coordination. Studio stages its saves and calls `AcceptSavedArchive` only
after persistence succeeds. Without a host callback, `SaveTo(path)` saves and
adopts that path while preserving encryption; standalone Save As keeps its existing save-copy behavior.
The caller owns the originally supplied `AssetsFile`; the editor owns and disposes
replacement packages created by `SaveTo`. Hosts making direct package changes
should call `MarkChanged`. Authoring hosts can load packages with
`AssetsFile.LoadOrCreate(path, password, encrypt, register: false)` to keep them
outside the runtime asset registry.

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

## Semantic GAF Add / Import

Open the destination archive in Studio or the standalone Assets editor. Save edits to loose files first. Both editors read the files from disk.

1. Choose **Add / Import** for one or more files, or drag a loose file from Studio’s **Working Directory** or the standalone **Asset files** tree onto the open archive’s grid or **Preview**. You can drag directly from Studio to a separate standalone window. Windows File Explorer also supports dropping several files at once. This loose-file workflow excludes folders, archives and individual definition members. Dragging a saved entry from another **Assets** grid opens the separate copy review.
2. Check each **Asset type** and **Destination entry**. GTS, GANI, GSCN, GSPR, GSND and GVID keep their native types. You can correct inferred media types and the `Misc` fallback for unknown files. To target an existing entry directly, start with **Replace** instead. This locks the selected type and name.
3. Choose **Add…** or **Move…** to preview the changes. The editor warns when both the type and entry name match an existing entry. To keep both versions, change the destination name in **Add / Import**. If the preview lists replacements, the confirmation reads **Add and replace** or **Move and replace**. **Cancel** at either step leaves the archive and loose files unchanged.

| Choice | Loose files and dependencies | When changes take effect |
| --- | --- | --- |
| **Add…** | Keeps the originals. Check **Import dependencies with Add** to copy referenced files recursively. Leave it unchecked to keep unselected dependencies external. | Changes stay in memory until **Save**. |
| **Move…** | Updates discovered references in scope and removes only the selected loose files after all writes succeed. Clear the dependency checkbox to enable Move. | Confirmation commits to disk, refreshes the archive and clears its Undo history. |

**Before moving**, save the archive and close other authoring documents, including any open in another application. Check the scope and affected files in the preview. Studio uses its working directory. The standalone editor uses its own workspace directory, even for a drag from Studio. References outside the inspected scope and arbitrary game code can still point to the old path.

**Replace → Add…** copies the exact bytes into the selected entry without dependency processing. Check that other documents can still resolve any members they use. **Replace → Move…** uses the same reference checks and disk transaction as other moves.

### How Add / Import handles dependencies

Each native file remains one document containing all its logical members, in order. Member identities, animation assignments, scene relationships, and audio and video URIs are preserved. References use the current destination GAF path; externally retained paths are rebased relative to its directory. Known dependencies in subdirectories retain paths relative to the first selected file's directory. Dependencies outside that directory use `dependencies/<AssetType>/<filename>`; resources copied from another GAF use `dependencies/<archive-name>/<entry-name>`. All names are shown in the preview.

**Add** checks the current archive, including unsaved edits. Only explicitly selected files can replace matching entries. Identical prepared bytes are reused. When replacing a definition, Add checks references to its logical members in the destination archive. It does not scan other archives or loose files for incoming references. A dependency discovered during import cannot overwrite a conflicting entry. Select that file explicitly to assign a different name or review a replacement.

Exact typed packed references can reuse existing members. Logical references require a unique member among selected and existing documents. Reused native documents keep their external dependencies, which appear in the preview even when dependency copying is enabled. A matching filename alone cannot resolve a missing or ambiguous source.

The importer follows explicit file references recursively. It does not scan neighboring folders or game code to guess missing sources. Include the relevant files in the selection or author explicit sources. Referenced external archives use the destination password when opening is required; archives requiring a different password are not supported by this workflow. URI resources are not downloaded.

The shared `Gondwana.Tooling.Assets` library prepares the additions and replacements against a snapshot. If the archive changes after preview, prepare a new plan. Cancellation or an ordinary write failure rolls back attempted additions and restores replaced bytes, preserving unrelated edits. Apply the plan on the editor thread. The in-memory operation provides no concurrent-writer synchronization or crash recovery.

## Reference-aware Rename / Move

Save the current archive and close other authoring documents first. Select the file row in **Assets** and choose **Rename…**. For example, enter `castle.gspr` to rename `actors/tower.gspr` to `actors/castle.gspr`. The folder, extension, asset type and template keys stay the same. Use **Move…** to change folders, move to another GAF or move to loose storage.

Review the search scope and any password prompts. The preview lists affected files and reference updates, including those inside the selected GAF. A rename updates matching references in native documents within the scope. Check game code and documents outside that scope separately. Confirm to commit the changes to disk and refresh the archive. Cancel leaves the originals untouched.

See [Assets Files — reference-aware moves](https://github.com/Isthimius/Gondwana/wiki/Assets-Files#reference-aware-rename-and-move) for all storage transitions, scope boundaries, encryption, rollback and interrupted-commit recovery. Outside-scope references and arbitrary C# are not rewritten. Existing pack/unpack semantics are unchanged.

## Reference-aware Delete

**Delete** reviews the explicit scope and all direct surviving references before touching an entry. Referenced entries are blocked by default. **Delete anyway…** requires a second confirmation to leave precisely the listed references dangling; dependents remain unchanged. Save the current archive. Studio lets saved, unrelated native tabs stay open. Close plugin documents first. The preview identifies conflicts in red and disables confirmation until you resolve them and retry. Standalone users should close other archives first. Success commits to disk and refreshes the same borrowed archive, leaving it clean; canceled or blocked operations do not change dirty state. Removing the last entry retains the archive.

See [Assets Files — reference-aware deletion](https://github.com/Isthimius/Gondwana/wiki/Assets-Files#reference-aware-deletion) for scope, credentials, batching, force semantics, and recovery guarantees.

## Workflow and safety reference

[Assets Files](https://github.com/Isthimius/Gondwana/wiki/Assets-Files) describes physical files, typed entries, logical members, and copy versus move. [Reference Relocation](https://github.com/Isthimius/Gondwana/wiki/Reference-Relocation#shared-tooling-and-safety) owns the shared scope, credentials, rollback/recovery guarantees, and deferred capabilities. Move and Delete share scope terminology, per-archive credential prompts, and a read-only preview whose default action is Cancel; forced Delete retains its separate consequence confirmation.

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


## GAF document undo and redo

**Edit → Undo** (Ctrl+Z) and **Edit → Redo** (Ctrl+Y or Ctrl+Shift+Z) target the
active archive. **Add** records new entries, copied dependencies and replacements
in one step. Undo removes additions, restores the previous bytes of replaced
entries and leaves reused entries alone. Unchanged bytes create no step. Raw
native-definition replacement does not discover logical members or rewrite
inbound references. The asset grid, type selector, and toolbar route document
shortcuts; Search keeps native text Undo. Filters, selection where possible,
scroll position, and docking layout survive replay.

Save establishes a checkpoint only after success. Undo back to it clears the
dirty marker; undo past it is dirty. New unsaved archives remain dirty. Studio
Save As adopts its new path; Undo then targets that archive, and retained native
references rebase from their capture origin. Standalone Save As creates a copy
and leaves the source path and checkpoint unchanged. Failed saves retain history.

Binary history retains only affected entry payloads, limited to **64 MiB per
document across Undo and Redo**, plus 200 operations. Oldest applied commands
are pruned first, then furthest redo. An individually oversized edit prompts
before mutation: approval performs it without Undo and clears previous history
only after success; cancellation or ordinary failure preserves earlier history.
Pruning, discarded redo, and document close release retained payload references.
The quota bounds retained history payloads, not temporary planning buffers or
the archive's own storage. There are no plaintext spill files for encrypted data.

Reviewed Rename/Move/Delete, persisted cross-file rewrites, Export, and Save are
not Undo steps. Successful committed disk transactions reset obsolete history
and establish a clean refreshed baseline. Failed/cancelled transactions retain
valid history. External callers mutating the borrowed `AssetsFile` must call
`MarkChanged()`, which invalidates history and marks the document dirty. A
packed-child save externally refreshes the clean parent GAF and clears its old
history; the child's history stays independent. Studio blocks replay during
pending coordinated archive saves and keeps its existing conflict checks.


GAF persistence and replay safeguards: normal standalone Save uses the same
version-checked, encrypted sibling staging as Studio; it never invalidates the
live archive buffer on a failed write. Retained native payloads track only their
own physical dependencies. Save As updates those targets from the copied
inventory at adoption, independently of the current Undo position; replay does
not build archive-wide relocation maps. Filesystem path comparisons follow the
platform's case sensitivity, while typed entry names remain case-insensitive.
Malformed or unsupported raw native replacements remain opaque and replay their
exact bytes after Save As; those opaque versions cannot promise reference rebasing.
A failed post-commit refresh blocks saving stale buffers, but discard/close,
shutdown, and confirmed Reload document remain available.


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

## Asset previews

The GAF **Preview** pane is the same in Studio and the standalone Assets editor.
Select an entry to preview raw images/icons, a GTS source image with its alpha
mask, raw audio, GSND resources, video, GANI animation, a static GSCN scene, or a
representative GSPR frame. GTS does not draw editor grids or region outlines;
GSCN uses authored visibility, projection, positioning, transforms and layer
order, with Zoom in, Zoom out and Fit. GSPR shows the selected sprite alone,
using its authored frame or the first animation frame; it does not load the
surrounding scene. Text previews remain bounded.

Compact dropdowns appear for multiple logical definitions and for multiple GSND or GVID
resources or GSPR sprites. The first member/resource is selected initially.
GANI shows its first frame immediately and provides Play, Pause and Stop/reset,
with frame counts and the editor's duration and cycle traversal behavior.

Audio uses the shared NAudio audition control also used by the GSND editor.
Play loads the resource and duration, Pause/Resume retains the position, Stop
releases playback, and the progress and volume sliders allow seeking and
preview-only volume changes. Formats follow the installed NAudio readers
(WAV, MP3, Ogg/Vorbis variants, MIDI, WMA and M4A by default; Windows decoder
availability still applies). Authored GSND format hints, volume, pan and speed
are honored. Selection never starts audio or enables authored looping.
URI audio is not fetched on selection; explicit Play reports that the current
NAudio backend does not support URI playback.

MIDI (`.mid`/`.midi`) uses Gondwana.Audio.Midi and its embedded General MIDI
SoundFont, including GSND format hints for extensionless entries. Rests are
preserved and playback ends at the authored duration. Seeking pauses playback
and runs in the background; forward seeks retain synthesizer state, while
backward seeks reconstruct it from the beginning and may take longer. Changing
selection or stopping during a seek keeps that player paused and releases it
when the decoder finishes, without resuming the retired preview.

GVID metadata is stored as `VideoDefinition`. **Import dependencies with Add** copies local clips into typed `Video` entries and rewrites the references. Select a definition and clip to preview local media with its volume, looping and speed defaults. URI clips remain external.

Video entries use Gondwana.Video's VLC backend, with Play/Resume, Pause, Stop,
seekable progress when the codec permits it, volume and independent Mute.
Selection does not open the decoder or start playback; duration and dimensions
appear after Play. Frames fit proportionally, playback does not loop, and Play
after the end restarts the clip. Streams come from the current in-memory GAF,
including unsaved replacements, without extracting media. The Windows Studio
and standalone GAF distributions bundle LibVLC 3.0.24 and its codec plugins;
keep the `libvlc` directory beside the application. No VLC installation is needed.
Unsupported or damaged media reports an inline error; codec and seek support
follow the bundled runtime. Video previews do not accept remote URI sources.

Dependencies resolve relative to the physical definition or containing archive,
using exact typed entry names. References to the open GAF read its current
in-memory entries, including unsaved replacements; loose and external GAF
sources retain their own identity. No runtime registries or GameHost are used.
For a protected external package, use **Retry / unlock dependencies** to supply
its password through the existing credential dialog. Errors stay in the pane.
Retry also refreshes a changed dependency; caches last only for the selection.

Previewing never saves authored content or marks the document dirty. Playback
stops when the pane hides, another document becomes active, the selection
changes, or the editor closes. Background results from older selections are
discarded. Decoder resources and backend-owned temporary audio files (needed
by file-based Windows decoders) are released when playback is replaced/stopped
or the preview closes; previewing does not extract authoring files.

Limits are 16 MiB per native definition, 64 MiB per encoded image, 16 million
pixels per image, 64 million decoded pixels per selection cache, 256 MiB per
audio/video resource, 16 million pixels per video frame (including native
padding), 64 KiB of text, and 100,000 projected scene cells across cached
members (maximum tile dimensions 16,384 pixels). Up to 64 member/resource
previews are cached per entry selection. Reselect the entry to clear that cache.
External GAFs are checked before and during decompression: at most 10,000 entries
per archive, 256 MiB per uncompressed entry, and 512 MiB of uncompressed entries
across external archives loaded by one selection. These bounds also apply to
unselected entries and protected packages; oversized dependencies report an
inline error. Empty scene layers are omitted from projection and rendering.
Scenes are authored static previews, without simulation or runtime execution;
animations do not follow runtime cycle-registry links. Waveforms and asset-grid
thumbnails are not included.
