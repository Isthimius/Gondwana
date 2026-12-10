# Shared WinForms docking

The six reusable editor controls and Studio source-link the docking helpers. There
is no runtime/engine dependency on these preferences and no additional docking framework.

`DockLayoutStore` centralizes the per-user directory and atomic writes. The default
root is `%LOCALAPPDATA%/Hidden Worlds Games/Gondwana/Tooling`; the entry assembly's
simple name selects the application directory (without its version). `shell.xml`
stores outer tool windows, while `gaf.xml`, `gts.xml`, `gani.xml`, `gsnd.xml`,
`gscn.xml`, and `gspr.xml` store independent editor-type arrangements under `Docking`.

Embedding hosts may set these process-wide AppContext values **before constructing
any editor or shell**:

- `Gondwana.Tooling.SettingsRoot`: an alternate preference root.
- `Gondwana.Tooling.ApplicationId`: a stable application directory name.

Ordinary hosts need no configuration: `Assembly.GetEntryAssembly()` keeps Studio
independent from each standalone executable. Studio sets its application ID to
`Gondwana.Studio.WinForms` at process startup to preserve existing docking,
workspace-session, and plugin preferences across the executable rename.
The shared xUnit isolation attribute sets both values before every WinForms
test, using a unique temporary root. The
store also accepts explicit root/application arguments for isolated use.

`EditorDockWorkspace` receives a profile key, creates panes with dedicated logical
IDs, registers default placements, and starts persistence once all panes exist.
`DockLayoutPersistence` uses DockPanelSuite 3.1.1 `SaveAsXml` / `LoadFromXml`. Its
resolver returns only registered instances, never documents or arbitrary types.
Unknown IDs are skipped; newly added panes use their registered default placement.
Invalid preferences fall back to the current defaults with a trace warning.

A 400 ms UI timer compares in-memory library snapshots. Two matching observations
debounce changes before writing; unchanged snapshots cause no filesystem access.
Disposal flushes pending changes before disposing any panes. Transient keyboard
focus is excluded so an unchanged sibling editor does not overwrite another's
arrangement. Tab selection and pane visibility remain part of the layout. Outer
documents are replaced with anonymous IDs in saved XML and ignored on restore.
No document paths, document data, or main-window placement are stored.

View provides **Reset application layout** and **Reset active editor layout**.
Reset clears the applicable profile and reapplies the current default placements
to the existing contents. Open documents survive shell reset. Inner panes remain
document-only and owned by their editor, including while hidden.

## Workspace sessions

`WorkspaceSessionStore` and `WorkspaceSessionRestore` implement the UI-independent,
versioned JSON preference and recovery policy. `WorkspaceSessionController` adds
shell menus and delegates opening/activation to the owning shell. The shared files
are source-linked like the docking helpers; they introduce no runtime dependency.
Application scoping and AppContext overrides are shared with `DockLayoutStore`.

