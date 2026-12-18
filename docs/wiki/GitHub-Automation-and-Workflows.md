Gondwana uses GitHub Actions and repository-level configuration to automate project maintenance, validation, documentation, synchronization, mirroring, and releases.

The main automation covers:

- validating PR builds/tests separately from scheduled and release packaging
- maintaining root and per-project changelogs
- publishing development and release API documentation
- synchronizing the GitHub Wiki with `docs/wiki`
- labeling pull requests
- formatting pull request titles and descriptions
- mirroring the repository to secondary Git hosts
- creating GitHub Releases
- publishing packages to NuGet.org and GitHub Packages

Most of the automation lives under:

```text
.github/
├── labeler.yml
├── release.yml
├── ci-paths.yml
└── workflows/
    ├── changelog-weekly.yml
    ├── ci-master.yml
    ├── docs.yml
    ├── format-pr-title.yml
    ├── labeler.yml
    ├── mirror-gitlab.yml
    ├── mirror-sourceforge.yml
    ├── mirror_bitbucket.yml
    ├── mirror_codeberg.yml
    ├── package-binaries.yml
    ├── release.yml
    ├── wiki-reconcile-weekly.yml
    └── wiki-sync.yml
```

Files under `.github/workflows/` are **GitHub Actions workflows**: they define things GitHub actually runs.

Files such as `.github/labeler.yml`, `.github/release.yml`, and `.github/ci-paths.yml` are **configuration files** consumed by workflows or by GitHub itself.

---

## Contents

