# Gondwana Studio

Gondwana Studio is the integrated Windows authoring shell for Gondwana's native content formats. It hosts the same public editor controls used by the standalone WinForms tools.

Studio is optional development tooling. It does not replace Gondwana's code-first runtime model, and games do not depend on Studio.

## Install Gondwana Studio

Setup requires Windows 10 version 1607 (build 14393) or later with x64 support. Use a [Windows edition supported by .NET 10](https://learn.microsoft.com/en-us/dotnet/core/install/windows).

1. [Download the latest stable installer for Windows x64](https://github.com/Isthimius/Gondwana/releases/latest/download/Gondwana-Studio-Setup.exe) and run `Gondwana-Studio-Setup.exe` under your own Windows account. The default folder is `%LOCALAPPDATA%\Programs\Gondwana`. Choose a writable location so Studio can manage plugins.
2. If Setup offers a **.NET runtime** page, choose the installed x64 .NET 10 Desktop Runtime to save space or the **self-contained** option to include a private runtime. Setup defaults to the installed runtime when compatible, and otherwise includes the private runtime. You can switch later by rerunning Setup.
3. **Standard** installs Studio and Scene Viewer. Choose **Full** to add the standalone editors, or **Custom** to pick components. Every installation includes Studio's matching CLI and official plugins.
4. Optionally add a desktop shortcut or register Studio with File Explorer. The **Open with** option covers `.gaf`, `.gts`, `.gani`, `.gsnd`, `.gscn` and `.gspr`. You control which app opens each file type by default.
5. Open **Gondwana Studio** from the **Gondwana** Start menu group. If you created a game from a template, open the `.gaf` in `Shared/assets/` to edit its starter scene.

Both choices work offline. Keep the x64 .NET 10 Desktop Runtime installed if you use the shared option. The portable ZIP and the 2.8.0 installer always include a private runtime.

**Disk usage.** Setup shows how much space the selected files need if it has to make separate copies. Where the volume supports hard links, Setup shares identical DLLs among Studio, its CLI and the other selected tools. Windows Installed Apps accounts for successful links. File Explorer can count the same data once per path. Use Setup to repair or update the tools since editing a linked DLL in place affects every tool using that file.

To build games, install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). If you want to run `gondwana` in a terminal, [install the global CLI](Home#install-the-cli) separately.

**Upgrade or remove Studio.** Close Studio and all standalone tools before running a newer installer. Setup reuses your install location and prior selections. Rerun Setup in the same folder to remove optional editors or Scene Viewer, or to turn off Explorer integration or the desktop shortcut. The original 2.8.0 installer only adds these options. To remove them with that installer, uninstall Studio and reinstall with the desired options. To remove the installed tools, uninstall Gondwana Studio from Windows Settings. Your preferences and third-party plugins stay on disk.

**Portable and preview builds.** Open [GitHub Releases](https://github.com/Isthimius/Gondwana/releases) and choose the version you want. For a portable copy, extract the entire `Gondwana-<version>-binaries.zip` archive into a writable folder. Run `Tooling/Gondwana.Tooling.Studio.WinForms/Gondwana.Tooling.Studio.WinForms.exe` and keep the neighboring folders together. To try a preview alongside an installed stable version, extract the preview ZIP to a separate directory.

## Reading Studio messages

Studio and its standalone editors use the same message colors in Dark, Dark Blue and Light themes.

| Color | Meaning | Example |
| --- | --- | --- |
| Blue | Information or progress | A proposed archive entry or a scan in progress |
| Green | A successful check or completed operation | A conflict-free preview, a saved file or a command that exited successfully |
| Amber | A warning or a step that needs your attention | Unsaved changes, an incomplete scan or a plugin waiting for restart |
| Red | An error or a broken reference | A failed preview or a dependency that deletion would break |

Read the message to see which step succeeded. A green conflict check in a GAF preview applies to the proposed changes. You still need to confirm the operation and save any pending edits. A partial dependency scan can miss references outside its scope.

Ordinary paths, counts and asset text keep the default foreground. Selected rows use the theme's selection colors. Command Console preserves explicit ANSI colors supplied by the CLI.

## Document navigation

The **Back** (left arrow) and **Forward** (right arrow) buttons at the end of
Studio's main toolbar follow the chronological document activation history,
not the tab order. A new visit after Back discards the forward branch.
Open documents are activated without reloading; closed saved documents can
be reopened through the normal opening workflow. Closed unsaved documents and
missing paths are skipped. The arrows enable only when a destination exists.
History is limited to 100 visits within the current Studio session and does not
track selections inside a document.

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

## External changes and document conflicts

Studio watches the physical sources of open documents and their explicit local
dependencies. It also watches files captured by the current Dependency Explorer
scan. Subscriptions are scoped to those files and released when no longer needed;
there is no recursive workspace watcher. Remote media URIs are not watched.

Tabs distinguish four states:

| Indicator | Meaning |
| --- | --- |
| `*` | Unsaved local edits |
| `[reload]` | Primary saved content changed, disappeared, or cannot currently be verified |
| `[conflict]` | The primary source changed while the editor contains local edits |
| `[preview]` | A referenced definition, image, or local media source changed |

Background notifications never discard edits or open a modal dialog. The tab
tooltip explains missing, renamed, and inaccessible sources. A rename does not
retarget the document automatically. Unreadable sources are retried.

Use the tab context menu to **Keep My Edits**, **Reload from Disk**, **Save As**,
or **Resolve external conflict**. Keep My Edits leaves the source version and save
protection unchanged; it is not permission to overwrite an external edit. Save As
uses the existing workflow to preserve local work under another filename. A Save
that encounters an external version offers the same resolution choices, once per
observed unresolved version. Resolve external conflict can reopen those choices.

Reloading a clean document needs no discard confirmation. Reloading a dirty
document requires explicit confirmation. Studio loads a replacement before closing
the previous editor. Invalid or incomplete replacements leave the original edits
and Undo/Redo history intact. Successful reload establishes a clean baseline with
new history, retains the selected logical member when it still exists, and keeps
the tab in its docking pane. Activation and focus are restored where possible;
tilesheet and scene previews retain zoom/Fit. Other transient preview selections
may reset.

**File > Reload dependency previews** is independent of primary document reload.
It refreshes the existing image/source previews and invalidates package caches,
including when the primary document is dirty. It does not discard edits or clear
history. For GSND the command refreshes the selected resource’s [audio preview](GSND-Files#audio-preview)
and validation. Select **Play** to start playback.

GAF monitoring distinguishes the physical archive from each exact typed entry.
Changing another entry does not conflict with an unchanged packed definition.
Encrypted packages retain their existing authentication and save coordination.
Own saves use the exact persisted content version rather than a suppression timer,
so an external write immediately after Save still requires attention.

Dependency Explorer describes **saved content**, which may differ from unsaved
editor buffers. Relevant changes invalidate results and cancel obsolete in-flight
scans. Working Directory refreshes are coalesced; expensive dependency scans run
only through the existing Refresh / Rescan action. Newly added files outside the
captured inventory require an explicit refresh. Switching working directories
releases scan subscriptions; sources of documents that remain open stay monitored.
Project Diagnostics remains an independent plugin, with no dependency on this
notification workflow.

Filesystem replacement is not compare-and-swap: the shared save infrastructure
cannot eliminate an unrelated process replacing a file between final verification
and installation. Two stable reads cannot prove that a paused writer has finished;
a failed reload should be retried when writing is complete. Missing parent
directories require an explicit refresh/reload or reopening after recreation.
Studio and standalone hosts share source monitoring and matching conflict
workflows; see [Standalone Desktop Tools](Standalone-Desktop-Tools#external-content-changes).
Document-source monitoring does not replace content in a running game or Scene Viewer.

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


## Supported content

Studio hosts six built-in editors:

| Format | Hosted editor control |
| --- | --- |
| GAF / ZIP | `AssetEditorControl` |
| GTS | `TilesheetEditorControl` |
| GANI (Animations & State Machines) | `AnimationEditorControl` |
| GSND | `AudioEditorControl` |
| GSCN | `SceneEditorControl` |
| GSPR | `SpriteEditorControl` |

The bundled [Video Editor](#video-editor) plugin adds loose GVID editing. Its **Videos (.gvid)** group appears in the Working Directory when the plugin is enabled.

The editor controls and their document models remain authoritative. Studio's document adapter routes shell commands into those existing APIs; it does not maintain duplicate format models or serializers.

For the format semantics themselves, see [Authoring formats](Studio-and-Desktop-Tools#authoring-formats).

## Running Studio

From the repository root on Windows:

```console
dotnet run --project Tooling/Studio/Gondwana.Tooling.Studio.WinForms --configuration Release
```

Choose **File > Open working directory…** to select an authoring directory. Directories are expanded lazily in the working-directory browser. Use **Open directory** on the pane toolbar to open the current Working Directory in File Explorer.

Right-click a loose file and choose **Add to .GAF** to select an existing archive. The [Add / Import review](#semantic-gaf-add--import) offers **Add…** to keep the source or **Move…** to retire it after updating references. Right-click a `.gaf` under **Assets** and choose **Unpack** to [extract that archive](#unpack-all). The **Misc** group uses available artwork for images, sound, video and documents, with a generic icon for unknown types.

Double-click a supported file, or use **File > Open…**, to open it as a Studio document. Opening a path that is already open activates the existing document.

**File > New** supports all six built-in formats. Right-click a Working Directory
type group (Assets, Tilesheets, Animations, Scenes, Sprites, or Sound) and choose
**Add New [type]** to start the same workflow. For nested folders, the Save dialog
defaults to that folder; new documents are not written until saved. The Misc group
has no creation command. On individual loose files and packed entries,
**Show Dependencies** and **Show Dependents** use the same Dependency Explorer
commands as the File menu.

## About and third-party artwork

**Help → About** displays the application license and artwork credits.
The published application directory includes `THIRD-PARTY-NOTICES.md` and
the third-party icon notices and licenses. See the
[repository notices](https://github.com/Isthimius/Gondwana/blob/master/THIRD-PARTY-NOTICES.md)
for details.

## Documents and saving

Studio treats each hosted editor as one outer document.

The shell routes:

- Save;
- Save As;
- Close;
- dirty-state indicators;
- duplicate-document activation;
- close/exit prompts

through the active editor's existing authoring API.

A `*` marks a document with unsaved changes. Closing a dirty document or exiting Studio offers the normal Save / Don't Save / Cancel choice.

Each format remains responsible for its own dependency rebasing and validation semantics. Studio does not reinterpret those rules.

## Packed definition documents

The Working Directory lists entries from each `.gaf` after loose files in their
stored asset-type group. Internal entry paths and an `(archive.gaf)` suffix keep
duplicates distinguishable; tooltips show the full archive path, type, and entry.
Subdirectories load lazily. Passive scans skip inaccessible archives without
requesting passwords; explicitly opening an encrypted GAF authenticates it for
the session so a refresh can reveal its entries.

Double-click or choose **Open** for a packed GTS, GANI, GSCN, GSPR, or GSND to edit
it in its normal editor. Reopening the same typed entry activates its existing
tab. Loose duplicates and identical entries in other archives remain independent.
These five formats need no extraction. Packed entries cannot use Open External.

For packed GVID, use the Assets editor to preview or export the definition. The Video Editor opens loose files only.

**Save** validates and serializes the complete document, including every logical
member, and replaces only that typed entry. Studio stages and validates the GAF
before atomic replacement, preserving unrelated entries and encryption. Save
failures preserve dirty edits and the original archive. Saves coordinate with
background scans without blocking the UI while waiting for archive access.

Sequential saves to different entries preserve each other's changes. A dirty
parent GAF must be saved before a child definition can save. Conflicting changes
to the same entry or external archive changes reject the save. **Reload document
from disk** requires confirmation before discarding edits; **Save As** can retain
the edits separately. For packed native definitions, Save As adopts a loose file
as the editing location, rebases outbound paths, and leaves the original entry
unchanged. Saving directly to another typed GAF entry is not offered.

Authoring previews honor explicit packed references even when loose duplicates
exist. GTS/GANI/GSCN/GSPR previews resolve nested definitions and images without
running the engine or changing dependency provenance. A saved dependency marks
affected open documents `[reload]`; **Reload dependency previews** refreshes them
without discarding unsaved edits. A changed document entry requires a full
document reload instead.

**View Scene** can launch a packed GSCN without Save As: Studio writes a uniquely named temporary loose snapshot with rebased references, and the Viewer uses the original content directory to discover neighboring assets and sprites. The snapshot includes unsaved edits, leaves the packed document and dirty state unchanged, and is deleted by the Viewer on normal exit. The runtime Viewer retains its existing loose-over-packed content-root precedence; Studio's authoring previews use explicit-source resolution.

## Dependency Explorer

Use **File > Find References**, **Show Dependencies**, or **Show Dependents** for
the selected logical definition. The same actions are available on document tabs
and working-directory file/packed-entry context menus. **View > Dependency
Explorer** restores the dockable pane. Its **Selected Member / Whole Document**
selector switches between the selected logical definition and all members of
its physical document, without rescanning. Switching back restores the current
member selection; when opening a query directly from a file/packed entry with
no member selected, **Selected Member** is disabled. **Refresh / Rescan**
rebuilds the saved-content snapshot and is independent of this query selector.
Inspecting results does not change the active editor; double-click a result or
choose **Open Referenced Definition** to navigate.

Dependencies and dependents retain the full physical path, expected asset type,
exact nested GAF entry name, logical member, and available reference field path.
Long paths and diagnostic messages wrap to the pane width.
Identically named entries in different archives remain distinct. Navigation
activates an existing editor or uses the normal editor factory and authentication
workflow. It never reloads or saves a dirty editor. When a field cannot be selected,
Studio selects the nearest supported member and displays the reference path.

The scan covers saved GTS, GANI, GSCN, GSPR, GSND and GVID content in the current working
directory, including packed definitions. It reuses the asset tooling's discovery
rules, exclusions, and safety checks. Background scans are cancelled on workspace
changes or shutdown; stale results cannot overwrite a newer scan. Completed
results are reused until invalidated by saves or reviewed asset operations.
Use **Refresh / Rescan** after these operations or external changes.

Results describe saved content; a warning identifies unsaved editor changes that
are not represented. Missing, ambiguous, invalid, inaccessible, and encrypted
resources produce diagnostics and an incomplete-scan warning. An unresolved
reference leaves other resolvable dependencies visible, including other sources
in the same scene. An unreadable document can still leave gaps. Empty partial
results are not evidence that a resource is unused. Open encrypted archives with
their correct passwords, then rescan. Outside-scope targets are identified, and
inbound queries cover only inspected sources. References without a logical selector
are grouped separately rather than attributed to a guessed member. Remote audio
URIs are displayed without fetching or opening them as local documents. Arbitrary
C# references are not discovered.

Dependency Explorer and Project Diagnostics share package discovery: a GAF is
always a package candidate, while an automatically discovered ZIP must contain
at least one file entry with a recognized Gondwana asset-type prefix. Ordinary
ZIPs are ignored and excluded from diagnostic archive counts. Unreadable ZIP
directories and malformed package candidates remain errors, as do invalid
explicit package references. Empty or wholly unrecognized legacy ZIP bundles
cannot be distinguished from ordinary ZIPs; use the GAF extension or specify
the archive explicitly. Refresh / Rescan after converting an ignored ZIP into
a Gondwana package.

The pane is built into Studio and does not require Project Diagnostics. That
optional plugin continues to report validation problems; Dependency Explorer
focuses on relationships and navigation. The shared identity, query, and navigation
contracts are independent of the pane. Dependency Explorer drags use the saved
resource address and the assignment rules of the destination editor.

## Resource drag and drop

To pack a **whole loose file**, drag it from **Working Directory** onto the grid or **Preview** of an open archive, including one in the standalone Assets editor. [Review Add or Move](#semantic-gaf-add--import) before committing. Packed entries and individual members keep their specialized drop targets.

Drag a loose GTS, GANI, GSPR or GSCN file or a typed packed entry from **Working
directory**. **Dependency Explorer** resource rows can also start a drag and
retain any recorded definition member. Arrange the source and destination
panes so both are visible.

The GTS, GANI, and GSPR preview toolbars provide **Drag tilesheet**, **Drag animation**,
and **Drag template** handles with matching file-type icons. Save changes before
dragging between separate applications; exact saved selections work in Studio and
the standalone editors.

| Saved resource | Drop targets |
| --- | --- |
| GTS tilesheet | GANI, GSCN, and GSPR **Tilesheets** source panes |
| Selected GTS frame | GANI frame sequence, GSCN scene or selection preview, GSPR **Template preview** |
| GANI animation | GSCN/GSPR **Animations** source panes, GSCN scene or selection preview, GSPR **Template preview** |
| GSPR template | GSCN **Sprites** pane to import a source, or **Scene preview** to place a sprite |
| Any of these resources | **Dependency Explorer** inspection and **Command Console** command drafting |

Source-pane drops import the definition without assigning a frame or animation.
The GTS handle carries the selected frame for assignment targets; a tilesheet with
no selected frame remains usable as a source. For resource-browser drags, Studio
asks for any missing member, frame, or layer on release. Canceling the picker
leaves the destination unchanged. Command Console drops prepare a command without
executing it. Dropping a template into **Scene preview** creates an independent scene-owned placement.

## Docking model

Studio uses a two-level docking model:

```text
Studio outer workspace
    |
    +-- Working directory
    +-- Output
    +-- plugin panes
    +-- editor document
           |
           +-- editor-owned inner docking workspace
```

The outer shell owns global tools and documents. Each editor owns its own panes.

For example, the Scene editor owns panes such as Scene structure, Scene preview, source browsers, Properties, Tile properties, and Validation. Those panes stay inside the Scene document instead of becoming global Studio windows.

Each GAF document owns **Assets**, **Preview** and **Validation**. In **Assets**, expand a file to see its definitions. For example, `bear.gts` can contain the tilesheet `bear`. Expand a `.gani` file to see animations and state machines, then expand a machine to see its states. Use the file row for archive operations.

Choose **View → Validation** to check the GAF. The tab starts beside **Preview** and can dock elsewhere within that document. **Validate draft** is available only when there are unsaved changes. **Validate saved** checks the file on disk. Both checks leave the archive unchanged.

By default, both checks follow explicit paths to loose files and entries in other GAFs. A working external reference gets an amber warning. Missing or ambiguous targets, invalid frames and key collisions are errors. Select **Require self-contained GAF** to test whether the archive has its own dependencies before distributing it. The game still needs to load any external definitions before the assets that use them.

Right-click a warning to copy a resolved dependency into the active GAF. You can also drag a file row between two **Assets** grids or use **Ctrl+C** and **Ctrl+V**. Save the source first. Review which dependencies to include and which destination references to update. The copy stays in the destination draft until you save. See [Copy between GAFs](Standalone-Desktop-Tools#copy-between-gafs).

The **View** menu can restore global tools and hidden panes belonging to the active editor.

## Layout persistence

DockPanelSuite layouts are stored per user under:

```text
%LOCALAPPDATA%/Hidden Worlds Games/Gondwana/Tooling/<entry-application>/Docking/
```

Studio keeps separate profiles for the outer shell and for each editor type.

Layout state includes docking positions, tab groups, splits, relative sizes, and hidden-pane visibility. It does not modify Gondwana content files or save document data. A separate workspace-session preference controls document reopening.

Useful recovery commands include:

- **View > Reset application layout**
- **View > Reset active editor layout**
- individual pane commands
- the active editor's **Show all … panes** command

Studio and the standalone applications keep independent layout profiles.

## Plugins

Open **Plugins > Manage Plugins…** or **View > Plugin Manager** to inspect installed
plugins, metadata and copyable failure diagnostics. **Enabled at next startup**
saves a per-user preference immediately; the current runtime changes only after
restarting Studio. The pane shows pending restart changes and participates in
normal dock-layout persistence. Install local ZIP/directory packages with **Install
Plugin…**, replace third-party packages with **Update from File…**, or queue
**Uninstall…**. Review and confirm each operation; pending changes apply before
discovery on the next startup after all Studio instances exit. The manager shows
pending operations and allows cancellation. Bundled plugins are disable-only.

Studio can discover optional plugins from its `plugins/` directory at startup.

Plugins can contribute global panels, menu items, loose-file editors and Working Directory categories. They can also receive working-directory lifecycle notifications. They do not replace Studio's six built-in editors.

Studio loads only package directories with a valid `plugin.json`. Invalid packages and compatibility/load failures are retained
in a structured discovery snapshot and logged to Output. See [[Studio Plugin Packages|Studio-Plugin-Packages]] for manifests, dependency boundaries, duplicate
precedence, manual deployment and trusted-code expectations.

### Video Editor

Choose **File → New → Video / GVID…**, open a loose `.gvid`, or right-click **Videos (.gvid)** and choose **Add New Video**. If that group is missing, check the Video Editor in **Plugins → Manage Plugins…** and restart Studio after enabling it. Without the plugin, the Working Directory lists loose and packed GVID entries under **Misc**.

1. Select a definition in **Videos** and edit its key in **Properties**. Use **+ Definition** for another group of clips.
2. Choose **Browse…** to add local files. For a clip in an unencrypted GAF, choose **+ Clip**, set `SourceKind` to `PackedAsset`, and enter `AssetsFilePath` and `AssetEntryName`.
3. Select the clip and set `Volume` (0–1), `PlaybackSpeed` (a positive multiplier) and `IsLooping`. Press **Play** to test it. Seeking, muting and adjusting preview volume leave the saved settings alone.
4. Save the definition. To bundle its media, use [Add / Import](#semantic-gaf-add--import) in the Assets editor and check **Import dependencies with Add** before choosing **Add…**.

Studio watches local preview inputs. The Video Editor also accepts an absolute URI for a trusted source. The [GAF preview](Assets-Files#asset-previews) plays local media only. See [GVID metadata and runtime loading](Native-Content-Serialization#video-definitions-gvid).

### Project Diagnostics

The Project Diagnostics plugin performs read-only inspection of the active working directory. It discovers GAF, GTS, GANI, GSND, GSCN, and GSPR files and reports explicit-reference, validation, missing-file, malformed-path, and missing packed-entry problems.

Its role is cross-cutting project inspection rather than content editing.

### External Asset Importer

The External Asset Importer plugin converts the following source formats into native Gondwana files.

- Godot 3.x and 4.x TileSets and sprite actors, including animated sprites, plus Godot 4 tile scenes
- Tiled TSX/TMX
- Aseprite ASE/ASEPRITE

The importer analyzes before writing, reports diagnostics, stages output, and validates native definitions. See [[External Asset Importing]] for the detailed support matrix.

## Scene Viewer integration

The scene editor's **Sprites** pane manages the selected scene definition's GSPR template sources beside **Tilesheets** and **Animations**. Add exact members from loose GSPR files or typed GAF entries, inspect their preview and usage counts, and open their exact source document. Source associations are saved in the GSCN and use its undo history.

Select a destination layer and a template, click **Place**, then click **Scene preview**, or drag a template into the preview. **Escape** cancels pending placement; **Alt** allows fractional grid coordinates. Each scene sprite appears beneath its owning layer in **Scene structure**, where you can edit, duplicate, remove, or select its template source. Source removal is disabled while instances use it. Every instance references a GSPR template and may supply explicit overrides. See [visual sprite placement](GSCN-Files#visual-sprite-placement).

The reusable GSCN editor includes **View Scene**, so the command is available in Studio as well as the standalone Scene editor.

It launches `Gondwana.Tooling.Studio.SceneViewer.WinForms` as a separate process. Save new or modified loose scenes first. For [packed scenes](#packed-definition-documents), Studio gives the viewer a temporary snapshot that includes unsaved edits.

This is intentionally separate from the editable Scene Preview:

| Scene Preview | Scene Viewer |
| --- | --- |
| Definition-driven | Runtime-driven |
| Embedded in the editor | Separate process |
| Editable | Read-only |
| Representative/static animation preview | Real GANI playback |
| No GameHost | Uses the WinForms GPU host |

See [[.gscn Files|GSCN-Files]] for scene serialization and runtime-viewer details.

## What Studio is not

Studio is not:

- required to create or run a Gondwana game;
- a replacement for the standalone editors;
- a second set of content formats;
- a running gameplay environment;
- the owner of foreign-format import logic.

The deprecated Avalonia Studio prototype and its duplicate editor stack have been retired. Current Studio authoring is WinForms-based; this does not affect Gondwana's Avalonia runtime host or templates.

## Where to read next

- [[Studio & Desktop Tools|Studio-and-Desktop-Tools]]
- [[Standalone Desktop Tools]]
- [[External Asset Importing]]
- [[.gscn Files|GSCN-Files]]
- [[Gondwana CLI Cheatsheet]]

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

Each native file remains one document containing all its logical members, in order. Member identities, animation assignments, scene relationships, audio URIs and video URIs are preserved. References use the current destination GAF path; externally retained paths are rebased relative to its directory. Known dependencies in subdirectories retain paths relative to the first selected file's directory. Dependencies outside that directory use `dependencies/<AssetType>/<filename>`; resources copied from another GAF use `dependencies/<archive-name>/<entry-name>`. All names are shown in the preview.

**Add** checks the current archive, including unsaved edits. Only explicitly selected files can replace matching entries. Identical prepared bytes are reused. When replacing a definition, Add checks references to its logical members in the destination archive. It does not scan other archives or loose files for incoming references. A dependency discovered during import cannot overwrite a conflicting entry. Select that file explicitly to assign a different name or review a replacement.

Exact typed packed references can reuse existing members. Logical references require a unique member among selected and existing documents. Reused native documents keep their external dependencies, which appear in the preview even when dependency copying is enabled. A matching filename alone cannot resolve a missing or ambiguous source.

The importer follows explicit file references recursively. It does not scan neighboring folders or game code to guess missing sources. Include the relevant files in the selection or author explicit sources. Referenced external archives use the destination password when opening is required; archives requiring a different password are not supported by this workflow. URI resources are not downloaded.

The shared `Gondwana.Tooling.Assets` library prepares the additions and replacements against a snapshot. If the archive changes after preview, prepare a new plan. Cancellation or an ordinary write failure rolls back attempted additions and restores replaced bytes, preserving unrelated edits. Apply the plan on the editor thread. The in-memory operation provides no concurrent-writer synchronization or crash recovery.

## Pack All

Use **File → Pack All** to move the saved content in the current **Working Directory** into new or existing GAFs. You can start with no open documents. Pack All works with or without a scene and preserves your existing asset keys.

1. Save and close your authoring documents. The destination GAF can stay open if it is saved and current. Close affected files in other applications too.
2. Choose **File → Pack All**. Leave **Include subdirectories** unchecked to move only files directly in the Working Directory. Check it to include nested definitions and their referenced media.
3. Select **Choose GAF…** and pick the destination for files directly in the Working Directory. Each nested directory with files to move gets a GAF named after the folder. Studio skips empty outputs, including the root if only nested folders contribute. Newly created archives share one protection choice. Existing archives keep their own credentials and unrelated entries.
4. Check the preview. It identifies all destinations, counts by type, originals to remove, exact entries to replace, references to update and skipped content. Check any dependent archives listed for updates. If the files change, review the new preview before continuing.
5. Choose **Move files to GAF** or **Move files to GAFs**. The button also says **and replace entries** when replacements are planned. **Cancel** keeps the files as they are. To keep the loose originals and add copies, use [Add / Import → Add](#semantic-gaf-add--import) instead.

With **Include subdirectories** checked, `levels/harbor.gscn` and `levels/main.gscn` become `harbor.gscn` and `main.gscn` in `levels/levels.gaf`. Their shared tower template becomes `tower.gspr` in `actors/actors.gaf`. Studio updates both scenes to reference that archive and keeps the scene IDs, template keys and placements.

| Content in the Working Directory | What Pack All does |
| --- | --- |
| Loose `.gts`, `.gani`, `.gspr`, `.gscn` and `.gsnd` | Includes all members in the selected folders, even unplaced templates and definitions used only by game code. The normal [discovery exclusions](Reference-Relocation#scope-and-credentials) apply. |
| Loose `.gvid` | Includes these when the Video Editor is active. Otherwise they remain loose, along with media used only by those definitions. Studio still checks shared references. |
| Referenced local media | Moves each file in the selected folders once and adds an entry for each required asset type. Unrelated media and source code stay in place. |
| Subdirectories when unchecked | Keeps nested files in place. If `bear.gts` references `art/bear.png`, that image stays loose and the packed definition still points to it. Studio still checks nested documents and lists any reference updates in the review. |
| Packed dependencies and remote media | Keeps existing packed sources in their archives and preserves URIs without downloading them. |

Resolve missing, ambiguous or inaccessible inputs before retrying. If a required loose file falls outside the working directory, relocate it and update its references, or choose a broader working directory and review everything that would move. **Review paths in game code and external projects separately.** Studio cannot discover arbitrary C# file references.

Confirmation writes the reviewed changes directly to disk, outside Undo. Studio installs all destinations and dependent updates before removing originals. It then refreshes the Working Directory and opens or reloads the root GAF, or the first nested output if the root contributed no files. If Studio reports that the move committed but refresh failed, reopen the saved archive and refresh the Working Directory. See [transaction recovery](Reference-Relocation#transactions-and-recovery) for interrupted writes.

## Unpack All

Choose **File → Unpack All** to extract saved GAFs throughout the Working Directory, including nested folders. To extract one archive, right-click its `.gaf` file under **Assets** and choose **Unpack**. Studio leaves every archive intact. Entry paths start beside the source archive, so `images/tower.png` inside `actors/actors.gaf` becomes `actors/images/tower.png`.

Loose definitions point to the other files exported in the same operation, including copies from sibling GAFs. Dependencies outside the selection stay at their original locations. When multiple entries need the same filename, identical media can share a copy. Studio adds the archive name to conflicting filenames such as `tower.blue.gts` and `tower.red.gts` and updates the loose references.

Review the paths before confirming. **Unpack and replace files** explicitly lists differing loose files for replacement. Identical copies stay untouched. Save and close any output document before replacing it. Cancel leaves the files unchanged. If the inputs or destinations change during review, start a fresh review.

## Reference-aware content moves

Use **File → Move / rename content…** for closed loose files and whole GAFs. For a packed file, use **Rename…** on the Assets toolbar or right-click the file row, or press **F2**. Enter the new filename with its original extension. **Move…** also lets you change the entry folder or destination. Drag the grid’s column headers to rearrange them. Studio suggests its working directory as the discovery scope, but you must review it. Save/close other authoring documents first. The shared transaction updates only inspected Gondwana references, refreshes the workspace and package catalog, and preserves logical member identities. Reopen moved documents at their new paths. Save As remains a copy, with portable outbound references and no inbound updates.

See [Assets Files — reference-aware moves](https://github.com/Isthimius/Gondwana/wiki/Assets-Files#reference-aware-rename-and-move) for all storage transitions, scope boundaries, encryption, rollback and interrupted-commit recovery. Outside-scope references and arbitrary C# are not rewritten.

## Reference-aware deletion

Use the shared GAF editor’s **Delete** for typed entries, or **File → Delete content…** for a batch of closed loose files and whole GAF/ZIP archives. Review the suggested working-directory scope and inbound references. Safe deletion blocks surviving references; **Delete anyway…** requires separate authorization to leave them dangling without deleting dependents. Save the current GAF. Saved, unrelated native tabs can stay open. Close plugin documents first because Studio cannot verify all of their references. The delete preview names any editor conflicts in red and disables confirmation until you resolve them and retry. Close the archive itself before deleting the whole file. Successful operations commit to disk, refresh the workspace and package catalog, and preserve the borrowed editor instance for entry deletions.

See [Assets Files — reference-aware deletion](https://github.com/Isthimius/Gondwana/wiki/Assets-Files#reference-aware-deletion) for scope, credentials, batching, force semantics, and recovery guarantees.

## Export and operation persistence

The hosted Assets editor's **Export** writes one complete entry as a loose copy using the same semantic planner as CLI unpack. Definitions preserve all members and rebase their outbound references; dependencies not exported remain packed. Save a dirty source archive first when exporting a native definition. Export does not change the archive, mark it dirty, or rewrite inbound references.

**Add** leaves unsaved archive edits, including when started from **Replace**. **Move** and **Delete** commit to disk after review and refresh the current archive and workspace. **Save As** rebases outgoing references in a copy. Studio adopts the new path and retains the original file.

See [Reference Relocation](Reference-Relocation#shared-tooling-and-safety) for shared architecture, scan scope, credentials, recovery, and deferred capabilities; [Assets Files](Assets-Files) owns the overall workflow model.

## Workspace sessions

Studio restores its last working directory, open saved files, tab order, and active
document. The standalone editors maintain independent sessions. Session metadata
is stored per application in `workspace-session.json` beside the `Docking` folder.
On current `master`, Studio uses the process’s current directory if there is no valid saved working directory or restoration is disabled. The 2.7.0 release also checked an older project-folder preference before the first session was saved.

Use **File > Restore workspace on startup** to opt out. **File > Start empty on
next launch**, holding Shift while launching, or passing `--empty-workspace`
starts without restoration. The menu option applies to one launch.

Files reopen through normal editor loaders using current disk contents. Missing,
corrupt, or unsupported files are skipped; see Studio's Output or the standalone
startup summary for the reason and reopen the corrected file with File > Open.
Encrypted archives request their passwords again; canceling skips that archive.
Invalid session metadata cannot prevent startup.

Sessions are captured after successful save/close approval and before disposal.
Canceling exit preserves the prior session. Unsaved edits, untitled documents,
passwords, archive bytes, gameplay saves, and editor-local selection/view state are
not persisted. Packed documents restore using archive path, stored asset type,
and exact entry name, including the active packed tab. Missing entries are skipped
with diagnostics while unrelated documents continue restoring.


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

## Visual scene authoring

With a GSCN document active, open **View → Navigation Profiles** to define each unit's terrain costs and restrictions. Open **View → Navigation** to paint cell overrides and compare routes and reachable cells using the **Profile** dropdown. Previewing a profile leaves the document unchanged. Assign the profile name in GSPR **Properties** or GSCN **Sprite properties** for gameplay. See [[Navigation in Studio]] for a step-by-step example.

GSCN documents use the same Select, Paint, Erase, rectangle, Fill and bulk-property
controls as the standalone editor. See [[GSCN Files#visual-map-editing]] for source
selection, keyboard navigation, sparse cells and grouped Undo behavior. Studio’s
Edit menu always targets the active document; scene edits do not affect other tabs.

## GAF multimedia previews

The GAF Preview pane now displays raw images/icons, GTS source images with alpha
masking, raw audio and GSND playback, raw video and GVID clips, GANI animation,
static GSCN scenes, and representative GSPR frames. Compact selectors choose
logical definitions, GSND resources and GVID clips. Audio never starts on selection; GANI provides
Play/Pause/Stop and GSCN provides zoom and Fit. GSND's own Preview pane shares
the audio player. Video uses Gondwana.Video with explicitly started Play/Resume,
Pause, Stop, seek where supported, volume and independent Mute. Frames fit the
pane, and metadata appears after Play; selection never starts decoding. Windows
Studio and GAF bundles include the native LibVLC runtime and codec plugins in
`libvlc`; keep that directory alongside the application. No separate VLC install
is needed. The archive preview accepts local files and packed streams. It applies
GVID volume, speed and looping settings and leaves URI sources unopened.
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

## Definition validation and round trips

Studio and the standalone editors use strict authoring document loaders and combined
`Validate`/`ValidateDocument` diagnostics. Runtime-only validation and capture flags do not
replace these authoring paths. Source panels, unused palette references, dependency discovery,
undo/redo, dirty state, source monitoring, and Save As rebasing continue to operate on the
complete definition document. Scene Viewer keeps comprehensive diagnostics while using runtime
registries for materialization. See [serialization boundaries](Native-Content-Serialization#definition-serialization-boundaries).
