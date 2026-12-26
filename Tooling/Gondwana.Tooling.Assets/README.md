# Shared authoring assets

## Document source monitoring and guarded saves

`DocumentSourceMonitor`, `DocumentSourceVersion`, `DocumentSourceChange`, and
`DocumentSourceSave` live in `Gondwana.Tooling.Assets` (`Authoring/`). They do not
require Studio, WinForms, a workspace scan, or a running engine.

`DocumentSourceVersion.Read(AssetLocation, password)` hashes fresh bytes with
SHA-256. For a packed resource, `PhysicalHash` describes the entire GAF and
`ContentHash` describes only the exact typed entry. Thus an unrelated entry change
reports `ContainerChanged`, not `ContentChanged`. Missing entries/files and
inaccessible sources have explicit statuses. Passwords are used only for detached
archive reads; no archives are registered or modified. Metadata is never proof of
content equality.

Capture a version before loading through the existing serializer, then call
`DocumentSourceSave.Verify(location, version)` before adopting the loaded model.
The five existing authoring document models do this on loose Open and retain
`SourceVersion`. Their loose Save methods check that version and only establish
the existing history checkpoint after successful persistence and refresh. Save As
checks its destination independently; it does not require overwriting a changed
original. Raw serializer calls retain their previous unconditional-save contract.

Register each primary source and explicit local dependency separately, retaining
the version of the bytes the host actually loaded:

```csharp
using var monitor = new DocumentSourceMonitor();
using var registration = monitor.Register(location, document.SourceVersion!,
    DocumentSourceRole.Primary, change => QueueHostNotification(change));

// For hosts using the serializers directly:
registration.Save(check => TilesheetDefinitionSerializer.Instance.SaveAll(
    location.Path, definitions, check));
```

Each registered parent directory has one nonrecursive watcher. The directory must
already exist; the file may be missing. Changed/Created/Deleted/Renamed and watcher
overflow request verification. Duplicate events coalesce, and background checking
requires two equal content observations separated by the debounce interval (150 ms
by default). Unreadable sources are retried until recovered or unregistered.
`Verify()` performs an immediate explicit check, useful on focus or refresh; it
returns `Unchanged` without issuing duplicate notifications. Recovery from a
previously missing/inaccessible source can notify `Unchanged` when accepted bytes
return. Role identifies primary versus dependency changes. Rename destinations are
advisory hints, reported only when the old source is verified missing; paths are
never followed automatically.

`Registration.Save` serializes verification, installation, and acceptance against
monitor callbacks. It accepts the hash of the **staging file**, never a fresh read
after saving and never a time-based suppression window. A subsequent external
write is still reported. For reload, pass the exact successfully loaded version to
`Accept`. A different accepted GAF physical version must come from a verified read
or the existing archive persistence result, not a guessed unchanged-entry hash.

The new `SaveAll(..., Action<string> beforeInstall)` serializer overloads retain
all existing reference rebasing, cloning and formats. The callback receives the
sibling staging path after preparation; throwing aborts and removes staging.
`DocumentSourceSave.Save` checks before preparation and immediately before
installation, returning the staged hash only after success. Existing destinations
use atomic `File.Replace`, new destinations `File.Move`. A readable destination
is held with write sharing denied during preparation on Windows. Missing,
inaccessible or changed destinations raise `DocumentSourceConflictException`.
The existing encrypted GAF persistence path remains unchanged.

### Host responsibilities and limits

- Notifications run under the monitor's serialization gate. Keep callbacks brief,
  enqueue UI work, and avoid synchronous cross-thread waits. Handler exceptions
  are traced and do not kill the watcher worker.
- Dispose registrations when documents close; dispose/register to change paths.
  The last registration releases its directory watcher. Disposing the monitor
  releases all subscriptions and prevents further callbacks.
- Filesystem replacement is not compare-and-swap. A noncooperating external process
  can replace a destination after the final check but before installation; portable
  .NET APIs cannot eliminate that last interval. In-place write sharing protection
  is strongest on Windows. Coordinate writers for a strict exclusive guarantee.
