#Requires -Version 7.0
# Exercise the actual installer in a disposable Windows user profile.
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$InstallerPath,
    [Parameter(Mandatory)]
    [string]$Version
)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Installer verification changes HKCU and the Start menu. Run it only on a hosted Windows runner.'
}

$installer = (Resolve-Path -LiteralPath $InstallerPath).Path
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Gondwana.Studio.Win64_is1'
$classes = 'HKCU:\Software\Classes'
$group = Join-Path ([Environment]::GetFolderPath('Programs')) 'Gondwana'
$shortcut = Join-Path $group 'Gondwana Studio.lnk'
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

function Assert-Associations([bool]$Enabled) {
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

foreach ($existing in @($uninstallKey, $group, $settings, "$env:LOCALAPPDATA\Programs\Gondwana")) {
    Assert-Absent $existing
}
Assert-Associations $false

$work = (New-Item -ItemType Directory -Path (Join-Path $env:RUNNER_TEMP "Studio-$PID")).FullName
$app = Join-Path $work 'Studio Test'
$studioDir = Join-Path $app 'Gondwana.Tooling.Studio.WinForms'
$studio = Join-Path $studioDir 'Gondwana.Tooling.Studio.WinForms.exe'
$plugin = Join-Path $studioDir 'plugins\UserPackage\plugin.json'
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

try {
    Invoke-Setup $installer 'install' @('/SP-', ('/DIR="{0}"' -f $app))
    foreach ($file in @($studio, $uninstaller, $shortcut, "$group\Gondwana Scene Viewer.lnk")) {
        if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing installed file $file" }
    }
    if ((Get-ItemPropertyValue -LiteralPath $uninstallKey -Name DisplayVersion) -cne $Version) {
        throw "Installed version does not match $Version"
    }
    Assert-Absent "$app\Gondwana.Tooling.Studio.Assets.WinForms"
    Assert-Associations $false

    # Re-run Setup without /DIR. It must find this installation and repair it in place.
    foreach ($file in $userData.Keys) {
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $file))
        [IO.File]::WriteAllText($file, $userData[$file])
    }
    Remove-Item -LiteralPath $studio
    Invoke-Setup $installer 'upgrade' @('/SP-', '/TYPE=full', '/TASKS=associations')
    & "$PSScriptRoot/Test-WindowsToolingBundle.ps1" -ToolingRoot $app
    Assert-UserData
    Assert-Associations $true
} finally {
    if (Test-Path -LiteralPath $uninstaller) {
        Invoke-Setup $uninstaller 'uninstall' @()
    }
}

foreach ($removed in @($uninstallKey, $studio, $shortcut, "$studioDir\cli\Gondwana.Cli.exe",
                       "$group\Gondwana Scene Viewer.lnk", "$studioDir\plugins\Video\plugin.json")) {
    Assert-Absent $removed
}
Assert-Associations $false
Assert-UserData
Remove-Item -LiteralPath $theme
Remove-Item -LiteralPath $work -Recurse -Force
Write-Host 'Verified per-user installation, in-place repair, component selection, associations and removal.'
