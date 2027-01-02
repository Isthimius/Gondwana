#Requires -Version 7.0
# Exercise the actual installer in a disposable Windows user profile.
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$InstallerPath,
    [Parameter(Mandatory)]
    [string]$Version,
    [string]$ExpectedFiles,
    [ValidateSet('None', 'SelfSigned', 'Azure')]
    [string]$SigningMode = 'None',
    [string]$CertificateThumbprint
)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Installer verification changes HKCU and the Start menu. Run it only on a hosted Windows runner.'
}

$installer = (Resolve-Path -LiteralPath $InstallerPath).Path
$verify = "$PSScriptRoot/../installer/Assert-InstallerSignature.ps1"
$signing = @{
    SigningMode = $SigningMode
    CertificateThumbprint = $CertificateThumbprint
    AzurePublisher = $env:GONDWANA_SIGNING_PUBLISHER
}
& $verify -Path $installer @signing
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Gondwana.Studio.Win64_is1'
$classes = 'HKCU:\Software\Classes'
$sceneClass = "$classes\.gscn"
$group = Join-Path ([Environment]::GetFolderPath('Programs')) 'Gondwana'
$shortcut = Join-Path $group 'Gondwana Studio.lnk'
$desktop = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'Gondwana Studio.lnk'
$settings = Join-Path $env:LOCALAPPDATA 'Hidden Worlds Games\Gondwana\Tooling'
$theme = Join-Path $settings 'theme.json'
$formats = @{
    gaf = 'Misc'
    gani = 'AnimationDefinition'
    gts = 'TilesheetDefinition'
    gspr = 'SpriteDefinition'
    gscn = 'SceneDefinition'
    gsnd = 'AudioDefinition'
}

function Assert-Absent([string]$Path) {
    if (Test-Path -LiteralPath $Path) { throw "Unexpected installer state at $Path" }
}

function Assert-Present([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "Missing installed file $Path" }
}

function Assert-Associations([bool]$Enabled) {
    if ((Get-Item -LiteralPath $sceneClass).GetValue('') -cne 'OtherEditor.Scene' -or
        (Get-Item -LiteralPath "$sceneClass\OpenWithProgids").GetValueNames() -notcontains 'OtherEditor.Scene') {
        throw 'Setup changed the default or Open With registration for another editor.'
    }

    foreach ($extension in $formats.Keys) {
        $progId = "Gondwana.Studio.$extension"
        $openWith = "$classes\.$extension\OpenWithProgids"
        $verb = "$classes\SystemFileAssociations\.$extension\shell\Gondwana.Studio"
        $registered = (Test-Path -LiteralPath $openWith) -and
            ((Get-Item -LiteralPath $openWith).GetValueNames() -contains $progId)
        if ($registered -ne $Enabled) { throw "Incorrect Open With registration for $progId" }

        if ($Enabled) {
            if ((Get-Item -LiteralPath "$classes\.$extension").GetValue('') -eq $progId) {
                throw "Setup set $progId as the default instead of offering Open With"
            }
            $expected = '"{0}" --source "%1" --source-type {1}' -f $studio, $formats[$extension]
            foreach ($key in @("$classes\$progId\shell\open\command", "$verb\command")) {
                if ((Get-Item -LiteralPath $key).GetValue('') -ne $expected) {
                    throw "Incorrect Studio launch command at $key"
                }
            }
        } else {
            Assert-Absent "$classes\$progId"
            Assert-Absent $verb
        }
    }
}

foreach ($existing in @($uninstallKey, $group, $desktop, $settings, $sceneClass, "$env:LOCALAPPDATA\Programs\Gondwana")) {
    Assert-Absent $existing
}
New-Item -Path $sceneClass | Out-Null
Set-Item -LiteralPath $sceneClass -Value 'OtherEditor.Scene'
New-Item -Path "$sceneClass\OpenWithProgids" | Out-Null
New-ItemProperty -LiteralPath "$sceneClass\OpenWithProgids" -Name 'OtherEditor.Scene' -Value '' | Out-Null
Assert-Associations $false

