# Gondwana Studio architecture checkpoints

**Reassessed Spaghetti Index of 3/10, down from 7/10.** The remaining points reflect the cost of following edit propagation, archive saves and preview invalidation across owners. Reaching two would require making at least one of those paths locally predictable.

This uses the five dimensions from the supplied December 17, 2026 Phase 0 review of [PR #670](https://github.com/Isthimius/Gondwana/pull/670). Implementation started on its merged tree at `4e557f1e3`. Scores are engineering judgments about the work a maintainer must trace. Zero means an explicit local owner, one means shared or partly implicit ownership, and two means a routine change crosses unrelated responsibilities.

| After phase | Edit to view | Shell | Standalone duplication | Source lifetime | Undo, docking, extensions | Total |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 0. Supplied baseline | 2 | 2 | 1 | 1 | 1 | 7 |
| 1. Scene edits | 1 | 2 | 1 | 1 | 1 | 6 |
| 2. Animation selection | 1 | 2 | 1 | 1 | 1 | 6 |
| 3. Source ownership | 1 | 2 | 1 | 1 | 1 | 6 |
| 4. Studio registrations and save | 1 | 1 | 1 | 1 | 1 | 5 |
| 5. Standalone hosts | 1 | 1 | 0 | 1 | 1 | 4 |
| 6. Document plugins | 1 | 1 | 0 | 1 | 0 | 3 |

## 1. Scene edits

History describes model changes on execute, undo and redo, including nested commands. SceneDocument classifies them before notifying the view. The posted refresh combines edits, with structural or unknown operations taking precedence. Painting preserves sprite nodes and visuals. Position edits read the existing placement and update both labels. Visible override edits replace only the affected visual. Changes to visibility or membership can require rebuilding. Bounds for tiles and sprites are retained separately.

The monitor was a second consumer of serialized references. It now reads document revisions. Commands that may affect references compare typed declarations after restoring their origins. Direct changes still require MarkChanged. The placement inspector uses the resolved template index and caches effective settings until the template or overrides change.

A regression at 1, 100 and 1,000 placements checks object identity, selected node, scroll, revision and replay. A full structural validator still runs on the posted edit path. Painting the viewport still sorts visible sprites, and bounds calculation for a move still visits visible sprites. The native-scale ghost test also exposed a half-pixel offset when an odd client width centered an even-sized scene. The preview aligns the origin to whole pixels at 100% zoom. Other zoom levels retain fractional centering.

## 2. Animation selection

The editor caches structural and machine diagnostics separately from selected frame, source and drop messages. Selection can consume the snapshot. Content changes invalidate it and explicit validation still validates current values. A tree audition interrupts queued clips while the toolbar follows authored transitions. Both paths use the existing session and the selected frame list follows the displayed cycle.

The loose and packed state tests check session, artwork, row and validation identity across selections, then a cycle edit and replay. Reusing a row removed an incidental SelectedIndexChanged event. The appending-frame test caught the resulting loss of source-frame preview. The editor now rebinds the selected source explicitly for paused, editable sequences. Displayed frame rows are updated in place. A thumbnail is reused only when its source bitmap and crop match, and unused slots are released. The Play button only regenerates its glyph when its state changes. This removes work within the existing edit-to-view score. Broad refresh after a machine edit and document-wide validation after edits remain.

## 3. Source ownership

The shared preview owns one decoded bitmap and observes both the definition and image paths. File length, modification time and explicit catalog invalidation inform reuse. GSPR indexes detached sheets by ResourceAddress. Each new consumer takes ownership of one matching, current sheet and the editor releases unclaimed sheets. A preview stops observing the borrowed catalog when its input is invalidated or its image is disposed. This bounds invalidation tracking to live previews. GANI also compares the values of mutable sheet declarations, so changing a path or entry in place can trigger a reload. Explicit reload discards the previous artwork. A borrowed catalog is invalidated by its host. Both hosts use a history revision to avoid refreshing all dependency subscriptions on a member switch. GSCN narrows this further to physical reference revisions. A new regression checks that moving to a second GANI cycle retains a live registration and renaming it triggers discovery. The existing source monitors retain responsibility for conflict checks and accepted content versions. The runtime viewer still owns registration and disposal.

Timestamp checks alone cannot detect a same-size rewrite preserving its timestamp. The host must signal invalidation or reload for such changes. Host monitoring and per-control preview lifetimes remain shared, and some changes still reload all dependencies of an affected document. The source score stays at one.

## 4. Studio registrations and save

[StudioEditorRegistry](../../Tooling/Studio/Gondwana.Tooling.Studio.WinForms/Documents/StudioEditorRegistry.cs) resolves formats for each window. [BuiltInEditors](../../Tooling/Studio/Gondwana.Tooling.Studio.WinForms/Documents/BuiltInEditors.cs) binds each opened control to its model. The tab owns the editor and calls the model's release hook once. History belongs to that model or the GAF editing session. The common definition model contract lives in platform-neutral tooling because the engine regression project also compiles those models without WinForms.

The GANI and GSND save tests exercise a reentrant request. A modal prompt can run another save before the initiating call returns its task. [StudioSaveCoordinator](../../Tooling/Studio/Gondwana.Tooling.Studio.WinForms/Documents/StudioSaveCoordinator.cs) publishes the pending operation before committing input or prompting. It checks ownership, validates and captures packed bytes before the archive readers drain. A rejected machine draft leaves the edit intact. Save All activates the outer tab before showing the inner State machines pane.

One point remains. The shell coordinates archive access, checks the destination again before installation, updates its path registry and schedules dependency refresh. It still handles specialized operations such as GTS region navigation, GAF ownership and GSPR placement in an open scene. Saving one tab can still schedule source registration work for other tabs.

## 5. Standalone hosts

All six standalone editors use [StandaloneWorkspace](../../Tooling/Studio/Shared/WinForms/StandaloneWorkspace.cs) for tab registration and removal, restoring the active file, gathering approval before session persistence and preserving dock order. The five definition hosts share open-or-activate, save, validation prompts and [source monitoring](../../Tooling/Studio/Shared/WinForms/DefinitionMonitoring.cs). The GANI editor owns machine-draft commit errors for both hosts. GTS supplies image dimensions and view refresh. Common menu creation and directory population use the same helpers across the hosts that share those behaviors.

Routine changes to these standalone workflows now have one owner. The score covers that duplication. Studio still supports simultaneous document types and asynchronous archive writes. GAF retains its own authentication, save-copy and discard rules. GANI allows discarding an invalid draft, while other standalone definition editors retain their existing property-grid veto on close. These UX differences are intentional. Format-specific actions, shortcuts, native resource drops and media lifetimes stay in their existing editors.

## 6. Document plugins

The optional [IStudioDocumentPlugin](../../Tooling/Studio/Gondwana.Tooling.Studio.WinForms/Extensibility/IStudioDocumentPlugin.cs) registers a loose-file extension, a menu label and an open factory before session restoration. Built-ins and duplicate extensions are protected. A plugin supplies a fresh StudioDocument with the editor, current path and dirty state, commit, validation, save and pane operations. Its model calls NotifyChanged on the UI thread and releases its own history through Release. The shell owns outer tabs and the editor owns its inner layout.

The [GVID fixture](../../Testing/Gondwana.Tooling.Studio.WinForms.Tests/DocumentPluginTests.cs) is a test-only text editor loaded by plugin discovery. It exercises registration, editing, save, reactivation, history, pane visibility, Save All, session restoration and disposal. Existing menu and panel plugins retain their contracts. A new loose editor no longer requires a switch in the shell. Packed entry types, typed dependency discovery, native format-specific drops and runtime playback remain outside this plugin contract. This score does not imply those capabilities are available to new formats.

## Windows performance check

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

The measurements cover warm paths. Reopening, external changes and conflicts have functional coverage. Separate cold, post-reopen and post-external-change latency distributions, native pointer dispatch and larger artwork remain unmeasured.

## Regression evidence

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

### Release results on December 17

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

## Next checks

- Profile GSCN validation and actual drawing separately before changing either. Retain the full fallback for hierarchy, visibility, projection, source and unclassified operations.
- Trace packed GANI tree selections with larger sheets. Separate resolver time, row and property updates, thumbnail generation and painting.
- Keep same-address reuse tests alongside changed-path, changed-entry and explicit-invalidation tests. A stale source and a dirty primary document require different decisions.
- Revisit the shell score when archive installation and refresh can be tested without constructing a Studio window. Keep directory scanning and archive readers off the UI thread.