- Two stable reads cannot prove that a paused external writer has finished. Hosts
  must still validate/retry parsing before accepting a reload. A rename event can
  be lost; then missing content is reported as deleted. Re-register if a watched
  directory itself is removed/recreated. Explicit Verify can recover missed events.
- Studio owns watcher registration, UI dispatch, explicit reload/conflict choices,
  and catalog/preview refresh through its existing document bindings (Phase 2).
  All six standalone hosts use the Shared.WinForms integration controller (Phase 3).
  This library implements no UI policy or runtime hot reload.

Diagnostic reference inspection retains only physical SHA-256 versions alongside
its existing file inventory when releasing payloads/passwords. Studio uses these
versions to reject stale scans and subscribe to later saved-content changes.
Archive Save As uses the existing copy helper's internal version-returning path;
the returned hash comes from staging, not a fresh post-save read. The public copy
API and encrypted serialization behavior are unchanged.

`AuthoringResourceResolver` loads GTS, GANI and GSCN definitions and decodes GTS
images for the authoring editors without starting the engine or registering
runtime assets. `AuthoringResource` keeps the physical path, expected `AssetTypes`
and exact packed entry name separate from the logical member selected within a
multi-definition document.

The reusable `AssetPackageCatalog` now lives in this project; its
`Gondwana.Tooling.Tilesheets.Sources` namespace is retained for existing callers.
It uses detached `AssetsFile` instances and checks the exact typed entry before
reading it. Explicit packed references never fall back to loose files, another
entry with the same basename, or another logical definition.

Relative dependency paths are resolved against the physical definition's parent
directory. For a packed definition this is the archive directory, not the virtual
entry directory. A packed GTS image with an entry name and no archive path uses
the containing archive. No references are rewritten during preview loading.

Catalogs buffer packages and close file streams before returning; decoded images
are owned by their editor source and disposed when replaced. No extraction or
paint-time archive reads occur. A package's length and last-write time invalidate
its cached contents on the next load. **Reload sources** in GANI/GSCN/GSPR and
**Reload image** in GTS explicitly invalidate caches, including changes that
preserve file timestamps. Other open editors retain their existing bitmaps until
reloaded.

Hosts may supply the existing `PasswordProvider` callback. Failed attempts are
cached until invalidation or a file change so passive loads do not repeatedly
prompt. GANI/GSCN/GSPR/GSND standalone controls create a shared password-prompt
implementation with in-memory credential reuse when no host catalog is supplied.
`PasswordAccepted` reports only successfully authenticated
credentials so a host can reuse them across dependency reloads and document opens.
Passwords are never stored in definitions.

`GetResources` lists exact physical entry identities filtered by stored `AssetTypes`.
`PackedResourceSelection` keeps the logical member separate, enumerates members
through existing serializers, and validates the selected member before application.
The single linked `Tooling/Studio/Shared/WinForms/PackedResourcePicker.cs` supplies the
GANI/GSCN/GSPR/GSND dependency UI, including **Reload / retry** for cached failures
or changed packages. Browsing never extracts or rewrites archives. Conflicting
logical names are rejected instead of silently switching an existing dependency.

The controls share Skia decoding, masking and owned GDI bitmap conversion through
`Tooling/Studio/Shared/WinForms/AuthoringPreviewImage.cs`. GANI keeps its existing playback
and timing; scenes use a representative first animation frame. Sprites with a
starting animation preview its first frame using that animation's own declared
GTS sources; scene/layer positioning remains unchanged.

