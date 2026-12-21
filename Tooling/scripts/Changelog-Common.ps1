# Shared release boundaries for the root/project generators and release publisher.
# Prereleases are published artifacts but transient changelog sections. Only stable
# vX.Y.Z tags establish permanent changelog boundaries.
$ChangelogVersionPattern = 'v?\d+\.\d+\.\d+(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?'
$ChangelogTagPattern = '^' + $ChangelogVersionPattern + '$'
$ChangelogPrereleaseTagPattern = '^v?\d+\.\d+\.\d+-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*$'
$ChangelogHeadingPattern = '(?m)^#[ \t]+(?:\[(?<Version>Unreleased|' + $ChangelogVersionPattern + ')\]|(?<Version>' + $ChangelogVersionPattern + '))(?=[ \t\r\n]|$)[^\r\n]*(?:\r?\n|$)'

function Set-ChangelogAsOf {
    param(
        [AllowEmptyString()][string]$ExistingContent,
        [AllowEmptyString()][string]$Content,
        [DateTimeOffset]$AsOfUtc = [DateTimeOffset]::UtcNow
    )

    $textLineOffsets = [System.Collections.Generic.HashSet[int]]::new()
    $null = Get-ChangelogMarkdownHeadings -Content $Content -TextLineOffsets $textLineOffsets
    $heading = [regex]::Matches($Content, $ChangelogHeadingPattern) |
        Where-Object { $textLineOffsets.Contains($_.Index) } |
        Select-Object -First 1
    if ($null -eq $heading) {
        return $Content
    }

    # Only the file header is generated metadata. Released sections may contain
    # the same words and must remain byte-for-byte authoritative. Literal header
    # examples are excluded by the same Markdown scan used for navigation.
    $prefix = $Content.Substring(0, $heading.Index)
    $stamp = [regex]::Matches($prefix, '(?m)^As of: \d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} UTC\.[ \t]*(?=\r?$)') |
        Where-Object { $textLineOffsets.Contains($_.Index) } |
        Select-Object -First 1
    if ($null -ne $stamp -and [string]::Equals($ExistingContent, $Content, [StringComparison]::Ordinal)) {
        return $ExistingContent
    }

    $timestamp = $AsOfUtc.UtcDateTime.ToString('yyyy-MM-dd HH:mm:ss', [Globalization.CultureInfo]::InvariantCulture)
    $line = "As of: $timestamp UTC."
    if ($null -ne $stamp) {
        $prefix = $prefix.Remove($stamp.Index, $stamp.Length).Insert($stamp.Index, $line)
    }
    else {
        $newLine = if ($Content.Contains("`r`n")) { "`r`n" } else { "`n" }
        $anchor = $null
        foreach ($pattern in @(
            '(?m)^All notable changes to this project will be documented in this file\.[ \t]*(?:\r?\n|$)',
            '(?m)^# Changelog[ \t]*(?:\r?\n|$)'
        )) {
            $anchor = [regex]::Matches($prefix, $pattern) |
                Where-Object { $textLineOffsets.Contains($_.Index) } |
                Select-Object -First 1
            if ($null -ne $anchor) { break }
        }

        if ($null -ne $anchor) {
            $prefix = $prefix.Insert($anchor.Index + $anchor.Length, $newLine + $line + $newLine)
        }
        else {
            $prefix = $line + $newLine + $newLine + $prefix
        }
    }

    return $prefix + $Content.Substring($heading.Index)
}

function Get-ReachableStableTags {
    param([Parameter(Mandatory = $true)][string]$RepoRoot)

    $tags = @(git -C $RepoRoot tag --merged HEAD --sort=-version:refname --list 'v[0-9]*')
    if ($LASTEXITCODE -ne 0) { throw 'Could not read reachable release tags.' }
    return @($tags | Where-Object { $_ -match '^v\d+\.\d+\.\d+$' })
}

