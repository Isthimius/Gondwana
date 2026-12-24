#Requires -Version 5.1
<#
.SYNOPSIS
    Generates per-project CHANGELOG.md files using git-cliff.

.DESCRIPTION
    Runs git-cliff once per library project, filtering commits by changed file
    paths via --include-path. Each project gets its own CHANGELOG.md placed in
    its project folder.

    Project selection is configured centrally; test-only projects are excluded.

    Behaviour:
      - If the project's CHANGELOG.md is new/empty, the complete project history
        is generated. Existing Git tags become versioned sections and current
        untagged commits are emitted as [Unreleased], unless -Tag is supplied.
      - If the changelog already exists, released history is preserved and any
        leading [Unreleased] section is replaced from commits since the latest
        Git tag.
      - With -Tag, the full range after the previous version is written under
        that tag, replacing any existing section for the same version on retries.
      - Without -Tag, [Unreleased] is present only when there are entries.

.PARAMETER Tag
    Stable version tag to generate or retry (e.g. "v1.2.3").
    When omitted, current unreleased commits remain under [Unreleased].

.PARAMETER PreviewOnly
    Print the final generated changelog output to the console instead of writing
    to disk. Nothing is modified on disk when this switch is set.

.PARAMETER Projects
    Select configured project folder paths (relative to repo root).
    GenerateChangelog must still be true; unknown paths are rejected.
    Accepts an array of strings, e.g. @("Gondwana", "Gondwana.Audio.Midi").

.PARAMETER CliffConfigPath
    Path to the cliff.toml config file. Defaults to cliff.toml in the repo root.

.EXAMPLE
    # Refresh [Unreleased] sections for all library projects
    .\Generate-Project-Changelogs.ps1

.EXAMPLE
    # Preview the current generated changelogs without touching disk
    .\Generate-Project-Changelogs.ps1 -PreviewOnly

.EXAMPLE
    # Convert the current unreleased changes to a versioned release section
    .\Generate-Project-Changelogs.ps1 -Tag v1.2.3

.EXAMPLE
    # Generate changelogs for a subset of projects only
    .\Generate-Project-Changelogs.ps1 -Projects @("Gondwana", "Gondwana.WinForms")
#>
param(
    [string]$Tag,
    [switch]$PreviewOnly,
    [string[]]$Projects,
    [string]$CliffConfigPath = "cliff.toml"
)

$ErrorActionPreference = "Stop"

