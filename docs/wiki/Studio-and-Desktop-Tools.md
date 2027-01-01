# Studio & Desktop Tools

Gondwana is code-first and does not require an editor, but it includes a Windows authoring layer for the native content formats used by the engine.

**[Download Studio for Windows x64](https://github.com/Isthimius/Gondwana/releases/latest/download/Gondwana-Studio-Setup.exe)** · [Setup options and portable ZIP](Gondwana-Studio#install-gondwana-studio)

The central design rule is simple:

> The standalone content editors are the authoritative authoring surfaces. Gondwana Studio hosts those same reusable editor controls in one shell rather than maintaining a second editor implementation.

That keeps Studio optional without making it a parallel content system.

## External content changes in Studio

Studio uses the shared document-source monitor for open loose definitions, GAF
archives, exact packed entries, and referenced local definitions/media. Tabs show
`[reload]` for changed clean documents, `[conflict]` when local edits exist, and
`[preview]` for dependency changes. Background changes never discard edits or
force a dialog. The tab menu offers Keep My Edits, Reload from Disk, Save As, and
Reload dependency previews. Keeping edits does not bypass guarded persistence.

Reload validates a replacement before closing the old editor; successful reload
starts clean history and retains logical-member selection where possible.
Dependency refresh is allowed on dirty documents and preserves their edits/history.
GAF checks distinguish container changes from changes to the specific typed entry,
including encrypted archives. Own saves accept exact persisted versions without
time-based notification suppression.

Dependency Explorer inspects saved content, while an editor can contain unsaved
changes. External changes invalidate its captured results; use Refresh / Rescan
to inspect again. Project Diagnostics remains an independent plugin. See
[Gondwana Studio — external changes](Gondwana-Studio#external-changes-and-document-conflicts)
for lifecycle, conflict choices, supported view-state preservation, and limitations.
Standalone editors use the same guarded-save and source-monitoring contracts,
with matching conflict actions. See [Standalone Desktop Tools — External content changes](Standalone-Desktop-Tools#external-content-changes)
for controls, lifecycle, and limitations. Authoring-document monitoring does not
replace content in a running game or Scene Viewer.

## Undo and redo

**Edit > Undo** / **Ctrl+Z** and **Edit > Redo** / **Ctrl+Y** operate on the
active GAF/ZIP, GTS, GSCN, GANI, GSPR, GSND or loose GVID document in Studio and the standalone editors.
Ctrl+Shift+Z also redoes. Textboxes and property-grid fields with pending text edits retain local
text undo. Commit the value before using keyboard document history; menu commands
commit valid pending property edits first. Non-editing grid values, trees, lists,
canvases, and drop-down-only selectors route to the document.
Selection, zoom, and preview-only visibility are not document edits.

Undoing back to the last successful save clears the dirty marker; undoing past
that save makes it dirty again. Save and Save As retain history and establish a
checkpoint only after success. New unsaved documents remain dirty. Editing after
Undo discards the redo branch. Each document retains up to 200 committed operations
by default; evicting history never makes an unreachable saved state clean.

History includes in-memory edits to loose and GAF-backed GTS/GSCN/GANI/GSPR/GSND definitions.
It cannot reverse committed archive relocation, file deletion, or cross-file
reference rewrites. A GAF **Add** records new entries, copied dependencies and
replacements together. Undo restores the previous bytes of replaced entries.
An Add that changes no bytes creates no step. Scene painting and fill edits participate
in document history. Audio history changes GSND metadata; it never deletes
media, downloads URIs, or rewrites an audio archive.

GAF histories retain only affected entry bytes, capped at 64 MiB across Undo and
Redo as well as 200 operations. Oldest applied entries, then furthest redo entries,
are pruned. An edit larger than the budget prompts before committing: approval
performs it without Undo and clears earlier history only after success. Cancel or
ordinary failure preserves earlier history. No plaintext history spill files are used.
Closing, pruning, or abandoning redo releases retained payload references.

Studio GAF Save As adopts the new path and establishes a checkpoint; retained
native payload references rebase from their capture origin during replay. Undo
changes the adopted archive. Standalone GAF Save As creates a separate copy, keeps
the source active, and does **not** advance its checkpoint. Normal Save does.
Failed persistence leaves checkpoints unchanged. Search retains native text Undo.

Successful reviewed Rename/Move/Delete commits are **not locally undoable** and
reset the refreshed archive to a clean baseline. Failed or cancelled transactions
retain history. Callers mutating a borrowed `AssetsFile` must call `MarkChanged()`,
which discards stale history and marks the archive dirty. A packed-child save is
an external refresh for a clean parent GAF, so its obsolete history is cleared;
the child keeps its own independent history. Pending archive saves block replay.

Grouped model edits form one undo step. An empty group creates no step;
cancelling a group restores its original state. Scene painting and fill edits
preserve sparse cells and use document history. Save As keeps reference targets
meaningful when older source-reference edits are undone.


## Choose an entry point

| Tool | Use it when |
| --- | --- |
| [[Gondwana Studio]] | You want one integrated Windows workspace for several Gondwana content formats, working-directory browsing, shared shell tools, and optional plugins. |
| [[Standalone Desktop Tools]] | You want a focused application for one content type, or you want to use/test an editor independently of Studio. |
| Scene Viewer | You want to see a saved GSCN materialized and rendered through the real Gondwana runtime rather than the lightweight authoring preview. |
| [[External Asset Importing]] | You want to convert supported Godot, Tiled, or Aseprite content into native Gondwana authoring files. |

All of these are development tools. A game does not need Studio or the standalone applications at runtime.

Standalone editor file dialogs open loose definition documents. Studio also opens
and saves GTS, GANI, GSCN, GSPR and GSND definitions directly inside GAF archives.
For packed GVID, use the Assets editor to preview or export, then edit the loose copy.
Both hosts share packed dependency previews. See [packed definition documents](Gondwana-Studio#packed-definition-documents)
for identities, Save As, conflicts, reloads and temporary Scene Viewer snapshots.

## Authoring formats

Studio and the standalone editors operate on the same native formats consumed by Gondwana:

| Format | Purpose | Standalone editor | Format documentation |
| --- | --- | --- | --- |
| GAF / ZIP | Typed asset containers | `Gondwana.Tooling.Studio.Assets.WinForms` | [[Assets Files]] |
| GTS | Tilesheet definitions | `Gondwana.Tooling.Studio.Tilesheets.WinForms` | [[.gts Files|GTS-Files]] |
| GANI | Animations & State Machines | `Gondwana.Tooling.Studio.Animations.WinForms` | [[Animations & State Machines (.gani)|GANI-Files]] |
| GSND | Audio definitions | `Gondwana.Tooling.Studio.Audio.WinForms` | [[.gsnd Files|GSND-Files]] |
| GSCN | Scene definitions and [navigation profiles](Navigation-in-Studio) | `Gondwana.Tooling.Studio.Scenes.WinForms` | [[.gscn Files|GSCN-Files]] |
| GSPR | Reusable sprite templates and their [default navigation profile names](GSPR-Files#navigation-profile-default) | `Gondwana.Tooling.Studio.Sprites.WinForms` | [[.gspr Files|GSPR-Files]] |
| GVID | Video sources and playback defaults | `Gondwana.Tooling.Studio.Plugin.Video` | [Video definitions](Native-Content-Serialization#video-definitions-gvid) |

The format pages remain authoritative for serialization, runtime behavior, provenance, dependency rules, and validation semantics. Tooling documentation explains how those formats are edited.

## Shared editor architecture

Each standalone authoring application exposes its main editor as a reusable WinForms `UserControl`. Studio embeds those same controls as documents:

```text
native format
    |
    v
definition/document model
    |
    v
reusable editor control
    |
    +--> standalone WinForms shell
    |
    +--> Gondwana Studio
```

Studio therefore does not translate files into Studio-specific models and does not own alternate serializers.

Each editor owns its own inner DockPanelSuite workspace and panes. The standalone application or Studio owns the outer application/document workspace.

## Gondwana Studio

[[Gondwana Studio]] combines six built-in editors in one Windows shell. The bundled Video Editor plugin adds GVID support.

Studio provides:

- a working-directory browser;
- multi-document editing;
- File/Open/New/Save/Save As/Close routing for the active document;
- global Output and plugin panes;
- per-editor pane restoration through the View menu;
- per-user dock-layout persistence;
- optional plugin loading from the Studio `plugins/` directory.

Studio does not require a `GameHost` or a running game loop for normal authoring.

## Standalone editors

[[Standalone Desktop Tools]] remain first-class applications rather than compatibility wrappers. They are useful when:

- editing one content type without launching the whole Studio shell;
- testing an editor in isolation;
- embedding or maintaining one editor surface;
- keeping separate layout preferences for a focused workflow.

Studio and the standalone applications store independent UI-layout profiles even though they reuse the same editor controls.

## Scene Viewer

The Scene Viewer is different from the definition editors.

`Gondwana.Tooling.Studio.SceneViewer.WinForms` opens a saved GSCN, resolves its authored dependencies, materializes an actual runtime `Scene`, and renders it through the current WinForms GPU host.

The GSCN editor's **View Scene** command launches the viewer in a separate process from either Studio or the standalone Scene editor. The lightweight Scene Preview remains definition-driven and editable; the Scene Viewer is the runtime check.

See [[.gscn Files|GSCN-Files]] for the GSCN model and the Runtime Scene Viewer section.

## Plugins and importing

Studio supports optional plugins without moving core editing functionality out of the built-in editors.

Current repository plugins include:

- [Video Editor](Gondwana-Studio#video-editor) — edits loose GVID files and adds the **Videos (.gvid)** group to the Working Directory.
- **Project Diagnostics** — read-only inspection of native authoring files and their explicit references in the active working directory.
- **External Asset Importer** — converts Godot 3.x/4.x TileSets and sprite actors, Godot 4 tile scenes, Tiled TSX/TMX content, and Aseprite sprites into native Gondwana definitions and generated PNG assets.

The import pipeline is headless beneath the Studio plugin, so foreign-format knowledge stays outside the native editors and runtime serializers.

See [[External Asset Importing]] for the supported conversion matrix and format-specific limits.

## Import into an open document

For GTS, GANI, GSCN, GSPR or GSND, choose **Import definition…** in the **Definition** toolbar and browse to an existing file of the same format. Legacy singleton files import directly. For a multi-definition file, check the members to import; **Select all** and **Select none** adjust the selection. Canceling or importing no members leaves the current document unchanged.

Imported members are independent copies appended to the current document. Existing names are retained when available; conflicts receive `-2`, `-3`, and subsequent suffixes. The first imported member becomes active and the destination becomes dirty. Save and Save As retain both existing and imported members; the source file is never changed.

Relative filesystem references, including GAF paths, are rebased to keep pointing at their original resources. Archive entry names and logical dependency selectors are retained. Resources are not copied or moved. Import does not rewrite logical references when a root name conflicts, or resolve collisions among inner sprite IDs, resource keys, or scene layer IDs. Review those relationships before runtime materialization. Incomplete authoring drafts can be imported and saved using the existing draft workflow; malformed document envelopes and duplicate source root identities are rejected.

## Asset management

Drag a loose file from Studio’s **Working Directory**, the standalone **Asset files** tree or File Explorer onto an open GAF’s grid or **Preview**. You can drag directly from Studio to a separate standalone window. **Add / Import** opens the same review. **Replace** fixes the destination type and name.

- **Add…** keeps the loose files and leaves edits pending until **Save**. Check **Import dependencies with Add** to include referenced files. **Replace → Add…** copies raw bytes.
- **Move…** updates references within the receiving editor’s scope, saves to disk and removes only the selected loose files after successful writes. Save the archive and close other authoring documents first. Move clears archive Undo history.
- Matching types and destination names trigger a warning. Review **Add and replace** or **Move and replace** before confirming. **Cancel** leaves files unchanged.

**Export** writes a copy immediately. Drag a grid header to reorder columns. **Rename…** (also on the right-click menu and **F2**), **Move…** and **Delete** review a scope and commit to disk. Studio also offers [Pack All](Gondwana-Studio#pack-all) and [Unpack All](Gondwana-Studio#unpack-all) under **File**. **Save As** copies and rebases outgoing references without changing inbound references to the original.

See [Assets Files](Assets-Files) for the workflow overview and [Reference Relocation](Reference-Relocation#shared-tooling-and-safety) for discovery, transactions, credentials, and intentional limitations. CLI adapters use those same shared planners, rather than UI code.

## Runtime boundary

Studio and the desktop tools edit the same files that the engine can load without those applications being present:

```text
Studio / standalone editor
        |
        v
native Gondwana definition
        |
        v
runtime serializer / loader
        |
        v
game
```

There is no Studio project format required by the engine; applications explicitly load their native content.

## GAF persistence and replay safeguards

Normal standalone Save uses the same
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


## Where to read next

- [[Gondwana Studio]]
- [[Standalone Desktop Tools]]
- [[External Asset Importing]]
- [[Assets Files]]
- [[.gts Files|GTS-Files]]
- [[Animations & State Machines (.gani)|GANI-Files]]
- [[.gsnd Files|GSND-Files]]
- [[.gscn Files|GSCN-Files]]
- [[.gspr Files|GSPR-Files]]
