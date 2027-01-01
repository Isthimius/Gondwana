#Requires -Version 7.0
# Build both layouts without modifying either publish directory.
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$ToolingRoot,
    [Parameter(Mandatory)]
    [string]$FrameworkRoot,
    [Parameter(Mandatory)]
    [string[]]$AppFolders,
    [Parameter(Mandatory)]
    [string]$OutputDir,
    [string]$ExpectedFiles
)

$ErrorActionPreference = 'Stop'
$directories = [Collections.Generic.List[string]]::new()
$layouts = @(
    @{ Mode = 'private'; Root = $ToolingRoot; Define = 'ToolingRoot'; Check = 'UsePrivateRuntime' }
    @{ Mode = 'shared'; Root = $FrameworkRoot; Define = 'FrameworkRoot'; Check = 'UseSharedRuntime' }
)

$files = foreach ($layout in $layouts) {
    $inventory = [Collections.Generic.List[string]]::new()
    $symbols = 0
    $symbolBytes = 0L
    foreach ($folder in $AppFolders) {
        $component = switch ($folder) {
            'Gondwana.Tooling.Studio.WinForms' { 'studio' }
            'Gondwana.Tooling.Studio.SceneViewer.WinForms' { 'viewer' }
            default { 'editors' }
        }

        foreach ($item in Get-ChildItem -LiteralPath (Join-Path $layout.Root $folder) -Recurse -Force) {
            if (-not $item.PSIsContainer -and $item.Extension -eq '.pdb') {
                $symbols++
                $symbolBytes += $item.Length
                continue
            }

            $path = [IO.Path]::GetRelativePath($layout.Root, $item.FullName)
            # Never interpret a published name as an Inno constant or preprocessor expression.
            if ($path -match '[{"\r\n]') { throw "Unsupported installer path: $path" }
            # Include Studio and its CLI so switching runtimes can retire private files.
            $inventory.Add($path)
            if ($item.PSIsContainer) {
                $directories.Add(('Name: "{{app}}\{0}"; Components: {1}; Check: {2}' -f $path, $component, $layout.Check))
                continue
            }

            [pscustomobject]@{
                Mode = $layout.Mode
                Define = $layout.Define
                Check = $layout.Check
                Path = $path
                Component = $component
                Extension = $item.Extension
                Bytes = $item.Length
                SHA256 = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash
            }
        }
    }

    $inventory | Set-Content -LiteralPath "$OutputDir/Gondwana-Studio.$($layout.Mode).files" -Encoding utf8BOM
    Write-Host "$($layout.Mode) layout omitted $symbols symbol files ($symbolBytes bytes)."
}

# Inno compresses each source only once across both publishes. Keep each hash
# group adjacent so the first selected destination can seed the remaining links.
$groups = $files | Group-Object SHA256
$entries = foreach ($group in $groups | Sort-Object { $_.Group[0].Extension }, { $_.Group[0].Path }) {
    $first = $group.Group[0]
    $source = '{#' + $first.Define + '}\' + $first.Path
    foreach ($file in $group.Group) {
        $dir = [IO.Path]::GetDirectoryName($file.Path)
        $name = [IO.Path]::GetFileName($file.Path)
        $entry = 'Source: "{0}"; DestDir: "{{app}}\{1}"; DestName: "{2}"; Components: {3}; Flags: ignoreversion; Check: {4}' -f
            $source, $dir, $name, $file.Component, $file.Check
        # Keep settings, editable assets and independently updated Studio plugins separate.
        if ($file.Extension -eq '.dll' -and $group.Count -gt 1 -and
            $file.Path -notlike 'Gondwana.Tooling.Studio.WinForms\plugins\*') {
            $entry += "; AfterInstall: LinkLibrary('$($file.SHA256)')"
        }
        $entry
    }
}

@(
    # Inno skips [Files] with Check predicates in wizard space estimates.
    # Supply each component's unlinked size for the final selection instead.
    foreach ($layout in $layouts) {
        foreach ($component in 'studio', 'viewer', 'editors') {
            $bytes = ($files | Where-Object { $_.Mode -eq $layout.Mode -and $_.Component -eq $component } |
                Measure-Object Bytes -Sum).Sum
            '#define public {0}_{1}_bytes "{2}"' -f $layout.Mode, $component, ([long]$bytes)
        }
    }
    '[Dirs]'
    $directories
    '[Files]'
    $entries
) | Set-Content -LiteralPath "$OutputDir/Gondwana-Studio.payload.iss" -Encoding utf8BOM
if ($ExpectedFiles) {
    $files | Select-Object Mode, Path, SHA256 | Export-Csv -LiteralPath $ExpectedFiles -NoTypeInformation
}

foreach ($layout in $layouts) {
    $selected = @($files | Where-Object Mode -eq $layout.Mode)
    $total = ($selected | Measure-Object Bytes -Sum).Sum
    Write-Host "$($layout.Mode) payload: $($selected.Count) files ($total bytes before hard links)."
}
$unique = ($groups | ForEach-Object { $_.Group[0].Bytes } | Measure-Object -Sum).Sum
Write-Host "Combined installer: $($groups.Count) unique sources ($unique bytes before compression)."
