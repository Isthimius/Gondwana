#Requires -Version 7.0
# Return ISCC arguments only. SignTool runs inside Inno for Setup and Uninstall.
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('None', 'SelfSigned', 'Azure')]
    [string]$SigningMode,
    [string]$CertificateThumbprint,
    [Parameter(Mandatory)]
    [string]$Scratch
)

$ErrorActionPreference = 'Stop'
if ($SigningMode -ne 'SelfSigned' -and $CertificateThumbprint) {
    throw 'A certificate thumbprint requires -SigningMode SelfSigned.'
}
if ($SigningMode -eq 'None') { return }

# Do not search the checkout or PATH for a signing tool.
$kits = Join-Path $([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\bin'
$sdk = Get-ChildItem -LiteralPath $kits -Directory |
    Where-Object { $_.Name -match '^10\.0\.\d+\.\d+$' -and (Test-Path -LiteralPath "$($_.FullName)\x64\signtool.exe") } |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
if (!$sdk) { throw 'Install the x64 Windows SDK Signing Tools.' }

# Inno substitutes $q for a double quote and $f for the quoted target path.
function Quote-SignToolPath([string]$Path) {
    return '$q' + $Path.Replace('$', '$$') + '$q'
}
$command = (Quote-SignToolPath "$($sdk.FullName)\x64\signtool.exe") + ' sign /fd SHA256'
if ($SigningMode -eq 'SelfSigned') {
    if ($CertificateThumbprint -notmatch '\A[0-9a-f]{40}\z') {
        throw 'Specify -CertificateThumbprint with the exact 40-character thumbprint of your test certificate.'
    }
    $cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert |
        Where-Object Thumbprint -EQ $CertificateThumbprint
    $now = Get-Date
    if (!$cert -or !$cert.HasPrivateKey -or $cert.Subject -cne $cert.Issuer -or
        $now -lt $cert.NotBefore -or $now -gt $cert.NotAfter) {
        throw 'A current self-signed code signing certificate with its private key is required in Cert:\CurrentUser\My.'
    }
    # /sha1 selects the certificate. The file digest is SHA-256.
    $command += " /sha1 $CertificateThumbprint"
} else {
    foreach ($name in 'ENDPOINT', 'ACCOUNT', 'PROFILE', 'PUBLISHER') {
        if ([string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable("GONDWANA_SIGNING_$name"))) {
            throw "Azure signing requires GONDWANA_SIGNING_$name."
        }
    }
    if ($env:GONDWANA_SIGNING_ENDPOINT -notmatch '\Ahttps://[a-z0-9-]+\.codesigning\.azure\.net/?\z') {
        throw 'Use the regional HTTPS endpoint of your Azure Artifact Signing account.'
    }
    if ([version]$sdk.Name -lt [version]'10.0.22621.0') {
        throw 'Azure signing requires Windows SDK 10.0.22621 or later.'
    }
    # The Dlib uses the active Azure CLI identity (OIDC in the release job).
    $metadata = Join-Path $Scratch 'signing.json'
    @{
        Endpoint = $env:GONDWANA_SIGNING_ENDPOINT.TrimEnd('/')
        CodeSigningAccountName = $env:GONDWANA_SIGNING_ACCOUNT
        CertificateProfileName = $env:GONDWANA_SIGNING_PROFILE
        ExcludeCredentials = @(
            'EnvironmentCredential', 'ManagedIdentityCredential', 'WorkloadIdentityCredential',
            'SharedTokenCacheCredential', 'VisualStudioCredential', 'VisualStudioCodeCredential',
            'AzurePowerShellCredential', 'AzureDeveloperCliCredential', 'InteractiveBrowserCredential'
        )
    } | ConvertTo-Json | Set-Content -LiteralPath $metadata -Encoding utf8NoBOM
    nuget.exe install Microsoft.ArtifactSigning.Client -Version 1.0.151 -ExcludeVersion -NonInteractive `
        -Source https://api.nuget.org/v3/index.json -OutputDirectory $Scratch | Out-Host
    $dlib = Join-Path $Scratch 'Microsoft.ArtifactSigning.Client\bin\x64\Azure.CodeSigning.Dlib.dll'
    if ($LASTEXITCODE -or !(Test-Path -LiteralPath $dlib -PathType Leaf)) {
        throw 'Could not install the x64 Azure Artifact Signing client.'
    }
    $command += ' /tr http://timestamp.acs.microsoft.com /td SHA256 /dlib ' + (Quote-SignToolPath $dlib) +
        ' /dmdf ' + (Quote-SignToolPath $metadata)
}

'/DGondwanaSign'
'/SGondwanaInstaller=' + $command + ' $f'
