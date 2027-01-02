#Requires -Version 7.0
# Run only on the disposable, unsigned compile fixture in the Windows job.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$CertificateThumbprint,
    [Parameter(Mandatory)][string]$Scratch,
    [Parameter(Mandatory)][string]$CompilerPath
)

$ErrorActionPreference = 'Stop'
$setup = Join-Path $Scratch 'Gondwana-Studio-Setup.exe'
$verify = "$PSScriptRoot/Assert-InstallerSignature.ps1"
$configure = "$PSScriptRoot/Get-InstallerSignTool.ps1"

function Assert-Rejected([scriptblock]$Test) {
    try { & $Test | Out-Null }
    catch { return }
    throw "Expected rejection of $Test"
}

& $verify -Path $setup -SigningMode None
Assert-Rejected { & $verify -Path $setup -SigningMode SelfSigned -CertificateThumbprint $CertificateThumbprint }
Assert-Rejected { & $configure -Scratch $Scratch -SigningMode SelfSigned }
Assert-Rejected { & $configure -Scratch $Scratch -SigningMode None -CertificateThumbprint $CertificateThumbprint }
Assert-Rejected { & $configure -Scratch $Scratch -SigningMode Azure }

$signArgs = @(& $configure -SigningMode SelfSigned -CertificateThumbprint $CertificateThumbprint -Scratch $Scratch)
& $CompilerPath /Q @signArgs "/DToolingRoot=$Scratch\private" "/DFrameworkRoot=$Scratch\shared" `
    /DAppVersion=0.0.0 /DFileVersion=0.0.0.0 "/DOutputDir=$Scratch" "$PSScriptRoot/Gondwana-Studio.iss"
if ($LASTEXITCODE) { throw 'Self-signed installer compilation failed.' }
& $verify -Path $setup -SigningMode SelfSigned -CertificateThumbprint $CertificateThumbprint
Assert-Rejected { & $verify -Path $setup -SigningMode SelfSigned -CertificateThumbprint ('0' * 40) }
Assert-Rejected { & $verify -Path $setup -SigningMode None }
Assert-Rejected { & $verify -Path $setup -SigningMode Azure -AzurePublisher 'Gondwana CI Test Only' }

# Change a byte in the signed DOS stub without disturbing the PE signature table.
$copy = Join-Path $Scratch 'tampered.exe'
$bytes = [IO.File]::ReadAllBytes($setup)
$bytes[80] = $bytes[80] -bxor 1
[IO.File]::WriteAllBytes($copy, $bytes)
Assert-Rejected { & $verify -Path $copy -SigningMode SelfSigned -CertificateThumbprint $CertificateThumbprint }
Write-Host 'Verified unsigned and self-signed setup, wrong signer, missing configuration and tamper detection.'

# Confirm client availability, metadata and timestamp parameters. No Azure
# identity or signing request is used for the PR or manual test build.
$env:GONDWANA_SIGNING_ENDPOINT = 'https://eus.codesigning.azure.net'
$env:GONDWANA_SIGNING_ACCOUNT = 'test-account'
$env:GONDWANA_SIGNING_PROFILE = 'test-profile'
$env:GONDWANA_SIGNING_PUBLISHER = 'Test Publisher'
$azure = @(& $configure -Scratch $Scratch -SigningMode Azure)
$data = Get-Content -LiteralPath "$Scratch/signing.json" -Raw | ConvertFrom-Json
if ($azure.Count -ne 2 -or $azure[1] -notlike '* /tr http://timestamp.acs.microsoft.com /td SHA256 /dlib * /dmdf * $f' -or
    $data.CodeSigningAccountName -cne 'test-account' -or $data.CertificateProfileName -cne 'test-profile' -or
    $data.Endpoint -cne $env:GONDWANA_SIGNING_ENDPOINT -or $data.ExcludeCredentials -contains 'AzureCliCredential') {
    throw 'Unexpected Azure signing configuration.'
}
Write-Host 'Verified Azure client, timestamp options and profile metadata without contacting the signing service.'
