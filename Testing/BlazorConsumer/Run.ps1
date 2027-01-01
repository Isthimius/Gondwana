param(
    [string] $WorkRoot = (Join-Path ([IO.Path]::GetTempPath()) ('gondwana-consumer-' + [guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path "$PSScriptRoot/../..").Path
$WorkRoot = [IO.Path]::GetFullPath($WorkRoot)
if ($WorkRoot.StartsWith($repo, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a work directory outside the repository (isolated SDK, NuGet and template state).'
}
if ((Test-Path $WorkRoot) -and @(Get-ChildItem -Force $WorkRoot).Count -gt 0) {
    throw 'WorkRoot must be empty to prevent cached consumer or package results.'
}
New-Item -ItemType Directory -Force $WorkRoot | Out-Null
$feed = New-Item -ItemType Directory -Force "$WorkRoot/feed"
function Run([string] $Command, [string[]] $Arguments) {
    Write-Host "$Command $($Arguments -join ' ')"
    & $Command @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Command failed ($LASTEXITCODE)" }
}
function Test-GameSolution([string] $Solution, [string[]] $Roles) {
    $name = [IO.Path]::GetFileNameWithoutExtension($Solution)
    $projects = @(dotnet sln $Solution list | Where-Object { $_ -like '*.csproj' } | ForEach-Object { $_.Replace('\', '/') })
    $expected = @($Roles | ForEach-Object { "$_/$name.$_.csproj" })
    if ($LASTEXITCODE -or !$projects.Count -or (Compare-Object $expected $projects -CaseSensitive)) {
        throw "Expected $expected in $Solution, got $projects."
    }
}
function Test-StagedArchive([string] $Path) {
    if ((Get-FileHash -LiteralPath $Path).Hash -ne $starterHash) {
        throw "Archive at $Path differs from the generated shared source."
    }
}
function Test-StarterInventory([string] $Directory, [string] $Name) {
    # The CLI permits the standard import only when the file matches its embedded copy.
    $expected = Get-FileHash -LiteralPath "$repo/Tooling/Gondwana.Templates/templates/Shared/AssetPacks.targets"
    $generated = Get-FileHash -LiteralPath "$Directory/Shared/AssetPacks.targets"
    if ($expected.Hash -ne $generated.Hash) {
        throw "Template processing changed Shared/AssetPacks.targets in $Directory."
    }
    $inventory = Get-Content -LiteralPath "$Directory/Shared/assets/packs.json" -Raw | ConvertFrom-Json
    if ($inventory.packs -isnot [array] -or $inventory.packs.Count -ne 1 -or
        $inventory.packs[0].fileName -cne "$Name.gaf" -or $inventory.packs[0].PSObject.Properties['sha256']) {
        throw "Expected only $Name.gaf with no install hash in the generated startup list for $Directory."
    }
}
function Test-StagedPack([string] $Assets) {
    if ((Get-FileHash -LiteralPath "$Assets/packs.json").Hash -ne $inventoryHash) {
        throw "Expected an unchanged copy of the CLI inventory in $Assets."
    }
    $files = @(Get-ChildItem -LiteralPath "$Assets/packs" -Filter '*.gaf')
    if ($files.Count -ne 1 -or $files[0].Name -cne 'Keep2.gaf' -or
        (Get-FileHash -LiteralPath $files[0].FullName).Hash -ne $packHash) {
        throw "Expected only the installed tower pack in $Assets/packs."
    }
}
$previousPackages = $env:NUGET_PACKAGES
$previousCliHome = $env:DOTNET_CLI_HOME
$previousIntegrityCheck = $env:DOTNET_SKIP_WORKLOAD_INTEGRITY_CHECK
$previousPath = $env:PATH
try {
    # Do not migrate unrelated VS/mobile workloads when initializing the isolated CLI home.
    # Compatibility is explicitly checked below, and native build/publish must still succeed.
    $env:DOTNET_SKIP_WORKLOAD_INTEGRITY_CHECK = '1'
    Push-Location $repo
    try {
        # Pack the runtime libraries under the repository's pinned .NET 10 SDK.
        foreach ($project in @(
            'Gondwana', 'Gondwana.Widgets', 'Gondwana.Hosting',
            'Gondwana.Blazor', 'Gondwana.Blazor.Hosting', 'Gondwana.Audio.Browser',
            'Gondwana.Avalonia', 'Gondwana.Avalonia.Hosting',
            'Gondwana.WinForms', 'Gondwana.WinForms.Hosting', 'Gondwana.Audio.NAudio',
            'Tooling/Gondwana.Templates', 'Tooling/Gondwana.Cli'
        )) {
            $name = Split-Path $project -Leaf
            $packArgs = @('pack', "$project/$name.csproj", '-c', 'Release', '-o', $feed.FullName, '--nologo')
            if ($name -eq 'Gondwana.Cli') {
                # NuGet can skip a duplicate input and still leave a valid-looking package.
                $packArgs += '-warnaserror:NU5118'
            }
            Run dotnet $packArgs
        }
    } finally { Pop-Location }

    # Use NBGV's actual package version; never assume command-line Version overrides it.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $templatePackages = @(Get-ChildItem "$feed/Gondwana.Templates.*.nupkg")
    if ($templatePackages.Count -ne 1) { throw 'Use a clean work directory with exactly one template package' }
    $zip = [IO.Compression.ZipFile]::OpenRead($templatePackages[0].FullName)
    try {
        $reader = [IO.StreamReader]::new(($zip.Entries | Where-Object FullName -like '*.nuspec').Open())
        try { [xml] $nuspec = $reader.ReadToEnd() } finally { $reader.Dispose() }
        $version = $nuspec.package.metadata.version
        $template = $zip.GetEntry('content/templates/gondwana-blazor/Blazor/MyGame.Blazor.csproj')
        if (!$template) { throw 'Distributed template project missing' }
    } finally { $zip.Dispose() }
    $zip = [IO.Compression.ZipFile]::OpenRead("$feed/Gondwana.Cli.$version.nupkg")
    try {
        $maps = @($zip.Entries | Where-Object Name -eq 'gondwana-asset-types.json')
        $cliAssembly = $zip.Entries | Where-Object FullName -clike 'tools/*/any/Gondwana.Cli.dll'
        if (!$cliAssembly -or $maps.Count -ne 1 -or
            $maps[0].FullName -cne $cliAssembly.FullName.Replace('Gondwana.Cli.dll', 'gondwana-asset-types.json')) {
            throw 'Expected one asset type map beside the packaged CLI executable'
        }
    } finally { $zip.Dispose() }
    $zip = [IO.Compression.ZipFile]::OpenRead("$feed/Gondwana.Audio.Browser.$version.nupkg")
    try {
        if (!$zip.GetEntry('staticwebassets/gondwana-audio.js')) { throw 'Packaged static web asset missing' }
        $reader = [IO.StreamReader]::new(($zip.Entries | Where-Object FullName -like '*.nuspec').Open())
        try { [xml] $nuspec = $reader.ReadToEnd() } finally { $reader.Dispose() }
        if ($nuspec.package.metadata.contentFiles.files | Where-Object { $_.include -like '*gondwana-audio.js' -and $_.buildAction -eq 'Compile' }) {
            throw 'Audio must not be packaged as C# contentFiles'
        }
        $nuspec.Save("$WorkRoot/audio.nuspec")
    } finally { $zip.Dispose() }

    # An independent global.json isolates the .NET 10 consumer test SDK selection.
    '{"sdk":{"version":"10.0.100","rollForward":"latestFeature","allowPrerelease":false}}' |
        Set-Content "$WorkRoot/global.json"
    $env:NUGET_PACKAGES = "$WorkRoot/packages"
    $env:DOTNET_CLI_HOME = "$WorkRoot/cli-home"
    Push-Location $WorkRoot
    try {
        $sdk = & dotnet --version
        if ($LASTEXITCODE -ne 0 -or $sdk -notmatch '^10\.0\.') { throw "Expected SDK 10.0, got $sdk" }
        $workloads = & dotnet workload list
        $workloads | Set-Content toolchain.txt
        if ($LASTEXITCODE -ne 0 -or ($workloads -join "`n") -notmatch '(?m)^wasm-tools\s+10\.0\.') {
            throw 'Install wasm-tools with the selected .NET 10 SDK before running this test.'
        }
        "SDK: $sdk; target: net10.0-browser" | Add-Content toolchain.txt
        $escapedFeed = [System.Security.SecurityElement]::Escape($feed.FullName)
        @"
<configuration>
  <packageSources><clear/><add key="local" value="$escapedFeed"/><add key="nuget.org" value="https://api.nuget.org/v3/index.json"/></packageSources>
  <packageSourceMapping>
    <packageSource key="local"><package pattern="Gondwana*"/></packageSource>
    <packageSource key="nuget.org"><package pattern="*"/></packageSource>
  </packageSourceMapping>
</configuration>
"@ | Set-Content NuGet.Config
        Run dotnet @('new', 'install', "$feed/Gondwana.Templates.$version.nupkg")
        Run dotnet @('tool', 'install', 'Gondwana.Cli', '--version', $version, '--tool-path', "$WorkRoot/tools", '--configfile', 'NuGet.Config')
        $cli = Join-Path "$WorkRoot/tools" $(if ($IsWindows) { 'gondwana.exe' } else { 'gondwana' })
        Run $cli @('new', 'blazor', 'Consumer', '-o', 'app')
        Test-GameSolution 'app/Consumer.sln' @('Shared', 'Blazor')
        Test-StarterInventory 'app' 'Consumer'
        $starterHash = (Get-FileHash app/Shared/assets/Consumer.gaf).Hash
        $blazor = 'app/Blazor/Consumer.Blazor.csproj'
        [xml] $projectXml = Get-Content $blazor -Raw
        if ($projectXml.Project.PropertyGroup.TargetFramework -ne 'net10.0-browser') { throw 'Wrong generated target framework' }
        if (Test-Path app/Blazor/wwwroot/gondwana-audio.js) { throw 'Audio must come from the package, not template source' }

        # The game name differs from the output folder. Add both desktop hosts to the same game.
        Add-Content -LiteralPath app/Shared/Game.cs -Value '// Keep this user edit when adding a host.'
        $sourceHash = (Get-FileHash app/Shared/Game.cs).Hash
        Push-Location app
        try {
            Run $cli @('add', 'avalonia')
            Run $cli @('add', 'winforms')
        } finally { Pop-Location }
        Test-GameSolution 'app/Consumer.sln' @('Shared', 'Blazor', 'Avalonia', 'WinForms')
        Test-StagedArchive 'app/Shared/assets/Consumer.gaf'
        if ((Get-FileHash app/Shared/Game.cs).Hash -ne $sourceHash) { throw 'Adding a host replaced shared game code.' }

        # Exercise both multi-host selectors without repeating the full build and publish below.
        Run $cli @('new', 'all', 'AllHosts', '--backbuffer', 'gpu')
        Test-GameSolution 'AllHosts/AllHosts.sln' @('Shared', 'WinForms', 'Avalonia', 'Blazor')
        Test-StagedArchive 'AllHosts/Shared/assets/AllHosts.gaf'
        Test-StarterInventory 'AllHosts' 'AllHosts'

        # With Blazor first, the desktop option still belongs to WinForms.
        New-Item -ItemType Directory 'pair' | Out-Null
        '<Project><PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup></Project>' |
            Set-Content 'pair/Directory.Packages.props'
        $centralHash = (Get-FileHash 'pair/Directory.Packages.props').Hash
        Run $cli @('new', 'blazor,winforms', 'TwoHosts', '-o', 'pair', '-b', 'gpu', '--skip-workload')
        Test-GameSolution 'pair/TwoHosts.sln' @('Shared', 'Blazor', 'WinForms')
        Test-StagedArchive 'pair/Shared/assets/TwoHosts.gaf'
        Test-StarterInventory 'pair' 'TwoHosts'
        if ((Get-FileHash 'pair/Directory.Packages.props').Hash -ne $centralHash) { throw 'Changed central package catalog.' }
        foreach ($role in 'Shared', 'Blazor', 'WinForms') {
            [xml] $xml = Get-Content "pair/$role/TwoHosts.$role.csproj" -Raw
            if ($xml.SelectNodes('//PackageReference[not(@VersionOverride) or @Version]').Count) {
                throw "Expected local version overrides in $role."
            }
        }
        foreach ($desktop in 'AllHosts/WinForms', 'AllHosts/Avalonia', 'pair/WinForms') {
            if (!(Select-String -LiteralPath "$desktop/GameHost.cs" -SimpleMatch 'GpuGameHost' -Quiet)) {
                throw "The GPU backbuffer was not applied to $desktop."
            }
        }

        # Use the disposable AllHosts project to compile both desktop compatibility paths.
        # The old Shared loader depends on FileStream.Name to resolve nearby files.
        Remove-Item -LiteralPath AllHosts/Shared/AssetPacks.targets
        @'
namespace AllHosts.Shared;
public sealed partial class GameContent
{
    public const string ArchiveName = "AllHosts.gaf";
    public void LoadAssets(System.IO.FileStream stream) { }
}
'@ | Set-Content -LiteralPath AllHosts/Shared/LegacyLoader.cs
        foreach ($platform in 'Avalonia', 'WinForms') {
            $hostSource = Get-Content -LiteralPath "AllHosts/$platform/GameHost.cs" -Raw
            if (!$hostSource.Contains('File.OpenRead(Path.Combine(AppContext.BaseDirectory, "assets", GameContent.ArchiveName))')) {
                throw "$platform must open the legacy GAF relative to the application directory."
            }
            Run dotnet @('build', "AllHosts/$platform/AllHosts.$platform.csproj", '-c', 'Release',
                '-p:EnableWindowsTargeting=true', '-o', "legacy-$platform")
            Test-StagedArchive "legacy-$platform/assets/AllHosts.gaf"
        }

        # Test the distributed projects as generated. Editing them here would hide missing pins.
        foreach ($role in 'Shared', 'Blazor', 'Avalonia', 'WinForms') {
            [xml] $xml = Get-Content "app/$role/Consumer.$role.csproj" -Raw
            $references = $xml.SelectNodes("/Project/ItemGroup/PackageReference[@Include='Gondwana' or starts-with(@Include,'Gondwana.')]")
            if (!$references.Count) { throw "$role project has no Gondwana references" }
            foreach ($reference in $references) {
                if ($reference.Version -cne "[$version]") {
                    throw "$role $($reference.Include) should use [$version], got $($reference.Version)"
                }
            }
        }
        Run dotnet @('restore', 'app/Consumer.sln', '--configfile', 'NuGet.Config', '-p:Configuration=Release', '-p:EnableWindowsTargeting=true')
        # Exercise the linked starter list before the CLI changes it for Release.
        Test-StarterInventory 'app' 'Consumer'
        Run dotnet @('build', $blazor, '-c', 'Debug', '--no-restore', '-bl:debug-build.binlog')
        Copy-Item "$PSScriptRoot/package.json", "$PSScriptRoot/package-lock.json", "$PSScriptRoot/browser.mjs" $WorkRoot
        Run npm @('ci', '--no-audit', '--no-fund')
        Run npx @('playwright', 'install', 'chromium')
        Run node @('browser.mjs', $WorkRoot, $version, 'development')

        # Install through the packaged CLI. Leave another GAF beside it to catch accidental wildcard staging.
        New-Item -ItemType Directory 'pack-source' | Out-Null
        '{"Key":"tower"}' | Set-Content pack-source/tower.gspr
        Run $cli @('assets', 'pack', 'pack-source', 'Keep2.gaf')
        Run $cli @('packs', 'install', 'Keep2.gaf', '--project', 'app', '--commit')
        $packHash = (Get-FileHash Keep2.gaf).Hash
        $installed = (Get-Content -LiteralPath app/Shared/assets/packs.json -Raw | ConvertFrom-Json).packs
        if ($installed.Count -ne 2 -or $installed[0].fileName -cne 'packs/Keep2.gaf' -or
            $installed[0].sha256 -ne $packHash -or $installed[1].fileName -cne 'Consumer.gaf' -or
            $installed[1].PSObject.Properties['sha256']) {
            throw 'Expected the installed pack and its hash before the original game in packs.json.'
        }
        $inventoryHash = (Get-FileHash -LiteralPath app/Shared/assets/packs.json).Hash
        Copy-Item Keep2.gaf app/Shared/assets/packs/unlisted.gaf

        # A manual edit lists a second archive defining the same sprite. Normal staging
        # and design-time builds must still work, but an opted-in build must reject it.
        $env:PATH = "$WorkRoot/tools" + [IO.Path]::PathSeparator + $previousPath
        $list = 'app/Shared/assets/packs.json'
        $original = [IO.File]::ReadAllBytes((Resolve-Path $list).Path)
        try {
            '{"packs":[{"fileName":"packs/Keep2.gaf"},{"fileName":"packs/unlisted.gaf"}]}' | Set-Content $list
            $edited = (Get-FileHash $list).Hash
            Run dotnet @('msbuild', $blazor, '-t:StageAssetPacks')
            Run dotnet @('msbuild', $blazor, '-t:StageAssetPacks', '-p:GondwanaValidatePacks=true', '-p:DesignTimeBuild=true')
            $result = & dotnet build $blazor --no-restore -p:GondwanaValidatePacks=true 2>&1
            if (!$LASTEXITCODE -or ($result -join "`n") -notmatch 'pack\.duplicate') {
                throw "Expected a duplicate sprite to fail the opted-in build. Output: $result"
            }
            if ((Get-FileHash $list).Hash -ne $edited) { throw 'Validation rewrote the inventory.' }
        } finally {
            [IO.File]::WriteAllBytes((Resolve-Path $list).Path, $original)
        }

        foreach ($platform in 'Avalonia', 'WinForms') {
            Run dotnet @('publish', "app/$platform/Consumer.$platform.csproj", '-c', 'Release', '--no-restore',
                '-p:EnableWindowsTargeting=true', '-p:GondwanaValidatePacks=true', '-o', "published-$platform")
            Test-StagedArchive "published-$platform/assets/Consumer.gaf"
            Test-StagedPack "published-$platform/assets"

            # Also exercise desktop templates directly and compile the other backbuffer choice.
            $templateName = "gondwana-$($platform.ToLowerInvariant())"
            Run dotnet @('new', $templateName, '-n', 'Desktop-Game', '-o', "gpu-$platform", '--Backbuffer', 'gpu')
            Test-GameSolution "gpu-$platform/Desktop-Game.sln" @('Shared', $platform)
            Test-StarterInventory "gpu-$platform" 'Desktop-Game'
            Run dotnet @('build', "gpu-$platform/Desktop-Game.sln", '-c', 'Release', '-p:EnableWindowsTargeting=true')
        }
        $nativeItems = & dotnet msbuild $blazor -getItem:NativeFileReference -getProperty:WasmBuildNative
        if ($LASTEXITCODE -ne 0 -or ($nativeItems -join "`n") -notmatch 'libSkiaSharp\.a') {
            throw 'SkiaSharp native WASM link inputs missing for the selected SDK/target'
        }
        $nativeItems | Set-Content native-items.json
        Run dotnet @('build', $blazor, '-c', 'Release', '--no-restore', '-p:GondwanaValidatePacks=true', '-bl:build.binlog')
        # The publish build can replace the Release development runtime with the stock
        # WASM runtime before linking its own native output. Exercise dotnet run first.
        Run node @('browser.mjs', $WorkRoot, $version, 'development-packs')

        Run dotnet @('publish', $blazor, '-c', 'Release', '--no-restore', '-o', 'published', '-bl:publish.binlog')
        $compileItems = & dotnet msbuild $blazor -t:ResolveReferences -getItem:Compile -p:Configuration=Release
        if ($LASTEXITCODE -ne 0) { throw 'Cannot inspect compilation items' }
        $compileItems | Set-Content compile-items.json
        if (($compileItems -join "`n") -match 'gondwana-audio\.js') { throw 'JavaScript included as C# compilation input' }
        Test-StagedArchive 'published/wwwroot/assets/Consumer.gaf'
        Test-StagedPack 'published/wwwroot/assets'
        if (!(Test-Path published/wwwroot/gondwana-audio.js)) { throw 'Published audio module missing' }
        if (Test-Path app/Blazor/wwwroot/gondwana-audio.js) { throw 'Build unexpectedly copied audio into source wwwroot' }
        Run node @('browser.mjs', $WorkRoot, $version, 'published')
        Run dotnet @('clean', 'app/Consumer.sln', '-c', 'Release', '-p:EnableWindowsTargeting=true')
        Test-StagedArchive 'app/Shared/assets/Consumer.gaf'
        if ((Get-FileHash -LiteralPath app/Shared/assets/packs.json).Hash -ne $inventoryHash) {
            throw 'Build, publish or clean changed the source pack inventory.'
        }
        if ((Get-FileHash app/Shared/assets/packs/Keep2.gaf).Hash -ne $packHash) {
            throw 'Build, publish or clean changed the installed pack.'
        }
    } finally { Pop-Location }
} finally {
    $env:NUGET_PACKAGES = $previousPackages
    $env:DOTNET_CLI_HOME = $previousCliHome
    $env:DOTNET_SKIP_WORKLOAD_INTEGRITY_CHECK = $previousIntegrityCheck
    $env:PATH = $previousPath
    Write-Host "Consumer test artifacts: $WorkRoot"
}
