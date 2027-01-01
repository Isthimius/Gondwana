#Requires -Version 7.0
# Exercise the actual installer in a disposable Windows user profile.
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$InstallerPath,
    [Parameter(Mandatory)]
    [string]$Version,
    [string]$ExpectedFiles
)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Installer verification changes HKCU and the Start menu. Run it only on a hosted Windows runner.'
}

$installer = (Resolve-Path -LiteralPath $InstallerPath).Path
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
$inventory = Join-Path $app 'Gondwana-Studio.files'
$uninstaller = Join-Path $app 'unins000.exe'
$userData = @{
    $plugin = '{"id":"UserPackage","schemaVersion":1}'
    $theme = '{"Theme":"Light"}'
}

function Invoke-Setup([string]$Program, [string]$Phase, [string[]]$Options) {
    Write-Host "Testing installer ($Phase)"
    $log = Join-Path $work "$Phase.log"
    $arguments = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', ('/LOG="{0}"' -f $log)) + $Options
    $process = Start-Process -FilePath $Program -ArgumentList $arguments -Wait -PassThru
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
}

function Assert-NoDebugSymbols {
    $symbol = Get-ChildItem -LiteralPath $app -File -Recurse -Force -Filter '*.pdb' | Select-Object -First 1
    if ($symbol) { throw "Setup installed a debug symbol file: $($symbol.FullName)" }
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
    if ((Get-ItemPropertyValue -LiteralPath $uninstallKey -Name DisplayVersion) -cne $Version) {
        throw "Installed version does not match $Version"
    }
    Assert-Absent $assetsDir
    Assert-Absent $desktop
    Assert-Associations $false
    Assert-NoDebugSymbols

    # Re-run Setup without /DIR. It must find this installation and repair it in place.
    foreach ($file in $userData.Keys) {
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $file))
        [IO.File]::WriteAllText($file, $userData[$file])
    }
    Remove-Item -LiteralPath $studio
    Invoke-Setup $installer 'upgrade' @('/SP-', '/TYPE=full', '/TASKS=associations,desktopicon')
    Assert-NoDebugSymbols
    # Check every destination against its own published bytes, including files
    # that share a name but have different content (such as plugin.json).
    if ($ExpectedFiles) {
        $payload = @(Import-Csv -LiteralPath $ExpectedFiles)
        if (-not $payload.Count) { throw 'The expected installer file list is empty.' }
        foreach ($entry in $payload) {
            $path = Join-Path $app $entry.Path
            if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $entry.SHA256) {
                throw "Installed file differs from the published file: $path"
            }
        }
        Write-Host "Verified $($payload.Count) installed files against the published bundle."
    }
    & "$PSScriptRoot/Test-WindowsToolingBundle.ps1" -ToolingRoot $app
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
    Invoke-Setup $installer 'standard' @('/SP-', '/TYPE=standard', '/MERGETASKS=!associations,!desktopicon')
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
Write-Host 'Verified installation, repair, Full to Standard to Studio only, task changes and removal.'
