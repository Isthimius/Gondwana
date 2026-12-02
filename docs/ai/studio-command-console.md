# Studio Command Console — implementation handoff

This is a forward-looking engineering plan, not user-facing documentation of shipped behavior.
Verify the current master branch, open PRs and tests before continuing. The four CLI parity
phases (importers, asset management, native definition inspection, project diagnostics) are merged.
The command console is intended for 2.7.0. Implement each phase in a separate branch and PR;
the maintainer reviews CI/Copilot, tests Studio locally and merges. Do not merge on their behalf.

## Seven phases

1. **Machine-readable CLI command catalog.** One source of truth: CLI registrations and Spectre
   settings attributes. Expose `gondwana commands --json` with versioned schema, hierarchy,
   default branch commands, aliases, descriptions, examples, positional arguments and options
   (including inherited settings), type/required/default metadata, completion hints, sensitive
   parameters and conservative command effects. Do not maintain a parallel Studio command list.
   Runtime CLI validation remains authoritative; conditional requirements are not guessed.
2. **CLI process runner and distribution packaging.** Ship matching CLI with Studio (no global
   tool prerequisite). Discover/version-check executable, invoke directly via structured
   arguments, no shell, explicit working directory, asynchronous stdout/stderr, cancellation
   and process-tree cleanup; test packaging and failure modes.
3. **Dockable console, command input and ANSI output rendering.** First-class Studio tool,
   default bottom dock alongside Output and Dependency Explorer; reuse DockPanelSuite,
   existing three themes, icons, workspace persistence. Monospace selectable output, clipboard,
   clear, run/stop, CLI version, elapsed time, exit status. Test redirected Spectre output,
   UTF-8, ANSI capability/width, resize, bounded transcript. No general terminal emulator.
4. **Context-aware autocomplete and parameter assistance.** Catalog-driven hierarchical
   commands/options, inline signatures/help/descriptions, required argument feedback, file/
   directory and format-aware path suggestions, packed typed entries, proper quoting.
   Tab / Ctrl+Space completion, arrows navigate popup or history, Ctrl+R searchable history,
   Enter execute, Esc dismiss, F1 contextual help, Ctrl+L clear, Ctrl+C copy/cancel as appropriate.
   Redact secrets from echoes/history; do not persist sensitive argument values.
5. **Metadata-driven Command Builder.** Optional graphical command/argument/option selection,
   browse dialogs, choices/booleans, required indicators, generated editable command, Insert
   Command and Execute. One generic renderer, no per-command graphical duplicate implementation.
6. **Studio integration.** Context-menu inspect/validate/references/diagnostics, drag/drop loose
   and typed archive resources, populate arguments safely; read-only executes against saved
   content, warn about dirty edits; previews permitted; mutating commands require review and
   Save All or Cancel when dirty. Conservative handling of unknown effects; use existing
   archive/version conflict workflow, source monitoring, dependency invalidation and refresh.
   Mutations outside document undo history; cancellation is not rollback. Secure archive
   credential handling; no passwords in history, echoes, persisted preferences or logs.
7. **Polish, regression tests and documentation.** All themes, keyboard/accessibility,
   docking/session restore, large output, cross-process failures/cancellation, packaging,
   protected archives, dirty documents, manual Windows verification and normal CI. Update
   existing README/wiki usage documentation only for implemented features.

## UX and architecture

A command-aware text input like Visual Studio Command Window + IntelliSense; the prompt shows
`gondwana>` (prefix optional in typed input). Main pane header/toolbar: working directory,
CLI version, Run, Stop, History, Builder, Copy, Clear. Bottom input, completion popup and
signature help, scrollback of colored output and exit codes. Command builder is optional,
keyboard-first workflow is primary. Context-menu read-only commands may execute directly;
mutating shortcuts populate for review. No arbitrary PowerShell/cmd, multiple sessions,
interactive terminal apps, favorites/sequences or scripting in initial scope.

Studio hosts a matching CLI child process, not an in-process engine/CLI host. CLI owns execution,
metadata and validation, shared Tooling.Assets/Importers own actual operations. Working Directory
supplies process context; no global current-directory changes. Commands operate on saved files.
Reuse MainForm.SourceMonitoring.cs / DocumentSourceMonitor, existing document version
guards, Dependency Explorer invalidation and Working Directory refresh. New files require
refresh; dirty documents must never be silently overwritten/reloaded. Do not implement
duplicate semantic validation or a second project-wide diagnostic engine.
The diagnostics command also supports `--target` and typed packed `--entry` / `--type`.
Resource Diagnostics drafts a targeted scan; Project diagnostics drafts the full working-directory scan.

