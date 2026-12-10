#Requires -Version 7.0
# Focused navigation tests; no Git history or repository files are changed.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Changelog-Common.ps1')

function Assert-TocTest {
    param($Condition, [string]$Message)

    if (-not $Condition) {
        throw $Message
    }
}

function Get-ChangelogTocTestTree {
    param([string]$Content)

    $startMarker = '<!-- generated-changelog-toc:start -->'
    $endMarker = '<!-- generated-changelog-toc:end -->'
    $start = $Content.IndexOf($startMarker, [StringComparison]::Ordinal)
    $end = $Content.IndexOf($endMarker, [StringComparison]::Ordinal)
    Assert-TocTest ($start -ge 0 -and $end -gt $start) 'Generated changelog navigation markers are missing or out of order'
    $innerStart = $start + $startMarker.Length
    $html = $Content.Substring($innerStart, $end - $innerStart)
    $tree = New-Object System.Xml.XmlDocument
    $tree.LoadXml('<toc>' + $html + '</toc>')
    Assert-TocTest ($tree.SelectNodes('/toc/details').Count -eq 1) 'The navigation must have one outer details element'
    Assert-TocTest ($tree.SelectSingleNode('/toc/details/summary').InnerText -ceq 'Release ToC') 'The outer summary must read Release ToC'
    Assert-TocTest ($tree.SelectNodes('//*[@open]').Count -eq 0) 'Generated navigation must be collapsed at every level'
    Assert-TocTest ($tree.SelectNodes('//h1 | //h2 | //h3 | //h4 | //h5 | //h6').Count -eq 0) 'Navigation must not introduce headings that change document anchors'
    return ,$tree
}

function Assert-ChangelogTocLinks {
    param([string]$Content, [string[]]$Expected)

    $tree = Get-ChangelogTocTestTree -Content $Content
    $actual = @($tree.SelectNodes('//a') | ForEach-Object { $_.GetAttribute('href') })
    Assert-TocTest (($actual -join "`n") -ceq ($Expected -join "`n")) (
        "Wrong navigation links. Expected: $($Expected -join ', '); actual: $($actual -join ', ')"
    )
}

function Assert-NoChangelogToc {
    param([string]$Content, [string]$Message)

    Assert-TocTest (-not $Content.Contains('<!-- generated-changelog-toc:') -and
        -not $Content.Contains('<summary>Release ToC</summary>')) $Message
}

