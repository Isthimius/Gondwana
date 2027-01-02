# Scripts

This directory contains maintainer tools for Gondwana development setup, local formatting and package iteration, changelog/release preparation, Windows packaging validation, GitHub Pages publication, API documentation, Wiki diagrams, Wiki synchronization, and repository-health reporting.

PowerShell `.ps1` scripts require **PowerShell 5.1+**, except the isolated changelog integration suites, which use **PowerShell 7**. The `api-docs/`, `wiki-sync/`, `plantuml-wiki/`, `project-portal/`, and `repository-health/` directories contain Python/shell tooling with subsystem-specific requirements. The repository uses .NET 10 for desktop development and Windows authoring-tool packaging.

Commands written `.\Script.ps1` assume you are inside `Tooling/scripts/`; from the repository root, use `./Tooling/scripts/Script.ps1` instead. See [Tooling Scripts](../../docs/wiki/Tooling-Scripts.md) for the architectural overview and [GitHub Automation and Workflows](../../docs/wiki/GitHub-Automation-and-Workflows.md) for CI triggers, schedules, tokens, and troubleshooting.

## Quick navigation

- [Developer setup](#setup-gondwana-devps1) and [formatting](#format-codeps1)
- [Local game development](#reinstall-gondwana-localps1), [CLI](#reinstall-gondwana-clips1), and [templates](#reinstall-gondwana-templatesps1)
- [Project](#generate-project-changelogsps1) and [root changelogs](#generate-root-changelogps1)
- [Changelog configuration](#changelog-projectgroupsps1-support-file), [navigation helpers](#changelog-tableofcontentsps1-support-file), and [release notes](#extract-releasenotesps1)
- [Local release orchestration](#releaseps1) and [template package checks](#test-templatepackagereferencesps1)
- [Windows tooling packaging](#windows-tooling-packaging)
- [API documentation publishing](#api-documentation-publishing)
- [Project portal](#project-portal-publishing) and [repository health](#repository-health)
- [PlantUML Wiki diagrams](#plantuml-wiki-diagrams)
- [Wiki synchronization](#wiki-synchronization)

---

## Scripts

### `Setup-Gondwana-Dev.ps1`

Idempotent one-shot setup script for new contributors to the Gondwana project. Run it once after cloning the repository to install everything needed to build, run, and develop Gondwana. Safe to re-run — install/restore steps also refresh to the latest available versions where applicable while retaining a newer already-installed `Gondwana.Templates` package.

**Gondwana 2.7.0:** The repository pins .NET 10 in `global.json`. Setup requires a compatible .NET 10 SDK; WebAssembly tooling remains optional for developers who do not build browser projects.

**What it does:**
1. Verifies Git is available on `PATH`.
2. Checks for the .NET 10 SDK, installing it via `winget` on Windows if missing, and verifies the SDK selected by `global.json`.
3. Restores local .NET tools (`nbgv`) from `.config/dotnet-tools.json` with cache bypass.
4. Restores NuGet packages for the solution with dependency reevaluation.
5. Builds the solution in `Release` configuration.
6. Installs/updates the `Gondwana.Cli` global tool (`gondwana`).
7. Installs `Gondwana.Templates` (`gondwana-winforms`, `gondwana-avalonia`, `gondwana-blazor`) when missing, otherwise checks for template updates and keeps a newer already-installed local package instead of downgrading it.
8. Installs or updates the optional .NET 10 `wasm-tools` workload in an isolated SDK 10 context for browser development.
9. Checks for SDL2 native binaries (required by `Gondwana.Input.SDL2`) and prints install guidance (including the official SDL releases page) if missing.
10. Checks for LibVLC native binaries (required by `Gondwana.Video`); installs VLC via `winget` if missing on Windows.
11. Ensures `git-cliff` is installed; updates it via `winget` when available on Windows.
12. Installs `butler` (itch.io) by downloading the latest binary from the [broth CDN](https://itch.io/docs/butler/installing.html), trying `broth.itch.ovh` first and `broth.itch.zone` as fallback, and extracting it to `%LOCALAPPDATA%\itch\butler` (Windows) or `~/.itch/butler` (Linux/macOS). Adds the directory to the current session PATH and prints a reminder to add it permanently. Prints `butler login` instructions after install.
13. Runs `gondwana doctor` to confirm the final environment state.

**Blazor SDK behavior:** The main solution uses the SDK selected by `global.json`. A missing .NET 10 SDK is a setup failure (Windows setup attempts `winget` installation). The browser-only `wasm-tools` workload is verified or installed at step 8 unless `-SkipOptional` is supplied. `gondwana doctor` also runs under the repository's .NET 10 SDK.

**Prerequisites:**
- Git on `PATH`
- PowerShell 5.1 or later

**Parameters:**

| Parameter | Description | Default |
|---|---|---|
| `-SkipBuild` | Skip step 5 (`dotnet build`). Restores packages and tools only. | — |
| `-SkipOptional` | Skip steps 8–12 (optional wasm-tools, SDL2, LibVLC, git-cliff, butler). | — |

**Examples:**
```powershell
# Full setup (from Tooling/scripts; use ./Tooling/scripts/... from the repository root)
.\Setup-Gondwana-Dev.ps1

# Skip building the solution
.\Setup-Gondwana-Dev.ps1 -SkipBuild

# Install core tools only (no optional WASM, SDL2, LibVLC, git-cliff, or butler)
.\Setup-Gondwana-Dev.ps1 -SkipOptional
```

---

### `Format-Code.ps1`

Optional, standalone C# formatting using [JetBrains CleanupCode](https://www.jetbrains.com/help/resharper/CleanupCode.html) and the repository's `.editorconfig`. This script is not called by CI or `Setup-Gondwana-Dev.ps1` and is not required to build Gondwana.

It reuses an existing `jb` executable (including the default global .NET tools directory), or installs `JetBrains.ReSharper.GlobalTools` globally on first use if necessary. It does not update an existing installation. It invokes the formatting-only profile (`Built-in: Reformat Code`) directly on the selected C# files in batches, without loading or building the solution. It does not request syntax modernization or full cleanup. Inspect the resulting Git diff; tool versions and generated-code exclusions may affect results.

**Prerequisites:** PowerShell 5.1 or later, a compatible .NET SDK for tool installation, Git for `-All`, and NuGet access if the tool must be installed.

| Parameter | Description |
|---|---|
| `-All` | Format existing Git-tracked `.cs` files, including files outside the solution; skip deleted files and `bin`/`obj` directories. |
| `-Files` | Format only the supplied literal C# file paths, relative to the repository root or absolute paths inside it. New, untracked source files can be selected explicitly. |
| `-NoInstall` | Fail if `jb` is not available instead of installing it. |
| `-WhatIf` | Show the selected scope without installing the tool or changing files. |

Choose exactly one scope. The script writes changes in place; review `git diff` before committing. It stops on a tool failure but does not roll back previously formatted files.

**Examples (from the repository root):**

```powershell
# Format all tracked C# source files, including project templates
./Tooling/scripts/Format-Code.ps1 -All

# Format only the specified files (paths are relative to the repository root)
./Tooling/scripts/Format-Code.ps1 -Files 'Gondwana/Scenes/Scene.cs', 'Gondwana/Engine.cs'

# Preview the scope without installing anything or modifying source
./Tooling/scripts/Format-Code.ps1 -All -WhatIf

# Require an existing jb installation
./Tooling/scripts/Format-Code.ps1 -All -NoInstall
```

---

### `Reinstall-Gondwana-Local.ps1`

Use this script to create and restore games against an unpublished Gondwana build. Run it from the repository root with PowerShell 5.1 or later and the .NET 10 SDK.

```powershell
.\Tooling\scripts\Reinstall-Gondwana-Local.ps1
```

The script packs the runtime libraries, CLI, and templates at the same version. It registers the feed as a user-level NuGet source, reinstalls the global `gondwana` tool and templates, then runs `gondwana new all` and restores the generated solution in a temporary directory.

| Parameter | Description | Default |
|---|---|---|
| `-Configuration` | Build configuration passed to `dotnet pack`. | `Release` |
| `-PackageOutput` | Local feed directory, absolute or relative to the repository root. | `.local-nuget` |
| `-SourceName` | Name of the NuGet source registered for the current user. | `Gondwana-Local` |

Existing games keep their package references. To switch one to the installed version, including any commit suffix, follow [Updating an existing game](../../docs/wiki/Tooling-Scripts.md#updating-an-existing-game).

---

### `Reinstall-Gondwana-Cli.ps1`

Packs `Tooling/Gondwana.Cli` and reinstalls the global `gondwana` tool from the newly built local package feed. Useful for repeated local CLI testing when a package version has not changed.

**What it does:**
1. Deletes stale `Gondwana.Cli.*.nupkg` files from the selected feed before packing, preventing an older branch prerelease from being selected.
2. Packs `Tooling/Gondwana.Cli/Gondwana.Cli.csproj` and identifies the exact package version produced.
3. Uninstalls the existing global `Gondwana.Cli` tool, if installed.
4. Removes the `gondwana.cli` directory from the active NuGet packages cache (`NUGET_PACKAGES` or the usual per-user cache), preventing same-version cache reuse.
5. Installs the exact freshly built version with `dotnet tool install --global` using `--version`, `--add-source`, and `--ignore-failed-sources`. It checks that the installed version matches the package.
6. Prints `gondwana --version` when available in the current shell.

**Important:** This script clears the existing CLI package cache; it does **not** use the isolated temporary `NUGET_PACKAGES` directory used by `Reinstall-Gondwana-Templates.ps1`. The two scripts deliberately use different package-cache strategies.

**Prerequisites:**
- .NET 10 SDK
- PowerShell 5.1 or later

**Parameters:**

| Parameter | Description | Default |
|---|---|---|
| `-Configuration` | Build configuration passed to `dotnet pack`. | `Release` |
| `-PackageOutput` | Local package-feed directory. Relative paths are resolved from the repository root. | `.local-nuget` |

**Examples:**
```powershell
# Repack and reinstall the local CLI from the repository default package feed
.\Reinstall-Gondwana-Cli.ps1

# Use a different build configuration
.\Reinstall-Gondwana-Cli.ps1 -Configuration Debug

# Use a custom local package-feed directory
.\Reinstall-Gondwana-Cli.ps1 -PackageOutput artifacts\local-tools
```

---

### `Reinstall-Gondwana-Templates.ps1`

Packs `Tooling/Gondwana.Templates` and reinstalls the exact freshly packed template package from an isolated local package source. Useful for repeated local template iteration before a package version is published to NuGet.

**What it does:**
1. Packs `Tooling/Gondwana.Templates/Gondwana.Templates.csproj` into a local package feed.
2. Detects the exact version that was just packed.
3. Uninstalls the existing `Gondwana.Templates` package when present.
4. Installs the archive directly with `dotnet new install <path-to-nupkg> --force` and a temporary `NUGET_PACKAGES` directory.
5. Prints the installed template package version and the currently available Gondwana templates.

This script packs only the templates. Use [`Reinstall-Gondwana-Local.ps1`](#reinstall-gondwana-localps1) when you also need matching engine and platform packages for game restore.

**Prerequisites:**
- .NET 10 SDK
- PowerShell 5.1 or later

**Parameters:**

| Parameter | Description | Default |
|---|---|---|
| `-Configuration` | Build configuration passed to `dotnet pack`. | `Release` |
| `-PackageOutput` | Local package-feed directory. Relative paths are resolved from the repository root. | `.local-nuget` |

**Examples:**
```powershell
# Repack and reinstall the local templates from the repository default package feed
.\Reinstall-Gondwana-Templates.ps1

# Use a different build configuration
.\Reinstall-Gondwana-Templates.ps1 -Configuration Debug

# Use a custom local package-feed directory
.\Reinstall-Gondwana-Templates.ps1 -PackageOutput artifacts\local-templates
```

---

### `Generate-Project-Changelogs.ps1`

Generates a `CHANGELOG.md` for each library project using [`git-cliff`](https://git-cliff.org/), filtering commits by changed file paths so each project only shows the changes that affected it. This is the standard monorepo approach described in the git-cliff docs. `release.ps1` invokes this script as part of the release flow, and `.github/workflows/changelog-weekly.yml` refreshes the running `[Unreleased]` sections from `master` once each Sunday night (or on manual dispatch) rather than modifying pull-request branches.

PR provenance is handled by the shared `cliff.toml` configuration. Squash-merged commits already contain GitHub's `(#NNN)` suffix, which is converted directly into a link to the originating PR. The weekly refresh runs only against merged `master` history, so normal scheduled and manual generation requires no GitHub API access and leaves direct, non-PR commits unlinked. `CHANGELOG_PR_NUMBER` and `CHANGELOG_PR_COMMITS` remain supported for isolated preview/test scenarios involving commits that have not yet been squash-merged.

Both generators ignore edits to `CHANGELOG.md` when deciding which projects a commit affects. A change to a generator and ten generated files appears under the generator's group alone. A commit that also changes a project's code still appears in that project's notes. During initial generation the script keeps release tags on commits that changed only changelogs so earlier changes stay under the correct version.

The word “changelog” in a commit title or body has no special meaning by itself. The filters recognize automated release and refresh subjects. To omit an ordinary commit, put `[skip release notes]` in its subject or on a separate line in the body. Quoting it within a sentence in the body leaves the entry visible. Breaking changes remain protected.

Breaking changes are detected from Conventional Commit `!` markers (for example, a squash-merged `refactor(core)!: change API`) or `BREAKING CHANGE:` footers. Newly generated release and Unreleased sections receive one warning below the heading and a **[BREAKING]** prefix on each affected entry. The root changelog consolidates warnings from its included project groups into one release-level warning; project changelogs warn only for breaking commits that touch their included paths. Existing released history and version selection remain unchanged.

Both generators add an `As of: YYYY-MM-DD HH:mm:ss UTC.` timestamp below the file's introductory paragraph. It records when that changelog's content was generated, updates when the content changes, and stays unchanged on an identical rerun so a scheduled refresh does not create timestamp-only commits. Navigation is refreshed before this comparison, and timestamp handling ignores literal examples in code, comments, and raw HTML. Preview output includes the proposed timestamp without writing it; section-only release notes omit the file header. Manually maintained header notes and released history are preserved, and an empty root-visible range remains a complete no-op.

**What it does:**
1. Loads `Changelog-ProjectGroups.ps1` and selects entries with `GenerateChangelog = $true` (optionally narrowed by `-Projects`).
2. Passes one `--include-path` filter to `git-cliff` for the current project directory and one for each configured previous directory.
3. If a project has no `CHANGELOG.md`, bootstraps history from stable Git tags, ignoring prerelease tags as permanent boundaries.
4. For an existing changelog, replaces temporary `[Unreleased]` and prerelease sections using commits since the preceding reachable stable tag. Without `-Tag`, only projects with new entries get an `[Unreleased]` section and link. With `-Tag`, the new section uses the requested version even if the project has no entries. Earlier stable history remains authoritative.
5. Refreshes the collapsed **Release ToC** header navigation for every generated project changelog, including bootstrap and preview output. Releases expand to their H2 change categories.
6. Writes through a temporary file so a failed `git-cliff` run does not destroy the existing changelog, and reports all project failures at the end.

> A single commit that touches multiple projects will appear in each matching project changelog — correct behaviour for a monorepo.
>
> Released history in an existing project changelog is treated as authoritative and is not regenerated during normal refreshes. The repository's canonical release history remains the root `CHANGELOG.md`, which includes changes from root-enabled projects and areas.
>
> The generators own `# [Unreleased]`. If a manual heading such as `## Unreleased` appears in the header, generation stops for that file to protect its notes. Move those notes to the appropriate release and remove the manual heading before rerunning. Use commit messages for upcoming changes.

**Prerequisites:**
- [`git-cliff`](https://git-cliff.org/) on `PATH` — install with `winget install --id orhun.git-cliff`.
- A `cliff.toml` config file at the repository root.

**Parameters:**

| Parameter | Description | Default |
|---|---|---|
| `-Tag` | Version tag to stamp on the current unreleased commits (e.g. `v1.2.3`). When omitted, they remain under `[Unreleased]`. | — |
| `-PreviewOnly` | Print generated output to the console without writing any files. | — |
| `-Projects` | Select configured paths relative to the repository root; disabled entries are skipped and unknown paths are rejected. | All entries with `GenerateChangelog = $true` |
| `-CliffConfigPath` | Path to the `cliff.toml` config. Relative paths are resolved from the repository root. | `cliff.toml` |

**Examples:**
```powershell
# Refresh running [Unreleased] sections for all projects
.\Generate-Project-Changelogs.ps1

# Preview the current generated output without touching disk
.\Generate-Project-Changelogs.ps1 -PreviewOnly

# Freeze the current unreleased commits under a release version
.\Generate-Project-Changelogs.ps1 -Tag v1.2.3

# Refresh a subset of projects only
.\Generate-Project-Changelogs.ps1 -Projects @("Gondwana", "Gondwana.WinForms")
```

---

### `Generate-Root-Changelog.ps1`

Regenerates the repository-level `CHANGELOG.md`'s current section. Normal refreshes preserve released history exactly; `-Tag` replaces sections for that version while preserving every other release. Its entries are grouped by project/area in the same format used by release notes. `.github/workflows/changelog-weekly.yml` runs this script alongside `Generate-Project-Changelogs.ps1` against `master` on the weekly schedule or by manual dispatch.

**What it does:**
1. Loads entries with `IncludeInRootChangelog = $true` from `Changelog-ProjectGroups.ps1`.
2. Uses `git-cliff` to collect commits since the preceding reachable **stable** tag; intermediate prerelease tags do not truncate the range.
3. Replaces existing temporary `[Unreleased]` and prerelease sections when root-visible entries exist. Empty changes still no-op without inventing an empty section.
4. Preserves manually maintained header notes and previous stable sections, while refreshing the managed **Release ToC** navigation. Root releases expand to their H2 project/area headings. Changelog generation can be retried for a version, but `release.ps1` refuses to reuse or move an already published tag.

> The canonical root `CHANGELOG.md` must already exist and contain a recognized `[Unreleased]` or versioned release heading. Unlike the project generator, this script deliberately does not bootstrap missing root history.

**Prerequisites:**
- [`git-cliff`](https://git-cliff.org/) on `PATH` — install with `winget install --id orhun.git-cliff`.
- A `cliff.toml` config file at the repository root.

**Parameters:**

| Parameter | Description | Default |
|---|---|---|
| `-Tag` | Version tag to stamp on the current unreleased commits (e.g. `v1.2.3`). When omitted, they remain under `[Unreleased]`. | — |
| `-PreviewOnly` | Print the complete resulting root changelog without modifying the file. | — |
| `-SectionOnly` | Internal mode used by `release.ps1` to return only the generated current section without modifying the file. | — |
| `-ChangelogPath` | Path to the root changelog. Relative paths are resolved from the repository root. | `CHANGELOG.md` |
| `-CliffConfigPath` | Path to the `git-cliff` config. Relative paths are resolved from the repository root. | `cliff.toml` |

**Examples:**
```powershell
# Refresh the grouped root [Unreleased] section
.\Generate-Root-Changelog.ps1

# Preview the complete resulting root changelog without touching disk
.\Generate-Root-Changelog.ps1 -PreviewOnly

# Convert the root [Unreleased] section into a versioned release section
.\Generate-Root-Changelog.ps1 -Tag v1.2.3

# Use a non-default root changelog path
.\Generate-Root-Changelog.ps1 -ChangelogPath docs\CHANGELOG.md
```

---

### `Changelog-TableOfContents.ps1` (support file)

Both changelog generators use this helper through `Changelog-Common.ps1`. Each complete generated changelog contains an outer **Release ToC** disclosure, collapsed by default. A release with H2 headings has its own independently collapsed disclosure: projects/areas in the root changelog, and change categories in project changelogs. Release titles and children are clickable. Releases without children remain simple links.

The navigation uses the document's actual GitHub-style heading anchors, including release dates and duplicate-heading suffixes. Manually maintained headings and deeper headings still count when resolving duplicate anchors, even though they are not added as release entries. Generated navigation uses HTML links without adding headings of its own.

The helper owns only the header block between these markers:

```html
<!-- generated-changelog-toc:start -->
<!-- generated-changelog-toc:end -->
```

Regeneration replaces that block in place. Manual notes, manually authored disclosures, and released-history text remain authoritative; marker examples in fenced header code or released history are left alone. A new block follows an existing `As of: ...` line, otherwise the standard introduction, otherwise `# Changelog`; a custom header with none of those anchors receives navigation at the start. Placement anchors inside code, comments, or raw HTML blocks are ignored. This helper does not create or update timestamps. Repeated generation preserves line endings and does not accumulate navigation blocks or blank lines.

`-PreviewOnly` includes the resulting navigation without writing files. Root `-SectionOnly` and `Extract-ReleaseNotes.ps1` return release content without this header. A root refresh with no visible changes still leaves the entire file unchanged, including any existing navigation.

`Changelog-Common.ps1` provides shared changelog section parsing and generation helpers. `Changelog-MarkdownHeadings.ps1` recognizes actual Markdown headings, anchors, and excluded code/HTML regions. These are support files used by the changelog tooling, not separate user-facing commands.

Focused navigation tests require PowerShell 7 and can run independently:

```powershell
./Tooling/scripts/Test-ChangelogTableOfContents.ps1
```

The existing `Test-ChangelogConfiguration.ps1` suite also runs these checks and verifies navigation through the real generators with `git-cliff`.

---

### `Changelog-ProjectGroups.ps1` (support file)

The single authoritative `$ChangelogProjects` array controls both generators and release staging. Library and tooling projects retain both outputs. `Build / Repository` remains root-only. Games and demos generate project changelogs only. Projects under `Testing/` and `Games/*/Tests/` are excluded. Shared Studio libraries use one root-only group.

`Test-ChangelogConfiguration.ps1` checks C# projects in `Gondwana.sln` against the registry. CI runs it when the solution changes. Register the project folder even if you deliberately set both flags to `$false`.

```powershell
[pscustomobject]@{
    Path = "Tooling/SomeProject"
    RootName = "Tooling / SomeProject"
    GenerateChangelog = $true
    IncludeInRootChangelog = $false
}
```

`Path` is the current repository-relative directory used for project selection, output and Git history. A moved project can list earlier directories in `PreviousPaths` for its individual changelog. For example, Spot!'s shared project also reads commits from `Demos/Spot.Shared` and `Games/Spot.Shared` while writing only to `Games/Spot/Shared/CHANGELOG.md`.

`RootName` is the root section heading. The two Boolean properties are independent.

| GenerateChangelog | IncludeInRootChangelog | Result |
|---|---|---|
| `$true` | `$true` | Project CHANGELOG and root entries |
| `$true` | `$false` | Project CHANGELOG only |
| `$false` | `$true` | Root entries only; no project CHANGELOG required |
| `$false` | `$false` | Neither output |

Root-only areas such as `Build / Repository` use `Path = $null` and explicit `IncludePaths` globs. They must have `GenerateChangelog = $false`. A commit matching multiple enabled groups appears in each. Existing headings, order, and path filters are preserved.

Disabling project generation leaves any existing project CHANGELOG untouched; it does not delete historical files. `-Projects` is now a selection of configured paths, not an escape hatch for arbitrary folders or disabled generation. Register a new project here first. Root visibility changes apply to newly generated sections only; other released versions are never rewritten. If no visible entries remain, the root file is left unchanged, so removing a stale derived block after a policy change requires an intentional edit.

The weekly refresh supports project-only, root-only, both, and no-output configurations. Staging enumerates existing CHANGELOG files and tolerates no project files. Release staging selects enabled project outputs from this metadata. A release with no root-visible changes produces no new root section. `release.ps1` retains its existing guard against publishing empty release notes and stops before committing or tagging; a weekly refresh with no generated changes exits successfully without creating a commit.

Run the isolated integration suite with PowerShell 7 and `git-cliff` on PATH:

```powershell
./Tooling/scripts/Test-ChangelogConfiguration.ps1
```

It creates temporary Git history and exercises all four combinations, missing-file bootstrap, preview safety, selection policy, PR links, repeated refreshes, tagged generation, retries before and after tagging, duplicate repair, released-history preservation, and excluded-only root no-ops. It also checks collapsed release/category navigation, exact duplicate and dated anchors, managed-block replacement, LF/CRLF and manual-note preservation, and exclusion of navigation from release notes. CI and the weekly workflow run this suite.

---

### `Extract-ReleaseNotes.ps1`

The release workflow calls this before changing the release branch or publishing packages. It requires exactly one section matching `-Tag`, requires that section to lead the changelog, and rejects notes without release entries. Bracketed and legacy headings are supported for stable and prerelease tags, including `v2.6.2-beta.1` and `v2.6.2-rc.1`. This prevents a retry from silently publishing an incomplete or wrong version's notes.

From the repository root, preview the first ten lines of the release notes using the tagged changelog. This works even when the working copy starts with `[Unreleased]`. If the tag is missing locally, run `git fetch origin tag v2.6.2` first.

```powershell
$changelog = (New-TemporaryFile).FullName
$notes = (New-TemporaryFile).FullName
try {
    git show v2.6.2:CHANGELOG.md | Set-Content -LiteralPath $changelog -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw 'Could not read CHANGELOG.md from v2.6.2.' }

    ./Tooling/scripts/Extract-ReleaseNotes.ps1 -Tag v2.6.2 -ChangelogPath $changelog -OutputPath $notes
    Get-Content -LiteralPath $notes -Encoding utf8 -TotalCount 10
} finally {
    Remove-Item -LiteralPath $changelog, $notes
}
```

`-ChangelogPath` and `-OutputPath` default to `CHANGELOG.md` and `RELEASE_NOTES.md`, relative to the current working directory. `Changelog-Common.ps1` provides shared section parsing and release-range selection for these scripts. The generated **Release ToC** belongs to the changelog header and is excluded from extracted release notes.

---

### `release.ps1`

Creates a new versioned release of Gondwana: updates the changelog, commits it, creates a Git tag, and atomically pushes the branch and tag to trigger the GitHub Actions release workflow, which tests and publishes the Studio installer, portable ZIP and NuGet packages. You do not need Inno Setup to run `release.ps1`.

**What it does:**
1. Validates that the working tree is clean, on the correct branch, and in sync with the remote.
2. Runs `Gondwana.Tests` unit tests and stops immediately if any test fails.
3. Resolves the next version using [`nbgv`](https://github.com/dotnet/Nerdbank.GitVersioning) (Nerdbank.GitVersioning).
4. Previews the new changelog section generated by [`git-cliff`](https://git-cliff.org/) and prompts for confirmation.
5. Runs `Generate-Root-Changelog.ps1` with the resolved version tag, replacing the root `[Unreleased]` block with the versioned release section.
6. Runs `Generate-Project-Changelogs.ps1` with the same tag to replace each project's running `[Unreleased]` section with its versioned release section.
7. Refuses any existing local or remote release tag; commits changelog updates, creates a fresh `vX.Y.Z` or `vX.Y.Z-prerelease` tag, and atomically pushes the branch and tag so neither remote ref is updated unless both updates succeed.

> **This publishes immutable packages.** Once a version is published to NuGet it cannot be replaced. Use `-PreviewOnly` to inspect release notes and do not reuse a published tag. Beta/RC releases have replaceable *changelog sections*, not replaceable package versions.

**Prerequisites:**
- [.NET SDK 10.0+](https://dotnet.microsoft.com/download) on `PATH`.
- [`git`](https://git-scm.com/) on `PATH`.
- [`nbgv`](https://github.com/dotnet/Nerdbank.GitVersioning) on `PATH` — install with `dotnet tool install -g nbgv`.
- [`git-cliff`](https://git-cliff.org/) on `PATH` — install with `winget install --id orhun.git-cliff`.
- A `cliff.toml` config file at the repository root.

**Parameters:**

| Parameter | Description | Default |
|---|---|---|
| `-Remote` | Git remote name. | `origin` |
| `-RequiredBranch` | Branch that must be checked out before tagging. | `master` |
| `-ChangelogPath` | Path to the changelog file, relative to the repository root or absolute. | `CHANGELOG.md` |
| `-CliffConfigPath` | Path to the `git-cliff` config file, relative to the repository root or absolute. | `cliff.toml` |
| `-PreviewOnly` | Generate and display the release notes preview without making any changes. | — |

**Examples:**
```powershell
# Preview the release notes for the next version without making any changes
.\release.ps1 -PreviewOnly

# Create a release (prompts for confirmation before proceeding)
.\release.ps1

# Target a different remote or branch
.\release.ps1 -Remote upstream -RequiredBranch main
```

### `Add-ReleaseDownloads.ps1`

The Release workflow calls this after extracting the changelog and appending any prerelease instructions. It prepends links to that tag's Windows installer, portable ZIP and NuGet package in `RELEASE_NOTES.md`. Use `-NotesPath` to target a scratch copy. It leaves the changelog and tags untouched.

### `Test-TemplatePackageReferences.ps1`

Run `./Tooling/scripts/Test-TemplatePackageReferences.ps1` with the .NET 10 SDK to pack isolated stable and prerelease examples. Add `-PackageDirectory ./nupkgs` to check a directory containing one actual `Gondwana.Templates` package instead.

The template project sets exact Gondwana versions on intermediate copies during `dotnet pack`, including `--no-build`. The test reads both the Shared and host projects from every packaged template, checks its pins against the manifest version, and checks third-party versions against the source templates.

**How-to:** See [How to Release Gondwana](../../docs/wiki/How-to-Release-Gondwana.md).

## Windows tooling packaging

`Publish-WindowsTooling.ps1` is the authoritative publisher for the Windows authoring/tool distribution. By default it publishes nine self-contained `win-x64` applications, including Studio, its editors and viewers, and the video-tool application. It also publishes an independent, version-matched CLI inside the Studio distribution and stages the official Video, ProjectDiagnostics, and ExternalImport plugins.

`Test-WindowsToolingBundle.ps1` verifies **staged output**, rather than treating a successful build as proof of a complete distribution. It checks application executables and runtimes, licenses and icon attribution, bundled video native libraries, plugin files and manifests, and Studio/CLI version compatibility. On Windows it also exercises the packaged CLI apphost.

From the repository root:

```powershell
# Publish a local self-contained distribution
./Tooling/scripts/Publish-WindowsTooling.ps1 -OutputRoot publish/Tooling

# Validate the files that were actually published
./Tooling/scripts/Test-WindowsToolingBundle.ps1 -ToolingRoot publish/Tooling

# Publish and validate the installed-runtime variant in a separate clean folder
./Tooling/scripts/Publish-WindowsTooling.ps1 -FrameworkDependent
./Tooling/scripts/Test-WindowsToolingBundle.ps1 -ToolingRoot publish/FrameworkTooling -FrameworkDependent
```

| Script | Relevant parameter | Default / requirement |
|---|---|---|
| `Publish-WindowsTooling.ps1` | `-OutputRoot` | `publish/Tooling` |
| `Test-WindowsToolingBundle.ps1` | `-ToolingRoot` | **Required**, points at the staged tool directory |

The nightly/PR `package-binaries.yml` workflow publishes into `release-assets/Tooling`, validates that same location, and packages it into `Gondwana-binaries.zip`. Tagged releases reuse the validated packaging workflow rather than maintaining a different distribution layout. These scripts require PowerShell and the .NET 10 SDK/workloads and are **not** needed when using Gondwana through NuGet.

The underlying projects and plugin manifests are authoritative for binaries; this README documents the workflow, not a second independent list of binaries.

---

## Windows installer

For a test build, select **Actions → Build Windows installer → Run workflow** and choose a branch. The default `None` produces **Gondwana-Studio-Setup**. Choose `SelfSigned` for **Gondwana-Studio-Setup-SelfSigned** with a disposable test certificate. Both artifacts expire after seven days. This workflow does not publish a release.

To build locally on Windows, install PowerShell 7, the repository's .NET SDK and [Inno Setup](https://jrsoftware.org/isinfo.php) 6.3 or newer. From the repository root, run the following command.

```powershell
./Tooling/scripts/Build-WindowsInstaller.ps1
```

The script restores the version tool, publishes to a fresh temporary directory, validates the bundle and compiles [Gondwana-Studio.iss](../installer/Gondwana-Studio.iss). It writes `publish/installer/Gondwana-Studio-Setup.exe`. Use `-CompilerPath` for an explicit path to `ISCC.exe` and `-OutputDirectory` to change the output location.

For tagged and nightly builds, the Windows job passes `-ToolingRoot` and `-Version` together to reuse the self-contained tools extracted from that run's ZIP. The installer build also publishes framework-dependent tools from the same checkout and checks that all host versions match. Use this mode only with a trusted, freshly extracted bundle. The version comes from Nerdbank.GitVersioning. Keep the setup filename and AppId stable across releases for the permanent download link and in-place upgrades.

[New-InstallerPayload.ps1](../installer/New-InstallerPayload.ps1) skips `.pdb` debug symbols and groups the remaining files by SHA-256. Inno Setup stores one source per group across both layouts using solid LZMA2 compression. Setup offers the installed x64 .NET 10 Desktop Runtime when detected and always includes a self-contained option. See the [silent setup arguments](../../docs/wiki/Tooling-Scripts.md#build-the-windows-installer) to force either mode or disable hard links. The portable ZIP retains its symbols for diagnostics.

Setup links matching DLLs only after verifying the installed file hashes. Filesystems without hard links keep individual copies. The Windows tests measure logical bytes and unique file bytes by volume and file ID, excluding uninstaller overhead and allocation rounding. CI passes the same `-ExpectedFiles` CSV path to the build and test scripts to verify every Full installation file against its published hash. The run summary shows the tested download size.

`Test-WindowsInstaller.ps1` runs on disposable GitHub-hosted Windows runners. It checks a standard installation, an in-place repair with all tools, a return to Standard, a Studio-only install and removal. It verifies that deselected files and shortcuts disappear while preferences, user files, third-party plugins and other applications’ file associations survive. Setup records the selected layout’s relative paths in `Gondwana-Studio.files`. For the original 2.8.0 install, Setup supplements the incoming list with the [optional symbol paths](../installer/Gondwana-Studio-2.8.0.symbols) from the [2.8.0 packaging log](https://github.com/Isthimius/Gondwana/actions/runs/53008966109/job/164139464127) when removing deselected tools. Only a tested installer can advance to release publication.

### Installer signing

The default `-SigningMode None` requires no certificate or Azure account. Signed builds require the x64 Windows SDK Signing Tools. Inno signs Setup, its temporary copies and the uninstaller. This leaves the Studio binaries, ZIP and NuGet packages unchanged.

For local testing, create a non-exportable code signing certificate **once** in your Windows user profile. Save the printed thumbprint for subsequent builds.

```powershell
$cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject 'CN=Hidden Worlds Games' `
    -CertStoreLocation Cert:\CurrentUser\My -KeyExportPolicy NonExportable `
    -KeyAlgorithm RSA -KeyLength 3072 -HashAlgorithm SHA256 -NotAfter (Get-Date).AddYears(2)
$cert.Thumbprint

# For later sessions use the saved thumbprint in place of $cert.Thumbprint.
./Tooling/scripts/Build-WindowsInstaller.ps1 -SigningMode SelfSigned -CertificateThumbprint $cert.Thumbprint
Get-AuthenticodeSignature ./publish/installer/Gondwana-Studio-Setup.exe | Format-List Status, StatusMessage, SignerCertificate
```

Self-signing checks the signing process. Windows can still flag the publisher as untrusted. The build verifies the expected thumbprint and allows the untrusted root for this test certificate only. It never adds a trusted root. Keep the private key on your PC. Public releases reject `SelfSigned`.

#### Enable Azure Artifact Signing

1. Set up a [public trust certificate profile](https://learn.microsoft.com/azure/artifact-signing/) and give the release identity the **Artifact Signing Certificate Profile Signer** role scoped to that profile.
2. Configure a GitHub environment named `studio-signing`. Restrict deployments to protected `v*` tags and require review before granting access. [Federate the environment with Microsoft Entra ID](https://learn.microsoft.com/azure/developer/github/connect-from-azure-openid-connect) using its exact GitHub OIDC subject. No client secret or PFX is needed.
3. Set these **environment variables** in the GitHub environment under **Settings → Environments → studio-signing**.

| Variable | Value |
|---|---|
| `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID` | IDs used by Azure Login |
| `GONDWANA_SIGNING_ENDPOINT` | Regional signing endpoint, e.g. `https://eus.codesigning.azure.net` |
| `GONDWANA_SIGNING_ACCOUNT` | Artifact Signing account name |
| `GONDWANA_SIGNING_PROFILE` | Public trust certificate profile name |
| `GONDWANA_SIGNING_PUBLISHER` | Exact signer certificate simple name, including capitalization |

For a real Azure build on a trusted local machine, set the four `GONDWANA_SIGNING_*` variables in your shell, sign in with `az login`, and run `./Tooling/scripts/Build-WindowsInstaller.ps1 -SigningMode Azure`. This requests real signatures. Use Windows SDK 10.0.22621 or newer, NuGet CLI (`nuget.exe`) and the x64 runtime required by [Microsoft.ArtifactSigning.Client](https://www.nuget.org/packages/Microsoft.ArtifactSigning.Client/1.0.151). The build installs the pinned client in its temporary directory and uses the [Microsoft timestamp service](https://learn.microsoft.com/azure/artifact-signing/how-to-signing-integrations).

For a tagged release, pass `-SigningMode Azure` to both the preview and real `release.ps1` invocation. Preview only reports the choice. The annotated tag carries the request to Actions. Missing credentials, an invalid signature, a missing timestamp or a publisher mismatch stop the release. See [How to Release Gondwana](../../docs/wiki/How-to-Release-Gondwana.md).

## API documentation publishing

See [Versioned API documentation](api-docs/README.md) for the stable `/api/`, development `/api/latest/`, historical version selector, publishing rules, and local validation.

## Project portal publishing

The `project-portal/` scripts maintain the lightweight landing page at https://isthimius.github.io/Gondwana/. Sources are in `docs/portal/` and `docs/logo/`. The `project-portal.yml` workflow validates relevant PRs and publishes relevant `master` changes or manual runs.

`publish.py` and `publish.sh` update only the portal-owned `index.html` and `portal-assets/` paths on `gh-pages`. Publishing retries on a concurrent change; it does not overwrite `api/` or `health/`.

Local validation (repository root):

```sh
python3 -m unittest discover -s Tooling/scripts/project-portal -p 'test_*.py' -v
```

See [project-portal/README.md](project-portal/README.md) for a disposable-site preview, theme testing, and scoped rollback.

## Repository health

The `repository-health/` scripts collect public GitHub Actions data and publish the [health dashboard](https://isthimius.github.io/Gondwana/health/). The collector distinguishes scheduled and PR runs, tracks the most recent meaningful completed results and active runs, and maintains observed persistent operational findings. Its reported test counts do not equal code coverage.

`collect.py` obtains bounded Actions metadata; `publish.py` and `publish.sh` update only `health/` on `gh-pages`. `notify.py` supports **optional**, default-disabled issue notifications for persistent failures. `security_status.py` is an **optional local-only** private alert-count tool, which must not be run in GitHub Actions or published to Pages. See the [repository-health README](repository-health/README.md) for permissions, privacy boundaries, recovery behavior, and supported local use.

Local validation:

```sh
python3 -m unittest discover -s Tooling/scripts/repository-health -p 'test_*.py' -v
node --check docs/health/dashboard.js
bash -n Tooling/scripts/repository-health/publish.sh
```

The `repository-health.yml` workflow refreshes hourly, on relevant `master` changes and after selected workflow completions. This does not rerun builds or tests just to refresh their observed status.

## PlantUML Wiki diagrams

`plantuml-wiki/render.py` renders authoritative `Solution Items/documentation/*.puml` sources into `docs/wiki/diagrams/*.svg`; archived `old/` diagrams are ignored. The workflow `plantuml-wiki-diagrams.yml` runs on active `.puml` changes, validates source and generated output, and commits SVG updates to same-repository feature branches. On `master`, it verifies the SVGs are already in sync. Wiki synchronization then publishes the committed diagram assets.

CI pins PlantUML `1.2026.8` with SHA-256 verification and Java 21. For local rendering, install Java, obtain the pinned JAR and run from the repository root:

```sh
python3 Tooling/scripts/plantuml-wiki/render.py --jar /path/to/plantuml-1.2026.8.jar
```

See [plantuml-wiki/README.md](plantuml-wiki/README.md) for Graphviz considerations and fork/credential limitations. Edit the `.puml` sources, not generated SVGs.

## Wiki synchronization

[`wiki-sync/`](wiki-sync/README.md) contains the shared Python synchronization
utility, checkpoint, and tests used by the event-driven `wiki-sync.yml` and
weekly `wiki-reconcile-weekly.yml` workflows.
See [Wiki synchronization and recovery](../../docs/wiki/README.md) for editing,
manual directional sync, checkpoints, conflicts, tokens, PRs, and release exclusions.
The imported Wiki articles remain byte-for-byte copies; migration infrastructure
documentation lives in that repository-only README.

Run its isolated local Git tests with:

```console
python3 -m unittest discover -s Tooling/scripts/wiki-sync -p 'test_*.py' -v
```
