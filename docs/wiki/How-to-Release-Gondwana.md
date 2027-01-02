# How to Release Gondwana

A pragmatic checklist for maintainers publishing alpha, beta, release-candidate (RC), or stable Gondwana versions. The implementation details live in [[Tooling Scripts]] and [[GitHub Automation and Workflows]].

> **Version examples:** All version numbers in this walkthrough (including `2.6.2-beta.1`) are illustrative examples of a release sequence. They do **not** identify the latest, current, or recommended Gondwana release. Replace them with the version actually being published or tested.

> **Warning:** Running the actual release script pushes a Git tag that triggers public NuGet publishing. The `-PreviewOnly` flag is the dry run. Never run a release as a test.

## 1. Choose and commit a version

Edit `version.json` on a branch, review it through a PR, and merge to `master`. Set `version` to a literal three-part SemVer version with an optional prerelease suffix; leave `assemblyVersion` numeric.

| Intended release | `version` |
| --- | --- |
| First beta | `2.6.2-beta.1` |
| Second beta | `2.6.2-beta.2` |
| Release candidate | `2.6.2-rc.1` |
| Final stable | `2.6.2` |

Never reuse a published version. Older Git tags, GitHub Releases, and NuGet packages remain available even when a prerelease changelog section is replaced.

## 2. Verify readiness

- Confirm required fixes are merged, `master` is current, and CI is passing; CI selects affected integration tests on ordinary PRs and master pushes.
- Confirm the **2:15 AM Eastern full CI run** has passed recently (or run `CI (master)` manually for comprehensive coverage).
- Confirm the daily `package-binaries.yml` validation (or run it manually via Actions).
- To check the installer on a branch, use [Actions → Build Windows installer → Run workflow](https://github.com/Isthimius/Gondwana/actions/workflows/windows-installer.yml). The run produces a test artifact without publishing a release. Inno Setup runs on GitHub, so the machine running `release.ps1` does not need it.
- Verify release-specific behavior such as Blazor template/native asset packaging when relevant.
- Install Git, the .NET 10 SDK selected by `global.json`, `nbgv` (`dotnet tool install -g nbgv`), and `git-cliff` (`winget install --id orhun.git-cliff`).
- On `master`, inspect `nbgv get-version -v NuGetPackageVersion`; it must match the intended version exactly.

## 3. Preview and publish

The default installer signing mode is `None`. Once [Azure signing is configured](https://github.com/Isthimius/Gondwana/blob/master/Tooling/scripts/README.md#enable-azure-artifact-signing), append `-SigningMode Azure` to **both** invocations below. The preview displays the selection without signing anything. The real release records the request in the tag annotation. Only the Azure installer job uses the protected `studio-signing` environment. Review the tag and approve that job when prompted. A failed signing check blocks all publication. Self-signed installers are for local and on-demand tests only.

From a clean, synchronized `master` working tree:

```powershell
git switch master
git pull --ff-only
nbgv get-version -v NuGetPackageVersion
.\Tooling\scripts\release.ps1 -PreviewOnly
```

Check the generated release notes and version tag. When correct:

```powershell
.\Tooling\scripts\release.ps1
```

Type `DEPLOY` only after reviewing the preview. The script runs the core tests and checks for an existing tag before asking for confirmation. Preview warns about a duplicate tag. A real release stops. After confirmation the script regenerates the changelogs, commits any changes, creates the version tag and atomically pushes the branch and tag. GitHub Actions then runs the **full CI suite on the tagged commit** (including Blazor NuGet/browser and all WinForms editor tests), validates release packages/binaries, and publishes only after those prerequisites pass.

## 4. Verify publication

In **Actions → Release**, verify that preflight, full CI, packaging and the Windows installer tests succeeded. On the GitHub Release, check that the download links target this tag's `Gondwana-Studio-Setup.exe` and `Gondwana-<version>-binaries.zip`. Confirm that the tag, installer version, NuGet package versions and release notes agree.

- **Alpha/beta/RC:** GitHub marks it as a prerelease; the latest stable Release stays unchanged. Stable `/api/` documentation is not republished.
- **Stable:** GitHub marks it as a normal release and updates the immutable versioned API documentation and stable `/api/` redirect.

For both stable and prerelease builds, verify that each generated project pins all Gondwana references to the exact template package version, including any suffix. The packaging job checks the archive with `Test-TemplatePackageReferences.ps1 -PackageDirectory ./nupkgs`. For games moving from .NET 8 to the 2.7 line, see [Migrating to Gondwana 2.7.0](Migrating-to-Gondwana-2.7.0).

To install a prerelease explicitly (the `2.6.2-beta.1` version below is an example, not a definitive or current release):

```powershell
dotnet add package Gondwana --version 2.6.2-beta.1
dotnet tool install -g Gondwana.Cli --version 2.6.2-beta.1
dotnet new install Gondwana.Templates::2.6.2-beta.1
```

If the global CLI is already installed, use `dotnet tool update -g Gondwana.Cli --version 2.6.2-beta.1` instead of `install`. Once running a CLI version that supports template version selection, you can also install prerelease templates with:

```powershell
gondwana templates install --prerelease
# Or pin the specific release being tested (example version):
gondwana templates install --version 2.6.2-beta.1
```

The first option allows the latest NuGet prerelease to be selected; the second pins the package and is preferable for repeatable beta validation. The 2.7 CLI targets .NET 10. Running `gondwana templates install` without options selects stable releases. Choose either `--prerelease` or `--version`. For generated prerelease projects, keep the matching pinned prerelease package references until intentionally upgrading.

## Changelog policy

The root and project changelogs always regenerate from **the preceding stable version tag**. `[Unreleased]` and any `-alpha`, `-beta`, or `-rc` changelog sections are temporary: each new prerelease or stable release replaces them. Previously published stable sections are preserved. The final stable section is the authoritative history of changes since the last stable version.

If something fails, do not force-move the tag or publish the same NuGet version again. Fix the issue and use a new prerelease identifier (e.g. `-beta.2`), or investigate the existing workflow run. For technical details, see [[Tooling Scripts]] and [[GitHub Automation and Workflows]].
