#Requires -Version 7.0
<#
.SYNOPSIS
    Compile the Windows Studio installer locally or from the release job's validated Tooling folder.
#>
[CmdletBinding(DefaultParameterSetName = 'Publish')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Packaged')]
    [string]$ToolingRoot,

    [Parameter(Mandatory, ParameterSetName = 'Packaged')]
    [string]$Version,

    [string]$OutputDirectory = 'publish/installer',
    [string]$CompilerPath
)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'Building the Studio installer requires Windows.' }
$repo = (Resolve-Path "$PSScriptRoot/../..").Path
if (-not $CompilerPath) {
    $CompilerPath = (Get-Command ISCC.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
    if (-not $CompilerPath) {
        $CompilerPath = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    }
}
if (-not (Test-Path -LiteralPath $CompilerPath -PathType Leaf)) {
    throw 'Install Inno Setup 6.3 or newer and supply -CompilerPath if ISCC.exe is not on PATH or in the standard installation directory.'
}
$CompilerPath = (Resolve-Path -LiteralPath $CompilerPath).Path
if (-not [IO.Path]::IsPathRooted($OutputDirectory)) {
    $OutputDirectory = Join-Path $repo $OutputDirectory
}

# Never pick up stale publish output, installed third-party plugins or files from a previous build.
$scratch = Join-Path ([IO.Path]::GetTempPath()) ("gondwana-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
try {
    if ($PSCmdlet.ParameterSetName -eq 'Publish') {
        Push-Location $repo
        try {
            dotnet tool restore
            if ($LASTEXITCODE) { throw 'Could not restore the repository-local version tool.' }
            $Version = dotnet nbgv get-version -v NuGetPackageVersion
            if ($LASTEXITCODE) { throw 'Could not determine the package version.' }
            $ToolingRoot = Join-Path $scratch 'Tooling'
            & "$PSScriptRoot/Publish-WindowsTooling.ps1" -OutputRoot $ToolingRoot
        }
        finally {
            Pop-Location
        }
    }

    if ($Version -cnotmatch '^(?<core>\d+\.\d+\.\d+)(?:-[0-9a-zA-Z.-]+)?(?:\+[0-9a-zA-Z.-]+)?$') {
        throw "Invalid installer version '$Version'."
    }
    $core = $Matches.core
    $ToolingRoot = (Resolve-Path -LiteralPath $ToolingRoot).Path
    & "$PSScriptRoot/Test-WindowsToolingBundle.ps1" -ToolingRoot $ToolingRoot
    $dll = Join-Path $ToolingRoot 'Gondwana.Tooling.Studio.WinForms/Gondwana.Tooling.Studio.WinForms.dll'
    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($dll)
    if ("$($info.FileMajorPart).$($info.FileMinorPart).$($info.FileBuildPart)" -ne $core) {
        throw "Studio $($info.FileVersion) does not match installer $Version."
    }

    # Preserve the exact relative paths for this version, including directories. An
    # upgrade may drop an optional host whose files differ from the new bundle.
    Get-ChildItem -LiteralPath $ToolingRoot -Directory -Filter 'Gondwana.Tooling.Studio.*' |
        Where-Object Name -ne 'Gondwana.Tooling.Studio.WinForms' |
        ForEach-Object { Get-ChildItem -LiteralPath $_.FullName -Force -Recurse } |
        ForEach-Object { [IO.Path]::GetRelativePath($ToolingRoot, $_.FullName) } |
        Set-Content -LiteralPath "$scratch/Gondwana-Studio.files" -Encoding utf8BOM

    # Compile in isolation so even a failed rerun cannot pass an old installer to the release job.
    & $CompilerPath /Qp "/DToolingRoot=$ToolingRoot" "/DAppVersion=$Version" "/DFileVersion=$core.0" `
        "/DOutputDir=$scratch" "$repo/Tooling/installer/Gondwana-Studio.iss"
    if ($LASTEXITCODE) { throw "Inno Setup failed with exit code $LASTEXITCODE." }
    $setup = Get-Item -LiteralPath "$scratch/Gondwana-Studio-Setup.exe"
    if (-not $setup.Length) { throw 'Inno Setup produced an empty installer.' }
    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
    Move-Item -LiteralPath $setup.FullName -Destination (Join-Path $OutputDirectory $setup.Name) -Force
    Write-Host "Built Gondwana Studio $Version in $OutputDirectory."
}
finally {
    Remove-Item -LiteralPath $scratch -Recurse -Force
}
