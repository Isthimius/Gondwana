# Verify the actual staged tool directories, not just successful dotnet builds.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$ToolingRoot,
    [switch]$FrameworkDependent,
    [switch]$PassThru
)

$ErrorActionPreference = 'Stop'
$ToolingRoot = (Resolve-Path -LiteralPath $ToolingRoot).Path
$deployment = if ($FrameworkDependent) { 'framework-dependent' } else { 'self-contained' }

function Assert-RuntimeLayout([string]$Directory, [string]$Name, [switch]$Desktop) {
    $config = Join-Path $Directory "$Name.runtimeconfig.json"
    $runtime = (Get-Content -LiteralPath $config -Raw | ConvertFrom-Json).runtimeOptions
    # The SDK writes "framework" for a single reference (CLI), "frameworks" for WinForms.
    $references = if ($runtime.frameworks) { $runtime.frameworks } else { $runtime.framework }
    if ($FrameworkDependent) {
        if ($runtime.includedFrameworks) { throw "Unexpected private runtime in $config" }
        $frameworks = $references
    } else {
        if ($references) { throw "Unexpected shared runtime dependency in $config" }
        $frameworks = $runtime.includedFrameworks
    }

    $required = @('Microsoft.NETCore.App')
    $privateFiles = @('hostfxr.dll', 'hostpolicy.dll', 'coreclr.dll', 'System.Private.CoreLib.dll')
    if ($Desktop) {
        $required += 'Microsoft.WindowsDesktop.App'
        $privateFiles += 'System.Windows.Forms.dll'
    }
    foreach ($framework in $required) {
        $version = ($frameworks | Where-Object name -eq $framework).version
        if ($version -notmatch '^10\.0\.\d+$' -or ($FrameworkDependent -and $version -ne '10.0.0')) {
            throw "Unexpected $framework version '$version' for $deployment host in $config"
        }
    }
    $expectPrivateRuntime = -not $FrameworkDependent
    foreach ($file in $privateFiles) {
        $path = Join-Path $Directory $file
        if ((Test-Path -LiteralPath $path -PathType Leaf) -ne $expectPrivateRuntime) {
            throw "Incorrect $deployment runtime layout at $path"
        }
    }
}

$apps = @(
    @{ Folder = 'Gondwana.Tooling.Studio.Plugin.Video'; Exe = 'Gondwana.Tooling.Studio.Plugin.Video' }
    @{ Folder = 'Gondwana.Tooling.Studio.WinForms'; Exe = 'Gondwana.Tooling.Studio.WinForms' }
    @{ Folder = 'Gondwana.Tooling.Studio.Assets.WinForms'; Exe = 'Gondwana.Tooling.Studio.Assets.WinForms' }
    @{ Folder = 'Gondwana.Tooling.Studio.Animations.WinForms'; Exe = 'Gondwana.Tooling.Studio.Animations.WinForms' }
    @{ Folder = 'Gondwana.Tooling.Studio.Audio.WinForms'; Exe = 'Gondwana.Tooling.Studio.Audio.WinForms' }
    @{ Folder = 'Gondwana.Tooling.Studio.Scenes.WinForms'; Exe = 'Gondwana.Tooling.Studio.Scenes.WinForms' }
    @{ Folder = 'Gondwana.Tooling.Studio.SceneViewer.WinForms'; Exe = 'Gondwana.Tooling.Studio.SceneViewer.WinForms' }
    @{ Folder = 'Gondwana.Tooling.Studio.Sprites.WinForms'; Exe = 'Gondwana.Tooling.Studio.Sprites.WinForms' }
    @{ Folder = 'Gondwana.Tooling.Studio.Tilesheets.WinForms'; Exe = 'Gondwana.Tooling.Studio.Tilesheets.WinForms' }
)

