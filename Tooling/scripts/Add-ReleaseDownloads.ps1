# Prepend links to this release's own assets. Historical releases must never point to "latest".
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Tag,
    [string]$NotesPath = 'RELEASE_NOTES.md'
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Changelog-Common.ps1')
if (-not $Tag.StartsWith('v') -or $Tag -cnotmatch $ChangelogTagPattern) {
    throw "Invalid release tag '$Tag'."
}
$path = (Resolve-Path -LiteralPath $NotesPath).Path
$notes = [IO.File]::ReadAllText($path)
$baseUrl = "https://github.com/Isthimius/Gondwana/releases/download/$Tag"
$version = $Tag.Substring(1)
$downloads = @"
## Downloads

| Download | Includes |
| --- | --- |
| [**Gondwana Studio installer**]($baseUrl/Gondwana-Studio-Setup.exe) | Windows x64, per user. Includes Studio, optional editors and Scene Viewer. |
| [Portable ZIP]($baseUrl/Gondwana-$version-binaries.zip) | Windows tooling, engine binaries and sample games. |
| [Gondwana on NuGet](https://www.nuget.org/packages/Gondwana/$version) | Engine packages for C# projects. |

"@
if (-not $notes.StartsWith($downloads)) {
    [IO.File]::WriteAllText($path, $downloads + "`n`n" + $notes, [Text.UTF8Encoding]::new($false))
}