The shell calls `Save` only after close approval and before document teardown.
Restore runs once on `Shown`, after the shell, editor adapters, and plugin panes
exist. The store writes atomically; invalid/missing preferences do not block startup.
Session identity records include only absolute saved-file paths and format keys.
Restoration deduplicates canonical paths, validates supported formats and file
existence, isolates each open failure, and activates only a successfully reopened
file. See the [Studio README](../../Gondwana.Tooling.Studio.WinForms/README.md#workspace-session-restoration)
for controls, empty-start recovery, and exclusions.

Startup recovery messages use a short-lived summary collector. Preference writes
use a separate ongoing reporter: Studio logs failures in Output; each standalone
shows a warning, including for option changes and approved shutdown snapshots.
A failed option write keeps the previous preference and restores its checkbox.

## Navigation icon and text size

`Navigation/` is compiled once into the existing shared WinForms appearance assembly.
`NavigationSizing.Attach` explicitly opts navigation trees into size changes; it does
not traverse arbitrary controls or replace `ToolingAppearance`. Studio, GAF/GTS
workspace browsers, standalone working-directory trees, GANI/GSCN frame-source trees,
GSCN scene structure, and GSPR frame trees use the same binding. Editor canvases,
property grids, editing grids/lists, toolbars, and document tabs keep their sizing.

Editor pane command bars use a shared DPI-aware 28-pixel command height and
16-pixel artwork. Routine commands are icon-only with descriptive tooltips;
source pickers and ambiguous operations retain labels and content-sized widths.
Navigation selectors, the main Studio toolbar, and definition bars keep their
own dimensions.

Each shell provides **View → Icon Size → Small / Medium / Large**, using 16/32/48
logical pixels and 9/11/13 point Segoe UI fonts. Icon dimensions and row padding scale
from the tree's current DPI, while font points are not multiplied a second time.
DPI changes rebuild only presentation resources. Text-only trees stay text-only.
Thumbnail trees retain their original image list and refresh independent scaled
copies after lazy loading; resizing never reloads definitions, archives, or nodes.

The preference is `%LOCALAPPDATA%/Hidden Worlds Games/Gondwana/Tooling/navigation-icon-size.txt`,
independent of the entry application. The settings-root override still applies.
On first use it migrates Studio's previous
`Gondwana.Studio.WinForms/Studio/directory-icon-size.txt` (or its configured
application scope). The original is retained as a backup; the shared preference
then takes precedence. With no valid saved preference, all registered Studio and
standalone navigation trees use Small (16 logical pixels, 9-point font), matching
the Icon Size menu. The fallback does not write a preference file. Embedding hosts
may explicitly pass `defaultSize: null` to preserve their original control defaults.
A successful menu choice updates every registered tree in the process immediately,
including hosted editors; new controls read the saved choice. Other running tools
read it when activated or
when opening the size submenu. Layout reset does not change the shared preference.
Failed writes report a warning and retain the current presentation.

Shell activation synchronization is registered independently of menus, so Studio
refreshes even before its lazy View menu is opened. Embedding hosts using an isolated
`NavigationPreferenceStore` pass that source to both `Attach(tree, store: source)`
and `CreateMenu(form, source)` (or `SynchronizeOnActivation` for a lazy menu).
Notifications are scoped by the canonical preference path; isolated roots do not
change the global tools' presentation. Migration publishes only if the shared file
is still absent and reads the winning value when another writer gets there first.


## Standalone source-monitor integration

`EditorSourceMonitorController` owns one shared `DocumentSourceMonitor` per host.
Its small callback `Adapter` supplies existing document identity, accepted version,
dirty state, serialized native payloads for reference discovery, and format-specific
save/reload/preview actions. It does not serialize documents to disk or own history.
One disposable `Document` binding attaches to each dock and rejects queued callbacks
after disposal/reconciliation using a generation number. Monitor callbacks only post
to the captured WinForms synchronization context; they never synchronously invoke UI.

Hosts call `Saved()` with their adapter already exposing the exact installed source
version. `Changed` coalesces reference reconciliation, `SaveFailed` offers explicit
conflict actions after a guarded save fails, and `Verify()` supports deterministic
verification. `Enabled = false` releases subscriptions without modifying accepted
versions or persistence protection. Password lookup uses only already authenticated
credentials; background verification never opens a password prompt.

Dependency discovery is shared with Studio through `DocumentSourceDependencies` in
Gondwana.Tooling.Assets. It reuses the existing native reference walker, tracks all
logical members and exact typed entries, ignores remote URIs, and retains partial
results plus previous subscriptions while a draft reference is incomplete.

## Shared asset previews

`Preview/` contains the read-only GAF browser, independent NAudio control,
selection-scoped dependency cache, animation player, sprite preview, and scene
tile compositor. The standalone GANI/GSPR editors use the extracted controls;
the GSCN editor and read-only viewport share `ScenePreviewRenderer`, while
editing gestures and overlays stay in the scene editor. Existing source type
namespaces are retained internally to keep the extraction focused. Editors use
friend-assembly access; GAF never references another editor executable.

`AssetPackageCatalog.OpenAssetOverride` lets a host supply an exact typed stream
from an open archive before disk lookup; `OpenExactAsset` enforces identity
without basename fallback. The GAF control opens these borrowed streams on the
editor thread and loads/decodes on a worker. Selection versions reject stale
results, cancellation detaches callbacks, and session disposal waits off the UI
thread for outstanding reads. Owned source images and projection caches outlive
the controls borrowing them. The catalog never disposes the edited archive.
Physical readers permit atomic file replacement while finishing their opened
snapshot; in-place writes remain excluded during the read.

The shared audio control lazily opens `IAudioPlaybackHandle` instances through
`NAudioAudioBackend`, without `AudioResourceManager`. Late handles have an owner
even after the UI message loop closes. `PreviewDocumentActivity` tracks the outer
document's activation, including documents that remain visible in split layouts.
See the Assets and Audio READMEs for formats, limits and user-facing behavior.
The player registers Gondwana.Audio.Midi's existing stream factory for `.mid`
and `.midi` without initializing the engine. Seeks run on a worker while paused;
generation checks prevent retired players from resuming. Pending seeks retain
ownership until decoder access ends, including after the UI loop closes.
Preview catalogs use bounded `AssetsFile.Load`: central-directory sizes and
entry count are checked before decryption/decompression, and actual output is
bounded while copying. Each selection permits 256 MiB per external entry and
512 MiB across loaded external archives, with at most 10,000 entries per archive.

Video uses `VideoPreviewControl` and a serialized worker owner for native player
creation, controls, polling and disposal. `VideoFramePresenter` in Gondwana.Video
is shared with `DirectVideo`; it retains only the latest callback frame and draws
on the presentation thread. The UI never waits for VLC shutdown or seeks, and late
players close even without a surviving UI message loop. Selection does not open
media. Local streams use the same exact typed resolver and unsaved-GAF override.
Preview limits are 256 MiB per encoded video and 16 million decoded pixels per
frame, including native padding. Only the Studio and GAF executable hosts declare
the native Windows package; shared libraries retain managed, platform-neutral
video references. `Shared/VideoRuntime` supplies architecture selection and
redistributed license notices, and the bundle check verifies native plugins.

## Shared source browsers and overlays

`TilesheetSourceBrowser` serves GANI, GSCN and GSPR. `AnimationSourceBrowser<TSource>` serves GSCN and GSPR with editor-supplied source identities, definitions and frame resolution. It owns only navigation and thumbnail presentation, including the adjustable horizontal splitter; editors retain source loading, disposal, assignments and history. `SourcePaneDrop` supplies the existing guarded loose/packed member import flow.

`AnimationKeyConverter` reads logical choices through `IAnimationKeySource`. It includes null and unresolved current assignments, deduplicates case-insensitively, and reversibly quotes keys that would collide with the null display label.

`Overlays/` owns the common overlay kinds, color settings (including the existing GTS filename and legacy fallback), legend rows and menu/color-dialog interaction. GTS and GSPR supply their own applicable geometry and visibility. Sprite authoring opts into overlays; asset previews keep their original presentation. None of these preferences is serialized into native content.

Disabled legend checkboxes paint their full background before drawing their glyph
and text, preventing stale pixels when the dropdown repaints. Rows and their
ToolStrip hosts follow the active font and DPI so labels, swatches and color buttons
remain aligned without changing applicability or saved overlay settings.