$work = (New-Item -ItemType Directory -Path (Join-Path $env:RUNNER_TEMP "Studio-$PID")).FullName
$app = Join-Path $work 'Studio Test'
$studioDir = Join-Path $app 'Gondwana.Tooling.Studio.WinForms'
$studio = Join-Path $studioDir 'Gondwana.Tooling.Studio.WinForms.exe'
$viewerDir = Join-Path $app 'Gondwana.Tooling.Studio.SceneViewer.WinForms'
$viewer = Join-Path $viewerDir 'Gondwana.Tooling.Studio.SceneViewer.WinForms.exe'
$viewerLink = Join-Path $group 'Gondwana Scene Viewer.lnk'
$assetsDir = Join-Path $app 'Gondwana.Tooling.Studio.Assets.WinForms'
$videoDir = Join-Path $app 'Gondwana.Tooling.Studio.Plugin.Video'
$plugin = Join-Path $studioDir 'plugins\UserPackage\plugin.json'
$pluginDll = Join-Path $studioDir 'plugins\UserPackage\libSkiaSharp.dll'
$inventory = Join-Path $app 'Gondwana-Studio.files'
$uninstaller = Join-Path $app 'unins000.exe'
$userData = @{
    $plugin = '{"id":"UserPackage","schemaVersion":1}'
    $theme = '{"Theme":"Light"}'
}

function Invoke-Setup([string]$Program, [string]$Phase, [string[]]$Options, [string]$ExpectedError) {
    Write-Host "Testing installer ($Phase)"
    $log = Join-Path $work "$Phase.log"
    $arguments = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', ('/LOG="{0}"' -f $log)) + $Options
    $process = Start-Process -FilePath $Program -ArgumentList $arguments -Wait -PassThru
    if ($ExpectedError) {
        if ($process.ExitCode -eq 0 -or !(Select-String -LiteralPath $log -SimpleMatch $ExpectedError -Quiet)) {
            throw "$Phase should have failed with '$ExpectedError'"
        }
        return
    }
    if ($process.ExitCode -ne 0) {
        if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Tail 40 }
        throw "$Phase failed with exit code $($process.ExitCode)"
    }
}

function Assert-UserData {
    foreach ($file in $userData.Keys) {
        if ([IO.File]::ReadAllText($file) -cne $userData[$file]) {
            throw "User data changed at $file"
        }
    }
    if ((Get-FileHash -LiteralPath $pluginDll).Hash -ne $pluginHash) {
        throw 'The installer modified a DLL in a user plugin.'
    }
}

function Assert-NoDebugSymbols {
    $symbol = Get-ChildItem -LiteralPath $app -File -Recurse -Force -Filter '*.pdb' | Select-Object -First 1
    if ($symbol) { throw "Setup installed a debug symbol file: $($symbol.FullName)" }
}

function Assert-Payload([string]$Mode, [switch]$Full, [switch]$NoLinks) {
    if ($Full) {
        # Includes a real "commands --json" invocation of the bundled CLI.
        & "$PSScriptRoot/Test-WindowsToolingBundle.ps1" -ToolingRoot $app -FrameworkDependent:($Mode -eq 'shared')
    }

    # Python on the hosted runner exposes Windows volume and file IDs via stat().
    # Count each file once, even when it has several names. Directory sizes in
    # Explorer count a hard link once per name and cannot verify sharing.
    $estimateKB = Get-ItemPropertyValue -LiteralPath $uninstallKey -Name EstimatedSize
    @'
import csv
import hashlib
from pathlib import Path
import sys

studio, viewer = map(Path, sys.argv[1:3])
mode, full, no_links = sys.argv[3:6]
hosts = (studio, studio / 'cli', viewer)
for host in hosts:
    if (host / 'coreclr.dll').exists() != (mode == 'private'):
        raise RuntimeError(f'Incorrect runtime in {host} for {mode}')

for dll in ('SkiaSharp.dll', 'libSkiaSharp.dll'):
    copies = [(host / dll).stat() for host in hosts]
    identities = {(s.st_dev, s.st_ino) for s in copies}
    if len(identities) != (len(hosts) if no_links == '1' else 1):
        raise RuntimeError(f'Unexpected file identities for {dll} in {mode}: {identities}')
    if no_links == '0' and copies[0].st_nlink < len(hosts):
        raise RuntimeError(f'Expected hard links for {dll}')

plugin = studio / 'plugins' / 'UserPackage' / 'libSkiaSharp.dll'
if plugin.exists() and plugin.samefile(studio / plugin.name):
    raise RuntimeError('Setup linked an unowned DLL in a user plugin')

if len(sys.argv) < 7 or not sys.argv[6]:
    sys.exit(0)
with open(sys.argv[6], encoding='utf-8-sig', newline='') as manifest:
    rows = [r for r in csv.DictReader(manifest)
            if full == '1' or Path(r['Path']).parts[0] in (studio.name, viewer.name)]
expected = {r['Path']: r['SHA256'] for r in rows if r['Mode'] == mode}
if not expected:
    raise RuntimeError(f'Empty {mode} installation manifest')

root = studio.parent
for other in {r['Path'] for r in rows} - expected.keys():
    if (root / other).exists():
        raise RuntimeError(f'Stale payload after selecting {mode}: {other}')
files = {}
total = 0
for relative, digest in expected.items():
    path = root / relative
    if hashlib.sha256(path.read_bytes()).hexdigest().upper() != digest.upper():
        raise RuntimeError(f'Installed file differs from the published file: {path}')
    info = path.stat()
    files[info.st_dev, info.st_ino] = info.st_size
    total += info.st_size
unique = sum(files.values())
# Windows lists the payload plus Setup's own inventory and uninstaller.
estimate = int(sys.argv[7]) * 1024
if not unique - 1024 <= estimate <= unique + 16 * 1024 * 1024:
    raise RuntimeError(f'Installed Apps reports {estimate} bytes for {unique} bytes of files')
print(f'Verified {mode} payload: {len(expected)} paths, {total} bytes, '
      f'{unique} bytes by file ID, {total - unique} bytes saved by hard links.')
'@ | python - $studioDir $viewerDir $Mode ([int]$Full.IsPresent) ([int]$NoLinks.IsPresent) $ExpectedFiles $estimateKB
    if ($LASTEXITCODE) { throw "Installed $Mode payload verification failed." }
}