## Phase 2 implementation notes

The process boundary lives in `Gondwana.Tooling.Studio.Core/Commands/`:
`CliInstallation.Locate(AppContext.BaseDirectory)` selects the bundled apphost
or known same-configuration source build; `CliProcessRunner.RunAsync` takes
structured arguments, an absolute working directory, a serialized output
callback and cancellation token. Output arrives as UTF-8 chunks tagged stdout
or stderr, not necessarily lines; marshal to the UI, preserve per-stream order,
and bound the UI transcript. The runner closes stdin and does not provide an
interactive terminal. Cancellation kills the running process tree best-effort,
not a transaction rollback; a detached child whose parent already exited may
survive. `CliCatalogClient.ReadAsync` obtains and verifies schema 1 and the exact
Studio informational version, returning an independent JSON snapshot; later UI
phases should perform that handshake before command execution. No global tool or
shell fallback. Windows release packaging publishes a self-contained CLI to
`Studio/cli/`; source builds require the matching CLI project build. Cross-platform
runner tests are in `Testing/Gondwana.Tests/Cli/StudioCliProcessRunnerTests.cs`.
The package validator checks executable/runtime files and versions on Linux and
can execute the catalog handshake on Windows. The Studio UI remains unchanged.

## Phase 3 implementation notes

The pane is `Panels/CommandConsolePanel.cs` and `.Output.cs` in the WinForms shell;
registered as `shell.command-console` by `MainForm.AddTool`, default bottom dock.
`MainForm.SetWorkingDirectory` updates its context and shutdown awaits
`StopAndWaitAsync`. The panel checks catalog schema/version before executing,
uses `CliProcessRunner.RunDisplayAsync` (width measured at launch), and consumes
bounded queued output on a UI timer. CLI opts into noninteractive UTF-8 ANSI
output via `GONDWANA_CLI_DISPLAY_WIDTH`; machine-readable runs remove that variable.
`AnsiOutputParser` retains split SGR sequences and per-stream styles, discards
terminal controls, and preserves text. Transcript max 250,000 chars; pending
queue max 128,000 chars; no persisted transcript. `ConsoleCommandInput.Parse`
uses double quotes with doubled quotes inside an argument, literal backslashes,
and optional gondwana prefix. `ValidateReadOnly` deliberately allows only
catalog read-only commands and help, rejects sensitive/unknown options, and
returns a command-name-only echo. Do not bypass this boundary before Phase 6;
refine safe execution, credential redaction, and mutation safeguards together.
The panel exposes the validated catalog snapshot; do not duplicate
catalog metadata. Tests cover
parsing, ANSI rendering primitives, redirected actual CLI output and docking.

## Phase 4 implementation notes

`ConsoleCompletion` in Studio.Core consumes the versioned catalog and returns
a replacement span, suggestions (display text, description, insertion, append-space)
and signature/required-parameter assistance. Its tolerant tokenizer handles
unfinished double quotes and mid-token editing; final parsing remains
`ConsoleCommandInput.Parse`. The CLI catalog has additive packed-entry relation
fields `archiveParameter`, `entryType`, `entryTypeParameter`, and registry-derived
importer IDs/extensions. `Panels/ConsoleValueCompletion.cs` handles bounded
filesystem and ZIP central-directory completion without loading payloads or
prompting for passwords; protected archives are excluded. The worker is debounced,
cancellable and single-flight; stale input, caret, directory and lifecycle results
are discarded. Filesystem enumeration can still be delayed by OS/network I/O.

`CommandConsolePanel.Completion.cs` owns the collapsible inline list above the
prompt, assistance, keyboard shortcuts and session-only history (100 unique
successful gate-approved commands). F1 uses a catalog path plus --help and
preserves the draft. No raw argument echo, sensitive options, or rejected commands
are stored. The original execution gate and fresh per-command catalog handshake
remain intact. Phase 5 should reuse the catalog and quoting primitives for the
generic builder; Phase 6 must implement mutating/external command safeguards
and protected credentials before lifting the current restrictions.
Regression coverage includes actual catalog hierarchy, quoting, required hints,
entry relationships, importer choices, filesystem/ZIP filtering and history recall.

## Phase 5 implementation notes

