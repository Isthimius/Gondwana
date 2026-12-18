# Gondwana Studio architecture checkpoints

See [Studio refactor II](#studio-refactor-ii) for the current ownership rules, migration guidance and self-assessment. The earlier measurements and assessments below are historical.

**The independent review scored the six-phase implementation 5/10.** The original estimate was 7/10 and the implementation report claimed 3/10. The audit counted duplication across Studio and the standalone hosts, and evaluated undo, docking and extensions together. The last two rows below apply that stricter interpretation. See [the remediation](#7-correctness-and-edit-completion) and [the final assessment](#architectural-reassessment) for current ownership and evidence.

This uses the five dimensions from the supplied December 17, 2026 Phase 0 review of [PR #670](https://github.com/Isthimius/Gondwana/pull/670). Implementation started on its merged tree at `4e557f1e3`. Scores are engineering judgments about the work a maintainer must trace. Zero means an explicit local owner, one means shared or partly implicit ownership, and two means a routine change crosses unrelated responsibilities.

| Assessment | Edit to view | Shell | Studio and standalone duplication | Source lifetime | Undo, docking, extensions | Total |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 0. Supplied baseline | 2 | 2 | 1 | 1 | 1 | 7 |
| 1. Scene edits | 1 | 2 | 1 | 1 | 1 | 6 |
| 2. Animation selection | 1 | 2 | 1 | 1 | 1 | 6 |
| 3. Source ownership | 1 | 2 | 1 | 1 | 1 | 6 |
| 4. Studio registrations and save | 1 | 1 | 1 | 1 | 1 | 5 |
| 5. Standalone hosts | 1 | 1 | 0 | 1 | 1 | 4 |
| 6. Initial implementation report | 1 | 1 | 0 | 1 | 0 | 3 |
| Independent audit at `15a756dfb` | 1 | 1 | 1 | 1 | 1 | 5 |
| Phases 7–11 reassessment | 1 | 1 | 1 | 1 | 1 | **5** |

Sections 1–6 and the first performance and regression tables record the original implementation. They describe its assumptions before the audit. Sections 7–11 supersede them where the findings changed the design.

## 1. Scene edits

History describes model changes on execute, undo and redo, including nested commands. SceneDocument classifies them before notifying the view. The posted refresh combines edits, with structural or unknown operations taking precedence. Painting preserves sprite nodes and visuals. Position edits read the existing placement and update both labels. Visible override edits replace only the affected visual. Changes to visibility or membership can require rebuilding. Bounds for tiles and sprites are retained separately.

The monitor was a second consumer of serialized references. It now reads document revisions. Commands that may affect references compare typed declarations after restoring their origins. Direct changes still require MarkChanged. The placement inspector uses the resolved template index and caches effective settings until the template or overrides change.

A regression at 1, 100 and 1,000 placements checks object identity, selected node, scroll, revision and replay. A full structural validator still runs on the posted edit path. Painting the viewport still sorts visible sprites, and bounds calculation for a move still visits visible sprites. The native-scale ghost test also exposed a half-pixel offset when an odd client width centered an even-sized scene. The preview aligns the origin to whole pixels at 100% zoom. Other zoom levels retain fractional centering.

## 2. Animation selection

The editor caches structural and machine diagnostics separately from selected frame, source and drop messages. Selection can consume the snapshot. Content changes invalidate it and explicit validation still validates current values. A tree audition interrupts queued clips while the toolbar follows authored transitions. Both paths use the existing session and the selected frame list follows the displayed cycle.

The loose and packed state tests check session, artwork, row and validation identity across selections, then a cycle edit and replay. Reusing a row removed an incidental SelectedIndexChanged event. The appending-frame test caught the resulting loss of source-frame preview. The editor now rebinds the selected source explicitly for paused, editable sequences. Displayed frame rows are updated in place. A thumbnail is reused only when its source bitmap and crop match, and unused slots are released. The Play button only regenerates its glyph when its state changes. This removes work within the existing edit-to-view score. Broad refresh after a machine edit and document-wide validation after edits remain.

## 3. Source ownership

The shared preview owns one decoded bitmap and observes both the definition and image paths. File length, modification time and explicit catalog invalidation inform reuse. GSPR indexes detached sheets by ResourceAddress. Each new consumer takes ownership of one matching, current sheet and the editor releases unclaimed sheets. A preview stops observing the borrowed catalog when its input is invalidated or its image is disposed. This bounds invalidation tracking to live previews. GANI also compares the values of mutable sheet declarations, so changing a path or entry in place can trigger a reload. Explicit reload discards the previous artwork. Originally, explicit reload relied on the host to invalidate a borrowed catalog. F3 below corrects that assumption. Both hosts use a history revision to avoid refreshing all dependency subscriptions on a member switch. GSCN narrows this further to physical reference revisions. A new regression checks that moving to a second GANI cycle retains a live registration and renaming it triggers discovery. The existing source monitors retain responsibility for conflict checks and accepted content versions. The runtime viewer still owns registration and disposal.

Timestamp checks alone cannot detect a same-size rewrite preserving its timestamp. Detecting such changes requires explicit invalidation or reload. Host monitoring and per-control preview lifetimes remain shared, and some changes still reload all dependencies of an affected document. The source score stays at one.

## 4. Studio registrations and save

[StudioEditorRegistry](../../Tooling/Studio/Gondwana.Tooling.Studio.WinForms/Documents/StudioEditorRegistry.cs) resolves formats for each window. [BuiltInEditors](../../Tooling/Studio/Gondwana.Tooling.Studio.WinForms/Documents/BuiltInEditors.cs) binds each opened control to its model. The tab owns the editor and calls the model's release hook once. History belongs to that model or the GAF editing session. The common definition model contract lives in platform-neutral tooling because the engine regression project also compiles those models without WinForms.

The GANI and GSND save tests exercise a reentrant request. A modal prompt can run another save before the initiating call returns its task. [StudioSaveCoordinator](../../Tooling/Studio/Gondwana.Tooling.Studio.WinForms/Documents/StudioSaveCoordinator.cs) publishes the pending operation before committing input or prompting. It checks ownership, validates and captures packed bytes before the archive readers drain. A rejected machine draft leaves the edit intact. Save All activates the outer tab before showing the inner State machines pane.

One point remains. The shell coordinates archive access, checks the destination again before installation, updates its path registry and schedules dependency refresh. It still handles specialized operations such as GTS region navigation, GAF ownership and GSPR placement in an open scene. Saving one tab can still schedule source registration work for other tabs.

## 5. Standalone hosts

All six standalone editors use [StandaloneWorkspace](../../Tooling/Studio/Shared/WinForms/StandaloneWorkspace.cs) for tab registration and removal, restoring the active file, gathering approval before session persistence and preserving dock order. The five definition hosts share open-or-activate, save, validation prompts and [source monitoring](../../Tooling/Studio/Shared/WinForms/DefinitionMonitoring.cs). The GANI editor owns machine-draft commit errors for both hosts. GTS supplies image dimensions and view refresh. Common menu creation and directory population use the same helpers across the hosts that share those behaviors.

The initial zero for duplication considered only the common standalone workflows. The audit widened this assessment to include Studio. Studio still supports simultaneous document types and asynchronous archive writes. GAF retains its own authentication, save-copy and discard rules. GANI allows discarding an invalid draft, while other standalone definition editors retain their existing property-grid veto on close. These UX differences are intentional. Format-specific actions, shortcuts, native resource drops and media lifetimes stay in their existing editors.

## 6. Document plugins

The optional [IStudioDocumentPlugin](../../Tooling/Studio/Gondwana.Tooling.Studio.WinForms/Extensibility/IStudioDocumentPlugin.cs) registers a loose-file extension, a menu label and an open factory before session restoration. Built-ins and duplicate extensions are protected. A plugin supplies a fresh StudioDocument with the editor, current path and dirty state, commit, validation, save and pane operations. Its model calls NotifyChanged on the UI thread and releases its own history through Release. The shell owns outer tabs and the editor owns its inner layout.

The [GVID fixture](../../Testing/Gondwana.Tooling.Studio.WinForms.Tests/DocumentPluginTests.cs) is a test-only text editor loaded by plugin discovery. It exercises registration, editing, save, reactivation, history, pane visibility, Save All, session restoration and disposal. Existing menu and panel plugins retain their contracts. A new loose editor no longer requires a switch in the shell. Packed entry types, typed dependency discovery, native format-specific drops and runtime playback remain outside this plugin contract. This score does not imply those capabilities are available to new formats.

## Initial Windows performance check

Windows, .NET 10 Release, 96 dpi. Each cell shows 4e557f1e3 → revised code. The probe warmed each action four times and recorded 100 operations. Median and nearest-rank p95 measure from dispatch on the UI thread through the first completed Preview WM_PAINT. Allocations cover that thread through the message pump. These are transparent WinForms test hosts with programmatically dispatched actions. The measurements exclude physical input and desktop presentation. Small timing differences in one run warrant caution.

The saved scene has one 12 × 12 layer with 32-pixel cells and 1, 100 or 1,000 visible 20 × 20 placements of one guard template at the same position. The scene actions select the last placement, toggle one cell's visibility and alternate horizontal nudge between 1 and 2 through the property adapter. Resetting selection between samples is outside the timed interval. The four-cycle animation file uses two 32 × 16 images with the same logical sheet name and distinct physical addresses. A three-state machine is applied in memory. Toolbar actions alternate two states sharing a sheet.

| Programmatic action | Median ms | p95 ms | Mean UI KiB |
| --- | ---: | ---: | ---: |
| Select placement, 1 | 6.71 → 6.91 | 7.97 → 8.73 | 118.46 → 122.25 |
| Edit one tile, 1 | 25.38 → 1.33 | 28.44 → 1.58 | 339.51 → 68.41 |
| Nudge one placement, 1 | 26.53 → 6.50 | 29.82 → 7.67 | 361.47 → 130.43 |
| Select placement, 100 | 7.17 → 7.80 | 8.13 → 8.95 | 145.50 → 144.19 |
| Edit one tile, 100 | 163.61 → 1.66 | 175.68 → 1.94 | 1,425.60 → 124.05 |
| Nudge one placement, 100 | 164.94 → 6.45 | 173.21 → 7.88 | 1,449.45 → 195.72 |
| Select placement, 1,000 | 8.30 → 8.09 | 9.43 → 10.02 | 383.17 → 383.24 |
| Edit one tile, 1,000 | 1,350.75 → 5.54 | 1,503.91 → 7.75 | 10,929.03 → 639.03 |
| Nudge one placement, 1,000 | 1,450.76 → 10.58 | 1,572.22 → 15.18 | 10,953.26 → 838.26 |

| Programmatic action | Median ms | p95 ms | Mean UI KiB |
| --- | ---: | ---: | ---: |
| Tree, same sheet, loose | 12.42 → 11.03 | 14.09 → 13.32 | 94.27 → 58.30 |
| Tree, different sheets, loose | 18.09 → 17.47 | 20.70 → 19.66 | 154.83 → 139.14 |
| Set state, loose | 3.10 → 2.36 | 3.78 → 2.80 | 24.50 → 22.44 |
| Tree, same sheet, packed | 14.32 → 13.42 | 17.45 → 22.03 | 112.09 → 69.05 |
| Tree, different sheets, packed | 20.50 → 19.94 | 22.48 → 24.98 | 158.65 → 143.24 |
| Set state, packed | 3.10 → 2.67 | 3.83 → 3.36 | 25.42 → 23.41 |

Across 100 edits at 1,000 placements the baseline created 100,000 visual objects, cleared 200 trees and validated 200 times for each edit type. The revised tile case created zero visuals. Nudge created 100. Neither case cleared a tree. Both validated 100 times. This still leaves work proportional to the scene size. Placement selection itself did not rebuild visuals on either version. Its p95 increased slightly at all three sizes. The original setup also revealed that selecting a layer could replace every placement node. The layer selection path now reuses the scene configuration. Each selection looks up the current node so the baseline also gets a live node.

Tree auditions went from 100 structural validations to zero. Same-sheet auditions and Set state had zero resolver opens, image loads or session replacements on both builds. Alternating distinct sources still incurred one browser image load and two instrumented resolver opens per action. Session reuse alone does not eliminate the cost of refreshing the browser.

The animation table shows the first paired run. The higher packed tree p95 prompted two further pairs, with the order reversed in the second run. The follow-ups included the fix to rebind a selected frame after editing a paused sequence.

| Packed GANI p95 in ms | Initial pair | Second pair | Third pair |
| --- | ---: | ---: | ---: |
| Tree, same sheet | 17.45 → 22.03 | 19.58 → 17.14 | 15.94 → 16.20 |
| Tree, different sheets | 22.48 → 24.98 | 28.54 → 25.65 | 23.31 → 25.23 |
| Set state | 3.84 → 3.36 | 3.83 → 2.94 | 3.97 → 3.12 |

All six animation cases used fewer managed bytes per action in each pair. The packed tree p95 increased in two of three pairs. The different-sheet median also increased in the third pair. The evidence supports less validation and allocation work. It leaves packed tree latency unresolved.

The initial measurements cover warm paths. Section 11 adds larger artwork, fresh-control reopen and external changes. Cold storage and native pointer dispatch remain unmeasured.

## Initial regression evidence

| Boundary | What the regression checks |
| --- | --- |
| [EditHistoryTests](../../Testing/Gondwana.Tests/EditHistoryTests.cs) | One nested notification, reverse undo order, stable item identity, cancellation, unknown-command fallback |
| [SceneSelectionPerformanceTests](../../Testing/Gondwana.Tooling.Scenes.WinForms.Tests/SceneSelectionPerformanceTests.cs) | Layer reselection, placement node and visual identity, scroll, labels, override and position replay |
| [SceneAnimationSourceTests](../../Testing/Gondwana.Tooling.Scenes.WinForms.Tests/SceneAnimationSourceTests.cs) | Source revision on edit, undo, redo, in-place mutation, rebased save and unchanged save |
| [MachineAuthoringTests](../../Testing/Gondwana.Tooling.Animations.WinForms.Tests/MachineAuthoringTests.cs) | Shared and distinct sheet addresses, draft and applied state, playback, session identity and frame rows |
| [AnimationBrowserTests](../../Testing/Gondwana.Tooling.Sprites.WinForms.Tests/AnimationBrowserTests.cs) | Transfer and disposal of loose and packed GSPR artwork |
| [SourceMonitoringTests](../../Testing/Gondwana.Tooling.Studio.WinForms.Tests/SourceMonitoringTests.cs) | Member switch without replacing a registration, real edit, conflicts and failed reload |
| [StandaloneSourceMonitoringTests](../../Testing/Gondwana.Tooling.Studio.WinForms.Tests/StandaloneSourceMonitoringTests.cs) | Clean and dirty documents, archive copies, dependency changes outside the selected member, cleanup |
| [WorkspaceSessionTests](../../Testing/Gondwana.Tooling.Studio.WinForms.Tests/WorkspaceSessionTests.cs) | Session persistence, restore, unsupported file formats and canceled close |
| [CompositionTests](../../Testing/Gondwana.Tooling.Studio.WinForms.Tests/CompositionTests.cs) and [PackedIntegrationTests](../../Testing/Gondwana.Tooling.Studio.WinForms.Tests/PackedIntegrationTests.cs) | Reentrant saves, destination ownership, exact packed entries, Save As and Save All |

Run the Release solution build and the engine regression project as described in [AGENTS.md](../../AGENTS.md). Run the seven Windows projects under Testing matching `Gondwana.Tooling.*.WinForms.Tests` sequentially on a desktop. Concurrent UI test hosts competed for foreground activation during this work. The invisible Studio fixture now pumps startup deactivation messages and retries activation for at most two seconds, retaining the active-form assertion.

### Initial Release results on December 17

The solution restore and Release build with Windows targeting succeeded. The final build recorded 131 warnings and zero errors. NuGet reported NU1903 for Microsoft.Extensions.Validation 10.0.14 (GHSA-rqwp-67g9-2w53) and Tmds.DBus.Protocol 0.21.2 (GHSA-xrw6-gwf8-vvr9) outside the Studio projects. Package versions were unchanged. Other warnings included framework compatibility and a missing VideoTest ruleset.

| Regression project | Passed | Skipped |
| --- | ---: | ---: |
| Gondwana.Tests | 2,064 | 1 |
| Studio | 823 | 0 |
| Scenes | 412 | 0 |
| Animations | 85 | 0 |
| Sprites | 89 | 0 |
| Tilesheets | 61 | 0 |
| Audio | 16 | 0 |
| Scene Viewer | 64 | 5 |
| **Total** | **3,614** | **6** |

The skips cover one CLI linked-directory test and five Scene Viewer GPU, snapshot or telemetry tests. The animation row uses the successful full rerun after the source-preview fix. Timings are separate from these counts.

## 7. Correctness and edit completion

### Frame ownership (F1)

[AnimationEditorControl](../../Tooling/Studio/Gondwana.Tooling.Studio.Animations.WinForms/AnimationEditorControl.cs) commits a focused grid before navigation and clears an obsolete frame binding synchronously on a member change or history replay. The adapter checks its original cycle and frame again on write. The frame list follows the displayed cycle and sheet revision, while a running machine resolves the displayed clip before creating thumbnails. The active document alone determines which frames are editable. Unchanged artwork remains reusable.

[FrameOwnershipTests](../../Testing/Gondwana.Tooling.Animations.WinForms.Tests/FrameOwnershipTests.cs) covers direct, model, member-selector and source-tree navigation, live duration input, a retained callback, replay, first display and persistence. [PackedFrameOwnershipTests](../../Testing/Gondwana.Tooling.Studio.WinForms.Tests/PackedFrameOwnershipTests.cs) opens the exact GAF entry and checks both cycles after a Studio save.

### Scene artwork (F2)

[SceneEditorControl](../../Tooling/Studio/Gondwana.Tooling.Studio.Scenes.WinForms/SceneEditorControl.cs) routes history and physical artwork changes through edit completion. Tile, position and appearance edits can reuse the structure. A changed definition, missing target, structural or unknown command still permits a full rebuild. When a property-grid move keeps existing overrides, it preserves their reference so that position remains classifiable.

A declaration revision cannot identify a particular decoded bitmap. During package resolution the previous binding remains paintable. A superseded load releases its temporary owners. Before retiring an installed sheet the editor detaches canvas sprites, selection images, source panes, paint previews and placement ghosts. Sprite discovery builds the placement index from the completed visual list. A second edit during a password dialog schedules a later drain. Edits before handle creation get a drain when hosted.

[SceneArtworkLifetimeTests](../../Testing/Gondwana.Tooling.Scenes.WinForms.Tests/SceneArtworkLifetimeTests.cs) checks rendered colors across GTS and GANI replacement, replay, fallback previews, credential callbacks and disposal. [SceneSelectionPerformanceTests](../../Testing/Gondwana.Tooling.Scenes.WinForms.Tests/SceneSelectionPerformanceTests.cs) protects identity, labels, selection, scrolling and targeted editing with existing overrides.

### Save checkpoints (F4)

[StudioSaveCoordinator](../../Tooling/Studio/Gondwana.Tooling.Studio.WinForms/Documents/StudioSaveCoordinator.cs) captures the content state and bytes together after committing and validating. A second request joins the published operation. Only the first destination is written. [EditHistory](../../Tooling/Gondwana.Tooling.Assets/Editing/EditHistory.cs) identifies content independently of the notification revision. A member selection leaves the checkpoint alone. Installing an earlier snapshot records that exact state, so undo can return to clean and redo can make the document dirty again. A whole-GAF install rejects changes to the buffer before replacement.

A successful write alone cannot authorize closing a tab. Studio returns to the UI thread to check pending edits, dirty state and any new save. Save All checks earlier tabs again. Shutdown checks discarded drafts and newly opened tabs before approving the batch. Explicit discard remains possible for invalid drafts. An earlier successful install remains on disk when a later item fails.

[SaveCheckpointTests](../../Testing/Gondwana.Tooling.Studio.WinForms.Tests/SaveCheckpointTests.cs), [AssetUndoRedoTests](../../Testing/Gondwana.Tooling.Studio.WinForms.Tests/AssetUndoRedoTests.cs) and [PackedDocumentTests](../../Testing/Gondwana.Tooling.Studio.WinForms.Tests/PackedDocumentTests.cs) exercise reader waits, concurrent requests, the installation callback, selection, late edits, failure, cancellation, shutdown and retry.

## 8. Reload, validation and rollback

- **F3.** Public explicit reload in the animation, scene and sprite editors also clears borrowed package caches. This retries failed opens and password cancellations, and detects replacement bytes even when length and timestamp match. Ordinary selection still uses address, freshness and explicit invalidation. [PreviewInvalidationTests](../../Testing/Gondwana.Tooling.Sprites.WinForms.Tests/PreviewInvalidationTests.cs) checks same-stamp pixels, retry and repeated drops.
- **F5.** [DependencyPreviewReload](../../Tooling/Studio/Shared/WinForms/DependencyPreviewReload.cs) evaluates versions and the editor reload together for both hosts. The reload checks a changed typed image on the same stream used for its hash, including images belonging solely to inactive members. A failed decode keeps the last accepted version and stale marker. A draft with no declared image remains distinct from an unreadable declared image. Ordinary monitoring still hashes without decoding. [DependencyPreviewReloadTests](../../Testing/Gondwana.Tooling.Studio.WinForms.Tests/DependencyPreviewReloadTests.cs) covers repeated failure, recovery, hidden members, loose and packed sources, and audio audition invalidation.
- **F6.** [DefinitionSelectionBar](../../Tooling/Studio/Shared/WinForms/DefinitionSelectionBar.cs) moves focus to the visible member selector if Validation is hidden. Commit still requires the grid to release focus and child validation to pass. The five formats use this rule. The [Studio tests](../../Testing/Gondwana.Tooling.Studio.WinForms.Tests/DefinitionSaveTests.cs) exercise a genuine validation veto and successful retry.
- **F7.** See the extension lifecycle below.
- **F8.** If an attempted rollback during cancellation throws, even if compensation succeeds, history ends all open scopes, drops unsafe replay entries, assigns a fresh dirty state, notifies once and propagates the error. Later commands can be undone and a subsequent save can establish a clean state. Successfully compensated ordinary undo or redo remains retryable. [EditHistoryTests](../../Testing/Gondwana.Tests/EditHistoryTests.cs) covers nested and outer failures.

## 9. Shared policy and extension lifecycle

[DefinitionSave](../../Tooling/Studio/Shared/WinForms/DefinitionSave.cs) is the common decision point for commit results, the dirty-only check, normalized destinations, format validation, duplicate-owner checks, validation overrides, successful completion and classification of conflicts against the accepted source. [StandaloneWorkspace](../../Tooling/Studio/Shared/WinForms/StandaloneWorkspace.cs) and Studio supply their prompts, path ownership and refresh callbacks. Native writers retain [DocumentSourceSave](../../Tooling/Gondwana.Tooling.Assets/Authoring/DocumentSourceVersion.cs) for staging and pre-install checks. Success adopts the writer's installed version. Conflict handling reads current bytes only to decide what changed. Studio keeps archive scheduling and parent/sibling reconciliation. Standalone GAF Save As remains a copy operation. Compare the [standalone](../../Testing/Gondwana.Tooling.Tilesheets.WinForms.Tests/DefinitionSaveTests.cs) and [Studio](../../Testing/Gondwana.Tooling.Studio.WinForms.Tests/DefinitionSaveTests.cs) tests for mismatched extensions, external replacement, Save As and reopened bytes.

[PrimarySourceConflict](../../Tooling/Studio/Shared/WinForms/PrimarySourceConflict.cs) tracks one prompt per conflicting version. An observed return to the accepted bytes, a verified packed rebase or a successful save ends the conflict and cancels any queued prompt. A later identical replacement deserves a new warning. [SourceInventory](../../Tooling/Studio/Shared/WinForms/SourceInventory.cs) retains prior versions and partial discoveries when a draft is malformed, prefers verified reload results and grants the fast path only for complete subscriptions. Studio passes detached inputs to its background reader. Standalone passes the current editor callbacks. Both check ownership again after modal validation.

Studio attaches services before enumerating editor contributions. [StudioPluginHost](../../Tooling/Studio/Gondwana.Tooling.Studio.WinForms/Extensibility/StudioPluginHost.cs) materializes a contribution before registration. Partial enumeration cannot reserve an extension. Disabling a plugin removes its formats from lookup and both New menus. Existing tabs remain available for saving. [StudioDockDocument](../../Tooling/Studio/Gondwana.Tooling.Studio.WinForms/Documents/StudioDockDocument.cs) unwinds failed initialization and isolates throwing plugin cleanup so other tabs can close. The plugin still owns its persistence safety. The text fixture demonstrates staged version checks and exact acceptance. [DocumentPluginLifecycleTests](../../Testing/Gondwana.Tooling.Studio.WinForms.Tests/DocumentPluginLifecycleTests.cs) and [DocumentPluginTests](../../Testing/Gondwana.Tooling.Studio.WinForms.Tests/DocumentPluginTests.cs) cover packages, service failure, command routing, disposal and competing writes.

## 10. Additional risks

The audit also confirmed stale secondary artwork and audio audition lifetime problems. Reload retires the selected sound's lazy resource and its private catalog without starting playback. A new selection or audition opens current bytes. Mixed Windows drive or UNC path spellings now go through the same containment and link checks, with [long-path coverage](../../Testing/Gondwana.Tooling.Studio.WinForms.Tests/PluginPackageOperationTests.cs).

Remaining limits include the interval between final verification and filesystem replacement, failures while reopening an already installed archive, and arbitrary third-party callbacks that fail before handing the host an editor. A refresh failure after installation can still require inspecting the on-disk result before retry. Device-specific audio behavior and actual GPU presentation need separate verification. An explicit reload may decode a changed active image twice and flush unrelated package entries in a shared catalog. This extra work is outside ordinary member selection. No general-purpose editor framework was added.

## 11. Verification after remediation

### Regression projects

Release on Windows using SDK 10.0.401, Windows targeting, installed workloads and cached packages. The seven WinForms suites ran serially on a desktop. The eight project counts include shared tests wherever a project runs them. The isolated audit and timing probes are excluded.

| Project | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: |
| Gondwana.Tests | 2,066 | 0 | 1 |
| Studio | 851 | 0 | 0 |
| Scenes | 418 | 0 | 0 |
| Animations | 94 | 0 | 0 |
| Sprites | 93 | 0 | 0 |
| Tilesheets | 62 | 0 | 0 |
| Audio | 17 | 0 | 0 |
| Scene Viewer | 64 | 0 | 5 |
| **Total** | 3,665 | 0 | 6 |

The engine row uses a complete rerun with the same binaries and arguments. The preceding attempt passed 2,065, skipped one and failed `Camera_FollowCentered_RemainsCentered` during disposal after the camera assertion. The exception came from [SceneManager.Unregister](../../Gondwana/Scenes/SceneManager.cs) while removing an item from a global list whose documented contract is engine-thread access. Other scene-creating tests overlapped. Concurrent access is plausible and unproven. The rerun passed without changes to runtime code, test scheduling or assertions.

The engine skip requires directory link privileges. The five Scene Viewer skips cover two GPU snapshot checks, one island playback scenario and two opt-in telemetry measurements. The build used the local NuGet cache with package auditing disabled and the Avalonia build logger disabled. There was no new package assessment. The original package advisories above remain open for review.

The Release solution build at `dc3e6a5f1` recorded 457 warnings and zero errors. The pre-remediation build had 458 warnings. Comparing messages after removing checkout roots and source coordinates gave 312 distinct warnings against 313, with no additions. Existing categories include package compatibility, obsolete APIs, nullable references, analyzer findings and a missing ruleset. A separate nonincremental build of the same source recorded 424 warnings and zero errors. Its log contained fewer NU1701 messages.

Before remediation the independent probes reproduced F1–F8. The permanent tests were also run against the old binaries for failed cancellation, late packed edits, tab close, shutdown and hidden Validation. The Studio conflict recurrence failed before the shared recovery fix. All eight original reproductions now meet their expected outcomes. F8 still throws the injected rollback exception, then reports a closed transaction, a dirty document, two notifications including the subsequent command, and usable undo. In the first full Studio run a new test expected the PropertyGrid to keep focus when it had transferred focus to its child. The corrected fixture checks `ContainsFocus` and counts the veto before permitting retry. All 22 focused Studio checks passed before the final suite.

### Performance

The original homogeneous fixture above is historical. These measurements use the independent audit's larger fixtures. Each action had four warm-ups and 30 timed dispatches per revision at 96 DPI. The three columns report median / nearest-rank p95 in milliseconds through the first completed preview paint with the expected state. The last column is mean managed allocation on the UI thread through message draining in the same revision order. It excludes native resources and other threads.

- Three 24 × 18 layers share 60 or 300 distributed placements from six GSPR templates with six distinct 512 × 512 PNGs, different markings, sizes and draw orders. Selection, cell visibility and property-adapter position changes were timed separately.
- Four GANI cycles and a three-state machine use two different 1,024 × 1,024 solid-color sheets, small crops and both loose and packed addresses. The test checks the displayed cycle. Pixel correctness is tested separately.
- The baseline and initial refactor columns reuse the archived audit data. The remediation run occurred later. These are test-host measurements, with no physical input, desktop presentation or full Studio watcher load.

| Action | Baseline `4e557f1e3` | Refactor `15a756dfb` | Remediation | UI KiB |
| --- | ---: | ---: | ---: | ---: |
| select-60 | 8.82 / 9.92 | 9.05 / 9.83 | 9.78 / 12.67 | 229.5 → 225.6 → 231.4 |
| tile-60 | 127.88 / 151.97 | 4.10 / 4.88 | 4.72 / 6.75 | 1298.3 → 190.4 → 186.9 |
| nudge-60 | 121.82 / 144.08 | 10.67 / 11.72 | 14.64 / 27.88 | 1288.3 → 268.0 → 274.8 |
| select-300 | 14.57 / 19.43 | 15.32 / 16.48 | 16.01 / 20.49 | 270.6 → 256.2 → 264.1 |
| tile-300 | 393.72 / 415.67 | 11.32 / 12.18 | 11.74 / 18.58 | 4066.5 → 281.5 → 281.5 |
| nudge-300 | 393.37 / 402.20 | 17.87 / 21.64 | 18.11 / 19.76 | 4094.7 → 410.3 → 408.1 |
| tree-same-packed | 18.02 / 23.22 | 17.48 / 30.59 | 18.55 / 23.06 | 105.9 → 66.5 → 69.1 |
| tree-distinct-packed | 70.91 / 81.02 | 71.44 / 79.76 | 72.04 / 77.10 | 167.3 → 152.8 → 150.5 |
| set-state-packed | 3.48 / 4.10 | 3.41 / 3.83 | 3.33 / 4.21 | 24.5 → 21.9 → 25.1 |
| tree-same-loose | 16.24 / 19.30 | 14.98 / 16.51 | 16.78 / 18.38 | 99.6 → 61.0 → 61.6 |
| tree-distinct-loose | 69.76 / 74.23 | 67.64 / 72.33 | 69.88 / 78.22 | 165.0 → 152.7 → 150.3 |
| set-state-loose | 3.52 / 4.24 | 2.98 / 3.80 | 3.41 / 3.77 | 23.8 → 21.5 → 21.8 |

All 360 primary actions and 360 additional animation actions matched on the first completed paint. None required forcing a refresh. At 300 placements, tile and nudge medians remained about 34× and 22× faster than the original baseline. Selection did not share those gains. The 60-placement nudge median and p95 were higher than in the archived refactor run.

Two more paired runs compared the refactor and remediation with 60 observations per action. Remediation ran first in A and second in B. All 1,440 paints matched without forcing refresh. At 60 placements nudge medians changed from 11.51 to 12.41 ms in A and 11.95 to 11.29 ms in B. The slowdown did not repeat consistently. At 300 placements both edit medians stayed within 0.4 ms of the refactor in these pairs, while both p95 values rose. The measurements support retaining the large baseline gains and investigating occasional slower frames.

| 300 placements | A refactor | A remediation | B refactor | B remediation |
| --- | ---: | ---: | ---: | ---: |
| Select | 15.99 / 21.46 | 15.69 / 16.82 | 15.63 / 17.83 | 15.98 / 19.25 |
| Edit tile | 10.82 / 11.85 | 11.20 / 12.96 | 11.48 / 12.35 | 11.42 / 15.44 |
| Nudge | 17.23 / 18.70 | 17.44 / 22.32 | 17.45 / 18.54 | 17.51 / 20.73 |

A separate 60-sample animation repeat gave packed same-sheet median / p95 of 18.21 / 20.88 → 18.77 / 21.23 → 17.99 / 20.14 ms, and distinct-sheet values of 73.30 / 83.22 → 72.04 / 80.79 → 71.07 / 77.89 ms. The archived repeat measured the refactor before the baseline. An earlier remediation run reached 97.02 ms p95 on the distinct packed case. The spread cautions against claiming a consistent tail improvement.

In a fresh loose GANI editor, first observed open was 882 → 940 → 963 ms, median of 11 subsequent opens was 613 → 575 → 623 ms and median of 12 explicit reloads after an external PNG change was 74.27 → 74.59 → 74.40 ms. Each reload checked the new pixel. The one initial observation per build cannot estimate cold startup. Separately, all 800 isolated validator calls returned zero errors. Without authored tiles, mean validator allocation rose from about 16 KB at 60 placements to 649 KB at 3,000. These calls exclude collision diagnostics, painting and monitoring.

## Architectural reassessment

The final score is **5/10**. The changes removed specific split decisions, but the five dimensions cover more than those decisions. The earlier 3 counted only standalone-to-standalone reuse and treated plugin registration as sufficient evidence for undo, docking and extension ownership together.

| Dimension | Points | What a maintainer still has to follow |
| --- | ---: | --- |
| Edit to view | 1 | The scene path runs from a history group through `SceneDocument.Changes`, `QueueEditCompletion` and `CompletePendingEdits`. Selection, physical source replacement and GANI inspector rebinding also have synchronous work. A new edit category still requires coordinated classification, invalidation and view checks. |
| Shell ownership of editor behavior | 1 | The coordinator owns admission and capture. `MainForm.SaveAndRefresh`, the archive reader gate, `SaveArchive`, the path index and close approval still jointly decide when a result can be adopted. |
| Studio and standalone duplication | 1 | Commit, ownership, dirty state, validation, conflict recovery and subscription baselines now use shared rules. Host code still independently reconstructs member selection on reload, schedules subscription refresh and determines when to recheck a batch of closing tabs. Changes spanning these steps need tests in both hosts. |
| Source loading and cache lifetime | 1 | A decoded sheet has a clear owner. Observing a replacement, invalidating a borrowed catalog, retiring playback and rebuilding canvas, thumbnail and secondary bindings still cross objects. Timestamp and length remain hints. |
| Undo, docking and extension boundaries | 1 | Rollback and contribution admission have explicit owners. `UndoRedoMenu` still arbitrates native text, drafts and model history. The inner workspace, outer dock and plugin callbacks divide layout, persistence and shutdown. Third-party writers must opt into version checks. |

A lower score needs evidence across whole workflows. First test restoration and close decisions once for both hosts, then separate archive installation and reconciliation from form controls. A third point would require a verifiable ownership boundary for edit completion or the full artwork lifetime. Do that work when a new edit or consumer makes the boundary concrete. A common base editor would obscure legitimate differences in playback, archive locking and discard decisions.

## Next checks

- Profile GSCN validation and actual drawing separately before changing either. Retain the full fallback for hierarchy, visibility, projection, source and unclassified operations.
- Trace packed GANI tree selections with larger sheets. Separate resolver time, row and property updates, thumbnail generation and painting.
- Keep same-address reuse tests alongside changed-path, changed-entry and explicit-invalidation tests. A stale source and a dirty primary document require different decisions.
- Revisit the shell score when archive installation and refresh can be tested without constructing a Studio window. Keep directory scanning and archive readers off the UI thread.

## Studio refactor II

This section starts at `e71d69eb0` (PR #673). The earlier assessment and timing tables above describe their respective revisions. These are maintainer notes and a self-assessment.

### Open, watch and close

Both hosts enter through `DocumentOpening<TKey>`. The outer request owns its key until activation and any requested selection finish. Studio uses `StudioDocumentIndex` for full paths and typed archive locations. Standalone editors use their own loose-file tab lists. Keep password UI and tab creation at those boundaries. For definition reloads, pass the saved key and the format to `DefinitionMember.Select`. Restore only one unambiguous match, even after reordering. A rename carries no persistent identity. Blank, missing and ambiguous keys leave the new default or existing selection alone. GAF restores the entry name **and** type.

`DocumentSubscriptions` owns registration, refresh coalescing, supersession, accepted dependencies and retirement. Studio's `MainForm.SourceMonitoring` and standalone `EditorSourceMonitorController` provide scheduling, UI and access to the editor. Replacing a different entry in the same GAF may advance a physical baseline when the accepted entry's hash still matches. A failed or superseded dependency load cannot advance accepted bytes. A dirty primary and stale preview are separate. `PrimarySourceConflict` permits a fresh prompt after recovery. No watcher can guarantee a notification from an absent directory.

For new tabs, wire history, pending revision, external change notifications, dirty state, commit and save into **one** `DocumentClose`. Reserve the whole batch before asking the first question. A discard covers the revision visible at the prompt. Join a pending save, check all tabs again after commits and validate the ordered membership before publishing approval. Recheck replacement eligibility when the old tab actually closes. Studio and standalone GANI permit explicit invalid-draft discard. Other standalone editors retain focused-property vetoes. An extension that hides changes from its host defeats these checks.

### Save and reconcile

1. `StudioSaveCoordinator` publishes the per-tab operation before prompting, orders whole archives first in Save All and uses `DefinitionSave` for commit, validation and destination admission. Showing Validation is a presentation choice. Save errors and real vetoes must reach the user even with the pane hidden. Save All can leave earlier successful tabs saved.
2. `ArchiveWrite.Capture` pairs detached content with a history checkpoint before draining readers. `DirectoryPanel` gates archive reads during mutation. The worker merges a packed edit into the current container only if the original typed bytes still match. Whole-archive saves check the accepted version. Save As preserves the destination checks and rebases references where required. Recheck the owner and parent just before installation.
3. `StudioArchiveSave` retains an installation receipt. Reopen under a read guard, compare the digest and reconcile the live owner, parent, siblings and dependencies. A matching sibling can advance its physical version. An altered sibling is in conflict. A changed consumer needs a preview refresh. A later local edit stays dirty. Undo to the captured state is clean and redo leaves it dirty.
4. Reopen or reconciliation failure reports that bytes were installed. Retry the same destination to **verify** the receipt. A mismatch requires recovery or a different destination. A verified earlier checkpoint may require another Save for newer changes. The receipt lasts for the open tab. An exception after ownership transfer cannot cause the transferred archive to be disposed by the worker. A competing writer can still win the interval between the last version check and filesystem replacement.
5. `MainForm.SaveAndRefresh` supplies UI dispatch, dialogs, tab enumeration and index binding. It refreshes captions and source registrations for the returned set after the reader gate is released. `DocumentClose` independently verifies closure. Standalone GAF retains its locking workflow. Loose writers and third-party save delegates remain responsible for their own installation checks.

During Save As, `StudioDocumentIndex` reserves the destination through adoption. A synchronous open can find the adopting tab once its live location changes. Opening the old path loads the original file. The reverse order matters too. A factory that is still opening a file holds that key against a competing Save As. For a loose definition, carry the destination version or absence selected before validation through the writer's installation check. For a whole GAF, the editor publishes the verified receipt hash with its adopted buffer. A generic workspace notification has no authority to change that hash.

Save All completes browser refresh and checks the full tab set after the last commit. A plugin can change another tab even while reporting its dirty state. Finish with a check of membership and host revisions. Standalone shutdown review follows the form's veto handlers. It gives no future tab close permission. See `SaveReentrancyTests.cs`.

### Editing and painting

| Operation | Refresh rule | Fall back when |
| --- | --- | --- |
| GSCN tile, placement move or override | `SceneChanges.Include` unions affected objects and flags across groups. `QueueEditCompletion` posts once. `CompletePendingEdits` asks `RefreshFor` and updates affected visuals, old and new bounds, properties and validation. | A placement or layer cannot be matched, the scene changes or sources differ. |
| GSCN nickname | Update the label and inspector. Keep unaffected nodes and artwork. Combined edits retain the stronger refresh. | Hierarchy, projection, visibility, unknown commands and source changes can require full structure or source reconstruction. |
| Selection, frame and duration | Commit the actual grid edit before navigation. Keep selection, frame adapters and playback distinct. Refresh frame information, timing, overlays or preview for the selected cycle. | Invalid input vetoes navigation. A changed binding retires the adapter even when the pixels are reusable. |
| Local GANI Apply | Pair the removed and inserted machine in history. Only the submitting editor can adopt its in-flight result. Update the root tag, draft baseline, normalized controls, references and applied evaluator. The posted tree check can retain the editor, transition controls, current row and compatible playback. | State removal, incompatible rows or routes, Revert, external replacement and replay can rebuild. A mixed or unknown edit keeps the full refresh. A newer draft or selection from a callback takes precedence. |

Keep the detached draft separate from history snapshots. Changing priority or a condition used to miss reference-based row matching and dispose the pane in a posted callback, long after the Apply handler had returned. Suppressing that callback would also suppress legitimate changes. Check both the applied object and the tree after the message queue drains. Use `MachineApplyTests.cs`, `MachinePaneEditingTests.cs` and `SceneSelectionPerformanceTests.cs` when adding a new edit category.

Only the initiating editor skips the notification for its own synchronous member selection. A nested Apply can change the machine bound to the selected node. In that case update the evaluator and resolve the state again. Both hosts use the GANI source signature. Replacing one machine, including replay of the same pair, can retain healthy registrations because discovery visits **all** declared cycle and sheet sources independently of machine keys. If that discovery rule changes, revisit `AnimationDocument.History.cs`. Unknown history changes and stale or incomplete inventories keep their conservative behavior.

### Artwork and playback lifetime

* `TilesheetPreview` owns decoded pixels and its catalog subscription. Independent `TilesheetSource` handles can share the same current resource and member. Dispose each handle. The last release retires the preview. A canvas or thumbnail consumer must release its binding before retiring its source. The selected frame and the active machine can be different consumers.
* `MachinePreviewSession` stages a replacement and checks the request generation after loading. It keeps the current clip's sheets plus at most two inactive addresses. A superseded selection disposes its pending handles. During explicit reload the GANI browser keeps old artwork paintable until the winning request publishes and refreshes its replacement or failure state. A frame adapter must never retarget another frame just because it uses the same image.
* Windows cache stamps include filesystem change time with a content fallback when unavailable. A stamp is a hint. A changed package requires SHA-256 equality for **each typed input** before borrowing a cached image. After a write notification, an authenticated reader can supply its credential for noninteractive verification. Its old entries are unavailable. Recheck the published reader's own stamp after credential callbacks. Explicit `Invalidate` or `Clear` retires reuse even for identical content. A non-seekable override cannot prove the active decode's digest. The cross-platform catalog retains its existing metadata hints outside Windows. Save conflict checks use content.
* `DependencyPreviewReload` uses the observed hash of a successful active decode and checks declared but unused images separately. It does not acknowledge corrupt, missing or superseded input. There is no shared playback clock or process-wide bitmap cache. GSPR, GSCN, secondary asset previews and audio still own their display or playback lifetimes. Keep their pixel, stream and teardown tests when changing invalidation.

### Commands, docks and extensions

`UndoRedoPolicy` decides native keyboard handling, unavailable commands, draft, pending property or history. The editor filter supplies the native recipient. `UndoRedoMenu` uses the same decision for display, clicks and host fallback. The console remains separate. Preserve the redo branch when a draft is pending. A normalized no-op grid commit cannot undo an older model edit. `EditHistory` owns execution guards, transactions, compensation and checkpoints. Do not replay on a different history after a callback switches documents.

Pending Undo may reverse only a single new checkpoint produced by the commit. An intervening rename leaves both edits intact. During Apply an earlier observer can also replace or undo the submitted machine before the editor receives its notification. Defer evaluator reconciliation to the posted tree refresh if the submitted machine is already gone.

`EditorDockWorkspace` owns inner panes, including hidden content. Cleanup attempts each pane even after a sibling throws. The host owns outer tabs and tools. `DockLayoutPersistence` owns stable snapshot observation, serialization and reset. Reset retains open tabs, including tabs admitted during removal callbacks, and restores the active document. Session restore reopens documents. A dock layout contains no document identity.

For a loose document extension, add a plugin project, `plugin.json`, an `IStudioDocumentPlugin` registration and a fresh editor factory. Use `DocumentPluginTests.cs` and `PluginHostTests.cs` as the contract example. GVID is a test fixture. Supply commit, dirty, validation, change, writer and release behavior. Register a unique extension through `StudioEditorRegistry`. For native packed support also review `BuiltInEditors.cs`, the definition interfaces, `AssetTypes`, dependency discovery, serialization and checkpoint acknowledgement.

Packaged discovery checks manifest schema 1 and contract 2. Legacy flat DLLs lack a declared contract guarantee. Registration materializes contributions before admission. Only attach unowned UI. Retire menus and panels before disposing constructed plugins in reverse order, including disabled plugins. The host can isolate failed attachment and lifecycle callbacks. It cannot enforce version checks inside a writer, recover resources never handed over or contain every later event in third-party code.

Keep menu and panel ownership linked to plugin admission. Disabling a plugin retires its global commands while existing document tabs remain saveable. Disposal stops discovery and new document admission. A failed diagnostic sink during teardown cannot interrupt the remaining releases.

### Strict reassessment at the original Refactor II candidate

| Dimension | Points | Change scenario and remaining boundary |
| --- | ---: | --- |
| Edit to view | 1 | A nickname change used to follow structural work. `SceneChanges` now classifies it, but adding a new placement property still requires the renderer and inspector to consume the classification. Test nested edits, replay and a member switch. GANI has a separate synchronous ownership path. |
| Shell | 0 | Changing what happens after replacement used to require tracing the form, readers, adoption and checkpoint. `StudioArchiveSave` now decides verification, reconciliation, retry and the affected set under the coordinator. `ArchiveSaveTests` exercises this without a Studio window. The shell still dispatches and presents results. That boundary cannot guarantee an arbitrary plugin writer. |
| Studio and standalone duplication | 0 | Changing the validity of a discard used to require separate prompt and batch logic. Change `DocumentClose` once and exercise both hosts in `DocumentLifecycleTests`. The same separation applies to opening, restoration and subscription admission. The standalone validation veto and archive lock are explicit inputs or distinct workflows. |
| Source lifetime | 1 | A changed GAF used to evict unrelated pixels. The catalog and `TilesheetPreview` can prove typed reuse, covered by `TilesheetCacheTests`. Adding a secondary consumer still requires coordinating observation, retained handles, display rebinding and retirement. Audio owns separate resources. |
| Undo, docking and extensions | 1 | Changing draft redo now goes through `UndoRedoPolicy`. Adding a docked plugin still crosses admission, outer layout, contribution ownership and shutdown. Use `UndoRedoPolicyTests`, `DockLayoutTests`, `DocumentPluginTests` and `PluginActivationTests`. In-process callbacks remain a counterexample to complete isolation. |

The self-assessment is **3/10** against the previous **5/10**. The reductions depend on the two end-to-end policy boundaries above. Control identity, test totals and implementation size alone do not establish either reduction.

### Verification on Windows

Release builds used the .NET 10 SDK and Windows targeting. The final nine project runs passed 3,967 tests with six skipped. Five opt-in SceneViewer cases also passed separately with hardware and telemetry checks enabled. Windows denied symbolic-link creation for the remaining theory. All 123 cases mapped to the eight earlier findings passed. Earlier attempts included activation and keyboard failures. The final Studio project passed all 896 cases. A successful rerun does not explain intermittent loss of focus.

On the generated six-cycle adventurer fixture with Studio watchers and Preview playing, a loose GANI priority Apply took 1,327.74 → 6.00 ms median and 1,369.76 → 7.84 ms p95 at 144 DPI. At virtualized 96 DPI it took 1,590.92 → 6.10 ms median and 1,760.45 → 8.09 ms p95. These are 30 samples after four warmups per action and revision, from dispatch through a completed paint with matching state. The largest p95 across both scales, play and pause, priority and condition, loose and packed Studio cases was 9.14 ms or less. The pane stayed attached and the watchers stayed registered across 480 candidate edits. Separate editor runs included a second machine, transition clips and 76 states, with 60 samples per action. Distinct-sheet packed navigation at 144 DPI improved from 78.87 to 31.10 ms median. Same-sheet navigation still took about 24 ms.

The benchmark used transparent WinForms hosts with verified `DeviceDpi`, including DPI virtualization for the 96 DPI case. The old removal-time bitmap was empty. The replacement kept its controls through the posted refresh and produced the expected label and selected values. Application snapshots cannot prove continuous physical desktop presentation. Check a real click, caret, pane contents and active playback on physical monitors at both scales before release.

The scene fixture has three 24 × 18 layers, six 512 × 512 sheets and 60, 300 or 1,200 placements. In the reversed 60-sample pair at virtualized 96 DPI, 300-placement selection, tile visibility and nudge took 14.74, 10.68 and 17.07 ms median compared with 14.72, 10.75 and 16.80 ms on fresh master. The 144 DPI tile result was less stable. Four runs of 60 at 300 placements yielded a pooled 8.71 → 9.12 ms median and 11.93 → 13.88 ms p95. The candidate had one 39 ms outlier. Track the tail separately from the large historical edit cost. Controlled validation in fresh processes took under 1 ms median even at 3,000 placements and 1,200 tiles. Both revisions produced identical scene captures in the compared cases.

Two of those four runs also exercised other scene sizes first on master. Two additional comparisons used identical 300-placement filters on fresh builds in opposite orders. Their 144 DPI tile-edit p95 values went from 13.83 to 11.55 ms and 10.09 to 10.49 ms. The earlier spike did not repeat. Standalone GANI also retained its file-backed watchers across 240 edits with a worst p95 of 11.27 ms. Its initial untitled tab is a separate monitoring owner.

Repeated open, play, replace, reload and dispose runs checked changed pixels and exclusive file access. After four warmups and 24 cycles per scale the candidate and master ended with the same GDI and USER counts at each scale. This does not rule out a slow leak. Live snapshot capture, initial opens, some loose-file registration reads and synchronous standalone saves can still delay input on large files or slow storage.
