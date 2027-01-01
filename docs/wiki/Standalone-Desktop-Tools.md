# Standalone Desktop Tools

Gondwana provides focused Windows applications for each native authoring format, plus a separate runtime Scene Viewer.

Choose **Full** in the [Studio installer for Windows x64](https://github.com/Isthimius/Gondwana/releases/latest/download/Gondwana-Studio-Setup.exe) to install all standalone editors and Scene Viewer. To run them without installing, follow the [portable ZIP instructions](Gondwana-Studio#install-gondwana-studio).

The standalone editors are not reduced copies of Gondwana Studio. Their reusable editor controls are the authoritative authoring surfaces that Studio hosts directly.

## Native content editors

| Format | Project | Primary job |
| --- | --- | --- |
| GAF / ZIP | `Gondwana.Tooling.Studio.Assets.WinForms` | Create and manage typed asset containers. |
| GTS | `Gondwana.Tooling.Studio.Tilesheets.WinForms` | Author tilesheets, regions, frames, collision metadata, and image sources. |
| GANI | `Gondwana.Tooling.Studio.Animations.WinForms` | Use **Animations & State Machines** to author GTS-backed cycles for tiles and sprites, and to edit and preview sprite state machines. |
| GSND | `Gondwana.Tooling.Studio.Audio.WinForms` | Author portable sound definitions and source metadata. |
| GSCN | `Gondwana.Tooling.Studio.Scenes.WinForms` | Author scenes, SceneLayers, sparse tile placements, GTS/GANI sources, and scene preview. |
| GSPR | `Gondwana.Tooling.Studio.Sprites.WinForms` | Author reusable sprite templates with artwork and animation references. |
| GVID | `Gondwana.Tooling.Studio.Plugin.Video` | Edit loose [video definitions](Native-Content-Serialization#video-definitions-gvid), select clips and preview playback. |

Run a tool from the repository root with the normal `dotnet run --project ...` command. For example:

```console
dotnet run --project Tooling/Studio/Gondwana.Tooling.Studio.Tilesheets.WinForms -c Release
```

For one of the six built-in Studio formats, replace the project name with the editor you want to run. The [Video Editor](Gondwana-Studio#video-editor) is also a standalone application. Its project lives under `Plugin/`.

```console
dotnet run --project Tooling/Studio/Plugin/Gondwana.Tooling.Studio.Plugin.Video -c Release
```

The standalone Video window opens one loose GVID at a time and supports New, Open, Save, Save As, Undo and Redo. Pass a file path as its first application argument to open it on startup. Use Studio for workspace sessions and automatic media monitoring. The shared shell features below apply to the other six editors.

## About and third-party artwork

Each standalone editor for a built-in format exposes **Help → About** with the same
third-party artwork credits as Studio. Published tooling includes
`THIRD-PARTY-NOTICES.md` and the Oxygen notice and license files.
See the [repository notices](https://github.com/Isthimius/Gondwana/blob/master/THIRD-PARTY-NOTICES.md).

## Shared architecture

The common pattern is:

```text
standalone MainForm
    |
    +-- working-directory / source browser
    |
    +-- one or more outer editor documents
            |
            +-- reusable editor UserControl
                    |
                    +-- editor-local DockPanelSuite panes
```

The same reusable `UserControl` is what [[Gondwana Studio]] embeds.

This means fixes to an editor's authoring behavior should normally be made in the editor itself, not separately in Studio.

## Format documentation remains authoritative

The standalone applications edit native Gondwana definitions; they do not define separate tooling-only formats.

Use the corresponding format pages for serialization and runtime semantics:

- [[Assets Files]]
- [[.gts Files|GTS-Files]]
- [[Animations & State Machines (.gani)|GANI-Files]]
- [[.gsnd Files|GSND-Files]]
- [[.gscn Files|GSCN-Files]]
- [[.gspr Files|GSPR-Files]]

The editor applications add authoring workflows such as source browsing, previews, property editing, validation, docking, and Save As.

## Working directories and documents

The standalone editors use a working-directory or source-browser model appropriate to their content type. Multiple authoring documents can remain open at once where the editor supports it.

Editor-specific behavior remains with the editor. Examples include:

- GAF entry import/export/filtering and password-protected containers;
- GTS image and packed-image browsing, plus a selected-frame **Preview** pane with
  independent zoom and frame, padding, overhang, and collision overlay controls;
- GANI tilesheet browsing, cycle playback, and sprite state-machine preview
- GSND portable audio-source editing without requiring a backend just to edit;
- GSCN provides scene and layer editing, GTS/GANI source browsing, sparse tile editing and previews. Use **View → Navigation Profiles** to edit terrain rules and **View → Navigation** to [compare routes](Navigation-in-Studio#compare-two-profiles).
- GSPR has Template preview, Tilesheets, Animations, Properties and Validation panes, with definition management in the outer toolbar. Sources belong to the selected definition. Assign AnimationKey and NavigationProfileName through Properties and place saved templates using the preview toolbar's Drag template handle. Preview overlays share the GTS legend and color preferences. The GSCN editor owns layer placements and their overrides.

GANI and GSCN share the **Tilesheets** pane: select a region in the tree to browse
its numbered frame thumbnails. Both use the same source toolbar, transparency
checkerboard, keyboard selection, and frame drag behavior. In GANI, activation
adds a frame to the animation; in GSCN, it assigns the frame to the selected tile.
GSCN **Tile properties** and GSPR **Properties** offer image-and-text `Frame` and
`AnimationKey` dropdowns. Thumbnails remain visible beside the selected values;
`Frame` includes **(none)** to clear a frame assignment. GSCN property edits affect
the active cell; Apply uses the selected paint source for the entire scene selection
and is disabled when no valid paint source is selected.

## Inspect and validate a GAF

The standalone editor and Studio share the **Assets**, **Preview** and **Validation** panes. In **Assets**, sort files by **Type**, **Size** or **Name**. Definition files start collapsed. Click a chevron or use **Right** to expand a row and **Left** to collapse it.

Expand `minotaur.gani` to see animations such as `minotaur.still` and `minotaur.walk`. If the file contains state machines, expand each machine to see its states. Child rows show definitions and their icons. Select the file row for archive operations. Media files and optional `Misc` entries such as `README.md` have no children.

Choose **View → Validation** to check for duplicate keys and unresolved references without changing the archive.

- **Validate draft** checks the open archive and is available only when there are unsaved changes.
- **Validate saved** checks the file on disk. Standalone **Save As** writes a separate copy. Open that copy to validate it.

The **Validation** tab starts beside **Preview**. Drag it to dock elsewhere within the active GAF document. **Show all asset panes** and **Reset active editor layout** apply to the active archive. Older layouts keep their pane positions.

Both checks follow explicit references to loose files and other GAFs. A resolved external dependency produces an amber warning. Missing or ambiguous references and duplicate keys produce errors. Select **Require self-contained GAF** to validate the archive in isolation. A successful authoring check does not load assets into the game. External definitions must be registered before the game loads the assets that use them.

### Copy between GAFs

Suppose `game.gaf` contains four bee animations that use `bee.gts` from `art.gaf`. In `game.gaf`, right-click the external dependency warning for `bee.gts` to review a copy. Alternatively, select the `bee.gts` file row in the saved source GAF, press **Ctrl+C**, then press **Ctrl+V** in the destination **Assets** grid. With both grids visible, you can drag the row between them.

- **Include dependencies** brings along the image that the tilesheet uses.
- **Update matching references in the destination** points all four animations at the new local tilesheet. References to a different source with the same filename stay untouched.

Both options start checked. Review the changes and choose **Copy**. Identical content can be reused and conflicting content blocks the copy. The source stays unchanged. You can undo the entire edit, use **Validate draft**, and save when ready.

## Docking and layout preferences

The newer standalone editors use an outer application workspace plus an inner editor-owned docking workspace.

Layouts are stored under:

```text
%LOCALAPPDATA%/Hidden Worlds Games/Gondwana/Tooling/<entry-application>/Docking/
```

Editor layout preferences are scoped by entry application, so a standalone editor and Studio can arrange the same editor type differently.

These preferences affect only UI layout. They do not alter native definitions or gameplay saves.

## Navigation sizing

Studio and the standalone editors for its six built-in formats provide **View → Icon Size → Small / Medium / Large**.
Small uses 16-pixel icons and 9-point text; Medium uses 32-pixel icons and 11-point
text; Large uses 48-pixel icons and 13-point text. Icon dimensions and navigation
row heights adapt to display DPI.

The choice applies immediately to working-directory and editor navigation trees.
It preserves tree selection and expanded nodes. Editor canvases, property grids,
editing grids/lists, toolbars, and document tabs retain their existing sizing.
Trees without icons remain text-only.

Studio and the six standalone editors for built-in formats share `navigation-icon-size.txt` in the per-user Tooling directory.
On current `master`, a missing or invalid preference leaves control defaults in effect. The 2.7.0 release could also import the former Studio setting.

Newly opened tools read the shared preference. Running tools pick up another tool's choice when activated or when opening
the Icon Size submenu. Resetting a docking layout does not reset this preference.

## Scene Viewer

`Gondwana.Tooling.Studio.SceneViewer.WinForms` is a separate utility rather than another definition editor.

Its purpose is:

> Show what a saved authored scene looks like when the Gondwana runtime actually loads and renders it.

Launch it directly with:

```powershell
Gondwana.Tooling.Studio.SceneViewer.WinForms.exe --scene "Content\Scenes\level1.gscn"
```

or use **View Scene** from the GSCN editor. The command is available in both the standalone Scene editor and Studio because it belongs to the shared `SceneEditorControl`.

The viewer:

- validates and materializes the saved GSCN;
- resolves authored GTS/GANI dependencies;
- resolves explicit GSPR template sources and searches neighboring GSPR files and GAF entries when no source is specified
- uses the WinForms GPU host;
- runs real animation playback and Gondwana rendering;
- supports camera movement and zoom;
- can show the runtime diagnostics overlay.

Common controls are:

| Input | Action |
| --- | --- |
| W/A/S/D or arrows | Move camera |
| Shift | Faster movement |
| Mouse wheel | Zoom |
| Home | Reset camera and zoom |
| F3 | Toggle runtime diagnostics |
| F4 | Pause/resume active tile animations |
| Esc | Close |

The viewer is read-only. There is no save-back, gameplay scripting, hot reload, or editor transport.

See the Runtime Scene Viewer section of [[.gscn Files|GSCN-Files]] for dependency resolution and runtime behavior.

## Studio or standalone?

Use [[Gondwana Studio]] when you want several content types open under one shell and want shared global tools or plugins.

Use a standalone editor when the task is focused on one format, when you are testing that editor independently, or when you prefer a smaller dedicated application.

The content model is the same either way.

## Where to read next

- [[Studio & Desktop Tools|Studio-and-Desktop-Tools]]
- [[Gondwana Studio]]
- [[External Asset Importing]]
- [[.gscn Files|GSCN-Files]]

## Workspace sessions

The standalone editors for the six built-in formats restore their own working directory, saved file
tabs, and active document. **File > Restore workspace on startup** controls this
preference. Use **Start empty on next launch**, hold Shift while launching, or
pass `--empty-workspace` for an empty startup. Missing or invalid files are skipped
with a summary; unsaved contents are not recovered. See
[Gondwana Studio — Workspace sessions](Gondwana-Studio#workspace-sessions) for the
shared save/close, privacy, and recovery behavior.

## External content changes

The standalone editors for the six built-in formats use the same source-version and filesystem
monitoring contracts as Studio. Watchers cover open documents and their explicit
local dependencies, including references in unselected logical definitions and
exact typed GAF entries. They do not recursively watch the workspace, and remote
media URIs are not watched. Filesystem events request SHA-256 verification; equal
file sizes and timestamps do not hide changed content.

Document captions distinguish:

- `*`: unsaved local edits.
- `[reload]`: the primary source changed externally; the clean document can reload.
- `[conflict]`: the primary source changed while local edits exist.
- `[preview]`: a referenced definition, image, or media source changed.

Right-click a document tab for **Reload from Disk**, **Keep My Edits**, **Save As**,
**Reload dependency previews**, and **Check sources now**. Background notifications
never interrupt editing with a dialog. Missing, renamed, or inaccessible primary
sources are explained in the tab tooltip. A rename does not silently redirect the
editor to a new path.

Reload loads the replacement before releasing the current editor. A clean reload
needs no confirmation; dirty documents require explicit discard confirmation.
Failed or cancelled reloads retain the document and its Undo/Redo history.
Successful reload starts a clean history and preserves the selected definition,
docking position, activation, and supported tilesheet/scene zoom where possible.
Other transient view state may reset.

**Keep My Edits** preserves the model and history but does not authorize an
overwrite or advance the accepted source version. Ordinary Save remains guarded.
A failed save offers conflict actions once per observed external version; the tab
menu remains available afterward. Native-definition **Save As** uses existing
reference rebasing and changes the active filename. The standalone **Assets Save
As** creates a separate copy, retaining the original active archive, dirty state,
and history. It does not adopt Studio's archive Save As behavior.

Dependency preview refresh works while the primary document is dirty. It uses the
existing format-specific preview loaders without replacing the document or its
history. GSND refreshes media validation and the selected resource’s audio preview. GAF container changes remain distinct from changes to a
specific typed dependency entry. An archive editor owns the whole GAF, so an
external change anywhere in that primary archive requires reload/conflict handling.

Own saves accept the exact staged version returned by persistence, without a
suppression timer. External writes immediately afterward remain detectable.
Closing a document releases its subscriptions; shutdown releases the host monitor.
Changing the working directory does not discard open documents or their necessary
subscriptions, and no subscriptions are retained solely for an old workspace.

**Monitor external changes** on the tab menu toggles automatic monitoring for the
current standalone application session. Disabling it releases watchers but does
not disable guarded-save conflict checks. Re-enabling reconciles current document
references. Missing parent directories or unavailable watcher resources may need
a later edit, reopen, or explicit check after access is restored. A paused partial
write can appear stable; failed loads still preserve the old document. Atomic
replacement is not a portable filesystem compare-and-swap: an unrelated process
can still write after the final pre-install version check.

Document-source monitoring applies to authoring editors; it does not replace
content in a running game or Scene Viewer. Studio's Dependency Explorer examines
saved content and invalidates stale scan results; open documents may contain
unsaved edits. Project Diagnostics remains an independent validation plugin.
