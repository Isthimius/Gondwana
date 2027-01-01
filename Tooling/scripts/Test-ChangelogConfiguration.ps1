#Requires -Version 7.0
# Read the checkout for project coverage. Generator tests write only to isolated Git history.
$ErrorActionPreference = 'Stop'
function Assert($Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

function Test-SolutionChangelogRegistration {
    . "$PSScriptRoot/Changelog-ProjectGroups.ps1"

    # Check the real solution before the generator tests replace the registry in an isolated fixture.
    $solution = Get-Content -LiteralPath "$PSScriptRoot/../../Gondwana.sln" -Raw
    $projects = [regex]::Matches($solution, '(?im)^\s*Project\("[^"]+"\)\s*=\s*"[^"]+",\s*"([^"]+\.csproj)"')
    Assert ($projects.Count -gt 0) 'No C# projects found in Gondwana.sln. Check the solution format.'

    $registered = @($ChangelogProjects | Where-Object Path | ForEach-Object Path)
    $shared = @($ChangelogProjects | Where-Object {
        $_.IncludeInRootChangelog -and $_.IncludePaths -ccontains 'Tooling/Studio/Shared/**/*'
    })
    $missing = foreach ($match in $projects) {
        $path = $match.Groups[1].Value.Replace('\', '/')
        if ($path -clike 'Testing/*' -or $path -clike 'Games/*/Tests/*.Tests.csproj') {
            continue
        }

        # Shared Studio libraries are covered by a single root-only group.
        if ($path -clike 'Tooling/Studio/Shared/*' -and $shared.Count -gt 0) {
            continue
        }

        $folder = [IO.Path]::GetDirectoryName($path).Replace('\', '/')
        if ($registered -cnotcontains $folder) {
            $path
        }
    }

    Assert (-not $missing) "Register these solution projects in Changelog-ProjectGroups.ps1: $($missing -join ', ')"

    $video = @($ChangelogProjects | Where-Object Path -CEQ 'Tooling/Studio/Plugin/Gondwana.Tooling.Studio.Plugin.Video')
    Assert ($video.Count -eq 1 -and $video[0].GenerateChangelog -and $video[0].IncludeInRootChangelog) 'Video requires both project and root changelogs.'
}

Test-SolutionChangelogRegistration

function Assert-ReleaseDownloads([string]$Version) {
    $script = Join-Path $PSScriptRoot 'Add-ReleaseDownloads.ps1'
    $original = Get-Content RELEASE_NOTES.md -Raw
    & $script -Tag "v$Version"
    $notes = Get-Content RELEASE_NOTES.md -Raw
    $prefix = "https://github.com/Isthimius/Gondwana/releases/download/v$Version"
    Assert ($notes.StartsWith('## Downloads') -and $notes.EndsWith($original)) 'Downloads changed the original notes'
    Assert ($notes.Contains("$prefix/Gondwana-Studio-Setup.exe")) 'Installer link targets the wrong release'
    Assert ($notes.Contains("$prefix/Gondwana-$Version-binaries.zip")) 'Portable ZIP link targets the wrong release'
    Assert ($notes.Contains("https://www.nuget.org/packages/Gondwana/$Version")) 'NuGet link targets the wrong release'
    & $script -Tag "v$Version"
    Assert ((Get-Content RELEASE_NOTES.md -Raw) -ceq $notes) 'Retry duplicated download links'
}

function Assert-BreakingSection([string]$Content, [int]$ExpectedEntries) {
    $headings = [regex]::Matches($Content, '(?m)^# (?:\[Unreleased\]|\[?v\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?\]?)(?=[ \r\n]|$)')
    Assert ($headings.Count -gt 0) 'No release heading found for breaking-change assertions'
    $start = $headings[0].Index
    $end = if ($headings.Count -gt 1) { $headings[1].Index } else { $Content.Length }
    $section = $Content.Substring($start, $end - $start)
    $warning = '> **WARNING: This release contains breaking changes.**'
    $warningPattern = [regex]::Escape($warning)
    $warningCount = [regex]::Matches($section, "(?m)^$warningPattern\r?$").Count
    Assert ($warningCount -eq [int]($ExpectedEntries -gt 0)) 'Current release must contain exactly one warning if and only if it has breaking entries'
    Assert ([regex]::Matches($section, '(?m)^- \*\*\[BREAKING\]\*\* ').Count -eq $ExpectedEntries) 'Wrong number of breaking-change entries'
    if ($ExpectedEntries -gt 0) {
        Assert ($section -cmatch ('\A#[^\r\n]*\r?\n(?:[ \t]*\r?\n)+' + $warningPattern + '(?=\r?\n|$)')) 'Breaking-change warning is not directly below the release heading'
    }
}
function Invoke-TestGit {
    & git @args | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "git failed: $args" }
}
. "$PSScriptRoot/Changelog-Common.ps1"
# Inject distinct times so idempotence cannot pass just because two runs finish
# in the same second. Preserve either newline style and all non-header bytes.
foreach ($newLine in @("`n", "`r`n")) {
    $intro = 'All notable changes to this project will be documented in this file.'
    $prefix = "# Changelog${newLine}${newLine}$intro${newLine}${newLine}## Maintained notes${newLine}${newLine}Keep this note.${newLine}${newLine}"
    $history = "# [v1.0.0] - 2000-01-01${newLine}${newLine}As of: 2000-01-01 00:00:00 UTC.${newLine}Released text — preserved.${newLine}"
    $unstamped = $prefix + "# [Unreleased]${newLine}${newLine}- Added fixture.${newLine}${newLine}" + $history
    $firstStamp = 'As of: 2026-12-10 13:15:00 UTC.'
    $secondStamp = 'As of: 2026-12-11 14:30:00 UTC.'
    $first = Set-ChangelogAsOf -ExistingContent $unstamped -Content $unstamped -AsOfUtc ([DateTimeOffset]'2026-12-10T08:15:00-05:00')
    Assert ($first.Contains("$intro${newLine}${newLine}$firstStamp${newLine}${newLine}")) 'Timestamp is not UTC or is not below the introduction'
    Assert ($first.Replace("$firstStamp${newLine}${newLine}", '') -ceq $unstamped) 'Initial timestamp changed existing notes or newline style'
    $unchanged = Set-ChangelogAsOf -ExistingContent $first -Content $first -AsOfUtc ([DateTimeOffset]'2026-12-11T14:30:00Z')
    Assert ($unchanged -ceq $first) 'Identical output advanced the timestamp'
    $changed = $first.Replace('- Added fixture.', '- Added feature.')
    $refreshed = Set-ChangelogAsOf -ExistingContent $first -Content $changed -AsOfUtc ([DateTimeOffset]'2026-12-11T14:30:00Z')
    Assert ($refreshed -ceq $changed.Replace($firstStamp, $secondStamp)) 'Changed output did not update exactly the header timestamp'
    Assert ($refreshed.EndsWith($history)) 'Timestamp refresh modified released history'
    $custom = "# Changelog${newLine}${newLine}# [Unreleased]${newLine}${newLine}- Custom header.${newLine}"
    $customStamped = Set-ChangelogAsOf -ExistingContent $custom -Content $custom -AsOfUtc ([DateTimeOffset]'2026-12-10T13:15:00Z')
    Assert ($customStamped.StartsWith("# Changelog${newLine}${newLine}$firstStamp${newLine}${newLine}# [Unreleased]")) 'Custom header did not receive its fallback timestamp'
}
. (Join-Path $PSScriptRoot 'Test-ChangelogTableOfContents.ps1')

# Both metadata passes must agree about literal examples and unchanged output.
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
            '# Changelog', '## Unreleased', '# [Unreleased]', $literal.End, '', ''
        ) -join $newLine
        foreach ($realAnchor in @($intro, '# Changelog', 'Maintainer notes.')) {
            $source = $example + $realAnchor + $newLine + $newLine + $releaseBody
            $parts = Split-ChangelogContent -Content $source
            Assert ($parts.Prefix.Contains($example)) 'A literal release heading split the changelog prefix'
            $withToc = Set-ChangelogTableOfContents -Content $source
            $stamped = Set-ChangelogAsOf -ExistingContent $source -Content $withToc -AsOfUtc ([DateTimeOffset]'2026-12-10T13:15:00Z')
            Assert ($stamped.Contains($example)) 'Combined metadata changed a literal header example'
            Assert ($stamped.Contains($firstStamp)) 'Literal examples prevented the real header timestamp'
            Assert ($stamped.IndexOf($firstStamp) -lt $stamped.IndexOf('<!-- generated-changelog-toc:start -->')) 'The timestamp must precede navigation'
            Assert ($stamped.EndsWith($releaseBody, [StringComparison]::Ordinal)) 'Combined metadata changed release content'
            Assert-ChangelogTocLinks $stamped @('#unreleased', '#added')
            $refreshedToc = Set-ChangelogTableOfContents -Content $stamped
            $unchanged = Set-ChangelogAsOf -ExistingContent $stamped -Content $refreshedToc -AsOfUtc ([DateTimeOffset]'2026-12-11T14:30:00Z')
            Assert ($unchanged -ceq $stamped) 'Combined metadata advanced the timestamp or changed identical output'
        }
        $literalOnly = Set-ChangelogAsOf -ExistingContent $example -Content $example -AsOfUtc ([DateTimeOffset]'2026-12-10T13:15:00Z')
        Assert ($literalOnly -ceq $example) 'A literal release heading must not create a file timestamp'
    }
}

