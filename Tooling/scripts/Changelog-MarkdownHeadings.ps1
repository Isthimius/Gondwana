#Requires -Version 5.1
# Heading discovery for the controlled Markdown emitted by the changelog generators.
# This deliberately does not parse arbitrary nested list/blockquote or raw HTML headings.
# GitHub anchor rules: https://docs.github.com/en/get-started/writing-on-github/getting-started-with-writing-and-formatting-on-github/basic-writing-and-formatting-syntax#section-links

function ConvertTo-ChangelogHeadingText {
    param([string]$Text, [System.Collections.Generic.HashSet[string]]$References)

    # Protect code and escaped punctuation before interpreting other inline markup.
    # In particular, an underscore in `some_name` is literal, not emphasis.
    $literals = New-Object 'System.Collections.Generic.List[string]'
    $literalPattern = '\\(?<Escaped>[\x21-\x2f\x3a-\x40\x5b-\x60\x7b-\x7e])|(?<!`)(?<Ticks>`+)(?!`)(?<Code>(?s:.*?))(?<!`)\k<Ticks>(?!`)'
    $text = [regex]::Replace($Text, $literalPattern, [System.Text.RegularExpressions.MatchEvaluator]{
        param($match)

        if ($match.Groups['Escaped'].Success) {
            $literal = $match.Groups['Escaped'].Value
        }
        else {
            $literal = $match.Groups['Code'].Value -replace '\r\n|\r|\n', ' '
            if ($literal.StartsWith(' ') -and $literal.EndsWith(' ') -and $literal.Trim(' ').Length -gt 0) {
                $literal = $literal.Substring(1, $literal.Length - 2)
            }
        }

        $literals.Add($literal)
        return ([string][char]0xe000) + ($literals.Count - 1) + [char]0xe001
    })

    $text = [regex]::Replace($text, '(?s)<!--.*?-->', '')
    $label = '\[(?<Label>(?:[^\[\]]|\[(?<Depth>)|\](?<-Depth>))*(?(Depth)(?!)))\]'
    $destination = '\((?:[^()]|\((?<Parens>)|\)(?<-Parens>))*(?(Parens)(?!))\)'
    $text = [regex]::Replace($text, '(?<Image>!?)' + $label + $destination, [System.Text.RegularExpressions.MatchEvaluator]{
        param($match)

        # Image alt attributes are not text nodes in a rendered heading.
        if ($match.Groups['Image'].Value -eq '!') { return '' }
        return $match.Groups['Label'].Value
    })

    $text = [regex]::Replace($text, '(?<Image>!?)' + $label + '\[(?<Reference>[^\]]*)\]', [System.Text.RegularExpressions.MatchEvaluator]{
        param($match)

        $reference = $match.Groups['Reference'].Value
        if ($reference.Length -eq 0) { $reference = $match.Groups['Label'].Value }
        $reference = [regex]::Replace($reference.Trim(), '\s+', ' ')
        if (-not $References.Contains($reference)) { return $match.Value }
        if ($match.Groups['Image'].Value -eq '!') { return '' }
        return $match.Groups['Label'].Value
    })

    $text = [regex]::Replace($text, '(?<Image>!?)' + $label + '(?![\[(])', [System.Text.RegularExpressions.MatchEvaluator]{
        param($match)

        $reference = [regex]::Replace($match.Groups['Label'].Value.Trim(), '\s+', ' ')
        if (-not $References.Contains($reference)) { return $match.Value }
        if ($match.Groups['Image'].Value -eq '!') { return '' }
        return $match.Groups['Label'].Value
    })

    # Autolinks contribute their visible address; ordinary inline tags do not.
    $text = [regex]::Replace($text, '<([A-Za-z][A-Za-z0-9+.-]{1,31}:[^<>\s]*|[^<>\s@]+@[^<>\s@]+)>', '$1')
    $text = [regex]::Replace($text, '</?[A-Za-z][^>]*>', '')
    $emphasisPatterns = @(
        '(?<!\*)(?<Marker>\*{1,3})(?!\*)(?=\S)(?<Value>.*?\S)\k<Marker>(?!\*)',
        '(?<![\p{L}\p{N}_])(?<Marker>_{1,3})(?!_)(?=\S)(?<Value>.*?\S)\k<Marker>(?![\p{L}\p{N}_])',
        '(?<!~)(?<Marker>~{1,2})(?!~)(?=\S)(?<Value>.*?\S)\k<Marker>(?!~)'
    )

    do {
        $previous = $text
        foreach ($pattern in $emphasisPatterns) {
            $text = [regex]::Replace($text, $pattern, '${Value}')
        }
    } while ($text -cne $previous)

    $text = [System.Net.WebUtility]::HtmlDecode($text)
    $text = [regex]::Replace($text, ([string][char]0xe000) + '(\d+)' + [char]0xe001, [System.Text.RegularExpressions.MatchEvaluator]{
        param($match)
        return $literals[[int]$match.Groups[1].Value]
    })
    return $text.Trim()
}

