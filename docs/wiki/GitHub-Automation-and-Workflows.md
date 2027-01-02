Start with the event that prompted your question. A passing CI run confirms that the code compiled and the selected tests passed. **Package binaries** checks whether the Windows bundle contains the expected applications, assets, and runtimes.

The [workflow directory](https://github.com/Isthimius/Gondwana/tree/master/.github/workflows) contains the jobs GitHub runs. Three files one level above it control [CI suite selection](https://github.com/Isthimius/Gondwana/blob/master/.github/ci-paths.yml), [PR labels](https://github.com/Isthimius/Gondwana/blob/master/.github/labeler.yml), and [generated release-note categories](https://github.com/Isthimius/Gondwana/blob/master/.github/release.yml). The [workflow index](#workflow-index) links each task to its source.

---

## Contents

- [Workflow overview](#workflow-overview)
- [Scheduled runs](#scheduled-runs)
- [CI — ci-master.yml](#ci--ci-masteryml)
- [Package validation — package-binaries.yml](#package-validation--package-binariesyml)
- [Windows installer](#windows-installer)
- [Changelog maintenance — changelog-weekly.yml](#changelog-maintenance--changelog-weeklyyml)
- [Wiki synchronization — wiki-sync.yml](#wiki-synchronization--wiki-syncyml)
- [Weekly Wiki reconciliation — wiki-reconcile-weekly.yml](#weekly-wiki-reconciliation--wiki-reconcile-weeklyyml)
- [API documentation — docs.yml](#api-documentation--docsyml)
- [PlantUML Wiki diagrams](#plantuml-wiki-diagrams)
- [Project portal](#project-portal)
- [Repository health](#repository-health)
- [PR labels — labeler.yml](#pr-labels--labeleryml)
- [PR title and description formatting](#pr-title-and-description-formatting)
- [Repository mirrors](#repository-mirrors)
- [Releases — release.yml](#releases--releaseyml)
- [Release-note configuration](#release-note-configuration)
- [Secrets and permissions](#secrets-and-permissions)
- [Where configuration ends and GitHub begins](#where-configuration-ends-and-github-begins)
- [Modifying a workflow](#modifying-a-workflow)
- [Troubleshooting](#troubleshooting)
- [Workflow index](#workflow-index)

---

# Workflow overview

For a PR targeting `master`, GitHub evaluates each workflow independently. A single change can select several checks. For example, changing the bundle validator selects both CI and packaging. Editing only a Wiki article skips both.

```mermaid
flowchart TD
    PR["Pull request to master"] --> META["Label and format PR"]
    PR --> FILES["Changed paths"]
    FILES -->|Code or build inputs| CI["Build and selected tests"]
    FILES -->|Packaging workflow or scripts| PKG["Validate bundle and create ZIP"]
    FILES -->|Portal or health inputs| SITE["Validate affected site"]
```

A branch push can also regenerate [PlantUML diagrams](#plantuml-wiki-diagrams) before the PR merges. On `master`, matching changes publish the Wiki, development API docs, portal, or health dashboard. The mirrors follow `master` and tags. A [release tag](#release-flow) starts its own full validation and publication sequence.

## Scheduled runs

| Workflow | Scheduled time | What to expect |
|---|---|---|
| [Package binaries](#package-validation--package-binariesyml) | Daily at **12:30 AM Eastern** | Validate packages and the Windows ZIP, then build and test the installer |
| [CI](#ci--ci-masteryml) | Daily at **2:15 AM Eastern** | Run all integration suites regardless of changed paths |
| [Repository health](#repository-health) | Every hour at minute 37 UTC | Refresh the dashboard from Actions data |
| [Changelog](#changelog-maintenance--changelog-weeklyyml) | Monday 03:00 UTC | Refresh `[Unreleased]` entries on `master` |
| [Wiki reconciliation](#weekly-wiki-reconciliation--wiki-reconcile-weeklyyml) | Monday 04:17 UTC | Check for drift between the Wiki and repository |

The daily jobs use `America/New_York` and follow daylight saving time. The weekly jobs stay on UTC. The two daily runs start independently, so a failure in one does not prevent the other from running.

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

This allows Windows-targeted assemblies to be built from Linux. The workflows install the SDK pinned by `global.json` (.NET 10 for Gondwana 2.7.0). The `windows-suite` matrix runs on `windows-latest`. The `winforms-editor-tests` job verifies its results on Ubuntu. The Blazor NuGet consumer job uses `ubuntu-24.04` with the matching .NET 10 `wasm-tools` workload and Playwright/Chromium.

---

## Restore and build

The workflow restores workloads and NuGet dependencies for `Gondwana.sln`, then performs a full Release build. This includes the projects in `Gondwana.Games.sln`. Spot!, Slider and Maze Chase consume published Gondwana NuGet packages even in the full solution. The same CI workflow covers both solutions.

The normal restore includes:

```text
/p:Configuration=Release
```

because some runtime-specific dependencies are resolved differently by configuration.

The build uses the already-restored dependency graph:

```bash
dotnet build Gondwana.sln \
    --configuration Release \
    --no-restore \
    /p:EnableWindowsTargeting=true
```

---

## Formatting and tests

For optional local formatting beyond Roslyn's built-in formatter, contributors can run `./Tooling/scripts/Format-Code.ps1 -All` or target specific C# files with `-Files`. See [Tooling Scripts](Tooling-Scripts#format-codeps1). JetBrains CleanupCode is not a CI dependency or validation step.

CI always checks whitespace and selected style diagnostics, builds the solution in Release configuration, and runs:

- `Testing/Gondwana.Tests/Gondwana.Tests.csproj` core unit tests (excluding game and demo test suites)
- fast Node.js browser-side tests in `Testing/BlazorPresentationTests.mjs` and `Testing/browser-audio.test.mjs`

The **integration jobs are change-aware** for PRs and pushes to `master`:

- `blazor-consumer` checks stable and prerelease template packages, packs engine and host dependencies and installs the CLI and templates in isolation. It creates a Blazor game, adds both desktop hosts, verifies that the shared files stay unchanged, and builds standalone desktop GPU templates. It compares the GAF in each published host and Blazor development copy with the source and checks browser startup in Chromium. The test uses the packaged references as shipped. It runs when a relevant engine, host, audio, CLI, template, CLI asset dependency, or build/test input changes. **Changes confined to game or demo source files do not trigger this consumer job.**
- `windows-suite` uses the Windows planner on PRs and pushes to `master`. Inputs include Studio, assets and importers, the CLI, Windows bundle scripts, the Maze Chase archive, the planner and relevant tests and fixtures. It selects affected suites from Tilesheets, Animations, Audio, Scenes, Sprites, Scene Viewer, Studio, and Importers. The Windows matrix groups the standalone editors, Scenes with Scene Viewer and Importers, Studio composition tests, and all remaining Studio classes on separate runners. Each generates its own `Testing/SelectedWinFormsEditorTests.slnf`. CLI bundle validation runs independently when selected. Changes to the Windows planner or its tests exercise all five jobs. The `winforms-editor-tests` aggregate check verifies the TRX files and combines both Studio partitions for Repository Health.
- `demo-tests` selects the affected suites for Spot!, Slider and Maze Chase under `Games/<game>/Tests/`. The Platformer, Asteroids and Adventure suites remain under `Testing/`. A change to `Gondwana.Games.sln` or `Games/GondwanaPackages.props` selects all three game suites. Changes to `Games/Spot/Shared/Spot.Assets.targets` or `Games/Spot/Shared/assets/gondwana-logo-text.png` select both Spot! and Slider because the two games share those files.
- `changelog-tests` runs for changes affecting changelog scripts, release preparation, and related CI/release configuration.

The `changes` job evaluates `.github/ci-paths.yml` using `dorny/paths-filter`. Shared Studio changes can select all eight suites. When adding a suite, update the filters and the Windows test planner in `.github/scripts/winforms.py` together.

**Full runs** include all six game and demo test projects, all eight Windows suites, Studio CLI validation, the Blazor consumer, and changelog integration tests. They publish the Blazor hosts for Slider, Asteroids, Adventure and Spot! The Spot! check compares the published startup icon with its shared source. Full runs also clean, build and publish Maze Chase for WinForms, Avalonia and Blazor. They compare the source and published `assets/mazechase.gaf` against the original archive, checking under `wwwroot` for Blazor. These publish checks run only on nightly, manual and tagged-release paths.

The Linux build job runs separately from the Windows matrix and follows this sequence.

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

The CI workflow leaves release packaging to [Package binaries](#package-validation--package-binariesyml). The Blazor consumer creates disposable NuGet packages for its own test.

---

# Package validation — `package-binaries.yml`

File:

```text
.github/workflows/package-binaries.yml
```

This workflow owns NuGet/package creation and full Windows release-bundle validation, so those expensive steps do not run on every pull request.

## Schedule and invocation

| Trigger | Source and behavior |
|---|---|
| PR targeting `master` | Runs when the PR changes any of the paths below |
| Daily at **12:30 AM Eastern** | Validates current `master` |
| **Actions → Package binaries → Run workflow** | Validates the selected ref |
| `workflow_call` from `release.yml` | Validates the tagged commit after full CI succeeds |

The PR filter matches these paths.

- `.github/workflows/package-binaries.yml`
- `Tooling/Gondwana.Templates/**`
- `Tooling/scripts/Test-TemplatePackageReferences.ps1`
- `Tooling/scripts/Publish-WindowsTooling.ps1`
- `Tooling/scripts/Test-WindowsToolingBundle.ps1`

An editor project change alone does not select packaging. To check its distributable output before merge, dispatch **Package binaries** on the branch.

## What packaging validates

The job:

1. checks out the source with full history and sets up the SDK pinned by `global.json` (.NET 10)
2. restores workloads and dependencies
3. builds `Gondwana.sln` in Release configuration
4. runs `dotnet pack Gondwana.sln --no-build` into `nupkgs/` and verifies all three packaged project templates against the template manifest version
5. publishes the engine libraries and the WinForms hosts for Slider and Spot!, then runs `Publish-WindowsTooling.ps1 -OutputRoot release-assets/Tooling`
6. stages the selected engine DLLs alongside the tooling and keeps the two WinForms games under `Demos/` in the ZIP for compatibility
7. runs `Test-WindowsToolingBundle.ps1 -ToolingRoot release-assets/Tooling`
8. zips the contents of `release-assets/` as `Gondwana-binaries.zip`

The tooling publisher writes directly into the directory that gets validated and zipped. It owns the application list. The validator independently checks the required files. When [adding a deployable project](Adding-a-New-Deployable-Project), update both scripts for a new Windows application. The workflow needs no per-application copy command.

Video illustrates why the distinction matters. The standalone editor ships in `Tooling/Gondwana.Tooling.Studio.Plugin.Video/`. Studio also loads the plugin from `Tooling/Gondwana.Tooling.Studio.WinForms/plugins/Video/`. The validator checks both layouts, including the standalone runtime and the plugin manifest.

This checks **package generation and the distributable bundle**, not just compilation.

## Artifacts and release reuse

PR and manual runs of **Package binaries** finish after ZIP creation. The scheduled run also passes the validated ZIP to the [Windows installer](#windows-installer) workflow for testing.

When called from `release.yml`, the workflow receives `upload_release_artifacts: true` and uploads:

- `Gondwana-binaries` — the validated ZIP
- `Gondwana-nupkgs` — the validated NuGet packages

The release workflow takes the self-contained tools from that ZIP, publishes the framework-dependent tools from the same checkout and verifies matching versions before packaging both in one installer.

A packaging regression may therefore be detected after a PR merges to `master`, rather than during PR validation. However, a tagged release cannot proceed to publication unless the same packaging validation succeeds.

---

# Windows installer

The [Build Windows installer workflow](https://github.com/Isthimius/Gondwana/actions/workflows/windows-installer.yml) runs Inno Setup on Windows. It verifies the compiler download, packages both runtime layouts, then tests runtime selection and switching, hard links, ordinary copies, repair, file associations, preservation of user data and removal.

| Trigger | Result |
|---|---|
| **Run workflow** with a selected branch | Choose unsigned `Gondwana-Studio-Setup` or the test artifact `Gondwana-Studio-Setup-SelfSigned`. Both are available for seven days. |
| PR to `master` changing installer or release automation, the tooling publisher or the bundle validator | Tests an unsigned fixture and a self-signed installer with a disposable key. No Azure login or artifact upload occurs. |
| Nightly **Package binaries** run | Reuses the ZIP from the same run for installation tests. |
| Tagged **Release** run | Reuses the validated release ZIP. The default is unsigned. With `release.ps1 -SigningMode Azure`, the tag annotation selects the protected Azure job. |

The jobs use the same Windows build and install tests. Only the Azure job can request an OIDC token for the `studio-signing` environment. It verifies the expected publisher, Windows trust and timestamp on both Setup and the installed uninstaller. The requested installer job must succeed before any packages are published. See [How to Release Gondwana](How-to-Release-Gondwana).

The [local build instructions](Tooling-Scripts#build-the-windows-installer) cover compiler requirements and output paths. Use a manual workflow run to test a branch without creating a release or publishing NuGet packages.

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

The generators preserve the introduction and published stable sections. A handwritten `Unreleased` heading before the generated releases stops regeneration so the maintainer can move those notes. Treat the generated `# [Unreleased]` section as replaceable. See [[Tooling Scripts]].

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
- games and demos can have project changelogs without appearing in the root changelog
- repository/build areas can appear only in the root changelog
- registered projects with both flags disabled appear in neither changelog

Register new solution projects even when both flags are off. `Test-ChangelogConfiguration.ps1` checks coverage, skips `Testing/` and `Games/*/Tests/`, and accepts the shared Studio libraries as a single root-only group.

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

while excluding areas such as games, demos, tests, and unrelated tooling.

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

# PlantUML Wiki diagrams

[plantuml-wiki-diagrams.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/plantuml-wiki-diagrams.yml) runs on branch pushes that change `Solution Items/documentation/**/*.puml`. It excludes `Solution Items/documentation/old/**`. Editing Markdown or an inline Mermaid diagram alone skips this workflow.

The runner verifies the pinned PlantUML download and calls `Tooling/scripts/plantuml-wiki/render.py` to check syntax and render SVGs into `docs/wiki/diagrams/`.

```mermaid
flowchart TD
    PUSH["PlantUML source push"] --> RENDER["Render and compare SVGs"]
    RENDER -->|No changes| DONE["Pass"]
    RENDER -->|Changed on feature branch| COMMIT["Commit SVGs to that branch"]
    RENDER -->|Changed on master| FAIL["Fail the consistency check"]
    COMMIT --> MERGE["Review and merge the PR"]
    MERGE --> SYNC["Wiki sync publishes the SVGs"]
```

The branch push uses `WIKI_SYNC_TOKEN` so regular PR checks can run on the generated commit. On `master`, a mismatch requires a corrective PR. The check leaves the branch untouched.

---

# Project portal

[project-portal.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/project-portal.yml) maintains the GitHub Pages landing page. Its path filters cover `docs/portal/**`, `docs/logo/gondwana-icon.png`, `Tooling/scripts/project-portal/**`, and the workflow itself.

PRs run the Python publisher tests and Node theme tests. A matching push to `master` or a manual run on `master` checks out current `master`, repeats validation, runs `Tooling/scripts/project-portal/publish.sh`, and requests a Pages build. The publisher stages `index.html` and `portal-assets/` on `gh-pages`. The API and health publishers maintain their own paths.

---

# Repository health

[repository-health.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/repository-health.yml) maintains the dashboard under `/health/`. PRs that touch `docs/health/**`, `Tooling/scripts/repository-health/**`, or the workflow itself run tests and syntax checks.

The publication job runs from `master` on matching pushes, manual dispatch, and the hourly schedule. It also checks the source repository and outcome of monitored `workflow_run` events. These same-repository completions qualify for an earlier refresh.

- Scheduled checks and Release runs
- Push CI on `master`
- Runs ending in `failure`, `timed_out`, `action_required`, or `startup_failure`

A successful PR can therefore appear on the next hourly refresh. A skipped publication job on a completion event is often expected.

```mermaid
flowchart TD
    REFRESH["Scheduled or eligible refresh"] --> READ["Read previous snapshot and Actions data"]
    READ --> COLLECT["Build health snapshot"]
    COLLECT --> PUBLISH["Publish health files to gh-pages"]
    PUBLISH -->|Changed or manual| BUILD["Request Pages build"]
    PUBLISH -->|Notifications enabled| ISSUES["Reconcile public issues"]
```

The publisher checks out trusted `master` and reads Actions metadata and diagnostics. It does not execute the triggering branch or consume its artifacts. After a successful publish job, the optional notification job reads the latest `health/snapshot.json` from `gh-pages`. Set the repository variable `HEALTH_ISSUE_NOTIFICATIONS` to `true` to enable public issue reconciliation. `HEALTH_ISSUE_ASSIGNEE` supplies an optional assignee.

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
- games and demos (the `demo` label)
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

The `testing` label covers `Testing/**`, `Games/*/Tests/**` and future `Gondwana.Testing*` projects.

Generated changelogs are explicitly excluded from the path rules:

```text
!**/CHANGELOG.md
```

so a project does not receive a functional label merely because its generated changelog changed.

Multiple labels are intentional. A Templates change, for example, may receive both a template-specific label and the broader tooling label. An Importers change similarly receives `gondwana-importers` and `tooling`.

The Label PR workflow handles `opened`, `synchronize`, `reopened`, `ready_for_review`, and `edited` events through `pull_request_target`. It reads the repository's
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

The workflow handles `opened`, `reopened`, `synchronize`, and `edited` events through `pull_request_target` for PRs targeting `master`, including forks. It skips titles beginning with `docs: update changelog`.

The first job reads PR metadata through the GitHub API without checking out or executing PR code. It invokes Copilot only for a title that needs formatting or a blank description. A separate job with PR write permission rechecks the live fields before editing. If someone supplied a conventional title or filled in the description while generation was running, the job preserves that field.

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

- first lines of commit messages and their short SHAs
- changed filenames, status, and addition and deletion counts from the GitHub API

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

Each mirror follows pushes to `master`, matching tag pushes, tag deletions, and manual dispatches. The delete handler ignores branch deletions. GitHub remains the source for all four mirrors.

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
    TAG["Push v* tag"] --> PREFLIGHT["Check version and release notes"]
    PREFLIGHT --> CI["Run full CI on the tag"]
    CI --> PKG["Build, validate and upload artifacts"]
    PKG --> INSTALL["Build and test Studio installer"]
    INSTALL --> PUB["Download and verify artifacts"]
    PUB --> BRANCH["Update release branch"]
    BRANCH --> GHREL["Create GitHub Release"]
    GHREL --> NUGET["Publish to NuGet.org"]
    NUGET --> GHPKG["Try GitHub Packages"]
    GHPKG --> CHECK{"Stable tag?"}
    CHECK -->|Yes| DOXY["Publish versioned and stable API docs"]
    CHECK -->|No| SKIP["Keep stable API docs unchanged"]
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

The [Windows installer](#windows-installer) job extracts the tooling from the validated ZIP. The release publication job downloads `Gondwana-nupkgs`, `Gondwana-binaries` and `Gondwana-Studio-Setup` from that same run.

The GitHub Release includes `Gondwana-<version>-binaries.zip` and `Gondwana-Studio-Setup.exe`. The installer keeps the same filename so the [latest stable download](https://github.com/Isthimius/Gondwana/releases/latest/download/Gondwana-Studio-Setup.exe) follows the latest stable release. Each release's notes link to that tag's own downloads, including on prereleases.

---

## Release notes come from `CHANGELOG.md`

The workflow extracts the tagged section of `CHANGELOG.md` into `RELEASE_NOTES.md`. Before publishing, `Add-ReleaseDownloads.ps1` puts links to the installer, portable ZIP and NuGet package above the release notes. GitHub displays the resulting file as the release body.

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

A tag such as `v2.6.2-beta.1` produces a GitHub Release marked **prerelease**, without becoming the latest stable release. The workflow appends exact-version installation commands to its release notes.

For stable and prerelease builds, `Gondwana.Templates.csproj` writes exact Gondwana references such as `[2.7.0]` to intermediate copies of the Shared and host projects for all three templates while packing. The source files and third-party versions stay unchanged. CI runs `Test-TemplatePackageReferences.ps1` on isolated stable and prerelease examples. Packaging runs the same check against the actual archive before publication.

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
- Gondwana.Video and Video.Widgets
- Testing
- Templates
- Tooling
- Games and demos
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

The portal, health, and API publication jobs request `contents: write` and `pages: write`. Health collection additionally requests `actions: read` and `checks: read`. Only the separate health notification job needs `issues: write` for operational issues.

A push made with the default token generally does not start another workflow. The changelog and diagram publishers use dedicated credentials when the resulting commit needs to trigger downstream checks.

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

The PlantUML workflow also uses this token to push regenerated SVGs to a non-master branch. That step needs repository Contents write access. Checking SVGs on `master` requires no push.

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

Only the generation job receives this permission. The separate update job has `pull-requests: write` and never runs Copilot or PR code.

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

First identify whether publishing, bundle validation, or ZIP creation failed. For a missing executable, compare the publisher's output with the exact path in the validation error. A successful solution build alone cannot verify that layout.

From the repository root, use a fresh output directory to avoid picking up stale files from an earlier publish.

```powershell
$bundle = Join-Path ([System.IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
./Tooling/scripts/Publish-WindowsTooling.ps1 -OutputRoot $bundle
./Tooling/scripts/Test-WindowsToolingBundle.ps1 -ToolingRoot $bundle
```

This reproduces the Windows tooling portion. For the complete package and ZIP checks, dispatch **Package binaries** on the affected ref. A failed tagged packaging run blocks release publication.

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

## Diagram and Pages failures

| Symptom | First checks |
|---|---|
| Missing generated SVGs | Check the source path and branch push, the renderer log, and the generated commit. For a failed push, check `WIKI_SYNC_TOKEN` and whether the branch moved. |
| Portal changes missing | Verify the run targeted `master`, then check the portal publisher, `gh-pages` commit, and Pages build request. PR runs only validate. |
| Dashboard appears stale | Compare `gh-pages:health/snapshot.json` with the latest eligible refresh. Check collection and publication separately from Pages deployment. |
| No operational issue appeared | Check `HEALTH_ISSUE_NOTIFICATIONS`, the published findings, the `notify` job, and its issue permissions. |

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

# Workflow index

| Task | Workflow source |
|---|---|
| Build and test | [ci-master.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/ci-master.yml) |
| Validate distributable packages | [package-binaries.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/package-binaries.yml) |
| Build and test the Studio installer | [windows-installer.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/windows-installer.yml) |
| Refresh changelogs | [changelog-weekly.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/changelog-weekly.yml) |
| Render Wiki diagrams | [plantuml-wiki-diagrams.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/plantuml-wiki-diagrams.yml) |
| Refresh the health dashboard | [repository-health.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/repository-health.yml) |
| Publish development API docs | [docs.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/docs.yml) |
| Publish the landing page | [project-portal.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/project-portal.yml) |
| Sync Wiki edits | [wiki-sync.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/wiki-sync.yml) |
| Apply PR labels | [labeler.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/labeler.yml) |
| Normalize PR metadata | [format-pr-title.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/format-pr-title.yml) |
| Mirror to GitLab | [mirror-gitlab.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/mirror-gitlab.yml) |
| Mirror to SourceForge | [mirror-sourceforge.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/mirror-sourceforge.yml) |
| Mirror to Bitbucket | [mirror_bitbucket.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/mirror_bitbucket.yml) |
| Mirror to Codeberg | [mirror_codeberg.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/mirror_codeberg.yml) |
| Publish a tagged release | [release.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/release.yml) |
| Reconcile Wiki drift | [wiki-reconcile-weekly.yml](https://github.com/Isthimius/Gondwana/blob/master/.github/workflows/wiki-reconcile-weekly.yml) |

For a failed run, start with the first failing job in [Actions](https://github.com/Isthimius/Gondwana/actions). The [schedule](#scheduled-runs) tells you when the next automatic check is due. The [troubleshooting guide](#troubleshooting) explains which checks you can repeat locally.