foreach ($app in $apps) {
    $appFolder = Join-Path $ToolingRoot $app.Folder
    foreach ($relative in @("$($app.Exe).exe", "$($app.Exe).dll",
                            "$($app.Exe).deps.json", "$($app.Exe).runtimeconfig.json",
                            'LICENSE', 'THIRD-PARTY-NOTICES.md',
                            'assets/icons/icons8/README.md',
                            'assets/icons/icons8/attribution.txt',
                            'assets/icons/oxygen/16x16/insert-image.png',
                            'assets/icons/oxygen/16x16/view-refresh.png',
                            'assets/icons/oxygen/16x16/go-up.png',
                            'assets/icons/oxygen/16x16/go-down.png',
                            'assets/icons/oxygen/16x16/media-playback-start.png',
                            'assets/icons/oxygen/16x16/media-playback-pause.png',
                            'assets/icons/oxygen/16x16/media-skip-backward.png',
                            'assets/icons/oxygen/16x16/media-skip-forward.png',
                            'assets/icons/oxygen/16x16/media-playback-stop.png',
                            'assets/icons/oxygen/16x16/object-rotate-left.png',
                            'assets/icons/oxygen/16x16/object-rotate-right.png',
                            'assets/icons/oxygen/16x16/object-flip-horizontal.png',
                            'assets/icons/oxygen/16x16/object-flip-vertical.png',
                            'assets/icons/oxygen/16x16/layer-visible-on.png',
                            'assets/icons/oxygen/16x16/layer-visible-off.png',
                            'assets/icons/oxygen/16x16/transform-move.png',
                            'assets/icons/oxygen/16x16/preferences-desktop-color.png',
                            'assets/icons/oxygen/16x16/preflight-verifier.png',
                            'assets/icons/oxygen/16x16/edit-find.png',
                            'assets/icons/oxygen/16x16/view-list-tree.png',
                            'assets/icons/oxygen/16x16/emblem-symbolic-link.png',
                            'assets/icons/oxygen/16x16/dialog-warning.png',
                            'assets/icons/oxygen/16x16/preferences-plugin.png',
                            'assets/icons/oxygen/16x16/archive-insert.png',
                            'assets/icons/oxygen/16x16/archive-remove.png',
                            'assets/icons/oxygen/README.md',
                            'assets/icons/oxygen/AUTHORS',
                            'assets/icons/oxygen/COPYING',
                            'assets/icons/oxygen/LGPL-3.0-or-later.txt',
                            'assets/icons/oxygen/GPL-3.0-only.txt')) {
        $path = Join-Path $appFolder $relative
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
            throw "Missing Windows tooling file: $path"
        }
    }

    Assert-RuntimeLayout -Directory $appFolder -Name $app.Exe -Desktop
    $looseIcons8 = Get-ChildItem -LiteralPath (Join-Path $appFolder 'assets/icons/icons8') -Filter '*.png' -File -Recurse
    if ($looseIcons8) {
        throw "Unexpected loose Icons8 artwork: $appFolder"
    }
}

# All video-capable hosts must be independently deployable without a global VLC installation.
foreach ($hostFolder in @('Gondwana.Tooling.Studio.WinForms', 'Gondwana.Tooling.Studio.Assets.WinForms', 'Gondwana.Tooling.Studio.Plugin.Video')) {
    foreach ($file in @('Gondwana.Video.dll', 'LibVLCSharp.dll', 'libvlc/COPYING.LIB', 'libvlc/NOTICE.md',
                        'libvlc/win-x64/libvlc.dll', 'libvlc/win-x64/libvlccore.dll',
                        'libvlc/win-x64/plugins/codec/libavcodec_plugin.dll',
                        'libvlc/win-x64/plugins/video_output/libvmem_plugin.dll',
                        'libvlc/win-x64/plugins/audio_output/libmmdevice_plugin.dll')) {
        $path = Join-Path (Join-Path $ToolingRoot $hostFolder) $file
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
            throw "Missing bundled video runtime component: $path"
        }
    }
}

$pluginFolder = Join-Path $ToolingRoot 'Gondwana.Tooling.Studio.WinForms/plugins'
foreach ($file in @(
    'Video/plugin.json',
    'Video/Gondwana.Tooling.Studio.Plugin.Video.dll',
    'Video/Gondwana.Tooling.Studio.Plugin.Video.deps.json',
    'ProjectDiagnostics/plugin.json',
    'ProjectDiagnostics/Gondwana.Tooling.Studio.Plugin.ProjectDiagnostics.deps.json',
    'ProjectDiagnostics/Gondwana.Tooling.Studio.Plugin.ProjectDiagnostics.dll',
    'ExternalImport/plugin.json',
    'ExternalImport/Gondwana.Tooling.Studio.Plugin.ExternalImport.dll',
    'ExternalImport/Gondwana.Tooling.Studio.Plugin.ExternalImport.deps.json',
    'ExternalImport/Gondwana.Tooling.Importers.dll'
)) {
    $path = Join-Path $pluginFolder $file
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Missing Studio plugin or dependency: $path"
    }
}