function Get-ChangelogMarkdownHeadings {
    <#
    .SYNOPSIS
        Finds document headings and their GitHub-style anchors without changing content.
    .DESCRIPTION
        Returns Level, Text, Slug and Index (the original .NET character offset).
        ATX and Setext headings share one duplicate-anchor namespace, including levels
        omitted from a displayed contents list. Fenced/indented code, HTML comments,
        and raw HTML blocks are excluded. Inline links, code, emphasis, escapes and
        common/numeric HTML entities are supported; this is not a general Markdown engine.
    #>
    param(
        [AllowEmptyString()][string]$Content,
        [AllowEmptyCollection()][System.Collections.Generic.List[object]]$TocMarkers,
        [AllowEmptyCollection()][System.Collections.Generic.HashSet[int]]$TextLineOffsets
    )

    $candidates = New-Object 'System.Collections.Generic.List[object]'
    $paragraph = New-Object 'System.Collections.Generic.List[string]'
    $references = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $paragraphIndex = 0
    $fence = ''
    $comment = $false
    $htmlEnd = ''
    $htmlUntilBlank = $false
    $blockTags = 'address|article|aside|base|basefont|blockquote|body|caption|center|col|colgroup|dd|details|dialog|dir|div|dl|dt|fieldset|figcaption|figure|footer|form|frame|frameset|h[1-6]|head|header|hr|html|iframe|legend|li|link|main|menu|menuitem|nav|noframes|ol|optgroup|option|p|param|search|section|source|summary|table|tbody|td|tfoot|th|thead|title|tr|track|ul'

    foreach ($lineMatch in [regex]::Matches($Content, '[^\r\n]*(?:\r\n|\n|\r|$)')) {
        $line = $lineMatch.Value.TrimEnd([char[]]"`r`n")

        if ($fence.Length -gt 0) {
            if ($line -match ('^ {0,3}' + [regex]::Escape($fence.Substring(0, 1)) + '{' + $fence.Length + ',}[ \t]*$')) {
                $fence = ''
            }
            continue
        }

        if ($comment) {
            if ($line.Contains('-->')) { $comment = $false }
            continue
        }

        if ($htmlEnd.Length -gt 0) {
            if ($line -match $htmlEnd) { $htmlEnd = '' }
            continue
        }

        # Header metadata is meaningful outside literal blocks. The closing
        # marker can still be inside the live ToC's raw HTML block.
        $tocMarker = [regex]::Match($line, '^<!-- generated-changelog-toc:(?<Kind>start|end) -->[ \t]*$')
        if ($null -ne $TocMarkers -and $tocMarker.Success) {
            $TocMarkers.Add([pscustomobject]@{ Kind = $tocMarker.Groups['Kind'].Value; Index = $lineMatch.Index })
        }

        if ($htmlUntilBlank) {
            if ([string]::IsNullOrWhiteSpace($line)) { $htmlUntilBlank = $false }
            continue
        }

        if ($line -match '^ {0,3}<!--') {
            $comment = -not $line.Substring($line.IndexOf('<!--') + 4).Contains('-->')
            $paragraph.Clear()
            continue
        }

        $openingFence = [regex]::Match($line, '^ {0,3}(?<Fence>`{3,}|~{3,})(?<Info>.*)$')
        if ($openingFence.Success -and
            ($openingFence.Groups['Fence'].Value[0] -ne '`' -or -not $openingFence.Groups['Info'].Value.Contains('`'))) {
            $fence = $openingFence.Groups['Fence'].Value
            $paragraph.Clear()
            continue
        }

        $rawHtml = [regex]::Match($line, '^ {0,3}<(?<Tag>pre|script|style|textarea)(?=[\s>])', 'IgnoreCase')
        if ($rawHtml.Success) {
            $end = '</' + $rawHtml.Groups['Tag'].Value + '[ \t]*>'
            if ($line -notmatch $end) { $htmlEnd = $end }
            $paragraph.Clear()
            continue
        }

        if ($line -match ('^ {0,3}</?(?:' + $blockTags + ')(?=[\s/>])')) {
            $htmlUntilBlank = $true
            $paragraph.Clear()
            continue
        }

        if ([string]::IsNullOrWhiteSpace($line) -or $line -match '^(?: {4}|\t)') {
            $paragraph.Clear()
            continue
        }

        # Placement anchors must be real Markdown text, not matching text in
        # code, comments, or an HTML block. Preserve original LF/CRLF offsets.
        if ($null -ne $TextLineOffsets) {
            [void]$TextLineOffsets.Add($lineMatch.Index)
        }

        $heading = [regex]::Match($line, '^ {0,3}(?<Marks>#{1,6})(?:[ \t]+(?<Text>.*)|[ \t]*)$')
        if ($heading.Success) {
            $rawText = [regex]::Replace($heading.Groups['Text'].Value, '(?:[ \t]+|^)#+[ \t]*$', '').Trim()
            $candidates.Add([pscustomobject]@{
                Level = $heading.Groups['Marks'].Length
                RawText = $rawText
                Index = $lineMatch.Index
            })
            $paragraph.Clear()
            continue
        }

        $underline = [regex]::Match($line, '^ {0,3}(?<Marks>=+|-+)[ \t]*$')
        if ($underline.Success -and $paragraph.Count -gt 0) {
            $candidates.Add([pscustomobject]@{
                Level = if ($underline.Groups['Marks'].Value[0] -eq '=') { 1 } else { 2 }
                RawText = $paragraph -join "`n"
                Index = $paragraphIndex
            })
            $paragraph.Clear()
            continue
        }

        $reference = [regex]::Match($line, '^ {0,3}\[(?<Label>[^\]^][^\]]*)\]:[ \t]*\S')
        if ($reference.Success) {
            [void]$references.Add([regex]::Replace($reference.Groups['Label'].Value.Trim(), '\s+', ' '))
            $paragraph.Clear()
            continue
        }

        if ($line -match '^ {0,3}(?:>|[-+*][ \t]|\d+[.)][ \t]|(?:\*[ \t]*){3,}$|(?:-[ \t]*){3,}$|(?:_[ \t]*){3,}$|<)') {
            $paragraph.Clear()
            continue
        }

        if ($paragraph.Count -eq 0) { $paragraphIndex = $lineMatch.Index }
        $paragraph.Add($line.Trim())
    }

    $used = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $counts = [System.Collections.Generic.Dictionary[string, int]]::new([StringComparer]::Ordinal)

    foreach ($candidate in $candidates) {
        $text = ConvertTo-ChangelogHeadingText -Text $candidate.RawText -References $references
        # Keep literal hyphens/underscores and repeated spaces; do not normalize them.
        $baseSlug = [regex]::Replace($text.ToLowerInvariant(), '[^\p{L}\p{M}\p{Nd}\p{Nl}\p{Pc}\- ]', '').Replace(' ', '-')
        $slug = $baseSlug
        if (-not $counts.ContainsKey($baseSlug)) { $counts[$baseSlug] = 0 }

        while ($used.Contains($slug)) {
            $counts[$baseSlug]++
            $slug = $baseSlug + '-' + $counts[$baseSlug]
        }

        [void]$used.Add($slug)
        [pscustomobject]@{
            Level = $candidate.Level
            Text = $text
            Slug = $slug
            Index = $candidate.Index
        }
    }
}