function Assert-Selection([bool]$Editors, [bool]$SceneViewer, [bool]$ShellTasks) {
    foreach ($file in @($studio, $shortcut, "$studioDir\cli\Gondwana.Cli.exe", "$studioDir\plugins\Video\plugin.json")) {
        Assert-Present $file
    }
    if ($SceneViewer) {
        Assert-Present $viewer
        Assert-Present $viewerLink
    } else {
        Assert-Absent $viewer
        Assert-Absent $viewerLink
    }
    foreach ($editor in @('Assets', 'Animations', 'Audio', 'Scenes', 'Sprites', 'Tilesheets', 'Video')) {
        $link = Join-Path $group "Gondwana $editor.lnk"
        if ($Editors) { Assert-Present $link } else { Assert-Absent $link }
    }

    # Check nested runtime and media files as well as the top-level applications.
    foreach ($dir in Get-ChildItem -LiteralPath $app -Directory -Force -Filter 'Gondwana.Tooling.Studio.*') {
        if ($dir.FullName -eq $studioDir) { continue }
        if ($dir.FullName -eq $viewerDir) {
            if ($SceneViewer) { continue }
        } elseif ($Editors) {
            continue
        }
        foreach ($file in Get-ChildItem -LiteralPath $dir.FullName -Recurse -File -Force) {
            if (-not $userData.ContainsKey($file.FullName)) {
                throw "Deselected component left behind $($file.FullName)"
            }
        }
    }

    if ($ShellTasks) { Assert-Present $desktop } else { Assert-Absent $desktop }
    Assert-Associations $ShellTasks
    Assert-UserData
}

