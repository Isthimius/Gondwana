# Shared header navigation for the root and per-project changelog generators.
. (Join-Path $PSScriptRoot 'Changelog-MarkdownHeadings.ps1')

function Set-ChangelogTableOfContents {
    param([AllowEmptyString()][string]$Content)

    $tocMarkers = New-Object 'System.Collections.Generic.List[object]'
    $headings = @(Get-ChangelogMarkdownHeadings -Content $Content -TocMarkers $tocMarkers)
    $releaseMatches = @{}
    foreach ($match in [regex]::Matches($Content, $ChangelogHeadingPattern)) {
        $releaseMatches[$match.Index] = $match.Groups['Version'].Value
    }

    $firstRelease = $headings | Where-Object { $_.Level -eq 1 -and $releaseMatches.ContainsKey($_.Index) } | Select-Object -First 1
    if ($null -eq $firstRelease -and $tocMarkers.Count -eq 0) {
        return $Content
    }

    # The managed block belongs only to the header. Released text, including any
    # examples containing these markers, stays byte-for-byte authoritative.
    $boundary = if ($null -eq $firstRelease) { $Content.Length } else { $firstRelease.Index }
    $prefix = $Content.Substring(0, $boundary)
    $originalPrefix = $prefix
    $body = $Content.Substring($boundary)
    $markerOffsets = [System.Collections.Generic.HashSet[int]]::new()
    foreach ($marker in $tocMarkers) {
        if ($marker.Index -lt $boundary) { [void]$markerOffsets.Add($marker.Index) }
    }
    $blockPattern = '(?ms)^<!-- generated-changelog-toc:start -->[ \t]*\r?\n.*?(?<End>^<!-- generated-changelog-toc:end -->)[ \t]*(?=\r?$)'
    $managedBlocks = @([regex]::Matches($prefix, $blockPattern) | Where-Object {
        $markerOffsets.Contains($_.Index) -and $markerOffsets.Contains($_.Groups['End'].Index)
    })
    foreach ($managed in $managedBlocks) {
        [void]$markerOffsets.Remove($managed.Index)
        [void]$markerOffsets.Remove($managed.Groups['End'].Index)
    }
    if ($markerOffsets.Count -gt 0) {
        throw 'The generated changelog ToC header has incomplete markers. Restore its matching start and end markers before regenerating.'
    }
    for ($index = $managedBlocks.Count - 1; $index -ge 0; $index--) {
        $prefix = $prefix.Remove($managedBlocks[$index].Index, $managedBlocks[$index].Length)
    }

    # Removing the only (empty) Unreleased section also removes its navigation.
    if ($null -eq $firstRelease) {
        $newLine = if ($Content.Contains("`r`n")) { "`r`n" } else { "`n" }
        return $prefix.TrimEnd() + $newLine
    }

    # Recompute against the document without the old ToC. Every real heading
    # consumes an anchor, even when it is not displayed in this two-level tree.
    $document = $prefix + $body
    $textLineOffsets = [System.Collections.Generic.HashSet[int]]::new()
    $headings = @(Get-ChangelogMarkdownHeadings -Content $document -TextLineOffsets $textLineOffsets)
    $releaseMatches = @{}
    foreach ($match in [regex]::Matches($document, $ChangelogHeadingPattern)) {
        $releaseMatches[$match.Index] = $match.Groups['Version'].Value
    }

    $releases = New-Object 'System.Collections.Generic.List[object]'
    $current = $null
    foreach ($heading in $headings) {
        if ($heading.Level -eq 1) {
            $current = $null
            if ($releaseMatches.ContainsKey($heading.Index)) {
                $current = [pscustomobject]@{
                    Text = $releaseMatches[$heading.Index]
                    Slug = $heading.Slug
                    Children = New-Object 'System.Collections.Generic.List[object]'
                }
                $releases.Add($current)
            }
        }
        elseif ($heading.Level -eq 2 -and $null -ne $current) {
            $current.Children.Add($heading)
        }
    }

    $lines = New-Object 'System.Collections.Generic.List[string]'
    $lines.Add('<!-- generated-changelog-toc:start -->')
    $lines.Add('<details>')
    $lines.Add('<summary>Release ToC</summary>')
    $lines.Add('<ul>')
    foreach ($release in $releases) {
        $label = [System.Net.WebUtility]::HtmlEncode($release.Text)
        $slug = [System.Net.WebUtility]::HtmlEncode($release.Slug)
        if ($release.Children.Count -eq 0) {
            $lines.Add(('<li><a href="#{0}">{1}</a></li>' -f $slug, $label))
            continue
        }

        $lines.Add('<li>')
        $lines.Add('<details>')
        $lines.Add(('<summary><a href="#{0}">{1}</a></summary>' -f $slug, $label))
        $lines.Add('<ul>')
        foreach ($child in $release.Children) {
            $label = [System.Net.WebUtility]::HtmlEncode($child.Text)
            $slug = [System.Net.WebUtility]::HtmlEncode($child.Slug)
            $lines.Add(('<li><a href="#{0}">{1}</a></li>' -f $slug, $label))
        }
        $lines.Add('</ul>')
        $lines.Add('</details>')
        $lines.Add('</li>')
    }
    $lines.Add('</ul>')
    $lines.Add('</details>')
    $lines.Add('<!-- generated-changelog-toc:end -->')

    $newLine = if ($Content.Contains("`r`n")) { "`r`n" } else { "`n" }
    $block = $lines -join $newLine
    if ($managedBlocks.Count -gt 0) {
        # Replace in place so even a manual note immediately after the block
        # retains its original spacing on every rerun. Repair duplicate blocks.
        $prefix = $originalPrefix
        for ($index = $managedBlocks.Count - 1; $index -ge 0; $index--) {
            $existing = $managedBlocks[$index]
            $replacement = if ($index -eq 0) { $block } else { '' }
            $prefix = $prefix.Remove($existing.Index, $existing.Length).Insert($existing.Index, $replacement)
        }
        return $prefix + $body
    }

    $anchor = $null
    foreach ($pattern in @(
        '(?m)^As of: [^\r\n]+(?:\r?\n|$)',
        '(?m)^All notable changes to this project will be documented in this file\.[ \t]*(?:\r?\n|$)',
        '(?m)^# Changelog[ \t]*(?:\r?\n|$)'
    )) {
        $anchor = [regex]::Matches($prefix, $pattern) |
            Where-Object { $textLineOffsets.Contains($_.Index) } |
            Select-Object -First 1
        if ($null -ne $anchor) { break }
    }

    if ($null -ne $anchor) {
        $insertionIndex = $anchor.Index + $anchor.Length
        $afterBlock = if ($prefix.Substring($insertionIndex).StartsWith($newLine)) { $newLine } else { $newLine + $newLine }
        $prefix = $prefix.Insert($insertionIndex, $newLine + $block + $afterBlock)
    }
    else {
        $prefix = $block + $newLine + $newLine + $prefix
    }
    return $prefix + $body
}