- [Workflow overview](#workflow-overview)
- [CI — ci-master.yml](#ci--ci-masteryml)
- [Package validation — package-binaries.yml](#package-validation--package-binariesyml)
- [Changelog maintenance — changelog-weekly.yml](#changelog-maintenance--changelog-weeklyyml)
- [Wiki synchronization — wiki-sync.yml](#wiki-synchronization--wiki-syncyml)
- [Weekly Wiki reconciliation — wiki-reconcile-weekly.yml](#weekly-wiki-reconciliation--wiki-reconcile-weeklyyml)
- [API documentation — docs.yml](#api-documentation--docsyml)
- [PR labels — labeler.yml](#pr-labels--labeleryml)
- [PR title and description formatting](#pr-title-and-description-formatting)
- [Repository mirrors](#repository-mirrors)
- [Releases — release.yml](#releases--releaseyml)
- [Release-note configuration](#release-note-configuration)
- [Secrets and permissions](#secrets-and-permissions)
- [Where configuration ends and GitHub begins](#where-configuration-ends-and-github-begins)
- [Modifying a workflow](#modifying-a-workflow)
- [Troubleshooting](#troubleshooting)
- [Mental model](#mental-model)

---

# Workflow overview

At a high level, Gondwana's repository automation looks like this:

```mermaid
flowchart TD
    PR[Pull Request] --> LABEL[Label PR]
    PR --> FORMAT[Normalize PR metadata]
    PR --> CI[Format + Build + Selective Tests]

    MASTER[Push to master] --> CI
    MASTER --> DOCS[Development API docs when relevant]
    MASTER --> MIRRORS[Repository mirrors]
    MASTER --> WIKIPUB[Publish docs/wiki changes to Wiki]

    WIKIEDIT[Edit GitHub Wiki] --> GOLLUM[gollum event]
    GOLLUM --> WIKIIMPORT[Import through automation/wiki-sync PR]
    WIKIIMPORT --> MASTER

    CHGWEEKLY[Monday 03:00 UTC] --> CHG[Refresh Unreleased changelogs]
    CHG --> MASTER

    WIKIWEEKLY[Monday 04:17 UTC] --> RECONCILE[Reconcile Wiki and docs/wiki drift]

    NIGHTLY[Daily 2:15 AM Eastern] --> FULLCI[Full CI integration suite]
    DAILY[Daily 12:30 PM Eastern] --> PKG[Validate NuGet packages + Windows binary bundle]

    TAG[Push v* tag] --> RELEASE[Release preflight]
    TAG --> MIRRORS
    RELEASE --> VALIDATE[Run full CI for the tag]
    VALIDATE --> SHARED[Run package-binaries.yml for tagged commit]
    SHARED --> PUB[Publish validated release artifacts]
    PUB --> GHREL[GitHub Release]
    PUB --> NUGET[NuGet.org]
    PUB --> GHPKG[GitHub Packages]
    PUB --> STABLEAPI[/api/vX.Y.Z/ + /api/]

    DOCS --> DEVAPI[/api/latest/]
```

The workflows answer different questions.

**CI answers:**

> Does the current code satisfy its formatting, build, and test checks?

**Package validation answers:**

> Can the current source produce NuGet packages and a correctly structured Windows binary release bundle?

**Changelog automation answers:**

> Are the derived `[Unreleased]` sections reasonably current without creating changelog churn after every merge?

**Wiki synchronization answers:**

> Do `docs/wiki` and the GitHub Wiki represent the same documentation while allowing either surface to be edited safely?

**Docs automation answers:**

> Can current development and tagged-release API documentation be generated and published?

**PR automation answers:**

> Can routine repository housekeeping happen consistently without manual work?

**Release automation answers:**

> Can a tagged version become an actual Gondwana release?

---

# CI — `ci-master.yml`

File:

```text
.github/workflows/ci-master.yml
```

The CI workflow is Gondwana's main validation pipeline.

It runs for:

- pushes to `master`
- pull requests that are opened
- pull requests that receive new commits
- reopened pull requests
- draft pull requests marked ready for review
- nightly runs at **2:15 AM Eastern** (full integration coverage)
- manual workflow dispatch (full integration coverage)
- `workflow_call` from the tagged release process (full integration coverage)

A newer commit to the same pull request cancels that PR's superseded CI run; master, scheduled, manual, and release runs are not canceled by that PR rule.

Documentation-only and changelog-only changes are excluded from the normal CI workflow.

The current `paths-ignore` rules include:

```text
docs/**
.github/workflows/docs.yml
CHANGELOG.md
**/CHANGELOG.md
```

That keeps generated changelog refreshes and documentation-only changes from rebuilding the entire engine.

A Wiki import is a special case: its checkpoint file lives under `Tooling/scripts/wiki-sync`, outside `docs/**`, so an imported Wiki PR is not accidentally treated as a documentation-only CI no-op.

---

## CI environment

CI currently runs on:

```yaml
runs-on: ubuntu-latest
```

with:

```yaml
global-json-file: global.json
```

Although Gondwana contains Windows-targeting projects, CI builds from Linux using:

```text
/p:EnableWindowsTargeting=true
```

This allows Windows-targeted assemblies to be built from Linux. The workflows install the SDK pinned by `global.json` (.NET 10 for Gondwana 2.7.0). The separate WinForms tooling interaction test job runs on `windows-latest`. The Blazor NuGet consumer job uses `ubuntu-24.04` with the matching .NET 10 `wasm-tools` workload and Playwright/Chromium.

---

## Restore and build

The workflow restores workloads and NuGet dependencies, then performs a full Release build.

The normal restore includes:

```text
/p:Configuration=Release
```

because some runtime-specific dependencies are resolved differently by configuration.

The build uses the already-restored dependency graph:

```bash
dotnet build \
    --configuration Release \
    --no-restore \
    /p:EnableWindowsTargeting=true
```

---

## Formatting and tests

For optional local formatting beyond Roslyn's built-in formatter, contributors can run `./Tooling/scripts/Format-Code.ps1 -All` or target specific C# files with `-Files`. See [Tooling Scripts](Tooling-Scripts#format-codeps1). JetBrains CleanupCode is not a CI dependency or validation step.

CI always checks whitespace and selected style diagnostics, builds the solution in Release configuration, and runs:

- `Testing/Gondwana.Tests/Gondwana.Tests.csproj` core unit tests (excluding demo-specific test suites)
- fast Node.js browser-side tests in `Testing/BlazorPresentationTests.mjs` and `Testing/browser-audio.test.mjs`

The **integration jobs are change-aware** for PRs and pushes to `master`:

- `blazor-consumer` packs the engine and browser dependencies, installs the CLI/templates into an isolated consumer environment, generates a Blazor project, then performs Debug/Release builds, publishing, and Chromium smoke tests. It runs when a relevant engine, Blazor, browser-audio, CLI, template, CLI asset dependency, or build/test input changes. **Demo-only changes do not trigger this consumer job.**
- `winforms-editor-tests` runs on PRs and `master` only when Studio editors, their tooling dependencies (assets/importers), or their test projects/fixtures change. It selects affected suites from Tilesheets, Animations, Audio, Scenes, Sprites, Scene Viewer, Studio, and Importers. The Windows matrix groups the standalone editors, Scenes with Scene Viewer and Importers, Studio composition tests, and all remaining Studio classes on separate runners. Each generates its own `Testing/SelectedWinFormsEditorTests.slnf`. CLI bundle validation runs independently when selected. Changes to the Windows planner or its tests exercise all five jobs. The aggregate check verifies the TRX files and combines both Studio partitions for Repository Health.
- `demo-tests` runs independently when Spot, Platformer, or Slider demo sources/assets or their dedicated tests change. On PRs and `master`, it runs only the corresponding test project, `Testing/Spot.Tests`, `Testing/Platformer.Tests`, or `Testing/Slider.Tests`. **Nightly/manual/release runs also publish Slider.Blazor and Spot.Blazor** and verify that the published Spot startup icon matches its shared source; these extra demo WASM publishes do not run during ordinary PR/master validation. Demo tests are not part of the core `Gondwana.Tests` execution. Other demo projects have no dedicated test suite yet.
- `changelog-tests` runs for changes affecting changelog scripts, release preparation, and related CI/release configuration.

All path filters are maintained centrally in **`.github/ci-paths.yml`** and evaluated by the `changes` job using `dorny/paths-filter`. Studio composition tests cover changes to the referenced standalone editors and tooling plugins. Changes to shared Studio code or test infrastructure select all eight editor suites; standalone editor changes select their affected suite(s). Changes outside Studio tooling, such as engine/runtime code, build configuration, CI configuration, or demo asset fixtures, do **not** trigger this Windows test job on ordinary PRs or `master` pushes; the nightly full suite catches cross-project regressions.

Newly added test suites or cross-project dependencies must be reflected in the filter file and the selector in `ci-master.yml`.

**Full integration coverage** runs nightly at 2:15 AM Eastern, through manual dispatch, and for a tagged release before packaging. Those modes run all three demo test projects **plus the two browser demo publishes and Spot icon check**, all eight Windows suites, Blazor consumer validation, and changelog integration tests, even if no matching paths changed. Slider's tests are isolated from core tests and run only when Slider files or tests change, or during full nightly/manual/release validation. The standalone weekly changelog workflow still validates changelog generation before writing generated files.

The Linux build/test job and Windows editor-test job are separate CI jobs. The Linux job's broad sequence is:

```text
Restore workloads and dependencies
  ↓
Verify whitespace and style
  ↓
Build (Release)
  ↓
Gondwana.Tests
  ↓
Browser helper tests
```

**Ordinary PR CI and pushes to `master` do not build or upload the full release binary bundle.** The conditional Blazor consumer test packs selected NuGet dependencies as disposable test fixtures, but complete release packaging and `Gondwana-binaries` validation are reserved for the separate daily packaging workflow and tagged releases.

---

# Package validation — `package-binaries.yml`

File:

```text
.github/workflows/package-binaries.yml
```

This workflow owns NuGet/package creation and full Windows release-bundle validation, so those expensive steps do not run on every pull request.

## Schedule and invocation

The workflow runs on a **daily schedule at 12:30 PM America/New_York time**, and supports manual execution through **Actions → Package binaries → Run workflow**.

It is also reusable through `workflow_call` and is called by `release.yml` when a `v*` tag is pushed.

Scheduled runs validate current `master`; manually dispatched runs validate the selected ref, and release invocations validate the tagged source.

## What packaging validates

The job:

1. checks out the source with full history and sets up the SDK pinned by `global.json` (.NET 10)
2. restores workloads and dependencies
3. builds the solution in Release configuration
4. runs `dotnet pack --no-build` to create NuGet packages in `nupkgs/`
5. publishes selected engine libraries, Windows tooling (including Studio and the standalones), and demos
6. stages the expected release directory layout
7. runs `Test-WindowsToolingBundle.ps1` against the staged tooling
8. creates `Gondwana-binaries.zip`

This checks **package generation and the distributable bundle**, not just compilation.

## Artifacts and release reuse

Scheduled and manually dispatched validation runs **do not upload persistent binaries or NuGet artifacts**. They validate that the packaging process completes.

When called from `release.yml`, the workflow receives `upload_release_artifacts: true` and uploads:

- `Gondwana-binaries` — the validated ZIP
- `Gondwana-nupkgs` — the validated NuGet packages

The release publication job then downloads and publishes those outputs. It does **not** rebuild the binaries or packages a second time.

A packaging regression may therefore be detected after a PR merges to `master`, rather than during PR validation. However, a tagged release cannot proceed to publication unless the same packaging validation succeeds.

---

# Changelog maintenance — `changelog-weekly.yml`

File:

```text
.github/workflows/changelog-weekly.yml
```

This workflow replaced the older `changelog-master.yml` design.

The important architectural change is that Gondwana no longer regenerates `[Unreleased]` and opens a changelog PR after every qualifying push to `master`.

Instead, changelogs are refreshed **in a scheduled batch**.

---

## Schedule and manual execution

The workflow runs:

```text
Monday 03:00 UTC
```

which is Sunday night in US Eastern time:

- 11:00 PM during EDT
- 10:00 PM during EST

It can also be started manually with:

```text
Actions → Changelog (weekly) → Run workflow
```

The schedule intentionally keeps normal development commits free from a second automated changelog PR after nearly every merge.

---

## What the weekly job does

The workflow:

1. verifies that `CHANGELOG_PUSH_TOKEN` is available
2. checks out current `master` with full history
3. records the starting `master` SHA
4. installs `git-cliff`
5. runs `Test-ChangelogConfiguration.ps1`
6. runs `Generate-Root-Changelog.ps1`
7. runs `Generate-Project-Changelogs.ps1`
8. stages only `CHANGELOG.md` files
9. fails if generation changed any other file
10. exits cleanly if the changelogs are already current
11. commits the refresh
12. verifies that `master` has not moved
13. pushes the commit directly to `master` with a force-with-lease guard

The generated commit is:

```text
docs: refresh unreleased changelogs [skip release notes]
```

---

## Why the workflow pushes directly to `master`

This is intentionally different from the former automation-PR design.

The weekly refresh is deterministic generated maintenance, and batching it once per week makes a dedicated PR less useful than it was when changelogs were regenerated continuously.

The workflow still protects against clobbering newer work.

Before pushing, it fetches `master` and confirms that the remote SHA still equals the SHA recorded at the beginning of the run.

The final push also uses:

```text
--force-with-lease
```

against that exact starting SHA.

So the contract is:

```text
record master SHA
      ↓
generate changelogs
      ↓
master unchanged?
   ├── no  → fail; rerun later
   └── yes → lease-protected push
```

A PR merge or other direct update that moves `master` during generation therefore causes a visible failure instead of an overwrite.

---

## Changelog configuration validation

Before touching the real changelogs, the weekly workflow runs:

```powershell
./Tooling/scripts/Test-ChangelogConfiguration.ps1
```

The test suite creates temporary Git history and exercises changelog behavior in isolation.

It checks contracts such as:

- root and project selection behavior
- missing-file bootstrap
- preview safety
- idempotent repeated refreshes
- tagged generation
- preservation of released history
- excluded-only root no-ops
- project configuration combinations

This keeps the scheduled write path behind a validation step.

---

## Project selection

The authoritative project metadata lives in:

```text
Tooling/scripts/Changelog-ProjectGroups.ps1
```

Each configured area independently declares:

```text
GenerateChangelog
IncludeInRootChangelog
```

That allows all four logical combinations.

For example:

- engine projects can have both a project changelog and root entry
- demos can have project changelogs without appearing in the root changelog
- repository/build areas can appear only in the root changelog
- omitted areas can generate neither

This is the central place to update when a new deployable project should participate in changelog generation.

---

## Changelog exclusions

`cliff.toml` contains explicit parser rules to keep automation noise out of generated changelogs.

Among other exclusions, it skips:

```text
docs(wiki):
changelog
[skip release notes]
docs: update changelog
```

That means Wiki-sync automation and the scheduled changelog-refresh commit do not recursively become changelog entries.

---

## Concurrency

The weekly workflow uses:

```text
changelog-weekly-master
```

with:

```text
cancel-in-progress: false
```

A manually started run and the scheduled run therefore do not update `master` concurrently.

---

## No-change behavior

If generation produces no staged changelog changes, the workflow reports that the changelogs are current and exits without creating a commit.

There is no automation branch or changelog PR to clean up.

---

# Wiki synchronization — `wiki-sync.yml`

Files and supporting code:

```text
.github/workflows/wiki-sync.yml
docs/wiki/
Tooling/scripts/wiki-sync/
```

Gondwana keeps its GitHub Wiki mirrored into the main repository under:

```text
docs/wiki
```

Both are supported editing surfaces.

You can:

- edit an article in the repository and merge it to `master`
- edit an article directly through GitHub's Wiki UI

The synchronization workflow keeps the two sides aligned without making either one permanently read-only.

The repository-only file:

```text
docs/wiki/README.md
```

documents the synchronization machinery itself and is deliberately excluded from publication to the Wiki.

---

## Day-to-day: repository → Wiki

A push to `master` that changes:

```text
docs/wiki/**
```

triggers `wiki-sync.yml`, except when the only relevant file is:

```text
docs/wiki/README.md
```

The workflow checks out the synchronization code from trusted `master`, runs its unit tests, then performs:

```text
repo-to-wiki
```

The comparison is content-aware. If the Wiki already represents the same content, there is no unnecessary content commit.

Normal repository edits therefore follow:

```text
branch
  ↓
PR
  ↓
merge to master
  ↓
wiki-sync.yml
  ↓
GitHub Wiki
```

---

## Day-to-day: Wiki → repository

Editing the GitHub Wiki produces a GitHub `gollum` event.

That triggers the same `wiki-sync.yml`, but in the opposite direction:

```text
wiki-to-repo
```

A Wiki import **never pushes directly to `master`**.

Instead, the sync machinery uses the stable branch:

```text
automation/wiki-sync
```

and creates or updates a pull request against `master`.

Automated Wiki-import PR titles begin with:

```text
docs(wiki):
```

The workflow requests auto-merge through GitHub's API, but normal repository rules remain authoritative. Required checks, branch protection, and required human review are not bypassed.

---

## Why Wiki imports use a PR

The Wiki UI is an external editing surface relative to the main source repository.

Importing through a PR gives the repository a reviewable boundary:

```text
Wiki edit
   ↓
gollum
   ↓
three-way comparison
   ↓
automation/wiki-sync
   ↓
docs(wiki): ... PR
   ↓
normal repository checks/review
   ↓
master
```

This is intentionally more conservative than silently copying Wiki state into `master`.

---

## Conflict behavior

The synchronizer uses whole-file three-way comparisons based on the last acknowledged state.

Its purpose is to preserve unrelated one-sided edits while refusing ambiguous two-sided edits.

Cases that fail visibly include:

- the same article independently changed on both sides
- delete/edit conflicts
- divergent Wiki history
- merge conflicts between the automation branch and current `master`
- concurrent remote changes detected while a push is in progress

There is no silent last-writer-wins policy.

Binary Wiki assets receive the same protection.

A conflict can therefore be conservative: two independent edits to different parts of the same Markdown file still count as competing whole-file edits.

---

## Checkpoints and source anchors

Synchronization state is recorded under:

```text
Tooling/scripts/wiki-sync/
```

including the imported Wiki revision.

Automated Wiki publication commits also record a source master SHA.

Together, those anchors let the script determine what changed on each side since the last common acknowledged state.

The checkpoint is intentionally outside `docs/**` so Wiki-import PRs are not skipped by CI's documentation-only path filter.

---

## Manual synchronization

`wiki-sync.yml` also supports `workflow_dispatch`.

Use:

```text
Actions → Wiki sync → Run workflow
```

and choose one of:

| Direction | Authoritative source | Destination |
|---|---|---|
| `repo-to-wiki` | current `master` `docs/wiki` | GitHub Wiki |
| `wiki-to-repo` | current GitHub Wiki | automation branch / PR |

Manual runs are **authoritative recovery operations**. They may replace destination content, including deletions, while still excluding the repository-only `docs/wiki/README.md`.

Use them when you intentionally know which side should win.

The `wiki-to-repo` manual direction still uses the protected PR path; it does not bypass `master`.

---

## Loop prevention

The sync system compares actual content rather than relying on token-based event suppression.

Repeated equivalent events become no-ops.

This matters because a successful import eventually creates a `master` change under `docs/wiki`, which can in turn trigger the repository-to-Wiki direction.

The content comparison recognizes that the destination is already current and stops the loop naturally.

---

## Concurrency

The day-to-day and weekly Wiki workflows share:

```text
wiki-sync-master
```

with in-progress work preserved rather than cancelled.

Runs read current heads and perform complete comparisons, so a later run can cover coalesced events without depending only on the original event's changed-file list.

---

# Weekly Wiki reconciliation — `wiki-reconcile-weekly.yml`

File:

```text
.github/workflows/wiki-reconcile-weekly.yml
```

Normal Wiki synchronization is **event-driven**.

The weekly workflow exists only as a safety net for events or runs that did not complete cleanly.

It runs:

```text
Monday 04:17 UTC
```

and can also be started manually.

The time is intentionally distinct from the Monday 03:00 UTC changelog refresh.

---

## What reconciliation does

The weekly job:

1. checks out trusted synchronization code from `master`
2. runs the Wiki synchronization unit tests
3. performs `wiki-to-repo`
4. performs `repo-to-wiki`

Import happens first so an unacknowledged Wiki edit gets its normal shared PR before repository publication is retried.

The workflow compares complete trees rather than relying on a prior event payload.

It can therefore recover from cases such as:

- a missed `gollum` event
- a failed or interrupted day-to-day sync
- a deletion that was not propagated
- rename edge cases
- temporary drift between the Wiki and `docs/wiki`

A rename can safely degrade to deletion plus addition.

If the trees are already equivalent, the weekly job does not invent work.

If both sides changed ambiguously, it fails rather than picking a winner.

So the intended relationship is:

```text
day-to-day events = normal synchronization
weekly reconcile  = recovery safety net
```

---

# API documentation — `docs.yml`

File:

```text
.github/workflows/docs.yml
```

The standalone docs workflow publishes **development API documentation** from `master`.

It can be started manually and also runs automatically when relevant API-affecting source or documentation infrastructure changes.

The path filter includes relevant:

- `.cs`
- `.csproj`
- `.props`
- `.targets`
- version configuration
- Doxygen configuration
- API-doc tooling

while excluding areas such as demos, tests, and unrelated tooling.

This is intentionally different from ordinary Wiki prose: editing `docs/wiki` does not require rebuilding Doxygen output.

---

## Development documentation

The workflow uses Nerdbank.GitVersioning to determine the current package version, validates the API-doc publisher, generates Doxygen output, and publishes it as:

```text
/api/latest/
```

The displayed version identifies it as development documentation from `master`.

The workflow then requests a GitHub Pages build.

---

## Stable release documentation

Stable API documentation is published by the tag-driven release workflow rather than `docs.yml`.

For a stable tag:

```text
vX.Y.Z
```

the release workflow publishes an immutable version under:

```text
/api/vX.Y.Z/
```

and updates the stable entry point:

```text
/api/
```

This produces two distinct tracks:

```text
/api/          → latest stable release
/api/latest/   → development master
/api/vX.Y.Z/   → immutable tagged release
```

Development publishing and release publishing share the concurrency group:

```text
api-docs-publication
```

so they do not update the Pages branch concurrently.

---

# PR labels — `labeler.yml`

There are two files called `labeler.yml`, and they have different jobs:

```text
.github/workflows/labeler.yml
.github/labeler.yml
```

The workflow file is executable automation.

The configuration file maps changed paths to labels.

Conceptually:

```mermaid
flowchart LR
    PR[Pull request changes] --> WF[workflows/labeler.yml]
    WF --> ACTION[actions/labeler]
    CONFIG[.github/labeler.yml] --> ACTION
    ACTION --> LABELS[PR labels]
```

---

## Current label behavior

Path rules cover areas including:

- Gondwana core
- Widgets
- Avalonia
- Blazor
- WinForms
- hosting
- input
- video
- CLI and templates
- MCP, Assets, and external Importers
- Studio Core, Studio WinForms, and Studio plugins (grouped as `gondwana-studio`)
- Tilesheets, Animations, Audio, Scenes, Sprites, and Scene Viewer standalone tools
- shared WinForms tooling
- tooling (the umbrella label)
- demos
- documentation
- repository chores

Dedicated tooling labels include `gondwana-importers`, `gondwana-mcp`,
`gondwana-assets`, `gondwana-studio`, `gondwana-tilesheets-editor`,
`gondwana-animations-editor`, `gondwana-audio-editor`,
`gondwana-scenes-editor`, `gondwana-sprites-editor`,
`gondwana-scene-viewer`, and `gondwana-tooling-shared`.
Matching component tests under `Testing/` receive the same project labels,
in addition to the existing `testing` label.

There are also broad category labels for:

```text
audio
testing
```

Audio matching is designed to cover current and future `Gondwana.Audio*` projects.

Testing matching covers the current `Testing/**` tree and future `Gondwana.Testing*` projects.

Generated changelogs are explicitly excluded from the path rules:

```text
!**/CHANGELOG.md
```

so a project does not receive a functional label merely because its generated changelog changed.

Multiple labels are intentional. A Templates change, for example, may receive both a template-specific label and the broader tooling label. An Importers change similarly receives `gondwana-importers` and `tooling`.

The Label PR workflow uses `pull_request_target` and reads the repository's
base-branch label configuration. Its token has `pull-requests: write` to apply
labels and `issues: write` so the labeler can create a missing project label on
its first match. `sync-labels: false` keeps user-assigned labels intact.
The `edited` event also allows an existing PR to be relabeled after the
configuration has merged to `master`. Rules on an unmerged branch are **not**
used by that branch's own `pull_request_target` run.

---

# PR title and description formatting

File:

```text
.github/workflows/format-pr-title.yml
```

This workflow provides Gondwana's AI-assisted PR metadata automation using GitHub Copilot CLI.

It listens to `pull_request_target` events, but only runs when the pull request:

- targets `master`
- originates from the same Gondwana repository

The same-repository restriction is important because `pull_request_target` runs with base-repository permissions.

Fork-provided content is therefore excluded from this automation.

---

## Conventional titles

The workflow recognizes titles shaped like:

```text
type(scope): description
```

with conventional types such as:

```text
feat
fix
perf
refactor
docs
test
build
ci
chore
revert
```

A breaking change may use:

```text
type(scope)!: description
```

If the existing PR title is already conventional, the workflow leaves it alone.

That means Wiki documentation PR titles such as:

```text
docs(wiki): update synchronization documentation
```

are already in the preferred form and do not need AI rewriting.

---

## Copilot context and safeguards

Copilot receives limited branch context:

- capped commit messages
- capped `git diff --stat` output

The returned title is validated deterministically for type, scope shape, casing, length, and punctuation.

If Copilot fails or returns an invalid title, the workflow attempts to use an existing conventional commit message.

If that also fails, it uses a safe fallback.

The workflow can similarly populate an empty PR description with a concise bullet summary, but it does not overwrite a human-written body.

AI therefore assists the metadata process; deterministic code decides whether its output is acceptable.

---

# Repository mirrors

Gondwana keeps GitHub as the canonical repository while maintaining read-only mirrors for availability and discoverability.

Current workflows include:

```text
.github/workflows/mirror_bitbucket.yml
.github/workflows/mirror_codeberg.yml
.github/workflows/mirror-gitlab.yml
.github/workflows/mirror-sourceforge.yml
```

The mirror workflows run for relevant updates to `master` and tags, and they can also be dispatched manually.

They push canonical GitHub history outward; development does not flow back from the mirrors into GitHub.

The intended model is:

```text
GitHub master/tags
       ↓
read-only mirrors
├── Bitbucket
├── Codeberg
├── GitLab
└── SourceForge
```

Mirror credentials are stored as repository secrets rather than committed into workflow files.

When changing mirror automation, preserve the rule that GitHub remains canonical.

---

# Releases — `release.yml`

File:

```text
.github/workflows/release.yml
```

The release workflow turns a Gondwana version tag into a published release.

It runs when GitHub receives a tag matching:

```text
v*
```

A tag is therefore an executable release event, not merely a label.

---

## Release flow

The tag workflow performs preflight validation (including matching the tag to the Nerdbank.GitVersioning package version and extracting release notes), invokes the **full reusable CI suite for the tagged commit**, invokes the reusable packaging workflow only after CI passes, and only then publishes.

```mermaid
flowchart TD
    TAG[Push v* tag] --> PREFLIGHT[Validate version and release notes]
    PREFLIGHT --> CI[Call full ci-master.yml suite for tag]
    CI --> PKG[Call package-binaries.yml]
    PKG --> BUNDLE[Build + Pack + Publish + Stage + Validate + ZIP]
    BUNDLE --> UPLOAD[Upload validated ZIP + NuGet artifacts]
    UPLOAD --> PUB[Release publication job]

    PUB --> BRANCH[Create release/vVERSION branch]
    PUB --> GHREL[GitHub Release with tagged changelog notes]
    PUB --> NUGET[NuGet.org]
    PUB --> GHPKG[GitHub Packages]
    PUB --> CHECK{Stable tag?}
    CHECK -->|Yes| DOXY[Generate stable API docs]
    CHECK -->|No| SKIP[Leave stable API docs unchanged]
    DOXY --> VERSIONED[/api/vX.Y.Z/]
    DOXY --> STABLE[/api/]
```

---

## Release branch

After preflight, full CI validation, and packaging succeed, the release publication job creates or overwrites:

```text
release/v<version>
```

pointing at the tagged release commit.

The immutable tag remains the actual release identity; the release branch provides a convenient named branch for that release state.

---

## Build, packages, and binaries

Only after the full CI suite passes does the release call `package-binaries.yml` on the tagged source. That reusable job restores, builds, packs, publishes, stages, and validates the release outputs **before** uploading artifacts.

The release publication job downloads `Gondwana-nupkgs` and `Gondwana-binaries` from that same workflow run. It does not rely on any previous PR CI or scheduled validation run, and does not rebuild the distributable outputs.

Packable projects are written under `nupkgs/` in the packaging job. The validated ZIP is renamed for publication as:

```text
Gondwana-<version>-binaries.zip
```

and attached to the GitHub Release.

---

## Release notes come from `CHANGELOG.md`

The tag-driven release workflow does **not** use GitHub's generated release-note body as its source of truth.

Instead, it extracts the newest released section from:

```text
CHANGELOG.md
```

into:

```text
RELEASE_NOTES.md
```

and supplies that file to the GitHub Release action.

If a usable release section cannot be extracted, the release fails.

During normal development, the weekly workflow keeps `[Unreleased]` reasonably current. All prerelease changelog sections (`-alpha`, `-beta`, `-rc`) are temporary and regenerated from the preceding stable tag when releasing a new prerelease or stable version.

When `release.ps1` performs a release, it runs the changelog generators with the resolved tag so the current derived section becomes the versioned release section **before the tag is created**.

The tagged commit therefore contains the release notes that `release.yml` will publish.

---

## NuGet.org

Generated `.nupkg` files, including alpha/beta/RC packages, are pushed to NuGet.org using:

```text
NUGET_API_KEY
```

with duplicate versions skipped. Prereleases are excluded from NuGet's default stable selection, but can be installed with an explicit version. The local release script blocks reusing an existing tag, because an already published package version cannot be overwritten.

---

## GitHub Packages

The workflow also attempts to publish packages to GitHub Packages using:

```text
GITHUB_TOKEN
```

GitHub Packages publication is treated as best effort: failures produce warnings rather than invalidating the entire release.

---

## Prerelease metadata and templates

A tag such as `v2.6.2-beta.1` produces a GitHub Release marked **prerelease**, without becoming the latest stable release. The workflow appends exact-version installation commands to its release notes. For any SemVer prerelease (alpha, beta, RC, preview, etc.), `package-binaries.yml` invokes `Prepare-PrereleaseTemplates.ps1` using the NBGV package version: in the disposable checkout, it pins only `Gondwana.*` references in the three templates, leaving third-party packages alone. Stable templates continue to use `2.*`. Release-version validation and prerelease-to-stable changelog transition tests protect this flow in CI.

The local orchestrator refuses to replace any existing local or remote tag. Publishing a later beta requires a new SemVer version, such as `2.6.2-beta.2`.

See [[How to Release Gondwana]] for the operator checklist.

## Stable API docs during release

For a stable semantic-version tag matching:

```text
vX.Y.Z
```

the release workflow validates the API publisher, generates Doxygen output, publishes the immutable versioned documentation, updates the stable `/api/` entry point, and requests a Pages build.

Only proper stable `vX.Y.Z` tags publish the stable API-doc track. A prerelease skips this job (rather than failing it), leaving the latest stable docs and version selector untouched.

---

# Release-note configuration

File:

```text
.github/release.yml
```

Do not confuse this with:

```text
.github/workflows/release.yml
```

The workflow file is the executable release pipeline.

`.github/release.yml` is GitHub's configuration for automatically generated release-note categories.

Current categories include:

- Breaking Changes
- New Features
- Fixes
- Gondwana (Core)
- Gondwana.Widgets
- Gondwana.Avalonia
- Gondwana.Blazor
- Gondwana.WinForms
- Audio
- Gondwana.Hosting
- Gondwana.Input.SDL2
- Gondwana.Video
- Testing
- Templates
- Tooling
- Demos
- Other Changes

Templates are deliberately categorized before Tooling because template PRs may also receive the broader tooling label.

The configuration excludes release-note noise associated with labels such as:

```text
documentation
docs
chore
ignore-for-release
```

and excludes PRs authored by:

```text
github-actions[bot]
```

Wiki documentation PRs receive normal documentation handling and are additionally excluded from `git-cliff` changelog generation by the `docs(wiki):` parser rule.

---

## Generated GitHub notes versus actual release notes

`.github/release.yml` remains useful GitHub metadata configuration, but the tag-driven Gondwana release currently supplies:

```text
RELEASE_NOTES.md
```

extracted from the repository changelog.

So for an actual automated Gondwana release:

```text
CHANGELOG.md
    ↓
RELEASE_NOTES.md
    ↓
GitHub Release body
```

The root changelog is the source of truth.

---

# Secrets and permissions

Repository automation sometimes needs credentials, but secret values should never appear in source control.

Each workflow should request only the permissions it actually needs.

---

## `GITHUB_TOKEN`

GitHub automatically provides:

```text
GITHUB_TOKEN
```

to workflow runs.

It is used for ordinary repository-scoped operations where its event behavior and permissions are sufficient, including examples such as:

- labels and PR metadata
- GitHub Releases
- GitHub Packages
- Pages build requests

A workflow-generated push made with the default token generally does not start a new chain of workflows. That behavior is one reason some Gondwana automation uses dedicated tokens when downstream workflow triggering is part of the design.

---

## `CHANGELOG_PUSH_TOKEN`

The weekly changelog workflow requires:

```text
CHANGELOG_PUSH_TOKEN
```

It must be an App token or fine-grained PAT with appropriate repository Contents read/write access.

The dedicated credential is important because the direct changelog push to `master` is intended to behave like a normal repository update and allow downstream automation to observe it.

The workflow fails early with a clear error if the secret is absent.

---

## `WIKI_SYNC_TOKEN`

Wiki synchronization uses:

```text
WIKI_SYNC_TOKEN
```

for authenticated Wiki Git access and repository branch/PR operations.

It requires working Wiki write access plus repository Contents and Pull requests read/write capability.

Credentials are passed through the environment and Git askpass rather than embedded in remote URLs or printed diagnostics.

---

## `NUGET_API_KEY`

Publishing to NuGet.org requires:

```text
NUGET_API_KEY
```

The value is managed in repository settings and is referenced only as a secret from the workflow.

---

## Mirror credentials

Each repository-mirror workflow uses provider-specific authentication secrets.

Keep those credentials isolated to the workflow that needs them and never place private keys, tokens, or known-host material directly into the repository.

---

## Copilot permissions

The PR-formatting workflow requests:

```text
copilot-requests: write
```

because it invokes GitHub Copilot CLI.

That permission is isolated to the workflow that uses it.

---

# Where configuration ends and GitHub begins

Not every part of Gondwana's automation exists in source control.

The YAML and scripts describe workflow behavior, but repository settings also matter.

Examples include:

- repository secrets
- GitHub Pages configuration
- branch protection
- Actions permissions
- whether Actions may create pull requests
- auto-merge availability and branch rules
- available labels
- NuGet credentials
- Wiki availability and permissions
- mirror credentials

If the YAML looks correct but an operation still fails, the missing piece may be a GitHub repository setting rather than a source-code bug.

---

# Modifying a workflow

Workflow files should be treated as production infrastructure.

The safest pattern is:

```text
create development branch
        ↓
modify workflow or script
        ↓
push branch
        ↓
inspect PR behavior
        ↓
merge after validation
```

Some write paths only execute from `master`, a schedule, a Wiki event, or a version tag, so a branch cannot perfectly reproduce every production trigger.

Where possible, Gondwana's workflows compensate with deterministic validation:

- changelog refresh runs `Test-ChangelogConfiguration.ps1` before writing
- Wiki sync runs its Python unit tests before synchronizing
- API docs validate the publisher before publication
- AI-generated PR metadata is checked before being written

---

## YAML indentation matters

YAML uses indentation to represent structure.

For example:

```yaml
jobs:
  build:
    runs-on: ubuntu-latest
```

is not equivalent to:

```yaml
jobs:
build:
  runs-on: ubuntu-latest
```

The first describes a `build` job.

The second is structurally wrong for a GitHub Actions workflow.

There are few faster ways to turn sophisticated automation into expensive whitespace.

---

## Pin dependencies deliberately

Workflow dependencies are versioned infrastructure.

Gondwana uses a mixture of release tags and deliberately pinned action revisions.

When changing an action version or pinned commit, review:

- the action's release notes
- Node/runtime requirements
- permission changes
- supply-chain implications
- whether output or behavior changed

Infrastructure should be boring.

Boring infrastructure is usually infrastructure that works.

---

# Troubleshooting

When a workflow fails, start in GitHub's **Actions** tab.

Follow:

```text
workflow
   ↓
job
   ↓
step
   ↓
log output
```

The useful error is usually near the end of the first failed step.

---

## CI failures

For restore/build failures, try reproducing locally with the same major options used by CI:

```text
Release
EnableWindowsTargeting=true
```

For unit-test failures, compilation succeeded but behavior no longer satisfies a tested contract.

For browser-presentation failures, inspect the Node test output separately from the .NET test output.

The regular CI build job does not perform full release packaging; the conditional Blazor consumer job packs selected dependencies to verify an isolated NuGet consumer. Check the **Package binaries** workflow for release bundle validation failures.

---

## Packaging validation failures

For `package-binaries.yml`, check the first failing restore, build, pack, publish, staging, or `Test-WindowsToolingBundle.ps1` step. Scheduled runs verify `master` without storing artifacts; tagged-release runs upload the validated ZIP and NuGet packages for publication.

A failed scheduled run does not undo an already-merged PR. A failed packaging job during a tagged release blocks the dependent release publication job.

---

## Permission failures

Errors such as:

```text
403
Resource not accessible by integration
permission denied
```

usually point to one of:

- workflow `permissions:`
- repository Actions settings
- token scopes
- branch rules
- Pages/Wiki/provider permissions

---

## Changelog automation failures

For `changelog-weekly.yml`, common failure categories are:

- `CHANGELOG_PUSH_TOKEN` is missing or under-scoped
- changelog configuration tests failed
- `git-cliff` installation or generation failed
- a generator modified a non-`CHANGELOG.md` file
- `master` moved while generation was running
- the lease-protected push was rejected

If `master` moved, the intended recovery is simply to rerun the workflow against the new head.

Do not bypass the lease check.

---

## Wiki synchronization failures

For `wiki-sync.yml` or `wiki-reconcile-weekly.yml`, check for:

- missing or under-scoped `WIKI_SYNC_TOKEN`
- synchronization unit-test failures
- same-file edits on both sides
- delete/edit conflicts
- a merge conflict on `automation/wiki-sync`
- rewritten/divergent Wiki history
- concurrent remote changes during publication
- branch protection or required checks preventing the import PR from merging

For an actual content conflict, decide which version should survive.

Then either resolve the automation PR normally or use a manual authoritative sync direction when appropriate.

The weekly reconciliation job should not be used as a conflict resolver; it intentionally follows the same conservative comparison rules.

---

## API documentation failures

Check:

- NBGV version detection
- Doxygen installation
- API publisher unit tests
- Doxygen generation
- `gh-pages` write permission
- Pages build permission
- concurrency with another API publication run

---

## NuGet publication failures

Check:

- whether `NUGET_API_KEY` exists
- whether it has expired
- whether the package version already exists
- whether the package ID is owned by the associated NuGet account

---

## GitHub Packages failures

The release workflow intentionally treats GitHub Packages uploads as non-fatal.

A warning there does not automatically mean the GitHub Release or NuGet.org publication failed.

---

## Copilot PR automation failures

The PR formatting workflow contains deterministic fallback behavior.

Check whether it:

1. obtained branch context
2. invoked Copilot CLI successfully
3. rejected the generated result during validation
4. selected a conventional-commit fallback
5. ultimately used the generic fallback

AI assists the workflow; it is not trusted as the validator.

---

## Mirror failures

Check:

- provider-specific authentication secrets
- SSH known-host configuration where applicable
- whether the provider is reachable
- whether the canonical GitHub ref still exists
- whether a provider rejected a force/prune operation

Fix mirror automation on GitHub; do not make the mirror authoritative to work around a synchronization problem.

---

# Mental model

The simplest reference table is:

| Concern | Source |
|---|---|
| Does Gondwana build and test? | `.github/workflows/ci-master.yml` (suite selection in `.github/ci-paths.yml`) |
| Can the NuGet packages and Windows release bundle be produced? | `.github/workflows/package-binaries.yml` |
| Are `[Unreleased]` changelogs current? | `.github/workflows/changelog-weekly.yml` |
| Do normal Wiki edits sync both ways? | `.github/workflows/wiki-sync.yml` |
| Is Wiki/repository drift reconciled? | `.github/workflows/wiki-reconcile-weekly.yml` |
| Are development API docs current? | `.github/workflows/docs.yml` |
| What labels should a PR receive? | `.github/workflows/labeler.yml` + `.github/labeler.yml` |
| Should PR metadata be normalized? | `.github/workflows/format-pr-title.yml` |
| Are secondary Git hosts mirrored? | `.github/workflows/mirror-*.yml` and `mirror_*.yml` |
| What happens when a version tag is pushed? | `.github/workflows/release.yml` |
| How would GitHub categorize generated release notes? | `.github/release.yml` |

Or, more compactly:

```text
Pull Request
├── label it
├── normalize metadata when needed
└── build + selective integration tests for normal code changes

Nightly at 2:15 AM Eastern
└── full CI suite (including demo tests, Blazor consumer + all WinForms editors)

master
├── build + test normal code changes
├── publish relevant development API docs
├── publish docs/wiki changes to the GitHub Wiki
└── mirror canonical history outward

Daily at 12:30 PM Eastern
└── validate NuGet packages and Windows release bundle
    └── no uploaded artifacts on scheduled runs

GitHub Wiki edit
└── import through automation/wiki-sync PR
      └── normal checks/review
            └── master

Sunday night / Monday UTC
├── 03:00 UTC → refresh [Unreleased] changelogs
│                └── guarded direct push to master
└── 04:17 UTC → reconcile Wiki drift

v* tag
├── mirror tag outward
└── validate version and release notes
    └── run full CI suite for tagged commit
        └── run reusable package-binaries.yml
            └── publish validated artifacts
            ├── create GitHub Release
            ├── publish NuGet packages
            ├── publish GitHub Packages
            └── publish stable/versioned API docs
```

The changelog path between development and release is:

```text
commits on master
      ↓
weekly [Unreleased] refresh
      ↓
release.ps1
      ↓
versioned changelog section
      ↓
v* tag
      ↓
release.yml
```

The Wiki path is:

```text
repository article ──merge──> master ──event──> GitHub Wiki
                                              ↑
GitHub Wiki edit ──gollum──> automation PR ───┘
```

These files are not part of the Gondwana engine runtime.

They are the machinery around the engine that keeps builds repeatable, pull requests organized, changelogs current, documentation synchronized, API references published, mirrors current, and releases reproducible.