foreach ($package in @('ProjectDiagnostics', 'ExternalImport', 'Video')) {
    $folder = Join-Path $pluginFolder $package
    $manifest = Get-Content -LiteralPath (Join-Path $folder 'plugin.json') -Raw | ConvertFrom-Json
    if ($manifest.schemaVersion -ne 1 -or $manifest.contractVersion -ne 2 -or
        $manifest.entryAssembly -ne "Gondwana.Tooling.Studio.Plugin.$package.dll") {
        throw "Invalid bundled plugin manifest: $folder"
    }
    foreach ($file in Get-ChildItem -LiteralPath $folder -Filter '*.dll' -Recurse) {
        if ($file.Name -ne $manifest.entryAssembly -and
            -not ($package -eq 'ExternalImport' -and $file.Name -eq 'Gondwana.Tooling.Importers.dll')) {
            throw "Unexpected private library in bundled plugin: $($file.FullName)"
        }
    }
}

# Validate the Studio-owned CLI as an independent Windows application.
$studioFolder = Join-Path $ToolingRoot 'Gondwana.Tooling.Studio.WinForms'
$cliFolder = Join-Path $studioFolder 'cli'
foreach ($file in @('Gondwana.Cli.exe', 'Gondwana.Cli.dll',
                    'Gondwana.Cli.deps.json', 'Gondwana.Cli.runtimeconfig.json',
                    'Gondwana.Tooling.Assets.dll', 'Gondwana.Tooling.Importers.dll',
                    'Spectre.Console.dll', 'Spectre.Console.Cli.dll',
                    'gondwana-asset-types.json', 'LICENSE', 'THIRD-PARTY-NOTICES.md')) {
    $path = Join-Path $cliFolder $file
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Missing Studio CLI component: $path"
    }
}
Assert-RuntimeLayout -Directory $cliFolder -Name 'Gondwana.Cli'
$studioVersion = [System.Diagnostics.FileVersionInfo]::GetVersionInfo(
    (Join-Path $studioFolder 'Gondwana.Tooling.Studio.WinForms.dll')).ProductVersion
$cliVersion = [System.Diagnostics.FileVersionInfo]::GetVersionInfo(
    (Join-Path $cliFolder 'Gondwana.Cli.dll')).ProductVersion
if ([string]::IsNullOrWhiteSpace($cliVersion) -or $studioVersion -cne $cliVersion) {
    throw "Studio and bundled CLI versions do not match: Studio=$studioVersion CLI=$cliVersion"
}

# On Windows also exercise the packaged apphost; the Linux packaging job
# verifies the same PE files and version metadata without executing them.
if ([System.Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([System.Runtime.InteropServices.OSPlatform]::Windows)) {
    $json = & (Join-Path $cliFolder 'Gondwana.Cli.exe') commands --json
    if ($LASTEXITCODE -ne 0) { throw 'Bundled CLI catalog discovery failed' }
    $catalog = ($json -join [Environment]::NewLine) | ConvertFrom-Json
    if ($catalog.schemaVersion -ne 1 -or $catalog.cliVersion -cne $studioVersion -or $catalog.commands.Count -eq 0) {
        throw 'Bundled CLI returned an incompatible catalog'
    }
}

# Validate the sibling layout recognized by SceneViewerLauncher.Locate.
$viewer = Join-Path $ToolingRoot 'Gondwana.Tooling.Studio.SceneViewer.WinForms/Gondwana.Tooling.Studio.SceneViewer.WinForms.exe'
foreach ($hostFolder in @('Gondwana.Tooling.Studio.WinForms', 'Gondwana.Tooling.Studio.Scenes.WinForms')) {
    $copiedViewer = Join-Path (Join-Path $ToolingRoot $hostFolder) 'Gondwana.Tooling.Studio.SceneViewer.WinForms.exe'
    if (Test-Path -LiteralPath $copiedViewer -PathType Leaf) {
        foreach ($extension in @('.dll', '.deps.json', '.runtimeconfig.json')) {
            if (-not (Test-Path -LiteralPath ([System.IO.Path]::ChangeExtension($copiedViewer, $extension)) -PathType Leaf)) {
                throw "Incomplete Scene Viewer copy in $hostFolder"
            }
        }
    }
    $fromHost = [System.IO.Path]::GetFullPath((Join-Path (Join-Path $ToolingRoot $hostFolder) "../Gondwana.Tooling.Studio.SceneViewer.WinForms/Gondwana.Tooling.Studio.SceneViewer.WinForms.exe"))
    if ($fromHost -ne [System.IO.Path]::GetFullPath($viewer) -or -not (Test-Path -LiteralPath $fromHost -PathType Leaf)) {
        throw "Scene Viewer is not discoverable from $hostFolder"
    }
}

Write-Host "Validated all nine $deployment Windows apps, Studio CLI and plugins, and Scene Viewer layout."
if ($PassThru) {
    # Only these validated application roots may be packaged by the installer.
    $apps.Folder
}
