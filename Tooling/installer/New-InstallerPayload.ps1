#Requires -Version 7.0
# Generate Inno entries from the validated portable bundle without modifying it.
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$ToolingRoot,
    [Parameter(Mandatory)]
    [string[]]$AppFolders,
    [Parameter(Mandatory)]
    [string]$OutputDir,
    [string]$ExpectedFiles
)

$ErrorActionPreference = 'Stop'
$directories = [Collections.Generic.List[string]]::new()
$inventory = [Collections.Generic.List[string]]::new()
$symbols = 0
$symbolBytes = 0L
$files = foreach ($folder in $AppFolders) {
    $component = switch ($folder) {
        'Gondwana.Tooling.Studio.WinForms' { 'studio' }
        'Gondwana.Tooling.Studio.SceneViewer.WinForms' { 'viewer' }
        default { 'editors' }
    }

    foreach ($item in Get-ChildItem -LiteralPath (Join-Path $ToolingRoot $folder) -Recurse -Force) {
        if (-not $item.PSIsContainer -and $item.Extension -eq '.pdb') {
            $symbols++
            $symbolBytes += $item.Length
            continue
        }

        $path = [IO.Path]::GetRelativePath($ToolingRoot, $item.FullName)
        # Never interpret a published name as an Inno constant or preprocessor expression.
        if ($path -match '[{"\r\n]') { throw "Unsupported installer path: $path" }
        if ($component -ne 'studio') {
            # Component removal needs every destination, including its parent directories.
            $inventory.Add($path)
        }
        if ($item.PSIsContainer) {
            $directories.Add(('Name: "{{app}}\{0}"; Components: {1}' -f $path, $component))
            continue
        }

        [pscustomobject]@{
            Path = $path
            Component = $component
            Extension = $item.Extension
            Bytes = $item.Length
            SHA256 = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash
        }
    }
}

# A single compressed source may have many independent installed filenames.
# Keep copies adjacent in the solid stream, with similar file types together.
$groups = $files | Group-Object SHA256
$entries = foreach ($group in $groups | Sort-Object { $_.Group[0].Extension }, { $_.Group[0].Path }) {
    $source = $group.Group[0].Path
    foreach ($file in $group.Group) {
        $dir = [IO.Path]::GetDirectoryName($file.Path)
        $name = [IO.Path]::GetFileName($file.Path)
        'Source: "{{#ToolingRoot}}\{0}"; DestDir: "{{app}}\{1}"; DestName: "{2}"; Components: {3}; Flags: ignoreversion' -f
            $source, $dir, $name, $file.Component
    }
}

@(
    '[Dirs]'
    $directories
    '[Files]'
    $entries
) | Set-Content -LiteralPath "$OutputDir/Gondwana-Studio.payload.iss" -Encoding utf8BOM
$inventory | Set-Content -LiteralPath "$OutputDir/Gondwana-Studio.files" -Encoding utf8BOM
if ($ExpectedFiles) {
    # Only the test runner consumes this list. Never include it in Setup.
    $files | Select-Object Path, SHA256 | Export-Csv -LiteralPath $ExpectedFiles -NoTypeInformation
}

$total = ($files | Measure-Object Bytes -Sum).Sum
$unique = ($groups | ForEach-Object { $_.Group[0].Bytes } | Measure-Object -Sum).Sum
Write-Host "Omitted $symbols symbol files ($symbolBytes bytes)."
Write-Host "Installer payload: $($files.Count) files ($total bytes), $($groups.Count) unique sources ($unique bytes) before compression."
