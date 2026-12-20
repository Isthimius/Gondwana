#Requires -Version 5.1
<#
.SYNOPSIS
    Check the three distributed game projects against their template NuGet package version.
.DESCRIPTION
    Pass -PackageDirectory to check release output. With no arguments, exercise both a
    stable pack and a prerelease pack in isolation, including the no-build release path.
#>
param([string]$PackageDirectory)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = (Resolve-Path "$PSScriptRoot/../Gondwana.Templates").Path
$hostsToCheck = 'winforms', 'avalonia', 'blazor'

function Read-PackageXml($archive, $name) {
    $entry = $archive.GetEntry($name)
    if (!$entry) {
        throw "Missing $name in template package."
    }

    $reader = [IO.StreamReader]::new($entry.Open())
    try {
        return [xml]$reader.ReadToEnd()
    }
    finally {
        $reader.Dispose()
    }
}

function Test-TemplatePackage([string]$directory, [string]$expectedVersion) {
    $packages = @(Get-ChildItem -LiteralPath $directory -File -Filter 'Gondwana.Templates.*.nupkg')
    if ($packages.Count -ne 1) {
        throw "Expected one Gondwana.Templates package in $directory."
    }

    $archive = [IO.Compression.ZipFile]::OpenRead($packages[0].FullName)
    try {
        $manifest = Read-PackageXml $archive 'Gondwana.Templates.nuspec'
        $version = $manifest.package.metadata.version
        if (!$version -or ($expectedVersion -and $version -cne $expectedVersion)) {
            throw "Unexpected template version '$version'. Expected '$expectedVersion'."
        }

        foreach ($platform in $hostsToCheck) {
            $path = "templates/gondwana-$platform/MyGame.csproj"
            [xml]$source = Get-Content -LiteralPath "$root/$path" -Raw
            $project = Read-PackageXml $archive "content/$path"
            $references = $project.SelectNodes('/Project/ItemGroup/PackageReference')
            if (!$project.SelectSingleNode("/Project/ItemGroup/PackageReference[@Include='Gondwana']") -or
                $references.Count -ne $source.SelectNodes('/Project/ItemGroup/PackageReference').Count) {
                throw "Incomplete package references in $path."
            }

            if ($platform -eq 'blazor') {
                $web = 'Microsoft.AspNetCore.Components.WebAssembly'
                $runtime = $project.SelectSingleNode("/Project/ItemGroup/PackageReference[@Include='$web']")
                $server = $project.SelectSingleNode("/Project/ItemGroup/PackageReference[@Include='$web.DevServer']")
                if (!$runtime.Version -or $runtime.Version -cne $server.Version) {
                    throw "Blazor WebAssembly and DevServer must use the same patch in $path."
                }
            }

            foreach ($original in $source.SelectNodes('/Project/ItemGroup/PackageReference')) {
                $id = $original.Include
                $reference = $project.SelectSingleNode("/Project/ItemGroup/PackageReference[@Include='$id']")
                if (!$original.Version -or $original.Version.Contains('*')) {
                    throw "Missing or floating $id in source $path."
                }

                $expected = $original.Version
                if ($id -eq 'Gondwana' -or $id -like 'Gondwana.*') {
                    $expected = "[$version]"
                }

                if ($reference.Version -cne $expected) {
                    throw "$path has $id $($reference.Version), expected $expected."
                }
            }
        }

        Write-Host "PASS: all template projects use [$version] and retain their third-party versions."
    }
    finally {
        $archive.Dispose()
    }
}

if ($PackageDirectory) {
    Test-TemplatePackage $PackageDirectory
    return
}

# This copy avoids NBGV overriding synthetic test versions and keeps source files untouched.
$temp = Join-Path ([IO.Path]::GetTempPath()) ('gondwana-template-test-' + [guid]::NewGuid().ToString('N'))
try {
    $project = "$temp/Tooling/Gondwana.Templates"
    New-Item -ItemType Directory -Path $project -Force | Out-Null
    Copy-Item "$root/../../gondwana-logo.png" $temp
    Copy-Item "$root/Gondwana.Templates.csproj", "$root/README.md", "$root/CHANGELOG.md" $project
    foreach ($platform in $hostsToCheck) {
        $path = "templates/gondwana-$platform"
        New-Item -ItemType Directory -Path "$project/$path" -Force | Out-Null
        Copy-Item "$root/$path/MyGame.csproj" "$project/$path"
    }

    $options = @()
    foreach ($version in '2.7.1', '2.7.2-rc.1') {
        $output = Join-Path $temp $version
        dotnet pack "$project/Gondwana.Templates.csproj" -c Release "-p:PackageVersion=$version" -o $output @options
        if ($LASTEXITCODE) {
            throw "Failed to pack $version."
        }

        Test-TemplatePackage $output $version
        $options = @('--no-build')
    }
}
finally {
    Remove-Item -LiteralPath $temp -Force -Recurse -ErrorAction SilentlyContinue
}
