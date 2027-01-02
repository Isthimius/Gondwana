#Requires -Version 7.0
# Verify Setup or the installed uninstaller without modifying Windows trust stores.
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Path,
    [Parameter(Mandatory)]
    [ValidateSet('None', 'SelfSigned', 'Azure')]
    [string]$SigningMode,
    [string]$CertificateThumbprint,
    [string]$AzurePublisher
)

$ErrorActionPreference = 'Stop'
$signature = Get-AuthenticodeSignature -LiteralPath $Path
$signer = $signature.SignerCertificate
if ($SigningMode -eq 'None') {
    if ($signature.Status -ne 'NotSigned' -or $signature.SignatureType -ne 'None' -or $signer) {
        throw "Expected an unsigned file at $Path."
    }
    return
}

if ($signature.SignatureType -ne 'Authenticode' -or !$signer) {
    throw "Missing embedded Authenticode signature on $Path."
}

if ($SigningMode -eq 'SelfSigned') {
    if ($signer.Thumbprint -ne $CertificateThumbprint -or $signer.Subject -cne $signer.Issuer) {
        throw "Unexpected self-signed certificate on $Path ($($signer.Thumbprint))."
    }
    $now = Get-Date
    if ($now -lt $signer.NotBefore -or $now -gt $signer.NotAfter) {
        throw "Self-signed certificate on $Path is outside its validity period."
    }
    # PowerShell maps CERT_E_UNTRUSTEDROOT (0x800B0109) to UnknownError
    # with the localized Win32 message. Allow only that error for this pinned key.
    $untrustedRoot = [System.ComponentModel.Win32Exception]::new(-2146762487).Message
    if ($signature.Status -eq 'UnknownError' -and $signature.StatusMessage -ceq $untrustedRoot) {
        return
    }
} else {
    $publisher = $signer.GetNameInfo('SimpleName', $false)
    if ([string]::IsNullOrWhiteSpace($AzurePublisher) -or $publisher -cne $AzurePublisher) {
        throw "Unexpected Azure signing publisher on $Path ('$publisher')."
    }
    if (!$signature.TimeStamperCertificate) {
        throw "Missing Azure signature timestamp on $Path."
    }
}

if ($signature.Status -ne 'Valid') {
    throw "Signature verification failed for $Path ($($signature.Status)): $($signature.StatusMessage)"
}
