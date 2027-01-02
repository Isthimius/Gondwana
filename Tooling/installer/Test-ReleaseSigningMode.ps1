#Requires -Version 7.0
# Use a disposable local repository. No release tag is pushed.
$ErrorActionPreference = 'Stop'
$reader = Join-Path $PSScriptRoot 'Get-ReleaseSigningMode.ps1'

function Invoke-TestGit {
    git -c user.name=Fixture -c user.email=fixture@example.invalid -c commit.gpgSign=false -c tag.gpgSign=false @args | Out-Null
    if ($LASTEXITCODE) { throw "git failed: $args" }
}

function Assert-Mode([string]$Tag, [string]$Expected) {
    $result = @(& $reader -Tag $Tag)
    if ($result.Count -ne 1 -or $result[0] -cne $Expected) {
        throw "Expected $Expected for $Tag, got '$result'."
    }
}

function Assert-Rejected([string]$Tag) {
    try { & $reader -Tag $Tag | Out-Null }
    catch { return }
    throw "Expected rejection of $Tag."
}

$fixture = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ("release-tags-" + [guid]::NewGuid()))
Push-Location -LiteralPath $fixture.FullName
try {
    $marker = 'Gondwana-Installer-Signing: Azure'
    Invoke-TestGit init -q
    Invoke-TestGit commit --allow-empty -m $marker
    Invoke-TestGit tag v1.0.0
    Invoke-TestGit tag -a v1.0.1 -m 'Ordinary annotated tag'
    Invoke-TestGit tag -a v1.1.0-beta.1 -m $marker
    Invoke-TestGit tag -a v1.1.1 -m 'Gondwana-Installer-Signing: SelfSigned'
    Invoke-TestGit tag -a v1.1.2 -m $marker -m $marker
    Invoke-TestGit tag -a v1.1.3 -m 'gondwana-installer-signing=azure'
    Assert-Mode v1.0.0 None
    Assert-Mode v1.0.1 None
    Assert-Mode v1.1.0-beta.1 Azure
    Assert-Rejected v1.1.1
    Assert-Rejected v1.1.2
    Assert-Rejected v1.1.3
    Assert-Rejected v1.1.4

    Invoke-TestGit commit --allow-empty -m 'Different commit'
    Assert-Rejected v1.0.0
    Assert-Rejected v1.1.0-beta.1
}
finally {
    Pop-Location
    Remove-Item -LiteralPath $fixture.FullName -Recurse -Force
}
Write-Host 'Verified release tag signing policy.'
