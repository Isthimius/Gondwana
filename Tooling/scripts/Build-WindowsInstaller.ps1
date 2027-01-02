#Requires -Version 7.0
<#
.SYNOPSIS
    Compile both runtime modes, reusing the portable self-contained bundle when supplied.
#>
[CmdletBinding(DefaultParameterSetName = 'Publish')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Packaged')]
    [string]$ToolingRoot,

    [Parameter(Mandatory, ParameterSetName = 'Packaged')]
    [string]$Version,

    [string]$OutputDirectory = 'publish/installer',
    [string]$CompilerPath,
    [string]$ExpectedFiles,
    [ValidateSet('None', 'SelfSigned', 'Azure')]
    [string]$SigningMode = 'None',
    [string]$CertificateThumbprint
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
    $signing = @{ SigningMode = $SigningMode; CertificateThumbprint = $CertificateThumbprint }
    $signArgs = @(& "$repo/Tooling/installer/Get-InstallerSignTool.ps1" @signing -Scratch $scratch)
    Write-Host "Installer signing mode: $SigningMode"
    Push-Location $repo
    try {
        if ($PSCmdlet.ParameterSetName -eq 'Publish') {
            dotnet tool restore
            if ($LASTEXITCODE) { throw 'Could not restore the repository-local version tool.' }
            $Version = dotnet nbgv get-version -v NuGetPackageVersion
            if ($LASTEXITCODE) { throw 'Could not determine the package version.' }
            $ToolingRoot = Join-Path $scratch 'Tooling'
            & "$PSScriptRoot/Publish-WindowsTooling.ps1" -OutputRoot $ToolingRoot
        }
        # The installed-runtime option needs SDK-generated apphosts, deps and runtimeconfig
        # files from the same checkout, including for tagged and nightly builds.
        $frameworkRoot = Join-Path $scratch 'FrameworkTooling'
        & "$PSScriptRoot/Publish-WindowsTooling.ps1" -OutputRoot $frameworkRoot -FrameworkDependent
    }
    finally {
        Pop-Location
    }

    if ($Version -cnotmatch '^(?<core>\d+\.\d+\.\d+)(?:-[0-9a-zA-Z.-]+)?(?:\+[0-9a-zA-Z.-]+)?$') {
        throw "Invalid installer version '$Version'."
    }
    $core = $Matches.core
    $ToolingRoot = (Resolve-Path -LiteralPath $ToolingRoot).Path
    $appFolders = & "$PSScriptRoot/Test-WindowsToolingBundle.ps1" -ToolingRoot $ToolingRoot -PassThru
    $dll = Join-Path $ToolingRoot 'Gondwana.Tooling.Studio.WinForms/Gondwana.Tooling.Studio.WinForms.dll'
    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($dll)
    if ("$($info.FileMajorPart).$($info.FileMinorPart).$($info.FileBuildPart)" -ne $core) {
        throw "Studio $($info.FileVersion) does not match installer $Version."
    }

    & "$PSScriptRoot/Test-WindowsToolingBundle.ps1" -ToolingRoot $frameworkRoot -FrameworkDependent
    foreach ($folder in $appFolders) {
        # ProductVersion includes the source revision. The validator also matches each CLI to Studio.
        $relative = "$folder/$folder.dll"
        $portable = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $ToolingRoot $relative)).ProductVersion
        $framework = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $frameworkRoot $relative)).ProductVersion
        if ([string]::IsNullOrWhiteSpace($portable) -or $portable -cne $framework) {
            throw "Runtime variants of $folder do not match: $portable vs $framework."
        }
    }

    & "$repo/Tooling/installer/New-InstallerPayload.ps1" -ToolingRoot $ToolingRoot -FrameworkRoot $frameworkRoot `
        -AppFolders $appFolders -OutputDir $scratch -ExpectedFiles $ExpectedFiles

    # Compile in isolation so even a failed rerun cannot pass an old installer to the release job.
    & $CompilerPath /Qp @signArgs "/DToolingRoot=$ToolingRoot" "/DFrameworkRoot=$frameworkRoot" `
        "/DAppVersion=$Version" "/DFileVersion=$core.0" `
        "/DOutputDir=$scratch" "$repo/Tooling/installer/Gondwana-Studio.iss"
    if ($LASTEXITCODE) { throw "Inno Setup failed with exit code $LASTEXITCODE." }
    $setup = Get-Item -LiteralPath "$scratch/Gondwana-Studio-Setup.exe"
    if (-not $setup.Length) { throw 'Inno Setup produced an empty installer.' }
    & "$repo/Tooling/installer/Assert-InstallerSignature.ps1" -Path $setup.FullName @signing `
        -AzurePublisher $env:GONDWANA_SIGNING_PUBLISHER
    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
    Move-Item -LiteralPath $setup.FullName -Destination (Join-Path $OutputDirectory $setup.Name) -Force
    Write-Host "Built Gondwana Studio $Version in $OutputDirectory ($($setup.Length) bytes)."
}
finally {
    Remove-Item -LiteralPath $scratch -Recurse -Force
}
