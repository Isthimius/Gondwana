Gondwana includes repository-maintenance tooling for development setup, local package iteration, formatting, changelog/release management, Windows binary packaging, API and Wiki documentation, PlantUML diagrams, project-site publication, and public CI health reporting.

Most of it lives under:

```text
Tooling/scripts/
├── Add-ReleaseDownloads.ps1
├── Build-WindowsInstaller.ps1
├── Changelog-Common.ps1
├── Changelog-MarkdownHeadings.ps1
├── Changelog-ProjectGroups.ps1
├── Changelog-TableOfContents.ps1
├── Extract-ReleaseNotes.ps1
├── Format-Code.ps1
├── Generate-Project-Changelogs.ps1
├── Generate-Root-Changelog.ps1
├── Publish-WindowsTooling.ps1
├── Reinstall-Gondwana-Cli.ps1
├── Reinstall-Gondwana-Local.ps1
├── Reinstall-Gondwana-Templates.ps1
├── Setup-Gondwana-Dev.ps1
├── Test-ChangelogConfiguration.ps1
├── Test-ChangelogTableOfContents.ps1
├── Test-TemplatePackageReferences.ps1
├── Test-WindowsInstaller.ps1
├── Test-WindowsToolingBundle.ps1
├── release.ps1
├── api-docs/          # versioned Doxygen site and publication
├── plantuml-wiki/     # render .puml sources into Wiki SVGs
├── project-portal/    # GitHub Pages landing page
├── repository-health/ # public Actions health dashboard
└── wiki-sync/         # bidirectional GitHub Wiki synchronization
```

These are **maintainer and contributor tools**. They are not part of the Gondwana runtime and are not required by games that consume Gondwana through NuGet.

Their purpose is to make repository operations repeatable instead of relying on somebody remembering the right sequence of `dotnet`, Git, NuGet, `git-cliff`, Doxygen, or GitHub commands.

---

## Contents