function Get-ChangelogUnreleased {
    param([Parameter(Mandatory = $true)][string]$RepoRoot)

    $previousTag = @(Get-ReachableStableTags -RepoRoot $RepoRoot) | Select-Object -First 1
    $rangeArguments = @()
    if ($previousTag) { $rangeArguments = @('--', "$previousTag..HEAD") }
    return [pscustomobject]@{
        PreviousTag = $previousTag
        # With an explicit stable..HEAD range, --unreleased would exclude
        # commits at prerelease-tagged HEAD even when those tags are ignored.
        # git-cliff will render the untagged range as [Unreleased] by default.
        Arguments = @('--ignore-tags', $ChangelogPrereleaseTagPattern)
        BootstrapArguments = @('--ignore-tags', $ChangelogPrereleaseTagPattern)
        RangeArguments = $rangeArguments
    }
}

function Get-ChangelogRelease {
    param([Parameter(Mandatory = $true)][string]$RepoRoot, [Parameter(Mandatory = $true)][string]$Tag)

    if ($Tag -cnotmatch $ChangelogTagPattern) {
        throw "Expected a release tag (vX.Y.Z or vX.Y.Z-prerelease), got '$Tag'."
    }

    $version = [version](($Tag.TrimStart('v') -split '-')[0])
    $previousTag = @(Get-ReachableStableTags -RepoRoot $RepoRoot) | Where-Object {
        [version]$_.Substring(1) -lt $version
    } | Select-Object -First 1
    $rangeArguments = @()
    if ($previousTag) { $rangeArguments = @('--', "$previousTag..HEAD") }

    # Ignore all earlier prerelease tags and this release's tag so retries
    # regenerate the entire range, even when the tag exists locally.
    $targetTagPattern = '^v?' + [regex]::Escape($Tag.TrimStart('v')) + '$'
    $ignoredTags = '(' + $targetTagPattern + '|' + $ChangelogPrereleaseTagPattern + ')'
    $arguments = @('--tag', $Tag, '--ignore-tags', $ignoredTags)
    return [pscustomobject]@{
        PreviousTag = $previousTag
        Arguments = $arguments
        SectionArguments = $arguments
        RangeArguments = $rangeArguments
    }
}

function Get-ChangelogReleaseHeadings {
    param([AllowEmptyString()][string]$Content, [switch]$ValidatePrefix)

    # Use the same Markdown boundaries as navigation. Examples in fences,
    # comments and HTML blocks must never become editable release sections.
    $releases = @{}
    foreach ($match in [regex]::Matches($Content, $ChangelogHeadingPattern)) {
        $releases[$match.Index] = $match
    }

    $inPrefix = $true
    foreach ($heading in Get-ChangelogMarkdownHeadings -Content $Content) {
        if ($heading.Level -eq 1 -and $releases.ContainsKey($heading.Index)) {
            $inPrefix = $false
            $releases[$heading.Index]
        }
        elseif ($ValidatePrefix -and $inPrefix -and $heading.Text -in @('Unreleased', '[Unreleased]')) {
            throw 'A manual Unreleased heading precedes the generated releases. Move its notes to the appropriate release before regenerating. Only # [Unreleased] is generated.'
        }
    }
}

function Split-ChangelogContent {
    param([AllowEmptyString()][string]$Content, [string]$Tag)

    $headings = @(Get-ChangelogReleaseHeadings -Content $Content -ValidatePrefix)
    if ($headings.Count -eq 0) {
        return [pscustomobject]@{ Prefix = $Content; ReleasedHistory = '' }
    }

    $history = New-Object System.Text.StringBuilder
    for ($i = 0; $i -lt $headings.Count; $i++) {
        $heading = $headings[$i]
        $version = $heading.Groups['Version'].Value
        $isTemporary = $version -eq 'Unreleased' -or $version -match $ChangelogPrereleaseTagPattern
        $isTarget = $Tag -and $version.TrimStart('v') -eq $Tag.TrimStart('v')
        if ($isTemporary -or $isTarget) { continue }

        $end = if ($i + 1 -lt $headings.Count) { $headings[$i + 1].Index } else { $Content.Length }
        [void]$history.Append($Content.Substring($heading.Index, $end - $heading.Index))
    }

    return [pscustomobject]@{
        Prefix = $Content.Substring(0, $headings[0].Index)
        ReleasedHistory = $history.ToString()
    }
}

. (Join-Path $PSScriptRoot 'Changelog-TableOfContents.ps1')
