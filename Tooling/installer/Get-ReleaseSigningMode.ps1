# Resolve a public release's signing request from its tag, both before push
# and in release preflight. Never infer signing from a commit message.
param([Parameter(Mandatory)][string]$Tag)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../scripts/Changelog-Common.ps1"
if (-not $Tag.StartsWith('v') -or $Tag -cnotmatch $ChangelogTagPattern) {
    throw "Invalid release tag '$Tag'."
}

$head = git rev-parse --verify HEAD
if ($LASTEXITCODE -or -not $head) { throw 'Cannot resolve the release commit.' }
$object = git rev-parse --verify --quiet "refs/tags/$Tag"
if ($LASTEXITCODE -or -not $object) { throw "Cannot resolve release tag $Tag." }
if ($object -ceq $head) { return 'None' }

# An annotated tag directly targeting HEAD starts with its object ID.
# A lightweight tag pointing elsewhere or an indirect tag must fail closed.
$annotation = @(git cat-file tag $object 2>$null)
if ($LASTEXITCODE -or $annotation[0] -cne "object $head") {
    throw "Release tag $Tag must point directly at the checked-out commit."
}

$markers = @($annotation -match '^\s*Gondwana-Installer-Signing')
if (-not $markers.Count) { return 'None' }
if ($markers.Count -ne 1 -or $markers[0] -cne 'Gondwana-Installer-Signing: Azure') {
    throw "Invalid or duplicate installer signing request on $Tag."
}
return 'Azure'
