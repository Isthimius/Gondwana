# Publish the nine Windows authoring/viewer applications in one consistent layout.
# Called by nightly packaging validation and tagged releases; keep this list authoritative for both.
[CmdletBinding()]
param(
    [string]$OutputRoot = "publish/Tooling"
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
if (-not [System.IO.Path]::IsPathRooted($OutputRoot)) {
    $OutputRoot = Join-Path $repositoryRoot $OutputRoot
}
New-Item -ItemType Directory -Path $OutputRoot -Force | Out-Null

$tools = @(
    @{ Name = 'Gondwana.Tooling.Studio.Plugin.Video'; Executable = 'Gondwana.Tooling.Studio.Plugin.Video.exe' }
    @{ Name = 'Gondwana.Tooling.Studio.WinForms'; Executable = 'Gondwana.Tooling.Studio.WinForms.exe' }
    @{ Name = 'Gondwana.Tooling.Studio.Assets.WinForms'; Executable = 'Gondwana.Tooling.Studio.Assets.WinForms.exe' }
    @{ Name = 'Gondwana.Tooling.Studio.Animations.WinForms'; Executable = 'Gondwana.Tooling.Studio.Animations.WinForms.exe' }
    @{ Name = 'Gondwana.Tooling.Studio.Audio.WinForms'; Executable = 'Gondwana.Tooling.Studio.Audio.WinForms.exe' }
    @{ Name = 'Gondwana.Tooling.Studio.Scenes.WinForms'; Executable = 'Gondwana.Tooling.Studio.Scenes.WinForms.exe' }
    @{ Name = 'Gondwana.Tooling.Studio.SceneViewer.WinForms'; Executable = 'Gondwana.Tooling.Studio.SceneViewer.WinForms.exe' }
    @{ Name = 'Gondwana.Tooling.Studio.Sprites.WinForms'; Executable = 'Gondwana.Tooling.Studio.Sprites.WinForms.exe' }
    @{ Name = 'Gondwana.Tooling.Studio.Tilesheets.WinForms'; Executable = 'Gondwana.Tooling.Studio.Tilesheets.WinForms.exe' }
)

# Studio's development CLI reference strips publish properties, creating a second
# parallel build of Gondwana.dll in the same obj directory. The bundle has its own CLI below.
foreach ($tool in $tools) {
    $project = Join-Path $repositoryRoot "Tooling/Studio/$($tool.Name)/$($tool.Name).csproj"
    if ($tool.Name -eq 'Gondwana.Tooling.Studio.Plugin.Video') {
        $project = Join-Path $repositoryRoot "Tooling/Studio/Plugin/Gondwana.Tooling.Studio.Plugin.Video/Gondwana.Tooling.Studio.Plugin.Video.csproj"
    }
    $destination = Join-Path $OutputRoot $tool.Name
    Write-Host "Publishing $($tool.Name) (win-x64, self-contained) ..."
    & dotnet publish $project -c Release -r win-x64 --self-contained true -o $destination --nologo /p:EnableWindowsTargeting=true /p:PublishTrimmed=false /p:BuildStudioDevelopmentCli=false
    if ($LASTEXITCODE -ne 0) {
        throw "Publish failed: $($tool.Name)"
    }
}

# The CLI is a separate self-contained process, never a Studio assembly reference.
# PackAsTool is only for the global tool NuGet package, not this apphost distribution.
$cliProject = Join-Path $repositoryRoot 'Tooling/Gondwana.Cli/Gondwana.Cli.csproj'
$cliDestination = Join-Path $OutputRoot 'Gondwana.Tooling.Studio.WinForms/cli'
if (Test-Path -LiteralPath $cliDestination) {
    Remove-Item -LiteralPath $cliDestination -Recurse -Force
}
Write-Host 'Publishing the Studio-bundled Gondwana CLI (win-x64, self-contained) ...'
& dotnet publish $cliProject -c Release -r win-x64 --self-contained true -o $cliDestination --nologo /p:PackAsTool=false /p:PublishTrimmed=false
if ($LASTEXITCODE -ne 0) {
    throw 'Publish failed: Gondwana.Cli'
}
foreach ($notice in @('LICENSE', 'THIRD-PARTY-NOTICES.md')) {
    Copy-Item -LiteralPath (Join-Path $repositoryRoot $notice) -Destination $cliDestination -Force
}

# Plugins are intentionally external to Studio's single-file/hosting decisions.
# They use the Studio assembly identity from the host, not private contract copies.
$plugins = @(
    @{ Name = 'Gondwana.Tooling.Studio.Plugin.Video'; Folder = 'Video'; Files = @('plugin.json', 'Gondwana.Tooling.Studio.Plugin.Video.dll', 'Gondwana.Tooling.Studio.Plugin.Video.deps.json') }
    @{ Name = 'Gondwana.Tooling.Studio.Plugin.ProjectDiagnostics'; Folder = 'ProjectDiagnostics'; Files = @('plugin.json', 'Gondwana.Tooling.Studio.Plugin.ProjectDiagnostics.dll', 'Gondwana.Tooling.Studio.Plugin.ProjectDiagnostics.deps.json') }
    @{ Name = 'Gondwana.Tooling.Studio.Plugin.ExternalImport'; Folder = 'ExternalImport'; Files = @(
        'plugin.json',
        'Gondwana.Tooling.Studio.Plugin.ExternalImport.dll',
        'Gondwana.Tooling.Studio.Plugin.ExternalImport.deps.json',
        'Gondwana.Tooling.Importers.dll'
    ) }
)
$pluginDestination = Join-Path $OutputRoot 'Gondwana.Tooling.Studio.WinForms/plugins'
New-Item -ItemType Directory -Path $pluginDestination -Force | Out-Null

foreach ($plugin in $plugins) {
    $project = Join-Path $repositoryRoot "Tooling/Studio/Plugin/$($plugin.Name)/$($plugin.Name).csproj"
    Write-Host "Building official Studio plugin $($plugin.Name) ..."
    & dotnet build $project -c Release --nologo /p:EnableWindowsTargeting=true /p:BuildStudioDevelopmentCli=false
    if ($LASTEXITCODE -ne 0) {
        throw "Plugin build failed: $($plugin.Name)"
    }

    $built = Join-Path $repositoryRoot "Tooling/Studio/Plugin/$($plugin.Name)/bin/Release/net10.0-windows"
    $packageDestination = Join-Path $pluginDestination $plugin.Folder
    New-Item -ItemType Directory -Path $packageDestination -Force | Out-Null
    foreach ($file in $plugin.Files) {
        $source = Join-Path $built $file
        if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
            throw "Plugin output is missing: $source"
        }
        Copy-Item -LiteralPath $source -Destination $packageDestination -Force
        if ($file -ne 'plugin.json') {
            $legacy = Join-Path $pluginDestination $file
            if (Test-Path -LiteralPath $legacy -PathType Leaf) { Remove-Item -LiteralPath $legacy -Force }
        }
    }
}

# The Scene Viewer must stay a sibling of the Scene editor and Studio.
# SceneViewerLauncher.Locate already supports this published layout.
Write-Host "Published Windows tooling to $OutputRoot"