- [Which tool should I use?](#which-tool-should-i-use)
- [Running the tools](#running-the-tools)
- [Setup-Gondwana-Dev.ps1](#setup-gondwana-devps1)
- [Format-Code.ps1](#format-codeps1)
- [Reinstall-Gondwana-Local.ps1](#reinstall-gondwana-localps1)
- [Reinstall-Gondwana-Cli.ps1](#reinstall-gondwana-clips1)
- [Reinstall-Gondwana-Templates.ps1](#reinstall-gondwana-templatesps1)
- [Changelog tooling](#changelog-tooling)
- [release.ps1](#releaseps1)
- [Release supporting scripts](#release-supporting-scripts)
- [Windows tooling packaging](#windows-tooling-packaging)
- [API documentation tooling](#api-documentation-tooling)
- [Project portal publication](#project-portal-publication)
- [Repository health tooling](#repository-health-tooling)
- [PlantUML Wiki diagram tooling](#plantuml-wiki-diagram-tooling)
- [Wiki synchronization tooling](#wiki-synchronization-tooling)
- [Safety and failure behavior](#safety-and-failure-behavior)
- [Mental model](#mental-model)

---

# Which tool should I use?

| Goal | Tool |
|---|---|
| Set up a new Gondwana development machine | `Setup-Gondwana-Dev.ps1` |
| Reformat repository C# source locally | `Format-Code.ps1` |
| Create and restore a game against an unpublished engine build | `Reinstall-Gondwana-Local.ps1` |
| Test changes to the `gondwana` CLI locally | `Reinstall-Gondwana-Cli.ps1` |
| Test changes to Gondwana `dotnet new` templates locally | `Reinstall-Gondwana-Templates.ps1` |
| Generate or preview project-specific changelogs | `Generate-Project-Changelogs.ps1` |
| Generate or preview the grouped root changelog | `Generate-Root-Changelog.ps1` |
| Configure which projects generate which changelog outputs | `Changelog-ProjectGroups.ps1` |
| Validate changelog configuration and generator behavior | `Test-ChangelogConfiguration.ps1` |
| Prepare and start an official Gondwana release | `release.ps1` |
| Validate and extract a tagged release's notes | `Extract-ReleaseNotes.ps1` |
| Add links for a specific release above its notes | `Add-ReleaseDownloads.ps1` |
| Verify pinned dependencies in packaged templates | `Test-TemplatePackageReferences.ps1` |
| Publish the self-contained Windows Studio/tools bundle | `Publish-WindowsTooling.ps1` |
| Validate the staged Windows tooling bundle | `Test-WindowsToolingBundle.ps1` |
| Create the Windows x64 setup executable | [Build-WindowsInstaller.ps1](#build-the-windows-installer) |
| Verify installation, repair and removal on a hosted Windows runner | `Test-WindowsInstaller.ps1` |
| Build or publish versioned API documentation | `api-docs/` scripts |
| Publish the project landing page | `project-portal/` scripts |
| Build the public CI health dashboard | `repository-health/` scripts |
| Render PlantUML sources into GitHub Wiki SVGs | `plantuml-wiki/render.py` |
| Synchronize `docs/wiki` with the GitHub Wiki | `wiki-sync/sync.py` |

A useful distinction is:

```text
DEVELOPMENT SETUP
└── Setup-Gondwana-Dev.ps1

LOCAL ITERATION
├── Format-Code.ps1
├── Reinstall-Gondwana-Cli.ps1
├── Reinstall-Gondwana-Local.ps1
└── Reinstall-Gondwana-Templates.ps1

CHANGELOG / RELEASE MANAGEMENT
├── Changelog-*.ps1 and Test-Changelog*.ps1
├── Generate-*-Changelog*.ps1
├── Extract-ReleaseNotes.ps1
├── Add-ReleaseDownloads.ps1
├── Test-TemplatePackageReferences.ps1
└── release.ps1

BINARY DISTRIBUTION
├── Publish-WindowsTooling.ps1
├── Test-WindowsToolingBundle.ps1
├── Build-WindowsInstaller.ps1
└── Test-WindowsInstaller.ps1

DOCUMENTATION
├── api-docs/
├── plantuml-wiki/
└── wiki-sync/

WEBSITE AND CI HEALTH
├── project-portal/
└── repository-health/
```

`Changelog-ProjectGroups.ps1` is configuration and is normally dot-sourced by the changelog tooling rather than run directly.

The `api-docs/`, `plantuml-wiki/`, `wiki-sync/`, `project-portal/`, and `repository-health/` scripts are primarily workflow implementation details. They can be run locally for validation; normal publication and synchronization are performed by GitHub Actions. The Windows tooling packaging scripts also run in CI and can be invoked manually for release-layout verification. For schedules, triggers, and permissions, see [[GitHub Automation and Workflows]].

---

# Running the tools

From the repository root, PowerShell scripts can be invoked with their repository-relative paths:

```powershell
.\Tooling\scripts\Setup-Gondwana-Dev.ps1
```

or:

```powershell
.\Tooling\scripts\release.ps1 -PreviewOnly
```

The maintainer PowerShell scripts resolve the repository root from their own location so they do not depend heavily on the caller's current working directory.

The general PowerShell requirement is **PowerShell 5.1 or later**. The isolated changelog integration suite is intended to run under **PowerShell 7**.

Python tooling under `api-docs/`, `project-portal/`, `repository-health/`, and `plantuml-wiki/` requires Python 3; `wiki-sync/` requires Python 3.11+. Some browser-facing checks use Node.js. The API documentation smoke build uses pinned Doxygen 1.14.0; Wiki diagram rendering uses pinned PlantUML 1.2026.8 and Java 21. Packaging and validation of Windows tooling use PowerShell and a compatible .NET 10 SDK.

---

# `Setup-Gondwana-Dev.ps1`

This is the bootstrap script for a Gondwana development environment.

Its intended use is:

> Clone Gondwana, run one script, and get the machine as close as possible to ready for development.

It is designed to be **idempotent**: rerunning it should restore, update, or verify existing dependencies rather than assuming a completely empty machine.

Basic usage:

```powershell
.\Tooling\scripts\Setup-Gondwana-Dev.ps1
```

## What it sets up

The script currently performs thirteen setup or verification steps:

1. verifies Git is available on `PATH`
2. verifies the required .NET 10 SDK, installing it through `winget` on Windows when missing, and checks the repository-selected SDK
3. restores repository-local .NET tools such as Nerdbank.GitVersioning
4. restores NuGet packages for the solution with dependency reevaluation
5. builds `Gondwana.sln` in Release configuration unless `-SkipBuild` is supplied
6. installs or updates the global `Gondwana.Cli` tool
7. installs or updates `Gondwana.Templates`, while retaining a newer already-installed local version instead of forcing a downgrade
8. installs/updates the optional .NET 10 `wasm-tools` workload in an isolated SDK 10 context for `net10.0-browser` development
9. checks for SDL2 native binaries and prints guidance if they are missing
10. explains how to deploy native LibVLC with the desktop application. Setup leaves global VLC installations alone
11. verifies `git-cliff` and can install/update it through `winget` on Windows
12. installs `butler` from itch.io's Broth CDN when missing and adds its install directory to the current shell's `PATH`
13. runs `gondwana doctor` when the command is available

Steps 8 through 12 are optional-development dependencies and can be skipped together. The repository's `global.json` selects .NET 10 for the solution and desktop development. A compatible .NET 10 SDK is mandatory at step 2; an installed SDK that does not satisfy `global.json` must be updated. Workload checks run under an isolated .NET 10 SDK context. Step 8 separately verifies the browser toolchain, and `gondwana doctor` uses the repository-selected SDK.

**Gondwana 2.7.0** requires the .NET 10 SDK even with `-SkipOptional`. The browser workload and the other checks in steps 8–12 are optional.

## Parameters

| Parameter | Purpose |
|---|---|
| `-SkipBuild` | Skip the Release build |
| `-SkipOptional` | Skip optional WASM, SDL2, LibVLC, `git-cliff`, and Butler setup |

Examples:

```powershell
# Full setup
.\Tooling\scripts\Setup-Gondwana-Dev.ps1

# Restore/install without building the solution
.\Tooling\scripts\Setup-Gondwana-Dev.ps1 -SkipBuild

# Core setup only
.\Tooling\scripts\Setup-Gondwana-Dev.ps1 -SkipOptional
```

---

# `Format-Code.ps1`

This is an **optional local contributor tool** for reformatting C# source with [JetBrains CleanupCode](https://www.jetbrains.com/help/resharper/CleanupCode.html). The root `.editorconfig` defines formatting preferences, and [AGENTS.md](https://github.com/Isthimius/Gondwana/blob/master/AGENTS.md) describes the conventions expected of code generation. CleanupCode complements Roslyn's formatter where its formatting rules are less granular.

The script uses the formatting-only profile, not full cleanup or syntax modernization. It operates directly on C# files without a solution build, reuses `jb` if available, and installs the global .NET tool only when needed. It is not part of developer bootstrap or CI.

Choose exactly one scope: `-All` selects existing Git-tracked C# files (including templates outside the solution, excluding `bin` and `obj`); `-Files` accepts literal repository-relative or absolute paths within the checkout, including new files. `-WhatIf` previews without installing or editing; `-NoInstall` requires an existing installation.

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

Formatting changes are written in place. Review `git diff` afterward; a failed run may have already formatted earlier batches. For prerequisites and parameter details, see the [scripts README](https://github.com/Isthimius/Gondwana/blob/master/Tooling/scripts/README.md#format-codeps1).

---

# `Reinstall-Gondwana-Local.ps1`

Use this script when you want to try a game with the engine, CLI, and templates from the same checkout. Run it from the Gondwana repository root with PowerShell 5.1 or later and the .NET 10 SDK.

```powershell
.\Tooling\scripts\Reinstall-Gondwana-Local.ps1
```

The script packs the runtime libraries, CLI, and templates at one version and registers the local feed as a NuGet source for your user account. It reinstalls the global CLI and templates, then runs `gondwana new all` in a temporary directory and restores the resulting solution. That checks Shared, WinForms, Avalonia, and Blazor together.

| Parameter | Purpose | Default |
|---|---|---|
| `-Configuration` | Build configuration passed to `dotnet pack` | `Release` |
| `-PackageOutput` | Local feed directory, absolute or relative to the repository root | `.local-nuget` |
| `-SourceName` | NuGet source name for the current user | `Gondwana-Local` |

Local builds keep a commit suffix even on `master` to avoid replacing a released package. A rerun preserves older versions in the feed and refreshes cached copies of the same local version when the package bytes changed. If the directory is already registered, the script reuses and enables that source. If the requested source name points elsewhere, choose another `-SourceName` for this checkout.

The check skips the WebAssembly workload prompt. It verifies package restore for all three hosts. Install `wasm-tools` to build the native Blazor game.

## Updating an existing game

Reinstalling leaves existing solutions unchanged. Generated projects pin the exact template version. For example, a reference to `[2.7.1-g7196d25f]` requires that specific build. A different commit or plain `2.7.1` cannot satisfy it.

To move to the new build, open PowerShell in the **game solution directory**. Enter the package version printed by the installer, including any suffix and omitting the square brackets.

```powershell
$version = Read-Host 'Local Gondwana package version'
gondwana upgrade --version $version --dry-run
```

Review the proposed changes for Shared and each host. To apply them, run the following in the same shell.

```powershell
gondwana upgrade --version $version
dotnet restore
```

If restore still fails, run `dotnet nuget list source` from the game directory. Check that the local feed is enabled and that the game's `NuGet.Config` allows Gondwana packages from it. Keep your usual sources available for third-party dependencies.

---

# `Reinstall-Gondwana-Cli.ps1`

This script supports local development of:

```text
Tooling/Gondwana.Cli
```

without publishing a new NuGet package first.

It:

1. removes stale `Gondwana.Cli.*.nupkg` files from the selected local feed before packing, so an older branch's higher-sorting prerelease version cannot be selected
2. packs `Gondwana.Cli` into that feed and identifies the exact version produced
3. uninstalls the currently installed global tool, when present
4. removes the `gondwana.cli` directory from the active NuGet package cache to prevent same-version cache reuse
5. installs the exact packed version with `dotnet tool install --global` using `--version`, `--add-source`, and `--ignore-failed-sources`; verifies that the installed version matches
6. displays `gondwana --version` when available in the current shell

That explicit package-cache removal matters during development because repeatedly rebuilding the same package version with different contents violates the normal assumption that a NuGet package ID/version pair is immutable.

## Parameters

| Parameter | Purpose | Default |
|---|---|---|
| `-Configuration` | Build configuration passed to `dotnet pack` | `Release` |
| `-PackageOutput` | Local package-feed directory | `.local-nuget` |

Examples:

```powershell
.\Tooling\scripts\Reinstall-Gondwana-Cli.ps1

.\Tooling\scripts\Reinstall-Gondwana-Cli.ps1 -Configuration Debug

.\Tooling\scripts\Reinstall-Gondwana-Cli.ps1 `
    -PackageOutput artifacts\local-tools
```

---

# `Reinstall-Gondwana-Templates.ps1`

This is the template-package equivalent of the CLI reinstall script.

It supports local iteration on:

```text
Tooling/Gondwana.Templates
```

without publishing a new template package.

This script packs only the templates. Use [`Reinstall-Gondwana-Local.ps1`](#reinstall-gondwana-localps1) when you also need matching engine and platform packages for game restore.

It:

1. packs `Gondwana.Templates`
2. identifies the exact package version that was just built
3. uninstalls the currently registered Gondwana template package when present
4. installs that exact local version with `dotnet new install`
5. uses an isolated temporary `NUGET_PACKAGES` directory to avoid stale package-cache reuse
6. prints the installed package version and available Gondwana templates
7. restores the caller's previous `NUGET_PACKAGES` environment and removes the temporary cache

## Parameters

| Parameter | Purpose | Default |
|---|---|---|
| `-Configuration` | Build configuration passed to `dotnet pack` | `Release` |
| `-PackageOutput` | Local package-feed directory | `.local-nuget` |

Examples:

```powershell
.\Tooling\scripts\Reinstall-Gondwana-Templates.ps1

.\Tooling\scripts\Reinstall-Gondwana-Templates.ps1 -Configuration Debug

.\Tooling\scripts\Reinstall-Gondwana-Templates.ps1 `
    -PackageOutput artifacts\local-templates
```

Choose the script according to what you need to install.

| Script | Installs |
|---|---|
| `Reinstall-Gondwana-Local.ps1` | Local runtime packages, user-level NuGet source, global CLI, and templates |
| `Reinstall-Gondwana-Cli.ps1` | Global CLI via `dotnet tool` |
| `Reinstall-Gondwana-Templates.ps1` | Templates via `dotnet new` |

---

# Changelog tooling

Gondwana maintains two related changelog views:

```text
root CHANGELOG.md
    └── canonical repository-wide grouped history

project CHANGELOG.md files
    └── package/project-specific histories
```

The changelog configuration and generators share one metadata source for both output types. `Changelog-Common.ps1`, `Changelog-MarkdownHeadings.ps1`, and `Changelog-TableOfContents.ps1` provide common section parsing, heading handling, and generated navigation; they are sourced by other scripts rather than run as standalone commands.

## `Changelog-ProjectGroups.ps1`

`Changelog-ProjectGroups.ps1` is the single authoritative changelog metadata source.

Each configured entry can independently choose whether it receives its own project changelog and whether its changes appear in the grouped root changelog.

Typical entry:

```powershell
[pscustomobject]@{
    Path = "Tooling/SomeProject"
    RootName = "Tooling / SomeProject"
    GenerateChangelog = $true
    IncludeInRootChangelog = $false
}
```

The two output flags are independent:

| `GenerateChangelog` | `IncludeInRootChangelog` | Result |
|---|---|---|
| `$true` | `$true` | Project CHANGELOG and root entries |
| `$true` | `$false` | Project CHANGELOG only |
| `$false` | `$true` | Root entries only |
| `$false` | `$false` | Neither output |

For ordinary projects, `Path` is the repository-relative project folder and also supplies the default Git history filter.

Root-only areas such as **Build / Repository** can use `Path = $null` plus explicit `IncludePaths` globs. Such entries must not request a project changelog.

Disabling project generation does not delete an existing historical `CHANGELOG.md`; it simply stops generating that output going forward.

When adding a new deployable project, register it here deliberately rather than relying on a generator's hard-coded project list.

## `Generate-Project-Changelogs.ps1`

This script generates and refreshes project-specific changelogs using `git-cliff`.

It now loads `Changelog-ProjectGroups.ps1` and processes configured entries where:

```text
GenerateChangelog = $true
```

The optional `-Projects` parameter is a **selection of configured project paths**. It is no longer an escape hatch for arbitrary unregistered folders. Unknown paths are rejected and disabled project-changelog entries are not generated.

When a project’s `CHANGELOG.md` is missing, the script builds it from Git tags and the current untagged range. It searches the current directory (`Path`) and any directories listed in `PreviousPaths`. For Spot!, Slider, and Maze Chase this includes both earlier layouts, so release notes can span both moves. Use the current path for `-Projects`. The generator writes only to that directory.

For an existing changelog, **stable release history** is authoritative. The generator replaces temporary `[Unreleased]`, `-alpha`, `-beta`, and `-rc` sections, including stale duplicates. It regenerates the range since the previous stable tag even when intermediate prerelease tags exist.

Keep permanent notes outside the generated `# [Unreleased]` section. A manual `Unreleased` heading in the introduction causes the generator to stop and ask you to move the notes. Review them before removing that heading. The root and project generators share this check.

Without `-Tag`, current commits are generated under:

```markdown
# [Unreleased]
```

With `-Tag vX.Y.Z` or `-Tag vX.Y.Z-beta.1`, the current range is written under that release version instead. The next prerelease replaces the preceding temporary section. Both changelog generators treat a matching version as a retry and can replace its section. Use `-PreviewOnly` when experimenting with tags.

Useful commands:

```powershell
# Refresh all enabled project changelogs
.\Tooling\scripts\Generate-Project-Changelogs.ps1

# Preview without writing
.\Tooling\scripts\Generate-Project-Changelogs.ps1 -PreviewOnly

# Generate a subset of configured projects
.\Tooling\scripts\Generate-Project-Changelogs.ps1 `
    -Projects @("Gondwana", "Gondwana.WinForms")

# Preview a release section using an illustrative version
.\Tooling\scripts\Generate-Project-Changelogs.ps1 -Tag v2.7.1 -PreviewOnly
```

Parameters:

| Parameter | Purpose |
|---|---|
| `-Tag` | Stamp the current range with a version instead of `[Unreleased]` |
| `-PreviewOnly` | Print generated output without writing files |
| `-Projects` | Narrow generation to configured project paths |
| `-CliffConfigPath` | Use a different `cliff.toml` configuration |

The script writes through temporary files and reports project failures after processing, avoiding destruction of existing changelogs when `git-cliff` fails.

Both generators now also:

- mark generated breaking-change entries with `[BREAKING]` and add a scoped warning under the new release heading when Conventional Commit markers or `BREAKING CHANGE:` footers indicate a breaking change
- maintain an `As of: YYYY-MM-DD HH:mm:ss UTC.` timestamp when content changes, without producing timestamp-only commits on identical refreshes
- generate a collapsible, linked **Release ToC** in the changelog header, including release children (root project groups or project change categories), while keeping stable release history and manually authored header notes intact

The root generator's no-op behavior remains authoritative: an empty root-visible range does not rewrite the file just to update navigation or a timestamp.

## `Generate-Root-Changelog.ps1`

The root generator produces the leading grouped section of the repository-level `CHANGELOG.md`.

It loads entries where:

```text
IncludeInRootChangelog = $true
```

independently of whether those entries also generate their own project changelogs.

It preserves existing **stable** released history and replaces the derived `[Unreleased]` and any previous prerelease sections. It deliberately does **not** bootstrap a missing root changelog; the canonical root file must already exist.

When no configured root-visible changes exist, generation is a no-op. In that case it does not invent an empty release section or rewrite the existing file merely to remove a stale block.

Useful commands:

```powershell
# Refresh the grouped root [Unreleased] section
.\Tooling\scripts\Generate-Root-Changelog.ps1

# Preview the complete resulting root changelog
.\Tooling\scripts\Generate-Root-Changelog.ps1 -PreviewOnly

# Preview a grouped release section using an illustrative version
.\Tooling\scripts\Generate-Root-Changelog.ps1 -Tag v2.7.1 -PreviewOnly
```

Parameters:

| Parameter | Purpose |
|---|---|
| `-Tag` | Stamp the current grouped range with a release version |
| `-PreviewOnly` | Print the complete resulting root changelog without writing it |
| `-SectionOnly` | Return only the generated current section; used internally by `release.ps1` |
| `-ChangelogPath` | Use a different root changelog path |
| `-CliffConfigPath` | Use a different `cliff.toml` configuration |

## `Test-ChangelogConfiguration.ps1`

This integration suite exists specifically to protect the metadata-driven changelog behavior.

Run it with PowerShell 7 and `git-cliff` on `PATH`:

```powershell
.\Tooling\scripts\Test-ChangelogConfiguration.ps1
```

It creates isolated temporary Git history and exercises, among other things:

- all four combinations of `GenerateChangelog` and `IncludeInRootChangelog`
- missing project-changelog bootstrap
- preview safety
- configured-project selection policy
- PR-link behavior
- repeated/idempotent refreshes
- tagged generation
- released-history preservation
- root no-op behavior when only excluded changes exist

The weekly changelog workflow runs this suite before touching the repository's real changelogs.

`Test-ChangelogTableOfContents.ps1` is the focused PowerShell 7 regression suite for navigation generation, GitHub-style anchors, duplicate headings, managed markers, and preserving released history:

```powershell
./Tooling/scripts/Test-ChangelogTableOfContents.ps1
```

The integration suite above also exercises this focused suite. See the [scripts README](https://github.com/Isthimius/Gondwana/blob/master/Tooling/scripts/README.md) for its full coverage.

## Weekly changelog refresh

The old push-driven `changelog-master.yml` model has been retired.

Current running `[Unreleased]` sections are maintained by:

```text
.github/workflows/changelog-weekly.yml
```

It runs once each Sunday night in US Eastern time and can also be started manually from the Actions tab.

The workflow:

1. checks out current `master`
2. installs `git-cliff`
3. runs `Test-ChangelogConfiguration.ps1`
4. runs both changelog generators
5. stages only `CHANGELOG.md` files
6. exits successfully when there is nothing to change
7. commits the refresh directly to `master` when needed
8. uses a lease-protected push so it fails instead of overwriting a concurrent update to `master`

The workflow deliberately requires a token that can trigger downstream workflows; the default Actions token is not used for that push.

Normal development therefore looks like:

```text
merged development accumulates on master
              ↓
weekly/manual changelog refresh
              ↓
validate changelog configuration
              ↓
refresh root + project [Unreleased] sections
              ↓
commit directly to master only if files changed
```

This avoids rewriting changelogs on every pull request or every push while still keeping the running development history reasonably current.

---

# `release.ps1`

Changelog generation always uses the preceding **stable** tag as its baseline. Beta and RC changelog sections are transient and replaced by the next prerelease or stable section. Previously published stable history remains unchanged. The release orchestrator separately prevents reusing a local or remote published tag. The release workflow validates that its tag matches the package version and that exactly one matching section leads the changelog before it changes the release branch or publishes packages.

`release.ps1` is the local release orchestrator.

It prepares the release and pushes the release tag; it does **not** directly publish NuGet packages itself. Publication is performed by GitHub Actions after the tag reaches GitHub.

The script:

1. verifies the repository is clean, on the required branch, and synchronized with the remote
2. runs the Gondwana unit tests and stops on failure
3. resolves the version with Nerdbank.GitVersioning (`nbgv`)
4. checks for duplicate local or remote tags. A real release stops on a duplicate. Preview mode warns and continues
5. generates a root release-notes preview with `git-cliff` and exits here for `-PreviewOnly`
6. requires explicit deployment confirmation for a real release
7. runs `Generate-Root-Changelog.ps1 -Tag vX.Y.Z[-prerelease]`
8. runs `Generate-Project-Changelogs.ps1 -Tag vX.Y.Z[-prerelease]`
9. commits changed changelogs, if any, and checks that the commit did not change the NBGV version
10. creates the new immutable version tag
11. atomically pushes the branch and tag so neither remote ref is updated unless both updates succeed

After the tag arrives, `.github/workflows/release.yml` builds and tests the Windows installer from the validated bundle before publishing the GitHub Release and NuGet packages. Both stable and prerelease tags produce an installer. Only stable releases update the default download and publish versioned API documentation.

Use preview mode before a release:

```powershell
.\Tooling\scripts\release.ps1 -PreviewOnly
```

Preview mode still fetches remote state, requires a clean working tree, runs the Gondwana unit tests, resolves the version, and generates the root release-notes preview. It skips the required-branch/alignment enforcement, changelog writes, deployment confirmation, commit/tag creation, and push so maintainers can validate the release path from a non-release branch.

For a real release:

```powershell
.\Tooling\scripts\release.ps1
```

The script requires the maintainer to type:

```text
DEPLOY
```

before making release changes.

Parameters:

| Parameter | Default | Purpose |
|---|---|---|
| `-Remote` | `origin` | Git remote used for synchronization and push |
| `-RequiredBranch` | `master` | Branch required for a normal release |
| `-ChangelogPath` | `CHANGELOG.md` | Root changelog location |
| `-CliffConfigPath` | `cliff.toml` | `git-cliff` configuration |
| `-PreviewOnly` | off | Validate and preview without deployment |

Published NuGet package versions are immutable. During `dotnet pack`, the template project pins each Gondwana reference to the package version in an intermediate copy. The source files stay untouched. This applies to stable, prerelease, and local packages.

See [Migrating to Gondwana 2.7.0](Migrating-to-Gondwana-2.7.0) for existing games.

For a short operational checklist, see [[How to Release Gondwana]].

# Release supporting scripts

The release workflow uses three helpers to check and prepare the downloads.

- `Extract-ReleaseNotes.ps1` requires exactly one leading changelog section for the requested `-Tag` and rejects empty release notes. This validates the notes before branch mutation or package publication. Managed changelog header navigation is excluded from extracted notes.
- `Add-ReleaseDownloads.ps1` adds the installer, portable ZIP and NuGet links for the supplied `-Tag` to the top of `RELEASE_NOTES.md`. It leaves `CHANGELOG.md` unchanged.
- `Test-TemplatePackageReferences.ps1` checks both the Shared and host projects in each of the three templates. It verifies exact Gondwana pins against the package manifest and checks that third-party versions match the source. CI exercises stable and prerelease packs. The packaging workflow checks its actual output.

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

Run the stable and prerelease checks from the repository root. To validate an existing build instead, pass `-PackageDirectory ./nupkgs` with a directory containing one `Gondwana.Templates` package.

```powershell
./Tooling/scripts/Test-TemplatePackageReferences.ps1
```

Consult [[How to Release Gondwana]] for the full release procedure and [[GitHub Automation and Workflows]] for remote workflow execution.

---

# Windows tooling packaging

`Publish-WindowsTooling.ps1` produces the self-contained `win-x64` Studio/editor/viewer distribution used by nightly package validation and tagged releases. The central list contains nine Windows application outputs, including the video-tool application, plus the standalone Studio-bundled Gondwana CLI.

Pass `-FrameworkDependent` to both publishing and validation scripts to build and check the installed-runtime layout. Use separate clean output directories for each mode. The publisher also builds and stages the official **Video**, **ProjectDiagnostics**, and **ExternalImport** plugins under Studio's `plugins/` directory. Plugins use the host's contracts rather than private copies.

`Test-WindowsToolingBundle.ps1` validates the **actual staged files**, not just whether `dotnet publish` returned success. It checks apphosts and .NET runtime files, license/icon resources, video native dependencies, plugin manifests and dependencies, and compatibility between the Studio version and bundled CLI. On Windows it can additionally exercise the CLI apphost; CI can verify the cross-published PE layout on Linux.

Local example from the repository root (requires the appropriate .NET SDK/workloads and PowerShell):

```powershell
./Tooling/scripts/Publish-WindowsTooling.ps1 -OutputRoot publish/Tooling
./Tooling/scripts/Test-WindowsToolingBundle.ps1 -ToolingRoot publish/Tooling
```

The `package-binaries.yml` workflow uses `-OutputRoot release-assets/Tooling` so the same validated layout becomes part of `Gondwana-binaries.zip`. The resulting binaries are **not** a prerequisite for consuming Gondwana through NuGet.

## Build the Windows installer

For a branch build, go to [Actions → Build Windows installer](https://github.com/Isthimius/Gondwana/actions/workflows/windows-installer.yml), select **Run workflow** and choose the branch. Leave signing at `None` for **Gondwana-Studio-Setup** or select `SelfSigned` for **Gondwana-Studio-Setup-SelfSigned** with a disposable test key. Download the artifact from the run summary within seven days. This tests the installer without creating a tag or publishing anything to GitHub Releases or NuGet.

For a local build, use PowerShell 7 on Windows with the repository's .NET SDK and Inno Setup 6.3 or later. Run the following command from the repository root.

```powershell
.\Tooling\scripts\Build-WindowsInstaller.ps1
```

The script publishes and validates the Windows tools, then compiles [Gondwana-Studio.iss](https://github.com/Isthimius/Gondwana/blob/master/Tooling/installer/Gondwana-Studio.iss) to `publish/installer/Gondwana-Studio-Setup.exe`. To use a specific Inno Setup compiler, pass `-CompilerPath` with the path to `ISCC.exe`.

Add `-SigningMode SelfSigned -CertificateThumbprint <thumbprint>` to use a local test certificate. Windows can still warn about an untrusted publisher. The [installer signing guide](https://github.com/Isthimius/Gondwana/blob/master/Tooling/scripts/README.md#installer-signing) covers creating the certificate, verifying the result and configuring Azure for public releases.

The installer contains both runtime layouts. Setup stores identical content once in the download. It uses hard links for matching DLLs where supported and falls back to independent copies. To require ordinary copies for a run, pass `/NOLINKS`.

| Setup argument | Runtime selection |
| --- | --- |
| Omitted | Reuse the previous choice when possible. On a fresh install use automatic detection. |
| `/RUNTIME=auto` | Use an installed stable x64 .NET 10 Desktop Runtime if available, otherwise include a private runtime. |
| `/RUNTIME=shared` | Require the installed runtime. Setup stops if it is unavailable. |
| `/RUNTIME=private` | Include the runtime even if .NET is already installed. |

Both layouts work offline. For debugging, use the matching release's portable ZIP, which retains the `.pdb` symbols.

The GitHub-hosted Windows runner also runs `Test-WindowsInstaller.ps1`. It installs the tools, switches runtime modes, verifies hard links by Windows file ID, checks each Full layout against its published SHA-256 hashes, checks the Start menu and file associations, repairs the installation, and uninstalls it. It verifies that preferences and a third-party plugin survive. The script changes the runner's Windows profile and only runs on hosted Windows runners. The run summary reports the tested installer size.

See [[Gondwana Studio]] to download and use the released installer.

---

# API documentation tooling

`Tooling/scripts/api-docs/` implements Gondwana's versioned Doxygen documentation system.

The published structure is:

| URL | Meaning |
|---|---|
| `/api/` | Redirect to the highest published stable release |
| `/api/latest/` | Current `master` development documentation |
| `/api/vX.Y.Z/` | Immutable documentation snapshot for a stable release |

The important implementation scripts are:

### `build.py`

Builds the Doxygen site for a specified version/source tree.

It:

- generates the Doxygen header and injects Gondwana's API-version selector
- keeps documentation configuration and presentation assets tied to the current tooling checkout even when source comes from a historical tag
- requires UTF-8 source files, including when rebuilding historical snapshots
- validates generated HTML as strict UTF-8 before publication

### `install-doxygen.sh`

Installs the pinned official Linux x64 **Doxygen 1.14.0** archive used by CI and verifies its SHA-256 checksum and executable version.

This avoids relying on a distribution's potentially older or unpinned Doxygen package.

### `publish.py`

Applies a built documentation tree to a Pages staging tree while enforcing Gondwana's publication policy:

- `api/latest/` is replaceable development output
- `api/vX.Y.Z/` release snapshots are create-once and retained unchanged
- `api/versions.json` is rebuilt from canonical published releases
- `api/index.html` is updated only by release publication so an old rerun cannot downgrade the stable redirect

### `publish.sh`

Wraps publication against the `gh-pages` branch.

It fetches the current branch, applies the scoped update in a disposable worktree, and performs a normal fast-forward push. On concurrent publication it refetches and reapplies the update rather than replacing the entire branch.

## Workflow usage

Development API docs are published by:

```text
.github/workflows/docs.yml
```

for relevant changes on `master` and on manual dispatch. That manual dispatch path still checks out `master` explicitly and only republishes `/api/latest/`; it does not publish a stable `api/vX.Y.Z/` snapshot or update the stable `/api/` redirect.

Stable release docs are published by the API-docs job in:

```text
.github/workflows/release.yml
```

using the triggering canonical `vX.Y.Z` release tag. Correspondingly, manual/local publication through `publish.py` and `publish.sh` is restricted to `latest` or canonical `vX.Y.Z` targets, and only canonical release publication updates `api/index.html`.

The historical one-time API archive migration is complete. Its executable rebuild tooling was retired; `history-validation.md` remains as the retained migration record.

## Local validation

See `Tooling/scripts/api-docs/README.md` for the full validation matrix and publishing rules.

Common checks include:

```sh
python3 -m unittest discover -s Tooling/scripts/api-docs -p 'test_*.py' -v
node --check docs/doxy/api-versions.js
bash -n Tooling/scripts/api-docs/publish.sh
python3 Tooling/scripts/api-docs/build.py \
    --version 'Development (master) - local-validation' \
    --output "$(mktemp -d)"
```

---

# Project portal publication

`Tooling/scripts/project-portal/` publishes the lightweight GitHub Pages landing page at [isthimius.github.io/Gondwana](https://isthimius.github.io/Gondwana/). Source files live in `docs/portal/` and `docs/logo/`.

The `project-portal.yml` workflow validates relevant PRs and publishes relevant `master` changes or manually dispatched runs. Publication updates only `index.html` and `portal-assets/` on `gh-pages`; it does not replace the API documentation tree or health dashboard. The publisher uses a disposable worktree and retries ordinary concurrent publication.

Local validation:

```sh
python3 -m unittest discover -s Tooling/scripts/project-portal -p 'test_*.py' -v
```

For manual preview instructions, consult [project-portal/README.md](https://github.com/Isthimius/Gondwana/blob/master/Tooling/scripts/project-portal/README.md).

---

# Repository health tooling

`Tooling/scripts/repository-health/` collects GitHub Actions metadata and builds the public [Repository health dashboard](https://isthimius.github.io/Gondwana/health/). It separates scheduled/full CI, PR CI, packaging, maintenance, documentation, mirrors, release and other workflow streams. It reports meaningful completed results, active runs, declared test counts, and persistent public operational findings.

The dashboard is **not** a code-coverage report or a private security-alert report. Public snapshots exclude sensitive alerts, raw logs, actors, branch names, and PR titles.

`repository-health.yml` runs hourly, on relevant `master` changes, and after selected workflow completions. Its scoped publisher owns only `health/` on `gh-pages` and never replaces the portal or immutable API snapshots. Optional issue notifications for persistent operational failures are off by default; see the [repository-health README](https://github.com/Isthimius/Gondwana/blob/master/Tooling/scripts/repository-health/README.md) for safe opt-in and local token instructions.

Local validation from the repository root:

```sh
python3 -m unittest discover -s Tooling/scripts/repository-health -p 'test_*.py' -v
node --check docs/health/dashboard.js
bash -n Tooling/scripts/repository-health/publish.sh
```

---

# PlantUML Wiki diagram tooling

The canonical source diagrams are `Solution Items/documentation/*.puml`; the generated SVGs are `docs/wiki/diagrams/*.svg`. Archived `old/` source diagrams are excluded.

`plantuml-wiki-diagrams.yml` runs **only** on branch pushes that change active `.puml` files. It renders and commits changed SVGs on same-repository feature branches, allowing normal CI and Wiki synchronization after merge. On `master`, it validates that committed SVGs match source rather than writing directly to the protected branch. PlantUML is pinned to `1.2026.8` with checksum validation and Java 21 in CI.

Local rendering (with Java, the pinned JAR and optionally Graphviz):

```sh
python3 Tooling/scripts/plantuml-wiki/render.py --jar /path/to/plantuml-1.2026.8.jar
```

Edit the `.puml` source, not the generated SVG. See [plantuml-wiki/README.md](https://github.com/Isthimius/Gondwana/blob/master/Tooling/scripts/plantuml-wiki/README.md) for fork and credential limitations.

---

# Wiki synchronization tooling

`Tooling/scripts/wiki-sync/sync.py` is the shared implementation behind Gondwana's bidirectional repository/Wiki synchronization.

The two supported editing surfaces are:

```text
docs/wiki/
GitHub Wiki UI
```

The normal workflows are:

```text
.github/workflows/wiki-sync.yml
.github/workflows/wiki-reconcile-weekly.yml
```

The event-driven workflow handles normal synchronization. The weekly reconciliation workflow is a safety net for missed events, deletions, incomplete rename events, interrupted runs, or other drift.

## `sync.py`

The script compares actual Git content from both sides and supports both directions:

| Direction | Authoritative source | Destination |
|---|---|---|
| `repo-to-wiki` | current `master` `docs/wiki` | GitHub Wiki |
| `wiki-to-repo` | current GitHub Wiki | shared automation branch/PR |

Wiki-to-repository imports use the shared:

```text
automation/wiki-sync
```

branch and PR titles beginning with:

```text
docs(wiki):
```

Conflicting two-sided edits are not silently resolved. The workflow fails so a maintainer can choose the correct version through the normal review process.

## `baseline.json`

This state file records the synchronization checkpoint used to identify the common acknowledged content between the repository and Wiki histories.

It lives outside `docs/**` so Wiki-import PRs are not accidentally skipped by documentation-only CI path filters.

## `test_sync.py`

Run the isolated Git-based synchronization tests with:

```console
python3 -m unittest discover -s Tooling/scripts/wiki-sync -p 'test_*.py' -v
```

For operational details—including manual directional sync, conflict recovery, token requirements, checkpoints, PR behavior, and release/changelog exclusions—see:

```text
docs/wiki/README.md
```

That repository-only README is intentionally excluded from publication to the GitHub Wiki.

---

# Safety and failure behavior

The PowerShell maintenance scripts generally fail fast and check the exit status of external commands.

That matters for:

- builds
- tests
- Git operations
- package installation
- changelog generation
- releases

You can rerun the local reinstall scripts after a failure. The global CLI, installed templates, and user-level NuGet source persist across shells. Before deleting a local feed, remove its registration with `dotnet nuget remove source Gondwana-Local`, substituting your source name if you used `-SourceName`. Games pinned to unpublished versions may still need packages from that feed.

The release and publication tools operate on persistent repository or public package state and therefore include stronger validation, preview, conflict/race detection, or explicit confirmation.

In particular:

- use `-PreviewOnly` before a real release
- changelog automation refuses to overwrite a moved `master`
- API publication preserves immutable release snapshots
- Windows packaging validates the staged distribution, bundled plugins, and CLI before release reuse
- project portal and repository health publishers stage only their owned `gh-pages` paths, with conflict-aware retries
- Wiki synchronization fails on ambiguous two-sided edits rather than choosing one silently

---

# Mental model

The repository tooling falls into six complementary layers:

```text
1. DEVELOPMENT ENVIRONMENT
   Setup-Gondwana-Dev.ps1
   └── bootstrap the SDK, tools, and optional dependencies

2. LOCAL ITERATION
   Format-Code.ps1; Reinstall-Gondwana-*.ps1
   └── format source and test unpublished local packages

3. CHANGELOG AND RELEASE MANAGEMENT
   Changelog-*.ps1; Generate-*.ps1; release.ps1
   Extract-ReleaseNotes.ps1; Test-TemplatePackageReferences.ps1
   └── assemble history, validate versions, and start releases

4. BINARY DISTRIBUTION
   Publish-WindowsTooling.ps1; Test-WindowsToolingBundle.ps1
   Build-WindowsInstaller.ps1; Test-WindowsInstaller.ps1
   └── build and validate the Windows distribution as shipped

5. DOCUMENTATION AUTOMATION
   api-docs/; plantuml-wiki/; wiki-sync/
   └── publish API docs, maintain diagrams, reconcile Wiki text

6. PUBLIC WEBSITE AND CI HEALTH
   project-portal/; repository-health/
   └── maintain the project landing page and health dashboard
```

GitHub Actions invokes the appropriate tooling at the boundaries:

```text
weekly/manual changelog refresh  → changelog-weekly.yml
nightly/manual binary validation → package-binaries.yml
on-demand installer build        → windows-installer.yml
development API publication      → docs.yml
Wiki/diagram changes             → wiki-sync.yml / plantuml-wiki-diagrams.yml
missed Wiki sync reconciliation  → wiki-reconcile-weekly.yml
portal updates                   → project-portal.yml
health data publication          → repository-health.yml
release tag                      → release.yml (reuses packaging)
```

For exact workflow triggers, schedules, permission boundaries, and troubleshooting, consult [[GitHub Automation and Workflows]]. For command-level examples and prerequisites, consult [Tooling/scripts/README.md](https://github.com/Isthimius/Gondwana/blob/master/Tooling/scripts/README.md).

None of these scripts is required to run a Gondwana game. They exist to make development, release engineering, documentation, and operational reporting repeatable.