try {
    # The Video application is unselected on a fresh Standard install. Even a
    # matching payload path belongs to someone else until Setup installs it.
    $foreign = Join-Path $videoDir 'LICENSE'
    [void][IO.Directory]::CreateDirectory($videoDir)
    [IO.File]::WriteAllText($foreign, 'Pre-existing license')
    Invoke-Setup $installer 'install' @('/SP-', ('/DIR="{0}"' -f $app))
    if ([IO.File]::ReadAllText($foreign) -cne 'Pre-existing license') {
        throw 'Fresh install changed an unowned file'
    }
    Remove-Item -LiteralPath $foreign
    foreach ($file in @($studio, $uninstaller, $shortcut, $viewerLink, $viewer)) { Assert-Present $file }
    & $verify -Path $uninstaller @signing
    Write-Host "Verified $SigningMode mode on Setup and the installed uninstaller."
    if ((Get-ItemPropertyValue -LiteralPath $uninstallKey -Name DisplayVersion) -cne $Version) {
        throw "Installed version does not match $Version"
    }
    Assert-Absent $assetsDir
    Assert-Absent $desktop
    Assert-Associations $false
    Assert-NoDebugSymbols
    # The hosted runner has the x64 .NET 10 Desktop Runtime.
    Assert-Payload shared

    # User files must survive runtime changes even if identical to an installed DLL.
    foreach ($file in $userData.Keys) {
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $file))
        [IO.File]::WriteAllText($file, $userData[$file])
    }
    Copy-Item -LiteralPath "$studioDir\libSkiaSharp.dll" -Destination $pluginDll
    $pluginHash = (Get-FileHash -LiteralPath $pluginDll).Hash

    # Point only child processes at an empty runtime root. Do not modify the machine installation.
    $previousRoot = $env:DOTNET_ROOT_X64
    try {
        $env:DOTNET_ROOT_X64 = (New-Item -ItemType Directory -Path "$work\NoRuntime").FullName
        Invoke-Setup $installer 'missing-runtime' @('/SP-', '/RUNTIME=shared') `
            -ExpectedError 'Gondwana requires the x64 .NET 10 Desktop Runtime for shared mode.'
        Assert-Absent "$studioDir\coreclr.dll"
        Invoke-Setup $installer 'fallback' @('/SP-', '/RUNTIME=auto', '/NOLINKS')
        Assert-Payload private -NoLinks
    } finally {
        $env:DOTNET_ROOT_X64 = $previousRoot
    }

    # Without /DIR or /RUNTIME, repair in place and remember private mode even with .NET available.
    Remove-Item -LiteralPath $studio
    Invoke-Setup $installer 'upgrade' @('/SP-', '/TYPE=full', '/TASKS=associations,desktopicon')
    Assert-NoDebugSymbols
    Assert-Payload private -Full
    Assert-Selection -Editors $true -SceneViewer $true -ShellTasks $true

    Invoke-Setup $installer 'shared' @('/SP-', '/TYPE=full', '/RUNTIME=shared', '/TASKS=associations,desktopicon')
    Assert-NoDebugSymbols
    Assert-Payload shared -Full
    Assert-Selection -Editors $true -SceneViewer $true -ShellTasks $true

    # Files beside the optional hosts and inside their payload directories must survive.
    foreach ($dir in @($assetsDir, $videoDir, $viewerDir)) {
        foreach ($file in @("$dir\user.txt", "$dir\user.pdb", "$dir\assets\icons\oxygen\16x16\custom.png")) {
            Assert-Absent $file
            $userData[$file] = 'User content'
            [IO.File]::WriteAllText($file, $userData[$file])
        }
    }
    # A new install does not own a PDB even when 2.8.0 shipped that filename.
    $customSymbols = Join-Path $assetsDir 'Gondwana.pdb'
    $userData[$customSymbols] = 'User symbols'
    [IO.File]::WriteAllText($customSymbols, $userData[$customSymbols])

    # Simulate a file shipped only in the previous release.
    $retired = 'Gondwana.Tooling.Studio.Assets.WinForms\retired.dll'
    [IO.File]::WriteAllText((Join-Path $app $retired), 'Previous release')
    Add-Content -LiteralPath $inventory -Value $retired
    Invoke-Setup $installer 'standard' @('/SP-', '/TYPE=standard', '/RUNTIME=private', '/MERGETASKS=!associations,!desktopicon')
    Assert-Payload private
    Assert-Selection -Editors $false -SceneViewer $true -ShellTasks $false

    # Model the first 2.8.0 installer, which did not record a file list.
    Remove-Item -LiteralPath $inventory
    Set-ItemProperty -LiteralPath $uninstallKey -Name DisplayVersion -Value '2.8.0'
    $legacySymbols = Join-Path $viewerDir 'Gondwana.pdb'
    [IO.File]::WriteAllText($legacySymbols, 'Shipped in 2.8.0')
    # /COMPONENTS selects Custom. Restore both tasks to exercise uninstall cleanup too.
    Invoke-Setup $installer 'studio-only' @('/SP-', '/COMPONENTS=studio', '/TASKS=associations,desktopicon')
    Assert-Absent $legacySymbols
    Assert-Selection -Editors $false -SceneViewer $false -ShellTasks $true
} finally {
    if (Test-Path -LiteralPath $uninstaller) {
        & $verify -Path $uninstaller @signing
        Invoke-Setup $uninstaller 'uninstall' @()
    }
}

foreach ($removed in @($uninstallKey, $inventory, $studio, $shortcut, $desktop, "$studioDir\cli\Gondwana.Cli.exe",
                       $viewerLink, "$studioDir\plugins\Video\plugin.json")) {
    Assert-Absent $removed
}
Assert-Associations $false
Assert-UserData
Remove-Item -LiteralPath "$sceneClass\OpenWithProgids"
Remove-Item -LiteralPath $sceneClass
Remove-Item -LiteralPath $theme
Remove-Item -LiteralPath $work -Recurse -Force
Write-Host 'Verified runtime detection and switching, hard links and copies, repair, component changes and removal.'
