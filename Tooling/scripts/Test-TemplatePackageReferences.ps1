#Requires -Version 5.1
<#
.SYNOPSIS
    Check the shared and platform projects distributed in all three game templates.
.DESCRIPTION
    Pass -PackageDirectory to check release output. With no arguments, exercise both a
    stable pack and a prerelease pack in isolation, including the no-build release path.
#>
param([string]$PackageDirectory)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = (Resolve-Path "$PSScriptRoot/../Gondwana.Templates").Path
$hostsToCheck = 'WinForms', 'Avalonia', 'Blazor'

function Read-PackageText($archive, $name) {
    $entry = $archive.GetEntry($name)
    if (!$entry) {
        throw "Missing $name in template package."
    }

    $reader = [IO.StreamReader]::new($entry.Open())
    try {
        return $reader.ReadToEnd()
    }
    finally {
        $reader.Dispose()
    }
}

function Read-PackageXml($archive, $name) {
    return [xml](Read-PackageText $archive $name)
}

function Test-TemplateProject($archive, $path, $sourcePath, $version) {
    [xml]$source = Get-Content -LiteralPath "$root/$sourcePath" -Raw
    $project = Read-PackageXml $archive "content/$path"
    $references = $project.SelectNodes('/Project/ItemGroup/PackageReference')
    if (!$project.SelectSingleNode("/Project/ItemGroup/PackageReference[@Include='Gondwana']") -or
        $references.Count -ne $source.SelectNodes('/Project/ItemGroup/PackageReference').Count) {
        throw "Incomplete package references in $path."
    }

    if ($path -clike '*/Blazor/MyGame.Blazor.csproj') {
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
            $folder = "templates/gondwana-$($platform.ToLowerInvariant())"
            $hostPath = "$folder/$platform/MyGame.$platform.csproj"
            Test-TemplateProject $archive $hostPath $hostPath $version
            Test-TemplateProject $archive "$folder/Shared/MyGame.Shared.csproj" 'templates/Shared/MyGame.Shared.csproj' $version

            $gameHost = Read-PackageText $archive "content/$folder/$platform/GameHost.cs"
            $scene = Read-PackageText $archive "content/$folder/Shared/GameScene.cs"
            $startup = if ($platform -eq 'Blazor') { 'DownloadAssetsAsync' } else { 'InitializeAsync' }
            $load = $gameHost.IndexOf('_game.Content.LoadAll(LoadStartupArchive)')
            if (!$gameHost.Contains($startup) -or $load -lt 0 -or
                $gameHost.IndexOf('IsContentLoaded = true') -lt $load -or !$scene.Contains('content.Scenes["Main"]') -or
                $scene.Contains('.LoadAll(') -or $scene.Contains('.LoadScene(')) {
                throw "Expected $folder to load content in GameHost and select the loaded Main scene by ID."
            }

            $inventory = Read-PackageText $archive "content/$folder/Shared/assets/packs.json" | ConvertFrom-Json
            if ($inventory.packs -isnot [array] -or $inventory.packs.Count -ne 1 -or
                $inventory.packs[0].fileName -cne '__GameName__.gaf' -or $inventory.packs[0].PSObject.Properties['sha256']) {
                throw "Expected $folder to list only the starter GAF without an install hash."
            }

            $platformProject = Read-PackageXml $archive "content/$hostPath"
            $shared = Read-PackageXml $archive "content/$folder/Shared/MyGame.Shared.csproj"
            $targets = Read-PackageXml $archive "content/$folder/Shared/AssetPacks.targets"
            $content = Read-PackageText $archive "content/$folder/Shared/GameContent.AssetPacks.cs"
            if (!$platformProject.SelectSingleNode("/Project/Import[@Project='../Shared/AssetPacks.targets']") -or
                $shared.SelectSingleNode("//EmbeddedResource[contains(@Include, 'packs.json')]") -or
                $content.Contains('GetManifestResourceStream') -or
                !$targets.SelectSingleNode("//Content[contains(@Include, 'packs.json') and @CopyToOutputDirectory='Always' and @CopyToPublishDirectory='Always']")) {
                throw "Expected $folder to import the shared targets and copy packs.json on every build and publish."
            }

            $starter = $archive.GetEntry("content/$folder/Shared/assets/MyGame.gaf")
            if (!$archive.GetEntry("content/$folder/MyGame.sln") -or !$starter) {
                throw "Missing solution or starter archive in $folder."
            }

            $game = [IO.Compression.ZipArchive]::new($starter.Open())
            try {
                if (!($game.Entries | Where-Object { $_.Name -eq 'SceneDefinition_Main.gscn' -and $_.Length -gt 0 })) {
                    throw "Starter scene missing in $folder."
                }
            }
            finally {
                $game.Dispose()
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
    Copy-Item "$root/templates" $project -Recurse -Force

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
