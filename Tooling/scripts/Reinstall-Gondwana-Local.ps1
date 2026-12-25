#Requires -Version 5.1
<#
.SYNOPSIS
    Installs a complete local Gondwana build and checks a new game against it.
.DESCRIPTION
    Packs the runtime libraries, CLI and templates from this checkout. Registers
    a per-user NuGet source, replaces the global CLI and templates, and restores
    a temporary all-host solution. Existing game projects are never edited.
.PARAMETER PackageOutput
    Local feed directory. Relative paths start at the repository root.
.PARAMETER SourceName
    Name for this feed in the user's NuGet configuration.
.EXAMPLE
    .\Tooling\scripts\Reinstall-Gondwana-Local.ps1
#>
[CmdletBinding()]
param(
    [ValidateNotNullOrEmpty()][string] $Configuration = 'Release',
    [ValidateNotNullOrEmpty()][string] $PackageOutput = '.local-nuget',
    [ValidateNotNullOrEmpty()][string] $SourceName = 'Gondwana-Local'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Invoke-DotNet([string[]] $Arguments) {
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments -join ' ') failed ($LASTEXITCODE)."
    }
}

function Register-LocalFeed([string] $Feed) {
    # Read the same file we pass to the CLI. Do not parse localized CLI output
    # or replace another checkout's source when the names happen to match.
    $config = if ($env:OS -eq 'Windows_NT') {
        Join-Path $env:APPDATA 'NuGet/NuGet.Config'
    } else {
        Join-Path $HOME '.nuget/NuGet/NuGet.Config'
    }

    if (!(Test-Path -LiteralPath $config)) {
        # On first use NuGet creates its user file with the normal default sources.
        Invoke-DotNet @('nuget', 'list', 'source') | Out-Null
    }
    [xml] $settings = Get-Content -LiteralPath $config -Raw -Encoding UTF8
    $sources = $settings.SelectNodes('/configuration/packageSources/add')
    $existing = $null
    $comparison = if ($env:OS -eq 'Windows_NT') { 'OrdinalIgnoreCase' } else { 'Ordinal' }

    foreach ($entry in $sources) {
        $path = [Environment]::ExpandEnvironmentVariables($entry.GetAttribute('value'))
        if ([IO.Path]::IsPathRooted($path) -and
            [string]::Equals([IO.Path]::GetFullPath($path).TrimEnd('/','\'), $Feed.TrimEnd('/','\'), $comparison)) {
            $existing = $entry.GetAttribute('key')
        } elseif ($entry.key -eq $SourceName) {
            throw "NuGet source '$SourceName' already points elsewhere. Choose a different -SourceName."
        }
    }

    if ($existing) {
        Write-Host "Reusing NuGet source '$existing'."
        Invoke-DotNet @('nuget', 'enable', 'source', $existing, '--configfile', $config)
        return
    }

    Invoke-DotNet @('nuget', 'add', 'source', $Feed, '--name', $SourceName, '--configfile', $config)
}

function Publish-LocalPackages([string] $Stage, [string] $Feed, [string[]] $PackageIds, [string] $Version) {
    # NuGet reuses an extracted package even if the feed now has different
    # bytes. Refresh only this checkout's exact prerelease, never the whole cache.
    $cacheLine = Invoke-DotNet @('nuget', 'locals', 'global-packages', '--list', '--force-english-output') |
        Where-Object { $_ -match '^global-packages:\s+' } | Select-Object -Last 1
    if (!$cacheLine) { throw 'Could not locate the NuGet global packages folder.' }
    $cache = $cacheLine -replace '^global-packages:\s+', ''

    foreach ($id in $PackageIds) {
        $file = "$id.$Version.nupkg"
        $package = Join-Path $Stage $file
        Copy-Item -LiteralPath $package -Destination $Feed -Force
        $cached = Join-Path $cache "$($id.ToLowerInvariant())/$($Version.ToLowerInvariant())"
        $archive = Join-Path $cached $file.ToLowerInvariant()
        if ((Test-Path -LiteralPath $archive -PathType Leaf) -and
            (Get-FileHash -LiteralPath $archive).Hash -ne (Get-FileHash -LiteralPath $package).Hash) {
            Remove-Item -LiteralPath $cached -Recurse -Force
        }
    }
}

function Test-LocalGame([string] $Version) {
    # Use the actual global shim even when this shell hasn't refreshed PATH.
    $cliHome = if ($env:DOTNET_CLI_HOME) { $env:DOTNET_CLI_HOME } else { $HOME }
    $shim = if ($env:OS -eq 'Windows_NT') { 'gondwana.exe' } else { 'gondwana' }
    $cli = Join-Path $cliHome ".dotnet/tools/$shim"
    & $cli new all LocalCheck --skip-workload
    if ($LASTEXITCODE -ne 0) { throw 'Could not generate the all-host test game.' }

    foreach ($role in 'Shared', 'WinForms', 'Avalonia', 'Blazor') {
        [xml] $project = Get-Content -LiteralPath "LocalCheck/$role/LocalCheck.$role.csproj" -Raw
        $pins = $project.SelectNodes("//PackageReference[@Include='Gondwana' or starts-with(@Include, 'Gondwana.')]")
        if (!$pins.Count) { throw "Missing Gondwana references in $role." }
        foreach ($pin in $pins) {
            if ($pin.Version -ne "[$Version]") {
                throw "$role references $($pin.Include) $($pin.Version), expected [$Version]."
            }
        }
    }

    # No explicit --source here. Verify that an ordinary game sees the user
    # feed along with its third-party sources, without a populated package cache.
    Invoke-DotNet @('restore', 'LocalCheck/LocalCheck.sln', '--packages', 'restore-cache',
        '-p:EnableWindowsTargeting=true', '-p:WasmBuildNative=false')
}

$repo = (Resolve-Path -LiteralPath "$PSScriptRoot/../..").Path
$work = Join-Path ([IO.Path]::GetTempPath()) "gondwana-local-$([guid]::NewGuid().ToString('N'))"
$stage = Join-Path $work 'stage'
$feed = if ([IO.Path]::IsPathRooted($PackageOutput)) { $PackageOutput } else { Join-Path $repo $PackageOutput }
$feed = [IO.Path]::GetFullPath($feed)
$previousPackages = $env:NUGET_PACKAGES

Push-Location -LiteralPath $repo
try {
    # A cleanup can remove an already registered directory. Restore needs it
    # to exist even before we publish the first package of the new build.
    [IO.Directory]::CreateDirectory($feed) | Out-Null
    [IO.Directory]::CreateDirectory($stage) | Out-Null
    Copy-Item -LiteralPath 'global.json' -Destination $work

    # Avoid restoring unrelated games, demos and Studio projects. In particular,
    # a game may depend on the very packages we are about to produce.
    $projects = @(
        Get-ChildItem -LiteralPath $repo -Directory -Filter 'Gondwana*' | ForEach-Object {
            $project = Join-Path $_.FullName "$($_.Name).csproj"
            if (Test-Path -LiteralPath $project -PathType Leaf) { Get-Item -LiteralPath $project }
        }
        Get-Item -LiteralPath 'Tooling/Gondwana.Cli/Gondwana.Cli.csproj'
        Get-Item -LiteralPath 'Tooling/Gondwana.Templates/Gondwana.Templates.csproj'
    )
    foreach ($project in $projects) {
        Write-Host "Packing $($project.BaseName)..."
        Invoke-DotNet @('pack', $project.FullName, '-c', $Configuration, '-o', $stage,
            '--nologo', '-p:PublicRelease=false')
    }

    # Let Nerdbank.GitVersioning supply the actual package version. Keep the
    # commit suffix even on master so we never shadow a published stable build.
    $templates = @(Get-ChildItem -LiteralPath $stage -File -Filter 'Gondwana.Templates.*.nupkg')
    if ($templates.Count -ne 1 -or $templates[0].Name -notmatch '^Gondwana\.Templates\.(\d+\.\d+\.\d+-[a-z0-9.-]+)\.nupkg$') {
        throw 'Expected exactly one local prerelease template package.'
    }
    $version = $Matches[1]
    foreach ($id in $projects.BaseName) {
        if (!(Test-Path -LiteralPath (Join-Path $stage "$id.$version.nupkg") -PathType Leaf)) {
            throw "Missing $id $version. Check that all projects use the same package version."
        }
    }

    Set-Location -LiteralPath $work
    Register-LocalFeed $feed
    Publish-LocalPackages $stage $feed $projects.BaseName $version

    # Never select the newest file in a shared feed or race a public source.
    $env:NUGET_PACKAGES = Join-Path $work 'tool-cache'
    $tools = Invoke-DotNet @('tool', 'list', '--global')
    if ($tools -match '^\s*Gondwana\.Cli\s') {
        Invoke-DotNet @('tool', 'uninstall', '--global', 'Gondwana.Cli')
    }
    Invoke-DotNet @('tool', 'install', '--global', 'Gondwana.Cli', '--version', $version, '--source', $stage)
    $tools = Invoke-DotNet @('tool', 'list', '--global')
    if (!($tools -match "^\s*Gondwana\.Cli\s+$([regex]::Escape($version))\s")) {
        throw "Expected global Gondwana.Cli $version."
    }
    $installed = Invoke-DotNet @('new', 'uninstall')
    if ($installed -match '^\s*Gondwana\.Templates(?:\s*::.*)?\s*$') {
        Invoke-DotNet @('new', 'uninstall', 'Gondwana.Templates')
    }
    Invoke-DotNet @('new', 'install', (Join-Path $feed $templates[0].Name), '--force')
    $env:NUGET_PACKAGES = $previousPackages

    Test-LocalGame $version
    Write-Host "Verified Gondwana $version from $feed" -ForegroundColor Green
    Write-Host "To preview updating an existing game, run this in its solution folder:"
    Write-Host "gondwana upgrade --version $version --dry-run"
} finally {
    $env:NUGET_PACKAGES = $previousPackages
    Pop-Location
    if (Test-Path -LiteralPath $work) {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
}