$fixture = Join-Path ([IO.Path]::GetTempPath()) ('gondwana-config-' + [guid]::NewGuid().ToString('N'))
$oldNumber = $env:CHANGELOG_PR_NUMBER
$oldCommits = $env:CHANGELOG_PR_COMMITS
try {
    New-Item "$fixture/Tooling/scripts" -ItemType Directory -Force | Out-Null
    Copy-Item "$PSScriptRoot/Generate-*-Changelog*.ps1" "$fixture/Tooling/scripts"
    Copy-Item "$PSScriptRoot/Changelog-*.ps1" "$fixture/Tooling/scripts"
    Copy-Item "$PSScriptRoot/Extract-ReleaseNotes.ps1" "$fixture/Tooling/scripts"
    Copy-Item "$PSScriptRoot/../../cliff.toml" $fixture
    Push-Location $fixture
    Invoke-TestGit init --quiet
    Invoke-TestGit config user.name 'Test'
    Invoke-TestGit config user.email 'test@example.com'
    $rootHistory = "# [v1.0.0] - 2000-01-01`r`n`r`nReleased root text — preserved.`r`n"
    $projectHistory = "# v1.0.0 - January 01, 2000`r`n`r`nReleased project text — preserved.`r`n"
    [IO.File]::WriteAllText("$fixture/CHANGELOG.md", "# Changelog`r`n`r`n$rootHistory")
    $metadata = '$ChangelogProjects = @(' + "`n"
    foreach ($name in @('Both', 'ProjectOnly', 'RootOnly', 'Neither')) {
        New-Item $name -ItemType Directory | Out-Null
        Set-Content "$name/code.txt" 'initial'
        $generate = $name -in @('Both', 'ProjectOnly')
        $include = $name -in @('Both', 'RootOnly')
        $metadata += "[pscustomobject]@{ Path = '$name'; RootName = '$name'; GenerateChangelog = `$$generate; IncludeInRootChangelog = `$$include }`n"
    }
    $metadata += ')'
    Set-Content Tooling/scripts/Changelog-ProjectGroups.ps1 $metadata
    Invoke-TestGit add .
    Invoke-TestGit commit -qm 'feat: initial fixture'
    $initialSection = (& ./Tooling/scripts/Generate-Root-Changelog.ps1 -SectionOnly -Tag v1.0.0) -join "`n"
    Assert ($initialSection.Contains('Initial fixture')) 'First release without earlier tags lost its commits'
    Assert ($initialSection -notmatch '(?m)^As of: ') 'Section-only output included file metadata'
    Assert-BreakingSection $initialSection 0
    Assert-NoChangelogToc $initialSection 'SectionOnly included header navigation'
    Invoke-TestGit tag v1.0.0
    foreach ($name in @('Both', 'ProjectOnly', 'RootOnly', 'Neither')) {
        Add-Content "$name/code.txt" 'changed'
        Invoke-TestGit add .
        Invoke-TestGit commit -q -m "feat: update $name" -m 'No CHANGELOG.md edits.'
    }
    Add-Content Both/code.txt 'breaking API'
    Invoke-TestGit add Both/code.txt
    Invoke-TestGit commit -q -m 'refactor(core)!: replace Both API (#125)' -m 'Updated the Unreleased changelog.'
    Add-Content Both/code.txt 'breaking behavior'
    Invoke-TestGit add Both/code.txt
    Invoke-TestGit commit -qm 'fix!: remove legacy Both behavior'
    Add-Content RootOnly/code.txt 'breaking protocol'
    Invoke-TestGit add RootOnly/code.txt
    Invoke-TestGit commit -q -m 'feat: replace root protocol' -m 'Changelog tests passed.' -m 'BREAKING CHANGE: old protocol removed'
    Add-Content Both/code.txt 'ordinary punctuation'
    Invoke-TestGit add Both/code.txt
    Invoke-TestGit commit -q -m 'fix: keep existing API!' -m 'Document the [skip release notes] marker.'
    Add-Content Both/code.txt 'marked in body'
    Invoke-TestGit add Both/code.txt
    Invoke-TestGit commit -q -m 'fix: hidden change in body' -m '[SKIP RELEASE NOTES]'
    foreach ($subject in @(
        'feat: add changelog navigation (#126)',
        'docs: update changelog for v2.0.0',
        'docs: update changelog for v2.0.0 (#700)',
        'chore: update CHANGELOG for v2.0.0-rc.1 (#701)',
        'chore: update CHANGELOG for v2.0.0-beta.1',
        'docs: update unreleased changelogs (#300)',
        'fix: hidden change [skip release notes]'
    )) {
        Add-Content Both/code.txt $subject
        Invoke-TestGit add Both/code.txt
        Invoke-TestGit commit -qm $subject
    }
    $env:CHANGELOG_PR_NUMBER = '123'
    $env:CHANGELOG_PR_COMMITS = '|' + ((& git rev-list v1.0.0..HEAD) -join '|') + '|'
    $root = './Tooling/scripts/Generate-Root-Changelog.ps1'
    $projects = './Tooling/scripts/Generate-Project-Changelogs.ps1'
    $rootBeforePreview = [Convert]::ToBase64String([IO.File]::ReadAllBytes("$fixture/CHANGELOG.md"))
    $rootPreview = (& $root -PreviewOnly 6>&1 | Out-String)
    $projectPreview = (& $projects -PreviewOnly 6>&1 | Out-String)
    [void](Get-ChangelogTocTestTree $rootPreview)
    Assert ([regex]::Matches($projectPreview, '<!-- generated-changelog-toc:start -->').Count -eq 2) 'Project bootstrap previews omitted navigation for an enabled output'
    Assert (-not (Test-Path Both/CHANGELOG.md)) 'Preview wrote a project file'
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes("$fixture/CHANGELOG.md")) -ceq $rootBeforePreview) 'Preview changed root bytes'
    & $root
    & $projects
    $content = Get-Content CHANGELOG.md -Raw
    $bothContent = Get-Content Both/CHANGELOG.md -Raw
    foreach ($generated in @($content, $bothContent)) {
        Assert ($generated -match '(?m)^As of: \d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} UTC\.\r?$') 'Generated root or bootstrapped project is missing its timestamp'
        Assert ($generated.Contains('Add changelog navigation ([#126](https://github.com/Isthimius/Gondwana/pull/126))')) 'A feature mentioning changelog in its title was skipped'
        Assert ($generated -notmatch 'Update changelog for v2\.0\.0|Update unreleased changelogs|Hidden change') 'Automated or explicitly skipped commit leaked into release notes'
        Assert ($generated -cnotmatch '(?m)^#{2,3} (Feat|Refactor)\r?$') 'Breaking change with changelog in its body used a raw commit type'
        Assert ($generated -cmatch '(?m)^#{2,3} Refactoring\r?\n\r?\n- \*\*\[BREAKING\]\*\* Replace Both API') 'Wrong category or spacing for breaking refactor'
        Assert ($generated -notmatch '(?:\r?\n){3,}') 'Generated content has consecutive blank lines'
    }
    Assert-BreakingSection $content 3
    Assert-BreakingSection $bothContent 2
    Assert-BreakingSection (Get-Content ProjectOnly/CHANGELOG.md -Raw) 0
    Assert-ChangelogTocLinks $content @('#unreleased', '#both', '#rootonly', '#v100---2000-01-01')
    $projectToc = Get-ChangelogTocTestTree $bothContent
    Assert ($projectToc.SelectNodes('/toc/details/ul/li/details').Count -eq 2) 'Project bootstrap must include current and historical release navigation'
    Assert ($projectToc.SelectSingleNode('/toc/details/ul/li[1]/details/summary/a').GetAttribute('href') -ceq '#unreleased') 'Project bootstrap lost its current release link'
    $categories = @($projectToc.SelectNodes('/toc/details/ul/li[1]/details/ul/li/a') | ForEach-Object { $_.GetAttribute('href') })
    Assert (($categories -join ',') -ceq '#added,#fixed,#refactoring') 'Project navigation must list H2 change categories, not root project names'
    Assert ($projectToc.SelectSingleNode('/toc/details/ul/li[2]/details/ul/li/a').GetAttribute('href') -ceq '#added-1') 'Project bootstrap did not disambiguate historical category anchors'
    [void](Get-ChangelogTocTestTree (Get-Content ProjectOnly/CHANGELOG.md -Raw))
    foreach ($breakingContent in @($content, $bothContent)) {
        Assert ($breakingContent.Contains('- **[BREAKING]** Replace Both API ([#125](https://github.com/Isthimius/Gondwana/pull/125))')) 'Squash PR link or scoped breaking marker was lost'
        Assert ($breakingContent.Contains('- **[BREAKING]** Remove legacy Both behavior')) 'Unscoped breaking marker was lost'
        Assert ($breakingContent.Contains('- Keep existing API!')) 'Ordinary punctuation was marked as breaking'
    }
    Assert ($content.Contains('- **[BREAKING]** Replace root protocol')) 'Breaking footer was not recognized'
    foreach ($name in @('Both', 'ProjectOnly', 'RootOnly', 'Neither')) {
        Assert ((Test-Path "$name/CHANGELOG.md") -eq ($name -in @('Both', 'ProjectOnly'))) "Wrong project output for $name"
        Assert (($content -match "(?m)^## $name\r?$") -eq ($name -in @('Both', 'RootOnly'))) "Wrong root output for $name"
    }
    Assert ($content.Contains('https://github.com/Isthimius/Gondwana/pull/123')) 'Missing PR link'
    Assert ($content.EndsWith($rootHistory)) 'Root released history changed'
    Assert ((Get-Content Both/CHANGELOG.md -Raw) -match '# v1.0.0') 'Bootstrap lost tagged history'

    # Repairing only navigation still changes the snapshot, so the real
    # generators must update its timestamp after refreshing the managed block.
    $oldStamp = 'As of: 2000-01-01 00:00:00 UTC.'
    foreach ($path in @('CHANGELOG.md', 'Both/CHANGELOG.md')) {
        $stale = (Get-Content $path -Raw).Replace('<summary>Release ToC</summary>', '<summary>Stale navigation</summary>')
        $stale = [regex]::Replace($stale, '(?m)^As of: [^\r\n]+', $oldStamp)
        [IO.File]::WriteAllText((Join-Path $fixture $path), $stale)
    }
    & $root
    & $projects
    $content = Get-Content CHANGELOG.md -Raw
    $bothContent = Get-Content Both/CHANGELOG.md -Raw
    foreach ($generated in @($content, $bothContent)) {
        Assert (-not $generated.Contains($oldStamp)) 'Navigation-only regeneration left a stale timestamp'
        [void](Get-ChangelogTocTestTree $generated)
    }

    # Existing custom history is authoritative, including CRLF and punctuation.
    foreach ($heading in @('## Unreleased', '# Unreleased', '## [Unreleased]')) {
        $manual = "# Changelog`n`n$heading`n`n- Manual note`n`n# [Unreleased]`n`n$projectHistory"
        [IO.File]::WriteAllText("$fixture/Both/CHANGELOG.md", $manual)
        $rejected = $false
        try { & $projects -Projects Both 3>$null } catch { $rejected = $true }
        Assert $rejected "Generator accepted a duplicate $heading in the prefix"
        Assert ((Get-Content Both/CHANGELOG.md -Raw) -ceq $manual) 'Rejected project refresh altered manual release notes'
    }
    [IO.File]::WriteAllText("$fixture/Both/CHANGELOG.md", "# Changelog`r`n`r`n## Historical implementation notes`r`n`r`n- Manual note preserved`r`n`r`n# [Unreleased]`r`n`r`nStale`r`n`r`n$projectHistory")
    & $projects
    Assert ((Get-Content Both/CHANGELOG.md -Raw).EndsWith($projectHistory)) 'Project released history changed'
    Assert ((Get-Content Both/CHANGELOG.md -Raw).Contains('Manual note preserved')) 'Project refresh lost manually maintained notes'
    $first = Get-Content Both/CHANGELOG.md -Raw
    Assert-ChangelogTocLinks $first @('#unreleased', '#added', '#fixed', '#refactoring', '#v100---january-01-2000')
    & $projects
    & $root
    Assert ((Get-Content Both/CHANGELOG.md -Raw) -ceq $first) 'Project refresh not idempotent'
    Assert ((Get-Content CHANGELOG.md -Raw) -ceq $content) 'Root refresh not idempotent'
    Set-Content Neither/CHANGELOG.md 'Existing disabled history'
    & $projects -Projects @('RootOnly', 'Neither')
    Assert ((Get-Content Neither/CHANGELOG.md).Trim() -ceq 'Existing disabled history') 'Disabled history was modified'
    Assert (-not (Test-Path RootOnly/CHANGELOG.md)) 'Selection bypassed disabled generation'
    $rejected = $false
    try { & $projects -Projects @('Unknown') } catch { $rejected = $true }
    Assert $rejected 'Unknown project was accepted'
    & $projects -Tag v2.0.0
    & $root -Tag v2.0.0
    Assert ((Get-Content Both/CHANGELOG.md -Raw).EndsWith($projectHistory)) 'Tagged project changed history'
    Assert ((Get-Content CHANGELOG.md -Raw).EndsWith($rootHistory)) 'Tagged root changed history'
    Assert ((Get-Content CHANGELOG.md -Raw) -notmatch '\[Unreleased\]') 'Tagged root retained unreleased'
    Remove-Item ProjectOnly/CHANGELOG.md
    & $projects -Projects @('ProjectOnly') -Tag v2.0.0
    Assert ((Get-Content ProjectOnly/CHANGELOG.md -Raw) -match '# v2.0.0') 'Tagged bootstrap missing version'
    Assert ((Get-Content ProjectOnly/CHANGELOG.md -Raw) -notmatch '\[Unreleased\]') 'Tagged bootstrap retained unreleased'
    $taggedRoot = Get-Content CHANGELOG.md -Raw
    $taggedProject = Get-Content Both/CHANGELOG.md -Raw
    Assert-BreakingSection $taggedRoot 3
    Assert-BreakingSection $taggedProject 2
    Assert-BreakingSection (Get-Content ProjectOnly/CHANGELOG.md -Raw) 0
    [void](Get-ChangelogTocTestTree (Get-Content ProjectOnly/CHANGELOG.md -Raw))
    $sectionOnly = (& $root -Tag v2.0.0 -SectionOnly) -join "`n"
    Assert-NoChangelogToc $sectionOnly 'SectionOnly leaked navigation from an existing generated header'
    Assert ($sectionOnly.Contains('Update Both')) 'SectionOnly lost release entries after navigation was added'
    Assert ((Get-Content CHANGELOG.md -Raw) -ceq $taggedRoot) 'SectionOnly changed the generated changelog'
    & $root -Tag v2.0.0
    & $projects -Tag v2.0.0
    Assert ((Get-Content CHANGELOG.md -Raw) -ceq $taggedRoot) 'Untagged release retry duplicated root notes'
    Assert ((Get-Content Both/CHANGELOG.md -Raw) -ceq $taggedProject) 'Untagged release retry duplicated project notes'
    Invoke-TestGit add .
    Invoke-TestGit commit -qm 'docs: checkpoint [skip release notes]'
    Invoke-TestGit tag v2.0.0
    & $root -Tag v2.0.0
    & $projects -Tag v2.0.0
    Assert ((Get-Content CHANGELOG.md -Raw) -ceq $taggedRoot) 'Retry with tag at HEAD lost root entries'
    Assert ((Get-Content Both/CHANGELOG.md -Raw) -ceq $taggedProject) 'Retry with tag at HEAD lost project entries'
    Remove-Item ProjectOnly/CHANGELOG.md
    & $projects -Projects @('ProjectOnly') -Tag v2.0.0
    $bootstrapped = Get-Content ProjectOnly/CHANGELOG.md -Raw
    Assert ($bootstrapped.Contains('Update ProjectOnly')) 'Bootstrap on an existing release tag lost original changes'
    Assert ([regex]::Matches($bootstrapped, '(?m)^# v2\.0\.0\b').Count -eq 1) 'Tagged bootstrap duplicated release'

    # Reproduce 2.6.0: an existing tag plus a later fix and duplicate headings.
    Add-Content Both/code.txt 'retry fix'
    Add-Content Both/CHANGELOG.md 'A mixed commit must keep its code change.'
    Invoke-TestGit add .
    Invoke-TestGit commit -qm 'fix: retry Both (#124)'
    [IO.File]::WriteAllText("$fixture/CHANGELOG.md", "# Changelog`r`n`r`n# [v2.0.0] - 2000-01-02`r`n`r`n- Retry only`r`n`r`n" + $taggedRoot.Substring($taggedRoot.IndexOf('# [v2.0.0]')))
    [IO.File]::WriteAllText("$fixture/Both/CHANGELOG.md", "# Changelog`r`n`r`n# [v2.0.0] - 2000-01-02`r`n`r`n- Retry only`r`n`r`n" + $taggedProject.Substring($taggedProject.IndexOf('# v2.0.0')))
    # A newer tag on unrelated history must not become the compare baseline.
    $orphan = 'unrelated' | & git commit-tree (& git rev-parse 'HEAD^{tree}')
    if ($LASTEXITCODE -ne 0) { throw 'Could not create unrelated tag fixture' }
    Invoke-TestGit tag v99.0.0 $orphan
    $beforePreview = Get-Content CHANGELOG.md -Raw
    & $root -Tag v2.0.0 -PreviewOnly
    & $projects -Tag v2.0.0 -PreviewOnly
    Assert ((Get-Content CHANGELOG.md -Raw) -ceq $beforePreview) 'Retry preview changed root notes'
    & $root -Tag v2.0.0
    & $projects -Tag v2.0.0
    $retryRoot = Get-Content CHANGELOG.md -Raw
    $retryProject = Get-Content Both/CHANGELOG.md -Raw
    foreach ($retry in @($retryRoot, $retryProject)) {
        Assert ($retry.Contains('Update Both')) 'Retry lost the original release changes'
        Assert ($retry.Contains('Retry Both')) 'Retry lost the follow-up fix'
        Assert ([regex]::Matches($retry, '(?m)^# (?:\[v2\.0\.0\]|v2\.0\.0)(?=[ \r\n])').Count -eq 1) 'Retry retained duplicate release sections'
    }
    Assert ($retryRoot.EndsWith($rootHistory)) 'Retry changed older root history bytes'
    Assert ($retryProject.EndsWith($projectHistory)) 'Retry changed older project history bytes'
    Assert ($retryRoot.Contains('compare/v1.0.0...v2.0.0')) 'Retry chose the wrong previous tag'
    & $root -Tag v2.0.0
    & $projects -Tag v2.0.0
    Assert ((Get-Content CHANGELOG.md -Raw) -ceq $retryRoot) 'Repeated retry changed root notes'
    Assert ((Get-Content Both/CHANGELOG.md -Raw) -ceq $retryProject) 'Repeated retry changed project notes'
    Invoke-TestGit tag -d v99.0.0

    $extract = './Tooling/scripts/Extract-ReleaseNotes.ps1'
    & $extract -Tag v2.0.0
    $releaseNotes = Get-Content RELEASE_NOTES.md -Raw
    Assert-BreakingSection $releaseNotes 3
    Assert-NoChangelogToc $releaseNotes 'Release-note extraction included changelog navigation'
    Assert ($releaseNotes.Contains('Update Both') -and $releaseNotes.Contains('Retry Both')) 'Extraction lost full release entries'
    Assert (-not $releaseNotes.Contains('Released root text')) 'Extraction included older history'
    Assert ($releaseNotes -notmatch '(?m)^As of: ') 'Extraction included the file timestamp'
    foreach ($badContent in @(
        $retryRoot.Replace('[v2.0.0]', '[v3.0.0]'),
        ($retryRoot + "`n# [v2.0.0] - 2000-01-02`n`n- Duplicate`n"),
        ("# [Unreleased]`n`n- Future change`n`n" + $retryRoot),
        "# [v2.0.0] - 2000-01-02`n`nNo entries.`n"
    )) {
        [IO.File]::WriteAllText("$fixture/CHANGELOG.md", $badContent)
        $rejected = $false
        try { & $extract -Tag v2.0.0 } catch { $rejected = $true }
        Assert $rejected 'Publisher accepted duplicate, mismatched, unreleased, or empty notes'
        Assert ((Get-Content RELEASE_NOTES.md -Raw) -ceq $releaseNotes) 'Failed extraction overwrote release notes'
    }
    [IO.File]::WriteAllText("$fixture/CHANGELOG.md", $retryRoot)
    Invoke-TestGit add .
    Invoke-TestGit commit -qm 'docs: checkpoint retry [skip release notes]'
    Invoke-TestGit tag -f v2.0.0

    Add-Content Both/code.txt 'pre-release feature'
    Add-Content ProjectOnly/code.txt 'pre-release feature'
    Invoke-TestGit add .
    Invoke-TestGit commit -qm 'feat: pre-release feature'
    Invoke-TestGit tag v3.0.0-rc.1
    Add-Content Both/code.txt 'post pre-release fix'
    Add-Content ProjectOnly/code.txt 'post pre-release fix'
    Invoke-TestGit add .
    Invoke-TestGit commit -qm 'fix: post pre-release fix'
    & $root -Tag v3.0.0
    & $projects -Tag v3.0.0
    $preReleaseRoot = Get-Content CHANGELOG.md -Raw
    $preReleaseProject = Get-Content Both/CHANGELOG.md -Raw
    Assert-BreakingSection $preReleaseRoot 0
    Assert-BreakingSection $preReleaseProject 0
    foreach ($section in @($preReleaseRoot, $preReleaseProject)) {
        Assert ($section.Contains('Pre-release feature')) 'Release section lost changes before an intermediate prerelease tag'
        Assert ($section.Contains('Post pre-release fix')) 'Release section lost changes after an intermediate prerelease tag'
        Assert (-not $section.Contains('v3.0.0-rc.1')) 'Release section retained an intermediate prerelease boundary'
    }
    Assert ([regex]::Matches($preReleaseProject, '(?m)^# v3\.0\.0\b').Count -eq 1) 'Project release generated multiple sections across a prerelease tag'
    Assert ([regex]::Matches($preReleaseRoot, '(?m)^# \[v3\.0\.0\]').Count -eq 1) 'Root release generated multiple sections across a prerelease tag'
    Remove-Item ProjectOnly/CHANGELOG.md
    & $projects -Projects @('ProjectOnly') -Tag v3.0.0
    $preReleaseBootstrap = Get-Content ProjectOnly/CHANGELOG.md -Raw
    Assert (-not $preReleaseBootstrap.Contains('v3.0.0-rc.1')) 'Full-history bootstrap retained a temporary prerelease boundary'
    Assert ($preReleaseBootstrap -match '(?i)pre-release feature') 'Full-history bootstrap lost changes from a prerelease tag'
    Invoke-TestGit add CHANGELOG.md Both/CHANGELOG.md ProjectOnly/CHANGELOG.md
    Invoke-TestGit commit -qm 'docs: checkpoint v3 release [skip release notes]'
    Invoke-TestGit tag v3.0.0

    # An edit confined to a project's generated output must not create a new
    # entry in the root or the project. The retry above covers a mixed commit.
    Add-Content Both/CHANGELOG.md 'Corrected historical text'
    Invoke-TestGit add Both/CHANGELOG.md
    Invoke-TestGit commit -qm 'docs: correct historical text'

    # Each excluded-only change must no-op independently, even with stale Unreleased.
    foreach ($name in @('ProjectOnly', 'Neither')) {
        Add-Content "$name/code.txt" 'excluded change'
        Invoke-TestGit add "$name/code.txt"
        Invoke-TestGit commit -qm "fix!: excluded $name"
        $staleToc = "<!-- generated-changelog-toc:start -->`n<details><summary>Stale header navigation</summary></details>`n<!-- generated-changelog-toc:end -->`n`n"
        [IO.File]::WriteAllText("$fixture/CHANGELOG.md", "# Changelog`n`n${staleToc}# [Unreleased]`n`nExisting derived text`n`n$rootHistory")
        $before = [Convert]::ToBase64String([IO.File]::ReadAllBytes("$fixture/CHANGELOG.md"))
        & $root
        & $root -PreviewOnly
        & $root -Tag v4.0.0
        $section = @(& $root -SectionOnly -Tag v4.0.0)
        Assert ($section.Count -eq 0) 'Empty root returned release text'
        Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes("$fixture/CHANGELOG.md")) -ceq $before) 'Empty root changed bytes'
    }
    # Both has no changes since v3.0.0. Refresh must remove an empty placeholder
    # and its link, and full-history bootstrap must not create them either.
    $history = $preReleaseProject.Substring($preReleaseProject.IndexOf('# v3.0.0'))
    $stale = Set-ChangelogTableOfContents -Content "# Changelog`n`n# [Unreleased]`n`n$history"
    [IO.File]::WriteAllText("$fixture/Both/CHANGELOG.md", $stale)
    foreach ($mode in @('refresh', 'bootstrap')) {
        if ($mode -eq 'bootstrap') { Remove-Item Both/CHANGELOG.md }
        & $projects -Projects Both
        $empty = Get-Content Both/CHANGELOG.md -Raw
        Assert ($empty -notmatch 'Unreleased') "Empty $mode retained the Unreleased heading or link"
        Assert ($empty.Contains('# v3.0.0') -and $empty.Contains('Pre-release feature')) "Empty $mode lost released history"
        if ($mode -eq 'refresh') {
            Assert ($empty.EndsWith($history, [StringComparison]::Ordinal)) 'Removing an empty section altered released history'
        }
        & $projects -Projects Both
        Assert ((Get-Content Both/CHANGELOG.md -Raw) -ceq $empty) "Empty $mode was not idempotent"
    }

    $onlyPlaceholder = Set-ChangelogTableOfContents -Content "# Changelog`n`nMaintained notes.`n`n# [Unreleased]`n"
    [IO.File]::WriteAllText("$fixture/Both/CHANGELOG.md", $onlyPlaceholder)
    & $projects -Projects Both
    $headerOnly = Get-Content Both/CHANGELOG.md -Raw
    Assert-NoChangelogToc $headerOnly 'Removing the only empty section left dangling navigation'
    Assert ($headerOnly.Contains('Maintained notes.') -and $headerOnly -notmatch 'Unreleased') 'Removing the last section damaged the header'

    # Prereleases are replaceable snapshots, based on the last stable tag.
    [IO.File]::WriteAllText("$fixture/CHANGELOG.md", $preReleaseRoot)
    [IO.File]::WriteAllText("$fixture/Both/CHANGELOG.md", $preReleaseProject)
    Add-Content Both/code.txt 'beta feature'
    Add-Content ProjectOnly/code.txt 'beta feature'
    Invoke-TestGit add .
    Invoke-TestGit commit -qm 'feat!: beta feature'
    & $root -Tag v4.0.0-beta.1
    & $projects -Tag v4.0.0-beta.1
    foreach ($section in @((Get-Content CHANGELOG.md -Raw), (Get-Content Both/CHANGELOG.md -Raw))) {
        Assert-BreakingSection $section 1
        Assert ($section.Contains('Beta feature')) 'Beta release lost initial changes'
        Assert ($section.Contains('v4.0.0-beta.1')) 'Beta release heading missing'
        Assert ($section.Contains('v3.0.0')) 'Beta release removed stable history'
    }
    Invoke-TestGit add .
    Invoke-TestGit commit -qm 'docs: beta checkpoint [skip release notes]'
    Invoke-TestGit tag v4.0.0-beta.1
    Add-Content Both/code.txt 'second beta fix'
    Invoke-TestGit add .
    Invoke-TestGit commit -qm 'fix: second beta fix'
    & $root -Tag v4.0.0-beta.2
    & $projects -Tag v4.0.0-beta.2
    foreach ($section in @((Get-Content CHANGELOG.md -Raw), (Get-Content Both/CHANGELOG.md -Raw))) {
        Assert ($section.Contains('Beta feature') -and $section.Contains('Second beta fix')) 'Second beta omitted earlier changes'
        Assert ($section.Contains('v4.0.0-beta.2')) 'Second beta heading missing'
        Assert (-not $section.Contains('v4.0.0-beta.1')) 'Second beta retained replaced beta heading'
    }
    Invoke-TestGit add .
    Invoke-TestGit commit -qm 'docs: second beta checkpoint [skip release notes]'
    Invoke-TestGit tag v4.0.0-beta.2
    & $root -Tag v4.0.0-rc.1
    & $projects -Tag v4.0.0-rc.1
    & $extract -Tag v4.0.0-rc.1
    Assert-ReleaseDownloads '4.0.0-rc.1'
    Assert ((Get-Content RELEASE_NOTES.md -Raw) -match 'Second beta fix') 'RC release-note extraction failed'
    foreach ($section in @((Get-Content CHANGELOG.md -Raw), (Get-Content Both/CHANGELOG.md -Raw))) {
        Assert ($section.Contains('v4.0.0-rc.1')) 'RC heading missing'
        Assert (-not $section.Contains('v4.0.0-beta.2')) 'RC retained beta section'
    }
    Invoke-TestGit add .
    Invoke-TestGit commit -qm 'docs: rc checkpoint [skip release notes]'
    Invoke-TestGit tag v4.0.0-rc.1
    & $root -Tag v4.0.0
    & $projects -Tag v4.0.0
    & $extract -Tag v4.0.0
    Assert-ReleaseDownloads '4.0.0'
    foreach ($section in @((Get-Content CHANGELOG.md -Raw), (Get-Content Both/CHANGELOG.md -Raw))) {
        Assert-BreakingSection $section 1
        Assert ($section.Contains('Beta feature') -and $section.Contains('Second beta fix')) 'Stable release lost beta/RC changes'
        Assert ($section.Contains('v4.0.0')) 'Stable release heading missing'
        Assert (-not $section.Contains('v4.0.0-rc.1')) 'Stable release retained temporary RC section'
        Assert ($section.Contains('v3.0.0')) 'Stable release removed previous stable history'
    }
    & $root
    & $projects
    Assert ((Get-Content CHANGELOG.md -Raw) -match '\[Unreleased\]') 'Unreleased refresh omitted version'
    Assert ((Get-Content CHANGELOG.md -Raw) -notmatch 'v4.0.0-rc.1') 'Unreleased refresh retained temporary prerelease section'

    # Exercise the real game registration across both moves and a notes-only tag.
    Copy-Item "$PSScriptRoot/Changelog-ProjectGroups.ps1" Tooling/scripts
    New-Item Demos/Spot.Shared -ItemType Directory -Force | Out-Null
    Set-Content Demos/Spot.Shared/code.txt 'original'
    Invoke-TestGit add Demos
    Invoke-TestGit commit -qm 'feat: original game'
    Set-Content Demos/Spot.Shared/CHANGELOG.md 'old notes'
    Invoke-TestGit add Demos
    Invoke-TestGit commit -qm 'docs: old notes only'
    Invoke-TestGit tag v4.0.0

    $changes = [ordered]@{
        'Demos/Spot.Shared' = 'demo feature'
        'Games/Spot.Shared' = 'flat feature'
        'Games/Spot/Shared' = 'nested feature'
        'Games/Spot/Tests' = 'unrelated tests'
        'Games/Slider/Shared' = 'unrelated game'
    }
    foreach ($path in $changes.Keys) {
        New-Item $path -ItemType Directory -Force | Out-Null
        Set-Content "$path/code.txt" $changes[$path]
        Invoke-TestGit add $path
        Invoke-TestGit commit -qm "feat: $($changes[$path])"
    }

    foreach ($mode in @('bootstrap', 'refresh', 'retry')) {
        if ($mode -eq 'retry') {
            Invoke-TestGit tag v4.1.0
            & $projects -Projects Games/Spot/Shared -Tag v4.1.0
        }
        else {
            & $projects -Projects Games/Spot/Shared
        }
        $game = Get-Content Games/Spot/Shared/CHANGELOG.md -Raw
        $heading = if ($mode -eq 'retry') { '# v4.1.0' } else { '# [Unreleased]' }
        Assert ($game.Contains($heading) -and $game.Contains('# v4.0.0')) "Game $mode lost a release boundary"
        foreach ($entry in @('Original game', 'Demo feature', 'Flat feature', 'Nested feature')) {
            Assert ([regex]::Matches($game, $entry).Count -eq 1) "Game $mode lost or duplicated '$entry'"
        }
        Assert ($game -notmatch 'Old notes only|Unrelated') "Game $mode included unrelated history"
        Assert ((Get-Content Demos/Spot.Shared/CHANGELOG.md) -ceq 'old notes') "Game $mode overwrote former output"
        Assert (-not (Test-Path Games/Spot.Shared/CHANGELOG.md)) "Game $mode created output under the former path"
    }
    Write-Host 'PASS: configurations, timestamps, previews, bootstrap, collapsed navigation, selection, history, retries, duplicate repair, release extraction, PR links, breaking-change warnings and markers, excluded-only no-op, beta/RC/stable lifecycle, game moves.'
}
finally {
    if ((Get-Location).Path -eq $fixture) { Pop-Location }
    $env:CHANGELOG_PR_NUMBER = $oldNumber
    $env:CHANGELOG_PR_COMMITS = $oldCommits
    Remove-Item $fixture -Recurse -Force -ErrorAction SilentlyContinue
}
