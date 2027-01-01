# Gondwana Studio

**[Download Studio for Windows x64](https://github.com/Isthimius/Gondwana/releases/latest/download/Gondwana-Studio-Setup.exe)** · [Installation and portable ZIP](../README.md#windows-release-bundles)

Gondwana Studio is the Windows (WinForms) workspace for authoring Gondwana assets.
It brings the standalone editors together in one dockable, multi-document interface:

- **Assets:** `.gaf` and `.zip` containers
- **Tilesheets:** `.gts`
- **Animations & State Machines** (`.gani`)
- **Sound:** `.gsnd`
- **Videos:** The Video Editor plugin contributes the `.gvid` folder and **Add New Video**. Without it, loose files and packed definitions appear under **Misc**. GAF can still preview and export packed definitions.
- **Scenes:** `.gscn`
- **Sprites:** `.gspr`

Studio reuses the standalone editor controls. It does not require a running game
or `GameHost`.

## Navigation

Set terrain, entry and exit sides, walkability and traversal cost on a GTS region or frame.
With a GSCN document active, use **View → Navigation Profiles** to define a unit's
terrain rules and **View → Navigation** to paint exceptions and preview routes.
Change **Profile** to compare reachable cells for different units on the same map.
Assign **NavigationProfileName** under **Navigation** in GSPR **Properties** or GSCN
**Sprite properties**. The [navigation guide](https://github.com/Isthimius/Gondwana/wiki/Navigation-in-Studio)
walks through a river crossing.

## Document navigation

The **Back** (left arrow) and **Forward** (right arrow) buttons at the end of
Studio's main toolbar follow the chronological document activation history,
not the tab order. A new visit after Back discards the forward branch.
Open documents are activated without reloading; closed saved documents can
be reopened through the normal opening workflow. Closed unsaved documents and
missing paths are skipped. The arrows enable only when a destination exists.
History is limited to 100 visits within the current Studio session and does not
track selections inside a document.

## Application status bar

Studio and all six standalone authoring applications share a fixed status bar
below their docking surfaces. The left side reports immediate operation results;
the right side follows the active editor's current selection, counts, and preview
information. Closing the last document returns the bar to Ready. Validation and
Output remain separate from this transient feedback.

## External source changes

Studio owns one shared `DocumentSourceMonitor`. Registrations live on the existing
`StudioDocument` bindings; primary versions come from the loaded/saved document or
verified archive snapshot. Callbacks only post to the UI context. Registration
generations reject stale callbacks after save, relocation, reload, or disposal.
Document edits recalculate explicit dependency subscriptions using the existing
native reference walker, including transitive definitions and local media.

Tabs use `[reload]`, `[conflict]`, and `[preview]` alongside the existing dirty `*`.
The tab menu exposes Keep My Edits, Reload from Disk, Save As, Resolve external
conflict, and Reload dependency previews. Keep My Edits never changes the accepted
version. Guarded-save conflicts use the resolution workflow rather than a generic
error; background notifications never prompt. Failed/cancelled reloads retain the
old editor and history. Successful reload preserves logical selection, docking
pane and activation/focus where possible, plus tilesheet/scene zoom, and creates
clean history. Other transient view selections may reset.

Dependency Explorer retains hashes (not media buffers or passwords) from its
existing saved-content scan for invalidation. Changes cancel/disregard obsolete
scans and invalidate completed results without launching an automatic full scan.
The Working Directory browser refresh is coalesced. Switching directories releases
scan subscriptions; documents kept open retain their own sources. Newly added
files outside the scan inventory require explicit Refresh / Rescan. Project
Diagnostics remains independent.

See [the Studio wiki source](../../../docs/wiki/Gondwana-Studio.md#external-changes-and-document-conflicts)
and [shared monitoring contracts](../../Gondwana.Tooling.Assets/README.md) for
threading, exact-version acceptance, and filesystem race limitations. Standalone
hosts use the same contracts through Shared.WinForms. No runtime hot reload is involved.

## Running

From the repository root on Windows:

```console
dotnet run --project Tooling/Studio/Gondwana.Tooling.Studio.WinForms --configuration Release
```

For CLI-enabled Studio features, build the companion CLI in the same configuration
when running from source:

```console
dotnet build Tooling/Gondwana.Cli --configuration Release
```

A full solution build already builds both projects. Released Studio bundles
contain a matching CLI in the adjacent `cli/` subdirectory. It uses the same runtime choice as Studio. Studio's
headless process runner locates that distribution first; it never searches the
project's working directory or PATH for a CLI. The catalog handshake checks
schema and exact informational version. The console pane uses this distribution.

## Command Console

**View > Command Console** opens a dockable, themed CLI transcript and prompt.
It runs the matching bundled CLI using the current Working Directory, not a
shell or globally installed tool. Building the Studio startup project also builds the CLI in the matching configuration. Studio checks the catalog schema and exact
informational version before execution. Paths containing spaces use double
quotes; backslashes are literal and the `gondwana` prefix is optional.

Try these commands (adjust filenames to your project):

```text
commands
assets diagnostics --scope .
assets diagnostics --scope . --target "Assets/cycles.gani"
scene info "Assets/world.gscn" --root .
assets references --scope . --target "Assets/game.gaf" --entry world.gscn --type SceneDefinition
assets replace "new.png" game.gaf --entry art.png --type Image
```

The last command is a preview; add `--commit` only after reviewing it.
Output includes ANSI styles, tables, elapsed time and exit status. The transcript
is bounded and not persisted; resizing affects future commands, not earlier tables.

| Key | Action |
| --- | --- |
| Enter | Run the prompt; recall a selection during history search |
| Tab | Accept the selected suggestion |
| Ctrl+Space | Request catalog-driven completion |
| Up / Down | Navigate suggestions or recall history when suggestions are dismissed |
| Ctrl+R | Search session history |
| Esc | Dismiss suggestions or restore the draft from history search |
| F1 | Contextual help, preserving the prompt |
| Ctrl+L | Clear transcript |
| Ctrl+C | Copy selection or cancel the running command when no selection exists |

The inline completion list shows command groups, options, descriptions, required
parameters, choices, paths, and saved unprotected typed archive entries. Resize
the bottom dock to reveal more rows. History contains up to 100 unique successful
non-mutating, non-credentialed commands for this session only. Failed commands,
rejected drafts, and mutations are excluded. The console echoes command names,
not raw argument values.

### Command Builder and resource shortcuts

Choose **Builder** to generate a form from the CLI catalog. Supported existing
prompt arguments populate its fields; unsupported or sensitive syntax is not
imported. The original prompt remains unchanged until insertion or execution.
Required fields, flags, choices, defaults, file/folder browsers and typed entry
selectors are generated from metadata. Type an entry prefix before browsing a
large archive; protected archive metadata is not enumerated by completion.
**Edit generated command** permits direct editing; uncheck it to regenerate.
**Insert Command** returns a draft to the prompt; **Execute** uses the ordinary
console execution path and safety checks.

The Working Directory tree and saved document tabs have a **CLI** submenu for
appropriate inspection, validation, references, diagnostics and deletion previews.
Dragging a loose resource or typed packed entry to the console drafts a command;
neither drag-and-drop nor context-menu shortcuts execute it automatically.
Inspect/Validate are available only for resources with a corresponding native
or archive CLI operation. Other resources can be queried for references.

The **CLI → Diagnostics** shortcut checks the selected native definition or archive
and its reachable dependencies, with the working directory as the logical lookup
scope (the containing directory for a document outside the working directory).
**CLI → Project diagnostics** and the Working Directory toolbar’s **CLI Project diagnostics**
retain the entire-project scan. Ordinary media entries offer project diagnostics only.

### Saved content, changes and credentials

Read-only commands and previews operate on saved files; unsaved edits are not
included. Supported content mutations require explicit confirmation and Save All
if documents are dirty. Console move and delete commits require all authoring tabs
to be closed. The GAF delete dialog can check individual open documents. Editors
are disabled during mutations; the archive-reader gate is held for the child
process. Afterward, Studio invalidates dependency and package caches, verifies
accepted source versions, and refreshes the browser. Open editor models are not
silently replaced: reload or resolve conflicts through the existing workflow.

CLI changes are **outside Studio Undo/Redo**. Stop requests cancellation and
process-tree termination; it does not roll back committed changes. Project
scaffolding, package/template management, deployment and external process
commands remain standalone CLI operations.

For a protected archive, select **Use credentials** before Run (or Execute in
the builder). Choose archives when a credential map is supported, or enter the
single archive password when requested. Passwords are prompted separately for
each protected invocation; do not type passwords or credential-file options in
the command prompt. Credentials travel through redirected standard input,
not OS command-line arguments or temporary files. Protected invocations are
excluded from history, and their raw output is deliberately withheld to avoid
credential disclosure; only exit status and elapsed time are displayed. For
detailed protected-archive reports use the standalone CLI in a trusted terminal.

If the CLI cannot be located or its version/schema differs, install a matching
Studio bundle or rebuild the CLI alongside Studio. The console never falls back
to an executable on PATH. CLI argument and semantic validation remain authoritative.

## Working with files

Choose **File > Open working directory…** to browse a folder. The **Working
directory** pane groups loose files and entries from `.gaf` archives by asset
type. Double-click a supported definition to open it in a document tab; the
active tab is also highlighted in the directory tree when present.

The main toolbar's **Refresh working directory** command opens a progress dialog
while it checks document sources, verifies saved files, scans folders, and loads
archive entries. File reads run in the background and large tree updates are
published in small batches so the dialog remains responsive. The dialog shows
the current stage and available work counts, and closes after archive entries
have been published. Studio temporarily blocks other commands during this
manual refresh; automatic refreshes after saves remain silent and coalesced.
Refresh preserves unsaved edits, document history, accepted source versions, and
the active file selection.

Startup uses the same progress window, titled **Loading workspace**. Studio shows
the window before scanning the working directory, reports each restored document,
then loads the directory and archive entries in one pass after the previous tabs
and any archive passwords have been restored. The window closes when the browser
is populated and the previous active document is selected. Cancelling an archive
password prompt skips that archive while allowing other documents to reopen.

Use **File > New** to create a document, or right-click a type group in the
working directory and choose **Add New …**. **File > Open…** opens an existing
file directly. Each document has its own editor panes; use **View** to reveal
hidden panes.

In a GAF document, expand a file in **Assets** to inspect its definitions.
For example, a `.gani` file lists animations and state machines. Expand a
machine to see its states. Select the file row for archive operations.

Choose **View → Validation** to check the archive. The pane starts beside
**Preview** and docks within the GAF document. **Validate draft** is available
only while the archive has unsaved changes. **Validate saved** checks the file
on disk.

Both checks follow explicit references to loose files and other GAFs. Resolved
external dependencies appear in amber. Missing or ambiguous references and
duplicate keys remain errors. Select **Require self-contained GAF** for an
isolated check before sharing the archive.

Right-click an external warning to copy the dependency into the active draft.
You can also drag a saved file row between **Assets** grids or use **Ctrl+C**
and **Ctrl+V**. Review dependencies and matching destination references before
copying. The source stays unchanged. Save the destination to persist the edit.
See [Copy between archives](../Gondwana.Tooling.Studio.Assets.WinForms/README.md#copy-between-archives).

**Save** writes the active document, **Save As** chooses a new destination,
and `*` on a tab indicates unsaved changes. Closing a dirty document prompts
you to save or discard its changes. **Save All** saves modified documents in
sequence (GAF editors before packed children) and coalesces Working Directory
refreshes until the batch ends, including when a later save is cancelled or
fails. Archive writes still wait for active archive reads to release their
handles.

If invalid data blocks a save, Studio brings the affected document forward and shows the validation reason and where to correct it. Save All stops at that document. Correct the issue and choose Save All again to finish the remaining documents.

To rename a saved loose file or archive in place, save and close authoring
documents, then right-click its physical file in **Working directory** and choose
**Rename file…**. Enter a new filename with the original extension, choose the
dependency search scope, and review the proposed changes before committing.
The existing reference-aware relocation transaction rewrites discovered references
within that scope and retires the original file; logical definition keys are
unchanged. Existing destinations and case-only renames are rejected. Packed entry
nodes do not offer this physical-file command; use the archive editor's
**Rename…** (toolbar, context menu or **F2**) or **Move…** for individual entries.
Drag grid headers to reorder columns. References outside the selected scope
and arbitrary game code are not rewritten.

Use **Open directory** on the Working Directory toolbar to open File Explorer.
Right-click a loose file and choose **Add to .GAF** to select an existing GAF.
**Add…** keeps the original and stages the copy until Save. **Move…** commits
the change to disk after reviewing references.

## Pack All

**File → Pack All** moves loose native definitions and their referenced local
media from the Working Directory into a new or existing GAF. **Include
subdirectories** starts unchecked. Check it to move nested definitions and
their media into a separate `<folder>/<folder>.gaf` for each participating
subdirectory. The chosen GAF receives only root files. Empty folders produce
no archive. Studio checks nested references in either case and shows any
updates or loose dependencies in the review. Save and close
other documents first. Check the files to remove, references to update and any
exact replacements before confirming. The move commits directly to disk and
opens the root or first participating archive. Use **Add / Import → Add** to keep originals.
See the [Pack All walkthrough](../../../docs/wiki/Gondwana-Studio.md#pack-all)
for scope, video support and recovery.

## Unpack All

**File → Unpack All** writes loose copies beside each GAF in the working
directory and its subdirectories. Right-click a GAF and choose **Unpack** for
one archive. The [review](../../../docs/wiki/Gondwana-Studio.md#unpack-all)
shows replacements and how filename conflicts are resolved. Extracted
definitions point at the corresponding loose copies. The GAFs remain intact.

## Editing packed definitions

Studio can open `.gts`, `.gani`, `.gsnd`, `.gscn`, and `.gspr` definitions
stored inside a `.gaf` archive, including files containing multiple definitions.
Select the entry under the archive in **Working directory** and open it as you
would a loose file. Dependencies can be previewed without unpacking the archive.

- **Save** updates that entry in its original archive while preserving other entries.
- **Save As** writes a loose file, switches the tab to the new file, and leaves
  the original archive entry unchanged.
- If the archive or entry changes elsewhere, Studio can reject a conflicting save.
  Use **File > Reload document from disk** or **Save As** as appropriate.

Encrypted archives require a password to open. Non-definition binary entries
are not edited as native Studio documents.

## Editing and navigating

**Edit > Undo / Redo** (Ctrl+Z / Ctrl+Y; Ctrl+Shift+Z also redoes) supports
document edits in the built-in editors. File relocation, deletion, and other
committed cross-file operations are not covered by document history; not every
canvas tool participates in undo.

Use **File > Find References**, **Show Dependencies**, or **Show Dependents**
to inspect relationships among authoring resources. Right-click a working-directory
entry for the same commands.

### Dependency Explorer

**View > Dependency Explorer** restores the results pane. Drop a saved file,
whole archive, or packed entry from **Working directory** onto this pane to pin
it as the query target and immediately inspect its dependencies and dependents.
A single file dropped from Windows Explorer also works. Physical files use
Whole Document scope; a dragged resource with an explicit logical member uses
Selected Member. No editor is opened and no frame or layer picker is required.
The current working directory remains the scan scope, and an existing scan is
reused when available. Open a result to navigate to the referenced document or
definition. **Refresh / Rescan** rebuilds
the reference index after saved files change. Results cover saved definitions in
the current working directory, not unsaved edits or arbitrary game code;
incomplete scans report diagnostics rather than implying a resource has no users.
Dependency Explorer and Project Diagnostics always inspect GAF files. During
automatic discovery, ZIP files are inspected as packages only when their file
entry names contain a recognized Gondwana asset-type prefix. Ordinary ZIPs are
ignored; unreadable ZIP directories, malformed package candidates, and invalid
explicit package references remain errors. A ZIP that has been skipped and later
becomes a package requires Refresh / Rescan to appear in Dependency Explorer.

### Drag and drop

Drag compatible tilesheet, animation, or scene resources from **Working
directory** or **Dependency Explorer** onto supported editor targets. Studio
prompts for a member, frame, or layer when a selection is needed.

The preview toolbars also expose **Drag tilesheet**, **Drag animation**, and
**Drag template**, each with its file-type icon. Saved selections work within
Studio and between standalone tool windows, retaining the exact loose file or
packed entry and logical definition.

| Dragged selection | Compatible targets |
| --- | --- |
| GTS tilesheet | **Tilesheets** source panes in GANI, GSPR, and GSCN |
| Selected GTS frame | GANI frame sequence, GSPR **Template preview**, GSCN scene or selection preview |
| GANI animation | GSPR/GSCN **Animations** source panes, GSPR **Template preview**, GSCN scene or selection preview |
| GSPR template | Selected layer in GSCN **Scene Preview** |
| Any of these three | **Dependency Explorer** inspection and **Command Console** command drafting |

Source-pane drops add the source without assigning a frame or animation. GTS
frame assignment uses the frame selected when the drag begins; a tilesheet with
no selected frame can still be imported as a source. Save changes before dragging
between applications. Command Console drops prepare a command without running it.

For visual sprite placement, use **Drag template** on the GSPR **Template preview**
toolbar and drop onto the selected GSCN scene layer. Each drop creates an independent
scene-owned placement. Hold **Alt** for fractional placement.
See [Place and move sprites](../Gondwana.Tooling.Studio.Scenes.WinForms/README.md#place-and-move-sprites).

## Workspace session restoration

Studio remembers the working directory, saved documents, tab order, and active
document between launches. It reloads documents from disk; **unsaved changes
are not recovered**.

Use **File > Restore workspace on startup** to enable or disable restoration.
To start without reopening the previous session, choose **File > Start empty on
next launch**, hold **Shift** during startup, or pass `--empty-workspace`:

```console
dotnet run --project Tooling/Studio/Gondwana.Tooling.Studio.WinForms -- --empty-workspace
```

Unavailable files are skipped, and encrypted archives may ask for their
password again. Session preferences are separate from content files.

## Layout and appearance

Dock layouts persist per application and editor type. Use **View > Reset
application layout** for Studio's outer panes or **View > Reset active editor
layout** for the current editor.

**View > Theme** offers Dark, Dark Blue, and Light. Theme selection is shared
with the standalone WinForms editors and takes effect on the next launch.
See [shared WinForms themes](../Shared/WinForms/Theming/README.md) and
[workspace preferences](../Shared/WinForms/README.md) for implementation details.

## Optional plugins

Open **Plugins > Manage Plugins…** or **View > Plugin Manager** to inspect installed
plugins, metadata and copyable failure diagnostics. **Enabled at next startup**
saves a per-user preference immediately; the current runtime changes only after
restarting Studio. The pane shows pending restart changes and participates in
normal dock-layout persistence. Install local ZIP/directory packages with **Install
Plugin…**, replace third-party packages with **Update from File…**, or queue
**Uninstall…**. Review and confirm each operation; pending changes apply before
discovery on the next startup after all Studio instances exit. The manager shows
pending operations and allows cancellation. Bundled plugins are disable-only.

Studio's six editors are built in. Optional plugins can add tools to the
workspace:

- [Project Diagnostics](../Plugin/Gondwana.Tooling.Studio.Plugin.ProjectDiagnostics/README.md)
  scans authoring files and references.
- [External Asset Importer](../Plugin/Gondwana.Tooling.Studio.Plugin.ExternalImport/README.md)
  imports supported Tiled, Godot, and Aseprite content.

Each plugin's README explains how to build, deploy, and use it. Studio runs
without either plugin. See [plugin package conventions](../../../docs/wiki/Studio-Plugin-Packages.md)
for manifests, dependency boundaries, and structured status.

## Development

Studio owns the outer docked workspace, file handling, and plugin integration;
the standalone WinForms projects supply the actual format editors. Shared
resource resolution is documented in
[Gondwana.Tooling.Assets](../../Gondwana.Tooling.Assets/README.md).

Windows UI tests live in `Testing/Gondwana.Tooling.Studio.WinForms.Tests`.
Studio uses [DockPanel Suite](https://github.com/dockpanelsuite/dockpanelsuite)
for docking (originally created by Weifen Luo).

For the other Studio applications and shared projects, see the
[Studio overview](../README.md); for CLI, templates, and other developer utilities,
see the [Tooling overview](../../README.md).

## GAF multimedia previews

The GAF Preview pane now displays raw images/icons, GTS source images with alpha
masking, raw audio and GSND playback, GANI animation, static GSCN scenes, and
representative GSPR frames. Compact selectors choose logical definitions and
GSND resources/GSPR sprites. Audio never starts on selection; GANI provides
Play/Pause/Stop and GSCN provides zoom and Fit. GSND's own Preview pane shares
the audio player. Video uses Gondwana.Video with explicitly started Play/Resume,
Pause, Stop, seek where supported, volume and independent Mute. Frames fit the
pane, and metadata appears after Play; selection never starts decoding. Windows
Studio and GAF bundles include the native LibVLC runtime and codec plugins in
`libvlc`; keep that directory alongside the application. No separate VLC install
is needed. Video accepts local packed streams; there is no URI playback input.
Raw and GSND MIDI resources (`.mid`/`.midi`) use Gondwana.Audio.Midi's embedded
General MIDI SoundFont. MIDI ends at its authored duration; seeking runs in the
background, with backward seeks potentially taking longer to reconstruct sound.

Dependencies use the current in-memory GAF for same-archive references, including
unsaved changes, plus exact typed loose/external references. Previews are read-only
and do not initialize the engine or runtime registries. Selection changes,
pane hiding, document switching and close stop playback and release resources.
Errors and resource-limit messages appear inside the pane. Use Retry / unlock
dependencies to refresh external content or provide a protected package password.

See [Assets Files — asset previews](https://github.com/Isthimius/Gondwana/wiki/Assets-Files#asset-previews)
for supported formats, dependency identities, resource limits and static-preview
limitations, and [GSND audio preview](https://github.com/Isthimius/Gondwana/wiki/GSND-Files#audio-preview)
for audition behavior. URI playback is unsupported by the current NAudio backend;
URIs are never fetched automatically.