This library resolves dependencies. [Studio](../Studio/Gondwana.Tooling.Studio.WinForms/README.md#editing-packed-definitions)
owns opening and editing packed native documents, coordinated transactional GAF
saves, conflict handling, and session restoration. It uses the same resolver for
their previews. Standalone editors share the preview controls but retain their
loose-document file dialogs.

## Document editing history

`Gondwana.Tooling.Editing.EditHistory` is UI- and format-independent. GAF/ZIP, GTS, GSCN, GANI, GSPR, and GSND
own separate histories. `IEditCommand`
provides a description, `Execute`, and `Undo`; delegate commands and `Set` cover
simple assignments. Commands must touch only their owning model and retain model
objects, never controls. `Undo` must also compensate a partially failed `Execute`,
and the inverse applies when restoring a failed undo. Recording during execution
is rejected. An unrecoverable compensation error discards history and leaves the
document dirty rather than claiming an exact state.

```csharp
using var edit = document.History.BeginTransaction("Change cells");
document.EditTile(layer, 0, 0, "Set animation", tile => tile.AnimationKey = "water");
document.EditTile(layer, 1, 0, "Set animation", tile => tile.AnimationKey = "water");
edit.Commit(); // Dispose without Commit rolls back; nested groups close in LIFO order.
```

Commands run immediately inside a transaction; the outer commit/cancel raises one
`Changed` event. Empty groups and unchanged property assignments create no undo
entry. `MarkSaved` records a stable state identity without clearing commands;
branching and pruning cannot accidentally reuse a saved identity. Hosts call it
only after persistence succeeds. Saves are not allowed during an open transaction.
`MarkUntracked` invalidates legacy history after direct mutations; supported editor
paths use reversible operations instead.

The configurable `Limit` defaults to 200 committed operations (a group counts as
one). Binary commands additionally report `IEditCommand.RetainedBytes`; `ByteLimit`
prunes by retained payload weight, including grouped commands and redo entries.
Definition-object commands use the count bound; a large collection edit retains
its affected objects. Pruning, divergent edits, `Clear`, and `Dispose` release
retained command references. History is owned and used on the editor thread.

`ModelEdits` captures scalar/replaced properties on one affected object, retaining
only changed fields. Callers must not mutate child collections through that API.
`ModelSnapshot` is reserved for affected modal collection editors, whose objects
can change in place: it temporarily captures that collection and records only
changed fields and membership. Neither mechanism serializes a whole document.
`ReferenceOrigins` uses weak keys to preserve the path base of dormant references
retained by undo across Save As. Logical instances and the current save location
are preserved during replay. These operations are suitable for future grouped
scene painting; no painting or cross-document history is implemented here.


### GAF entry history

`AssetEditSession` is a stable accessor over the editor's current `AssetsFile`, not
a second archive model or history engine. Import retains only the approved typed
additions, never the planner's whole-archive stale-plan snapshot. One approved
import is one command; reused entries are excluded. Redo uses retained bytes,
without reopening input files or rediscovering dependencies. Replace retains only
the exact typed name and before/after bytes, suppressing byte-identical changes.
Raw native-definition replacement remains opaque; it does not discover logical
members or update inbound references. Initial imports retain existing stale-plan,
cancellation, and failure-compensation protections.

The default binary history budget is **64 MiB per document**, across both undo and
redo, plus the shared 200-command limit. Weight is the sum of affected payload
lengths (including both sides of replacements); object/array overhead and the
archive's own buffers are additional. No complete archive is retained by commands.
Oldest applied commands are pruned first, then furthest redo. Pruning, branch
discard, clear, and disposal release command references for garbage collection.
No plaintext history spill files are created, including for encrypted archives.

An individually oversized operation requires an explicit confirmation callback.
Without it the operation is rejected before mutation; declining cancels it. The
WinForms prompt explains that proceeding is non-undoable and clears earlier
Undo/Redo **after success**. Ordinary failure rolls back affected entries and
preserves history/checkpoints. This permits legitimate large edits without
silently advertising Undo. Temporary input/planning/replay buffers are outside
the retention quota; this is not a general archive-streaming redesign.

Normal Save marks a checkpoint after persistence. Studio Save As adopts the new
archive and keeps history: commands resolve the current archive and relocate
native payload references from their captured origin when paths differ.
Standalone Save As saves a separate copy without adopting it or advancing the
source checkpoint. Save/Save As is never a command.

Reviewed physical Move/Delete remains outside history. Successful external
refreshes use `ResetSaved` to discard obsolete deltas and establish a clean
baseline; failed/cancelled transactions leave local history intact. Direct
borrowed-archive mutations must call `MarkChanged`/`MarkUntracked`. Packed-child
saves invalidate clean-parent GAF history while preserving independent child
history. All six editors share `UndoRedoMenu.Route` and Ctrl+Z/Ctrl+Y/Ctrl+Shift+Z;
search and pending text edits keep native Undo.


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


`DocumentSourceDependencies` supplies the explicit, transitive local reference
inventory used by Studio and standalone hosts. `Discover` consumes existing native
payloads (not a second serializer), exposes hashes of bytes it traverses, and records
partial results for hosts to preserve subscriptions across incomplete edits.
`ArchiveRoots` walks native entries already loaded by an archive editor. Its identity
comparer keeps physical paths and exact typed entry names distinct. The integration
controller lives in Shared.WinForms; the monitor and dependency walker remain host-neutral.


## Move a working directory into a GAF

`AssetPackAllPlan.Create` snapshots a working directory, discovers all loose
documents of the supplied native types and prepares a single `AssetRelocationPlan`.
No scene or open editor is required. Pass the active editor registrations so
that optional formats such as GVID become roots only when available.

```csharp
var plan = AssetPackAllPlan.Create(directory, destination, activeDefinitionTypes, credentials);
if (plan.Relocation is { } move && ConfirmMove(plan.Preview))
{
    // The host checks move.AffectedFiles for open or unsaved documents before committing.
    if (!plan.IsCurrent())
        throw new IOException("The files changed. Prepare and review a new plan.");

    move.Commit();
}
```

`ConfirmMove` represents the host's review dialog. A null `Relocation` means
there is nothing to move. Show `Preview` before committing, including any exact
typed replacements and original files to retire. Each selected source keeps
its working-directory-relative entry name. A surviving document that shares
media gets its reference updated, even when its editor is inactive. Unrelated
media and existing packed dependencies stay in place. Outside or excluded
loose dependencies must be relocated or brought inside the scope before retrying.

Refresh affected editors and reopen the committed destination using its final
path. Preserve the distinction between a failed move and a failed refresh
after a successful commit. This operation uses the ordinary GAF format and
does not add distribution metadata or modify runtime keys.

## Project-wide and targeted content diagnostics

`ProjectContentDiagnostics.Scan` extends the shared read-only reference discovery
snapshot with image-header/region geometry, authored frame-grid checks. It returns an inventory summary, diagnostics and unchecked
external URIs without retaining open archives or creating runtime objects.
The CLI exposes it as `gondwana assets diagnostics --scope <path>` with optional
credential maps and JSON output. `ProjectContentDiagnostics.ScanTarget` accepts an exact
`AssetLocation` (native loose file, packed definition, or archive) in the scope and
checks the reachable definition graph once per typed document.
The full inventory remains available for logical resolution, and inventory failures
are retained. The report distinguishes inventoried and checked documents. The CLI
exposes this via `--target` and optional packed `--entry` / `--type`.
The Studio plugin's existing diagnostics UI
and scanner remain unchanged.

## Portable asset packs

Use `AssetPackValidator.Validate(path, scope)` on a saved GAF or pass a named
`AssetsFile` to inspect pending editor changes. The dependency directory defaults
to the directory containing the selected pack. A requirement for `siege.stone`
selects `siege.stone.gaf` there and checks its manifest ID and exact version.
The validator never walks an unrelated working directory to fill in missing keys.

`ValidateGame(gamePath, packPaths)` checks the final composition. Each pack sees
only itself and its declared dependencies. The game sees the selected packs.
A successful report lists providers in load order. A missing pack ID prefix
produces a `pack.prefix` warning and leaves the key unchanged. Duplicate runtime
keys, unresolved dependencies, missing resources and invalid frames still fail
validation. A missing manifest in the selected GAF reports `pack.manifest.missing`.
A missing provider manifest reports `pack.dependency`. Remote media and stale
authoring hints can produce warnings. No URI is fetched. An authoring hint can
be stale if the required logical key is still available from the right provider.

Game code with its own archive sources can pass the selected manifests to
`AssetPackLoadOrder.Resolve` before the first `LoadAll`. This checks dependency
versions, cycles and minimum engine versions without registering content.