# -Projects selects configured paths; it never overrides generation policy.
. (Join-Path $PSScriptRoot "Changelog-ProjectGroups.ps1")
. (Join-Path $PSScriptRoot 'Changelog-Common.ps1')
if ($Projects) {
    $Projects = @($Projects | ForEach-Object { $_.Replace('\', '/').TrimEnd('/') })
    foreach ($path in $Projects) {
        if ($path -notin $ChangelogProjects.Path) {
            throw "Unknown changelog project '$path'. Add it to Changelog-ProjectGroups.ps1 first."
        }
    }
}
$selectedGroups = @($ChangelogProjects | Where-Object {
    $_.GenerateChangelog -and (-not $Projects -or $_.Path -in $Projects)
})

# Resolve the repo root from the script's location:
# Tooling/scripts/ -> Tooling/ -> root
$repoRoot = (Get-Item (Join-Path $PSScriptRoot '../..')).FullName
$release = if ($Tag) { Get-ChangelogRelease -RepoRoot $repoRoot -Tag $Tag } else { Get-ChangelogUnreleased -RepoRoot $repoRoot }

if (-not [System.IO.Path]::IsPathRooted($CliffConfigPath)) {
    $CliffConfigPath = Join-Path $repoRoot $CliffConfigPath
}

if (-not (Test-Path $CliffConfigPath)) {
    throw "Missing cliff.toml at '$CliffConfigPath'. Ensure it exists in the repository root."
}

if (-not (Get-Command git-cliff -ErrorAction SilentlyContinue)) {
    throw "git-cliff was not found on PATH. Install with: winget install --id orhun.git-cliff"
}

function Join-ChangelogContent {
    param(
        [AllowEmptyString()]
        [string]$Prefix,

        [AllowEmptyString()]
        [string]$CurrentSection,

        [AllowEmptyString()]
        [string]$ReleasedHistory
    )

    if ($Prefix.Contains("`r`n") -or $ReleasedHistory.Contains("`r`n")) {
        $newLine = "`r`n"
    }
    else {
        $newLine = "`n"
    }

    # Prefix and released history come from the existing changelog and are
    # deliberately appended without trimming or normalization. Only the
    # generated section and the boundaries around it are derived state.
    if ([string]::IsNullOrWhiteSpace($CurrentSection)) {
        return $Prefix + $ReleasedHistory
    }

    $result = $Prefix
    if (-not [string]::IsNullOrEmpty($result)) {
        if ($result.EndsWith($newLine + $newLine)) {
            # The prefix already has the desired blank line.
        }
        elseif ($result.EndsWith($newLine)) {
            $result += $newLine
        }
        else {
            $result += $newLine + $newLine
        }
    }

    $result += ($CurrentSection.Trim() -replace "`r?`n", $newLine)

    if (-not [string]::IsNullOrEmpty($ReleasedHistory)) {
        $result += $newLine + $newLine + $ReleasedHistory
        return $result
    }

    return ($result + $newLine)
}

function Normalize-GeneratedContent {
    param(
        [Parameter(Mandatory = $true)]
        [AllowEmptyString()]
        [string]$Content
    )

    if ([string]::IsNullOrWhiteSpace($Content)) {
        return ""
    }

    $newLine = if ($Content.Contains("`r`n")) { "`r`n" } else { "`n" }
    $releaseBoundaryPattern = '(?:\r\n|\n|\r){3,}(?=^#\s+(?:\[Unreleased\]|\[?v?\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?\]?)(?:\s|$))'
    $normalized = [regex]::Replace(
        $Content.TrimEnd(),
        $releaseBoundaryPattern,
        $newLine + $newLine,
        [System.Text.RegularExpressions.RegexOptions]::Multiline
    )

    return ($normalized + $newLine)
}

function Get-BootstrapSkips {
    param([string[]]$ProjectPaths)

    # Excluding CHANGELOG.md from the path filter would also remove the
    # commits carrying stable tags. Leave them in the walk to establish
    # release boundaries, then suppress only their notes-only entries.
    $changelogs = @($ProjectPaths | ForEach-Object { "$_/CHANGELOG.md" })
    $notes = @(git -C $repoRoot rev-list HEAD -- @changelogs)
    if ($LASTEXITCODE -ne 0) { throw "Failed to read changelog history for '$($ProjectPaths[0])'." }
    if ($notes.Count -eq 0) { return }

    # A move can touch notes in one directory and code in another.
    $sourcePaths = foreach ($path in $ProjectPaths) {
        "$path/"
        ":(exclude)$path/CHANGELOG.md"
    }
    $changes = @(git -C $repoRoot rev-list HEAD -- @sourcePaths)
    if ($LASTEXITCODE -ne 0) { throw "Failed to read history for '$($ProjectPaths[0])'." }
    foreach ($id in $notes) {
        if ($id -notin $changes) { "--skip-commit=$id" }
    }
}

function Invoke-GitCliffToContent {
    param(
        [Parameter(Mandatory = $true)]
        [string[]]$Arguments,

        [Parameter(Mandatory = $true)]
        [string]$Project,

        [string[]]$RangeArguments = @()
    )

    $tempChangelog = Join-Path `
        ([System.IO.Path]::GetTempPath()) `
        ("gondwana-changelog-" + [Guid]::NewGuid().ToString("N") + ".md")

    Push-Location $repoRoot
    try {
        try {
            & git-cliff @Arguments "--output" $tempChangelog @RangeArguments
            if ($LASTEXITCODE -ne 0) {
                throw "git-cliff failed for project '$Project' (exit $LASTEXITCODE)."
            }

            $content = Get-Content $tempChangelog -Raw
            if ($null -eq $content) {
                return ""
            }

            return (Normalize-GeneratedContent -Content $content)
        }
        finally {
            if (Test-Path $tempChangelog) {
                Remove-Item $tempChangelog -Force
            }
        }
    }
    finally {
        Pop-Location
    }
}

function Write-Utf8NoBom {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Path,

        [Parameter(Mandatory = $true)]
        [AllowEmptyString()]
        [string]$Content
    )

    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($Path, $Content, $utf8NoBom)
}

$failed = @()

foreach ($group in $selectedGroups) {
    $project = $group.Path
    $projectFolder = Join-Path $repoRoot $project
    if (-not (Test-Path $projectFolder)) {
        Write-Warning "Project folder not found, skipping: $projectFolder"
        continue
    }

    $projectPaths = @($project)
    if ($group.PreviousPaths) {
        $projectPaths += $group.PreviousPaths
    }
    $changelogPath = Join-Path $projectFolder "CHANGELOG.md"
    $existingContent = if (Test-Path $changelogPath) {
        Get-Content $changelogPath -Raw
    }
    else {
        ""
    }
    $changelogIsNew = [string]::IsNullOrWhiteSpace($existingContent)

    if ($changelogIsNew) {
        $mode = "bootstrap full history"
    }
    elseif ($Tag) {
        $mode = "release $Tag"
    }
    else {
        $mode = "refresh [Unreleased]"
    }

    Write-Host ""
    Write-Host "--- $project ---"
    Write-Host "  changelog    : $changelogPath"
    Write-Host "  mode         : $mode"

    # Attach the glob to the option so PowerShell cannot expand it before git-cliff runs.
    $baseCliffArgs = @("--config", $CliffConfigPath, "--repository", ".")
    foreach ($path in $projectPaths) {
        Write-Host "  include-path : $path/**/*"
        $baseCliffArgs += "--include-path=$path/**/*"
    }

    try {
        if ($changelogIsNew) {
            $cliffArgs = @($baseCliffArgs) + @(Get-BootstrapSkips -ProjectPaths $projectPaths)
            if ($Tag) {
                $cliffArgs += $release.Arguments
            }
            else {
                # Full bootstrap must include earlier stable sections; --unreleased
                # would discard them, so only ignore prerelease tag boundaries.
                $cliffArgs += $release.BootstrapArguments
            }

            $finalContent = Invoke-GitCliffToContent -Arguments $cliffArgs -Project $project
        }
        else {
            # Replace derived text for this version on a retry; preserve every
            # other released section, including its original formatting.
            $existingParts = Split-ChangelogContent -Content $existingContent -Tag $Tag

            $cliffArgs = @($baseCliffArgs) + @("--strip", "header", "--exclude-path=**/CHANGELOG.md")
            $rangeArguments = @()
            if ($Tag) {
                $cliffArgs += $release.SectionArguments
                $rangeArguments = $release.RangeArguments
            }
            else {
                $cliffArgs += $release.Arguments
                $rangeArguments = $release.RangeArguments
            }

            $currentSection = Invoke-GitCliffToContent -Arguments $cliffArgs -Project $project -RangeArguments $rangeArguments
            # The template omits empty Unreleased sections. A requested tag
            # must always produce a version heading, even without entries.
            if ($Tag -and [string]::IsNullOrWhiteSpace($currentSection)) {
                throw "git-cliff did not generate a current changelog section for project '$project'."
            }

            $finalContent = Join-ChangelogContent `
                -Prefix $existingParts.Prefix `
                -CurrentSection $currentSection `
                -ReleasedHistory $existingParts.ReleasedHistory
        }

        $finalContent = Set-ChangelogTableOfContents -Content $finalContent
        $finalContent = Set-ChangelogAsOf -ExistingContent $existingContent -Content $finalContent

        if ($PreviewOnly) {
            Write-Host "  (preview only)"
            Write-Host $finalContent
        }
        else {
            Write-Utf8NoBom -Path $changelogPath -Content $finalContent
            Write-Host "  Written."
        }
    }
    catch {
        Write-Warning $_.Exception.Message
        $failed += $project
    }
}

Write-Host ""

if ($failed.Count -gt 0) {
    throw "git-cliff failed for the following projects: $($failed -join ', ')"
}

Write-Host "Done. Per-project changelogs generated."