function Test-ChangelogTableOfContents {
    $startMarker = '<!-- generated-changelog-toc:start -->'
    $endMarker = '<!-- generated-changelog-toc:end -->'
    $intro = 'All notable changes to this project will be documented in this file.'
    $stamp = 'As of: 2026-12-10 14:30:00 UTC.'

    foreach ($newLine in @("`n", "`r`n")) {
        $header = @('# Changelog', '', $intro, '', $stamp, '') -join $newLine
        $notes = @(
            '', '## Unreleased', '', 'Manual header notes — preserve exactly.', '',
            '## Added', '', '<details open><summary>Maintainer notes</summary>',
            'Keep this manually expanded section.', '</details>', ''
        ) -join $newLine
        $history = @(
            '# [Unreleased]', '', '## Added', '', '- New entry.', '', '## Fixed', '', '- Fixed entry.', '',
            '# [v2.6.2] - 2026-11-03', '', '## Added', '', '- Older entry.', '',
            '## Build & Repository', '', '- Historical text — retain punctuation and spaces.  ', '',
            '# v2.3.0 - May 19, 2026', '', 'Historical release without subheadings.', ''
        ) -join $newLine
        $content = $header + $notes + $newLine + $history
        $updated = Set-ChangelogTableOfContents -Content $content
        Assert-ChangelogTocLinks $updated @(
            '#unreleased-1', '#added-1', '#fixed', '#v262---2026-11-03',
            '#added-2', '#build--repository', '#v230---may-19-2026'
        )
        $tree = Get-ChangelogTocTestTree $updated
        Assert-TocTest ($tree.SelectNodes('//details').Count -eq 3) 'Only releases with H2 children should have nested details'
        Assert-TocTest ($tree.SelectNodes('/toc/details/ul/li').Count -eq 3) 'Manual header headings must not become releases'
        Assert-TocTest ($tree.SelectNodes('/toc/details/ul/li/details/summary/a').Count -eq 2) 'Expandable releases need clickable summary links'
        Assert-TocTest ($tree.SelectNodes('/toc/details/ul/li/details/ul/li/a').Count -eq 4) 'H2 links must belong to their release'
        Assert-TocTest ($tree.SelectSingleNode('/toc/details/ul/li[3]/a').GetAttribute('href') -ceq '#v230---may-19-2026') 'A release without children must remain a clickable leaf'
        Assert-TocTest ($tree.SelectSingleNode('//a[@href="#build--repository"]').InnerText -ceq 'Build & Repository') 'HTML encoding changed a child label'
        Assert-TocTest ($updated.IndexOf($startMarker) -gt $updated.IndexOf($stamp) -and
            $updated.IndexOf($endMarker) -lt $updated.IndexOf('## Unreleased')) 'Navigation must follow the existing timestamp and precede manual header notes'
        Assert-TocTest ($updated.EndsWith($notes + $newLine + $history, [StringComparison]::Ordinal)) 'Navigation changed manual notes or released-history bytes'
        Assert-TocTest ((Set-ChangelogTableOfContents -Content $updated) -ceq $updated) 'Repeated navigation generation is not idempotent'

        if ($newLine -ceq "`r`n") {
            Assert-TocTest ($updated -cnotmatch '(?<!\r)\n') 'Navigation introduced LF-only lines into a CRLF document'
        }

        # Bare Unreleased is a manual heading, but still consumes GitHub's first anchor.
        $manualH1 = Set-ChangelogTableOfContents -Content $content.Replace('## Unreleased', '# Unreleased')
        Assert-ChangelogTocLinks $manualH1 @(
            '#unreleased-1', '#added-1', '#fixed', '#v262---2026-11-03',
            '#added-2', '#build--repository', '#v230---may-19-2026'
        )

        $start = $updated.IndexOf($startMarker)
        $end = $updated.IndexOf($endMarker) + $endMarker.Length
        $staleBlock = $startMarker + $newLine +
            '<details open><summary>Old navigation</summary><a href="#obsolete">Obsolete</a></details>' +
            $newLine + $endMarker
        $stale = $updated.Substring(0, $start) + $staleBlock + $updated.Substring($end)
        $repaired = Set-ChangelogTableOfContents -Content $stale
        Assert-TocTest ($repaired -ceq $updated) 'Stale navigation replacement changed content outside its managed block'
        Assert-TocTest ([regex]::Matches($repaired, [regex]::Escape($startMarker)).Count -eq 1) 'Navigation replacement duplicated the header block'

        # Markers documented inside a release are history, not another managed header.
        $historicalExample = $newLine + $startMarker + $newLine +
            '<details><summary>Historical example</summary></details>' + $newLine + $endMarker + $newLine
        $withExample = Set-ChangelogTableOfContents -Content ($content + $historicalExample)
        Assert-TocTest ($withExample.EndsWith($history + $historicalExample, [StringComparison]::Ordinal)) 'Navigation rewrote an example in released history'
        Assert-TocTest ((Set-ChangelogTableOfContents -Content $withExample) -ceq $withExample) 'A historical marker example prevents idempotent refresh'
    }

    $release = "# [Unreleased]`n`n## Added`n`n- Entry.`n"
    foreach ($prefix in @(
        "# Changelog`n`n$intro`n`n",
        "# Changelog`n`n",
        "# Changelog`n"
    )) {
        $note = "<!-- Adjacent manual header note -->`n`n"
        $updated = Set-ChangelogTableOfContents -Content ($prefix + $note + $release)
        Assert-ChangelogTocLinks $updated @('#unreleased', '#added')
        Assert-TocTest ($updated.StartsWith($prefix, [StringComparison]::Ordinal)) 'Navigation moved ahead of the standard introduction or title'
        Assert-TocTest ($updated.IndexOf($endMarker) -lt $updated.IndexOf($note)) 'Navigation was inserted after manually maintained header notes'
        Assert-TocTest ($updated.EndsWith($note + $release, [StringComparison]::Ordinal)) 'Header fallback changed manual text or release bytes'
        Assert-TocTest ((Set-ChangelogTableOfContents -Content $updated) -ceq $updated) 'Adjacent manual header notes cause navigation whitespace to accumulate'
    }

    $markdownNote = "Manual **note** beside the original title.`n`n"
    $updated = Set-ChangelogTableOfContents -Content ("# Changelog`n" + $markdownNote + $release)
    Assert-TocTest ($updated.Contains($endMarker + "`n`n" + $markdownNote)) 'Navigation needs a blank line before adjacent manual Markdown'
    Assert-TocTest ($updated.EndsWith($markdownNote + $release, [StringComparison]::Ordinal)) 'Navigation changed an adjacent manual Markdown note'
    Assert-TocTest ((Set-ChangelogTableOfContents -Content $updated) -ceq $updated) 'Adjacent manual Markdown causes navigation whitespace to accumulate'

    $customHeader = "Maintainer's custom introduction.`n`n"
    $updated = Set-ChangelogTableOfContents -Content ($customHeader + $release)
    Assert-TocTest ($updated.StartsWith($startMarker, [StringComparison]::Ordinal)) 'A custom header without standard anchors needs navigation at the start'
    Assert-TocTest ($updated.EndsWith($customHeader + $release, [StringComparison]::Ordinal)) 'Start-of-document fallback changed existing bytes'
    Assert-TocTest ((Set-ChangelogTableOfContents -Content $updated) -ceq $updated) 'Start-of-document navigation is not idempotent'

    $withoutRelease = "# Changelog`n`n$intro`n`n## Maintainer notes`n`nNo published sections yet.`n"
    Assert-TocTest ((Set-ChangelogTableOfContents -Content $withoutRelease) -ceq $withoutRelease) 'Navigation invented a release in an empty changelog'

    $headerExample = @(
        '```html', $startMarker, '<details><summary>Literal example</summary></details>',
        $endMarker, '```', '', ''
    ) -join "`n"
    $updated = Set-ChangelogTableOfContents -Content ("# Changelog`n`n" + $headerExample + $release)
    Assert-ChangelogTocLinks $updated @('#unreleased', '#added')
    Assert-TocTest ($updated.EndsWith($headerExample + $release, [StringComparison]::Ordinal)) 'Navigation replaced a fenced example in the manual header'
    Assert-TocTest ((Set-ChangelogTableOfContents -Content $updated) -ceq $updated) 'Fenced header marker examples prevent idempotent refresh'

    # Literal examples must not become insertion anchors, even when they match
    # a higher-priority timestamp or precede a genuine introduction/title.
    foreach ($newLine in @("`n", "`r`n")) {
        $releaseBody = @('# [Unreleased]', '', '## Added', '', '- Entry.', '') -join $newLine
        foreach ($literal in @(
            @{ Start = '```text'; End = '```' },
            @{ Start = '~~~text'; End = '~~~' },
            @{ Start = '<!--'; End = '-->' },
            @{ Start = '<pre>'; End = '</pre>' }
        )) {
            $example = @(
                $literal.Start, 'As of: 2000-01-01 00:00:00 UTC.', $intro,
                '# Changelog', $literal.End, '', ''
            ) -join $newLine
            foreach ($realAnchor in @($stamp, $intro, '# Changelog')) {
                $header = "Maintainer's header.${newLine}${newLine}" + $example + $realAnchor + $newLine + $newLine
                $updated = Set-ChangelogTableOfContents -Content ($header + $releaseBody)
                Assert-ChangelogTocLinks $updated @('#unreleased', '#added')
                Assert-TocTest ($updated.StartsWith($header, [StringComparison]::Ordinal)) 'A literal anchor displaced the genuine header anchor'
                Assert-TocTest ($updated.Contains($realAnchor + $newLine + $newLine + $startMarker)) 'Navigation was not placed immediately after the genuine anchor'
                Assert-TocTest ($updated.Contains($example)) 'Navigation changed a literal header example'
                Assert-TocTest ($updated.EndsWith($releaseBody, [StringComparison]::Ordinal)) 'Literal-anchor filtering changed release content'
                Assert-TocTest ((Set-ChangelogTableOfContents -Content $updated) -ceq $updated) 'A literal insertion anchor causes duplicate navigation on refresh'
                Assert-TocTest ([regex]::Matches($updated, [regex]::Escape($startMarker)).Count -eq 1) 'Literal-anchor handling duplicated navigation'
            }

            $header = "Maintainer's custom header.${newLine}${newLine}" + $example
            $updated = Set-ChangelogTableOfContents -Content ($header + $releaseBody)
            Assert-TocTest ($updated.StartsWith($startMarker, [StringComparison]::Ordinal)) 'Only literal candidate anchors must use the start-of-document fallback'
            Assert-TocTest ($updated.EndsWith($header + $releaseBody, [StringComparison]::Ordinal)) 'Literal-only anchors changed the original document'
            Assert-TocTest ((Set-ChangelogTableOfContents -Content $updated) -ceq $updated) 'Literal-only anchors prevent idempotent navigation'
        }
    }
    Write-Host 'PASS: nested collapsed release navigation, exact anchors, header placement, preservation, replacement, and idempotence.'
}

Test-ChangelogTableOfContents