`CommandBuilderModel` in Studio.Core projects the same versioned CLI catalog
into command/parameter descriptors and builds quoted argument drafts. It checks
required fields, positional gaps and listed choices without taking over CLI
semantic validation. `CommandBuilderForm` in Studio.WinForms/Panels is one generic
catalog-driven modal dialog: fields, flags, choice lists, optional values,
repeatable values, file/folder browsing and unprotected packed-entry browsing
reuse the existing completion metadata. Defaults are shown without emitting
unspecified options. It is launched by the console Builder toolbar action; the
current prompt selects the initial command, but does not import its arguments.
The editable preview can be inserted for review or executed via the normal prompt.
`ConsoleCommandInput.ValidateDraft` permits known non-sensitive non-read-only
command drafts; `ValidateReadOnly` remains the mandatory execution gate. A fresh
version/schema handshake still occurs on actual execution. Neither builder nor
history persists credentials. Protected options are shown as unavailable and
excluded from generated commands. Phase 6 should extend the shared execution
policy, not create a builder-only path. Tests cover catalog-based generation,
quoting, required fields, defaults, sensitive options and the WinForms preview.

## Phases 6 and 7 implementation notes

`ConsoleExecutionPolicy` is the execution boundary shared by the prompt and
builder. Every registration declares `studioAllowed` explicitly alongside its
effect. Studio denies absent/false eligibility and unsupported effects; no
parallel command-name allowlist is maintained. Conditional effects are evaluated
conservatively; project-management/external-process commands remain standalone.
The builder and completion descriptions consume the same eligibility policy. `ValidateDraft` still rejects plaintext sensitive
options. Context actions and typed resource drags compose drafts, not automatic
writes. Whole archive references use archive scope; supported native
inspection uses the working-directory root when the document lies inside it.

`MainForm.CommandConsole.cs` coordinates review, Save All, the existing
move/delete open-document restrictions, a mutation lease, and the directory
panel's archive-reader gate. On lease release the existing source monitor
verifies against accepted baselines, dependency/package caches are invalidated,
and the browser refreshes. Do not refresh accepted source registrations merely
to acknowledge a CLI write. Mutations are not undoable in Studio; cancellation
does not undo them. Regression tests cover review/save cancellation and
external content changes during a lease. Additional packed-document and UI
failure-path testing remains valuable.

The console's opt-in credential prompts serialize bounded JSON to redirected
stdin; the child receives only a sentinel option and transport flag, not
passwords in its OS argument list or on disk. Protected output is intentionally
suppressed, rather than relying on incomplete secret-pattern redaction. Each
invocation prompts again to permit retry. Tests exercise actual protected pack,
list and scoped diagnostics commands. History excludes mutations, failures,
and protected invocations. Builder import is conservative and all-or-nothing;
aliases, quoting and supported fields round-trip, while ambiguous syntax or
sensitive values are not imported. The original prompt remains untouched until
the builder returns an accepted command.

Phase 7 reuses the existing icon assignments, adds accessible completion labels
and scopes inspection menus to supported resource types. The inline completion
list remains intentional (no separate floating popup). The README/wiki now
describe the actual workflow and limitations. The remaining release checks are
the normal CI/build/package checks and hands-on Windows smoke testing in all
three themes, at ordinary and high DPI, with docked and floating panes. Verify
the manual checklist below before declaring the release validated.

### Windows release smoke checklist

- Open/close/float/redock the console, restart Studio, and verify saved layout.
- Test keyboard focus, Tab, Ctrl+Space, Ctrl+R, F1, Esc, Ctrl+L, Ctrl+C and
  native textbox editing versus editor Undo/Redo.
- Exercise builder import, flag and choice fields, browse dialogs and Insert/
  Execute; verify unsupported drafts do not silently change the original prompt.
- Inspect loose and packed definitions, archive references and diagnostics;
  drag typed resources and check quoting and entry identity.
- Test preview, cancelled review, cancelled Save All, confirmed content mutation,
  failed/cancelled process and stale document reload/conflict behavior.
- Test protected archives, wrong password then retry, and inspect copied output
  and history for secrets.
- Test long ANSI output/scrollback, missing/mismatched CLI, and Stop.
- Launch the Windows distribution without a global CLI and verify the catalog
  handshake and a real content command.

## Continuation workflow

Read AGENTS.md and docs/ai/README.md, then current CLI Program.cs, catalog source/tests,
Studio MainForm partials, Panels/OutputPanel.cs, Studio README and packaging scripts.
One executable statement per physical line; Allman blocks; blank line after control flow.
Run normal .NET 10 build/test path where available, otherwise disclose CI verification pending.
Preserve existing command behavior and exit codes. Do not edit generated changelogs by hand.
Wiki is general usage documentation, not a development log. In a new chat or Codex session,
refer to this file and the latest master/PR status; resume the next unmerged phase rather
than guessing from historical chat context.
