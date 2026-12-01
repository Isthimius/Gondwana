# Gondwana Studio

Gondwana Studio is the Windows (WinForms) workspace for authoring Gondwana assets.
It brings the standalone editors together in one dockable, multi-document interface:

- **Assets:** `.gaf` and `.zip` containers
- **Tilesheets:** `.gts`
- **Animations:** `.gani`
- **Sound:** `.gsnd`
- **Scenes:** `.gscn`
- **Sprites:** `.gspr`

Studio reuses the standalone editor controls. It does not require a running game
or `GameHost`.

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
contain the self-contained CLI in the adjacent `cli/` subdirectory. Studio's
headless process runner locates that distribution first; it never searches the
project's working directory or PATH for a CLI. The catalog handshake checks
schema and exact informational version. The console pane uses this distribution.

## Command Console

Open **View > Command Console** to run supported read-only CLI commands from the
current Working Directory. Enter `commands`, `help`, or, for example,
`assets diagnostics --scope .`. The `gondwana` prefix is optional. Double-quote
paths containing spaces; backslashes are literal. The console invokes structured
arguments directly, not a shell. Run or Enter executes one command; Stop cancels,
Copy copies selected output (or the full transcript), and Clear clears it.
Ctrl+L clears the transcript. Ctrl+C copies a selection, or cancels a running
command when no transcript selection exists. Output includes ANSI styles,
Spectre tables, exit codes, and elapsed time. Width is measured when each command
starts; resizing does not reflow previously rendered tables. The transcript and
pending output are bounded and not persisted. The pane uses normal Studio docking
and theme preferences.

The initial console only allows catalog-classified read-only commands and help.
It runs against saved content and warns about dirty editors. Mutations, external
commands, and sensitive options remain unavailable until the document-safety
and credential workflows are implemented. The standalone CLI retains its full
capabilities.

The prompt loads the version-checked CLI catalog on demand. Start typing to see
command and option suggestions with descriptions; Tab accepts the selected
suggestion, Up/Down navigates the list, Ctrl+Space requests completion, and Esc
dismisses it. The assistance line identifies required parameters and the current
parameter description. F1 executes contextual help without discarding the draft.
Paths are relative to the Working Directory unless absolute; compatible files,
directories, importer IDs, catalog choices and unprotected typed archive
entries are suggested. Archive completion reads ZIP directory metadata only,
never payloads or credentials. File/entry suggestions are bounded and refreshed
asynchronously. Drag the bottom dock taller if more suggestion rows are desired.

With the suggestion list dismissed, Up/Down recalls successful commands. The
History toolbar action or Ctrl+R searches the most recent 100 unique successful
commands; type a substring, then Tab or Enter recalls the selection. Esc restores
the draft. History is session-only; rejected commands, unsuccessful invocations,
and protected credential options are not recorded. Command names, not raw
argument values, are echoed. CLI validation and the execution safety gate remain
authoritative; assistance does not enable commands marked help-only.

### Command Builder

Choose **Builder** in the console toolbar to compose a command visually. Select
a catalog command and fill its generated fields; required values are marked,
flags and choices use dedicated controls, and defaults are shown without adding
unspecified options. Browse files, folders and saved unprotected archive entries.
The current prompt selects the initial command; its arguments are not imported.
Review the generated command line or select **Edit generated command** to revise
it manually. Unchecking that option regenerates the draft from the fields.
**Insert Command** places the draft in the prompt without running it; **Execute**
uses the same version-checked execution path as Run. Non-read-only commands can
be drafted but cannot yet execute. Protected credential options are unavailable.
CLI validation remains authoritative; the builder does not write assets itself.

## Working with files

Choose **File > Open working directory…** to browse a folder. The **Working
directory** pane groups loose files and entries from `.gaf` archives by asset
type. Double-click a supported definition to open it in a document tab; the
active tab is also highlighted in the directory tree when present.

Use **File > New** to create a document, or right-click a type group in the
working directory and choose **Add New …**. **File > Open…** opens an existing
file directly. Each document has its own editor panes; use **View** to reveal
hidden panes.

**Save** writes the active document, **Save As** chooses a new destination,
and `*` on a tab indicates unsaved changes. Closing a dirty document prompts
you to save or discard its changes.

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

**View > Dependency Explorer** restores the results pane. Open a result to
navigate to the referenced document or definition. **Refresh / Rescan** rebuilds
the reference index after saved files change. Results cover saved definitions in
the current working directory, not unsaved edits or arbitrary game code;
incomplete scans report diagnostics rather than implying a resource has no users.

### Drag and drop

Drag compatible tilesheet, animation, or scene resources from **Working
directory** or **Dependency Explorer** onto supported editor targets. Studio
prompts for a member, frame, or layer when a selection is needed.

For visual sprite placement, open a GSPR and GSCN side by side. Drag a sprite
from **Sprites** onto the desired scene layer, then reposition it in **Scene
Preview**. Hold **Alt** for fractional placement and save the GSPR afterward.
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
pending operations and allows cancellation. Bundled plugins are disable-only;
legacy flat DLLs remain manually deployed.

Studio's six editors are built in. Optional plugins can add tools to the
workspace:

- [Project Diagnostics](../Plugin/Gondwana.Tooling.Studio.Plugin.ProjectDiagnostics/README.md)
  scans authoring files and references.
- [External Asset Importer](../Plugin/Gondwana.Tooling.Studio.Plugin.ExternalImport/README.md)
  imports supported Tiled, Godot, and Aseprite content.

Each plugin's README explains how to build, deploy, and use it. Studio runs
without either plugin. See [plugin package conventions](../../../docs/wiki/Studio-Plugin-Packages.md)
for manifests, legacy compatibility, dependency boundaries, and structured status.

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
