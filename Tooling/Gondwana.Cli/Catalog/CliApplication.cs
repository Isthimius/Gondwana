using Gondwana.Assets;
using Gondwana.Cli.Commands;
using Gondwana.Cli.Commands.Assets;
using Gondwana.Cli.Commands.Definitions;
using Gondwana.Cli.Commands.Deploy;
using Gondwana.Cli.Commands.Import;
using Gondwana.Cli.Commands.New;
using Gondwana.Cli.Commands.Publish;
using Gondwana.Cli.Commands.Run;
using Gondwana.Cli.Commands.Templates;
using Gondwana.Cli.Commands.Tilesheets;
using Gondwana.Tooling.Importers;
using Spectre.Console.Cli;

namespace Gondwana.Cli.Catalog;

internal static class CliApplication
{
    internal static CommandCatalog Configure(IConfigurator config)
    {
        config.SetApplicationName("gondwana");
        config.UseAssemblyInformationalVersion();
        var catalog = new CommandCatalog();
        var root = new CatalogConfiguration(config, catalog);

        root.AddCommand<CommandsCommand>("commands")
            .WithDescription("List commands and their metadata; use --json for machine-readable output.")
            .WithEffect("readOnly", studioAllowed: true)
            .WithData(catalog);

        root.AddCommand<HelpCommand>("help")
            .WithDescription("Show a summary of all available commands.")
            .WithEffect("readOnly", studioAllowed: true);

        root.AddCommand<DoctorCommand>("doctor")
            .WithDescription("Validate your local Gondwana development environment.")
            .WithEffect("conditional", studioAllowed: false, "--fix", true);

        root.AddCommand<InfoCommand>("info")
            .WithDescription("Show information about the Gondwana project in the current directory.")
            .WithEffect("readOnly", studioAllowed: true);

        root.AddCommand<CheckCommand>("check")
            .WithDescription("Validate a Gondwana project's packages, startup assets, resources, and configuration.")
            .WithEffect("conditional", studioAllowed: false, "--fix", true)
            .WithHint("--project", "file-or-directory", extensions: [".csproj"]);

        root.AddCommand<UpgradeCommand>("upgrade")
            .WithDescription("Upgrade the referenced Gondwana package family together.")
            .WithEffect("conditional", studioAllowed: false, "--dry-run", false)
            .WithHint("--project", "file-or-directory", extensions: [".csproj"]);

        root.AddCommand<AddCommand>("add")
            .WithDescription("Add a game host or feature at the project's existing Gondwana version.")
            .WithExample("add", "avalonia", "--backbuffer", "gpu")
            .WithExample("add", "blazor")
            .WithEffect("mutating", studioAllowed: false)
            .WithHint("--project", "file-or-directory", extensions: [".csproj"]);

        root.AddCommand<ServeCommand>("serve").WithDescription(
            "Serve an existing published browser build locally with WASM isolation headers.")
            .WithEffect("external", studioAllowed: false)
            .WithHint("--project", "file-or-directory", extensions: [".csproj"])
            .WithHint("--root", "directory");

        root.AddBranch(
            "packs",
            branch =>
            {
                branch.SetDescription("Discover and manage project-local asset packs.");
                branch.AddCommand<FindPacksCommand>("find")
                    .WithDescription("Find GAF files in a local directory.")
                    .WithEffect("readOnly", studioAllowed: true)
                    .WithHint("directory", "directory");
                branch.AddCommand<ListPacksCommand>("list")
                    .WithDescription("List GAFs in startup order and show local edits to CLI installs.")
                    .WithEffect("readOnly", studioAllowed: true)
                    .WithHint("--project", "file-or-directory", extensions: [".csproj", ".sln"]);
                branch.AddCommand<ValidatePacksCommand>("validate")
                    .WithDescription("Check dependencies and duplicate keys in packs.json startup order.")
                    .WithExample("packs", "validate", "--json")
                    .WithEffect("readOnly", studioAllowed: true)
                    .WithHint("--project", "file-or-directory", extensions: [".csproj", ".sln"]);

                foreach (var verb in new[] { "install", "update", "remove" })
                {
                    var registration = branch.AddCommand<ChangePacksCommand>(verb)
                        .WithDescription($"Preview a pack {verb} operation. Use --commit to apply it.")
                        .WithEffect("conditional", studioAllowed: false, "--commit", true)
                        .WithHint("--project", "file-or-directory", extensions: [".csproj", ".sln"]);

                    if (verb != "remove")
                        registration.WithHint("pack", "file", extensions: [".gaf"]);
                }
            });

        root.AddBranch(
            "assets",
            branch =>
            {
                branch.SetDescription("Pack, inspect, validate, unpack, and edit asset bundles.");

                branch.AddCommand<AssetsImportCommand>("import").WithDescription("Preview or commit a semantic asset import into an existing archive.")
                    .WithEffect("conditional", studioAllowed: true, "--commit", true)
                    .WithHint("source", "file")
                    .WithHint("archive", "file", extensions: [".gaf", ".zip", ".assets"])
                    .WithHint("--entry", "packed-entry", archiveParameter: "archive", entryTypeParameter: "--type")
                    .WithHint("--type", "choice", choices: Enum.GetNames<AssetTypes>());
                branch.AddCommand<AssetsReplaceCommand>("replace").WithDescription("Preview or commit replacement of an exact typed archive entry.")
                    .WithEffect("conditional", studioAllowed: true, "--commit", true)
                    .WithHint("source", "file")
                    .WithHint("archive", "file", extensions: [".gaf", ".zip", ".assets"])
                    .WithHint("--entry", "packed-entry", required: true, archiveParameter: "archive", entryTypeParameter: "--type")
                    .WithHint("--type", "choice", required: true, choices: Enum.GetNames<AssetTypes>());
                branch.AddCommand<AssetsReferencesCommand>("references").WithDescription("Inspect scoped local and external asset references.")
                    .WithEffect("readOnly", studioAllowed: true)
                    .WithHint("--scope", "directory-or-archive", required: true, extensions: [".gaf", ".zip", ".assets"])
                    .WithHint("--credentials", "file", extensions: [".json"], sensitive: true)
                    .WithHint("--target", "file")
                    .WithHint("--entry", "packed-entry", archiveParameter: "--target", entryTypeParameter: "--type")
                    .WithHint("--type", "choice", choices: Enum.GetNames<AssetTypes>());
                branch.AddCommand<AssetsDiagnosticsCommand>("diagnostics").WithDescription("Validate project content or a selected definition and its dependencies.")
                    .WithEffect("readOnly", studioAllowed: true)
                    .WithHint("--scope", "directory-or-archive", required: true, extensions: [".gaf", ".zip", ".assets"])
                    .WithHint("--credentials", "file", extensions: [".json"], sensitive: true)
                    .WithHint("--target", "file")
                    .WithHint("--entry", "packed-entry", archiveParameter: "--target", entryTypeParameter: "--type")
                    .WithHint("--type", "choice", choices: Enum.GetNames<AssetTypes>());

                branch.AddCommand<AssetsMoveCommand>("move").WithDescription(
                    "Preview or commit a scoped reference-aware move/rename; use --scope and --commit.")
                    .WithEffect("conditional", studioAllowed: true, "--commit", true)
                    .WithHint("--scope", "directory-or-archive", required: true, extensions: [".gaf", ".zip", ".assets"])
                    .WithHint("--credentials", "file", extensions: [".json"], sensitive: true)
                    .WithHint("source", "file")
                    .WithHint("--source-entry", "packed-entry", archiveParameter: "source", entryTypeParameter: "--type")
                    .WithHint("--type", "choice", choices: Enum.GetNames<AssetTypes>())
                    .WithHint("destination", "file")
                    .WithHint("--destination-entry", "packed-entry", archiveParameter: "destination", entryTypeParameter: "--type");

                branch.AddCommand<AssetsDeleteCommand>("delete").WithDescription(
                    "Preview scoped deletion; --commit executes and --force explicitly permits known broken references.")
                    .WithEffect("conditional", studioAllowed: true, "--commit", true)
                    .WithHint("--scope", "directory-or-archive", required: true, extensions: [".gaf", ".zip", ".assets"])
                    .WithHint("--credentials", "file", extensions: [".json"], sensitive: true)
                    .WithHint("source", "file")
                    .WithHint("--source-entry", "packed-entry", archiveParameter: "source", entryTypeParameter: "--type")
                    .WithHint("--type", "choice", choices: Enum.GetNames<AssetTypes>());

                branch.AddCommand<AssetsPackCommand>("pack")
                    .WithDescription("Pack a directory into a bundle (also available as gondwana pack).")
                    .WithExample("assets", "pack", "./Fortifications", "./Packs/siege.gaf")
                    .WithEffect("mutating", studioAllowed: true)
                    .WithHint("source", "directory")
                    .WithHint("output", "file", extensions: [".gaf", ".zip", ".assets"]);

                branch.AddCommand<AssetsListCommand>("list").WithDescription("List bundle entries and byte sizes.")
                    .WithEffect("readOnly", studioAllowed: true)
                    .WithHint("file", "file", extensions: [".gaf", ".zip", ".assets"]);
                branch.AddCommand<AssetsInspectCommand>("inspect").WithDescription("Show bundle summary and entries.")
                    .WithExample("assets", "inspect", "./Packs/siege.gaf")
                    .WithEffect("readOnly", studioAllowed: true)
                    .WithHint("file", "file", extensions: [".gaf", ".zip", ".assets"]);

                branch.AddCommand<AssetsExtractCommand>("unpack")
                    .WithDescription("Safely extract bundle entries; use --overwrite to replace files.")
                    .WithEffect("mutating", studioAllowed: true)
                    .WithHint("file", "file", extensions: [".gaf", ".zip", ".assets"])
                    .WithHint("output", "directory");

                branch.AddCommand<AssetsExtractCommand>("extract").WithDescription("Alias for assets unpack.")
                    .WithEffect("mutating", studioAllowed: true)
                    .WithHint("file", "file", extensions: [".gaf", ".zip", ".assets"])
                    .WithHint("output", "directory")
                    .WithAliasOf("assets unpack");

                branch.AddCommand<AssetsValidateCommand>("validate")
                    .WithDescription("Validate bundle integrity and tilesheets. Use --pack to check for missing assets and key collisions.")
                    .WithExample("assets", "validate", "./Packs/siege.gaf", "--pack", "--json")
                    .WithEffect("readOnly", studioAllowed: true)
                    .WithHint("--credentials", "file", extensions: [".json"], sensitive: true)
                    .WithHint("file", "file", extensions: [".gaf", ".zip", ".assets"]);

                branch.AddCommand<AssetsGenerateKeysCommand>("generate-keys")
                    .WithDescription("Generate C# asset key constants.")
                    .WithEffect("conditional", studioAllowed: true, "--output", true)
                    .WithHint("file", "file", extensions: [".gaf", ".zip", ".assets"])
                    .WithHint("--output", "file", extensions: [".cs"]);
            });

        root.AddBranch(
            "import",
            branch =>
            {
                branch.SetDescription("Analyze and convert external assets into native Gondwana definitions.");
                branch.AddCommand<ImportFormatsCommand>("formats").WithDescription("List supported external formats.")
                    .WithEffect("readOnly", studioAllowed: true);
                branch.AddCommand<ImportAnalyzeCommand>("analyze").WithDescription("Preview dependencies, outputs, and diagnostics without writing.")
                    .WithEffect("readOnly", studioAllowed: true)
                    .WithHint("source", "file", extensions: ExternalImporterRegistry.CreateProviders()
                        .SelectMany(provider => provider.SupportedExtensions).Distinct(StringComparer.OrdinalIgnoreCase).ToArray())
                    .WithHint("--output", "directory", required: true)
                    .WithHint("--format", "importer", choices: ExternalImporterRegistry.CreateProviders().Select(provider => provider.Id).ToArray());
                branch.AddCommand<ImportConvertCommand>("convert").WithDescription("Convert external assets after validating outputs.")
                    .WithEffect("mutating", studioAllowed: true)
                    .WithHint("source", "file", extensions: ExternalImporterRegistry.CreateProviders()
                        .SelectMany(provider => provider.SupportedExtensions).Distinct(StringComparer.OrdinalIgnoreCase).ToArray())
                    .WithHint("--output", "directory", required: true)
                    .WithHint("--format", "importer", choices: ExternalImporterRegistry.CreateProviders().Select(provider => provider.Id).ToArray());
            });

        root.AddBranch(
            "tilesheet",
            branch =>
            {
                branch.SetDescription("Inspect and validate Gondwana .gts files.");

                branch.AddCommand<TilesheetInfoCommand>("info")
                    .WithDescription("Show image, region, frame, and collision metadata.")
                    .WithEffect("readOnly", studioAllowed: true)
                    .WithHint("file.gts", "file", extensions: [".gts"]);

                branch.AddCommand<TilesheetValidateCommand>("validate")
                    .WithDescription("Validate image references, layouts, and frame metadata.")
                    .WithEffect("readOnly", studioAllowed: true)
                    .WithHint("file.gts", "file", extensions: [".gts"]);
            });

        root.AddBranch(
            "animation",
            branch =>
            {
                branch.SetDescription("Inspect and validate Gondwana .gani files.");
                branch.AddCommand<AnimationInfoCommand>("info").WithDescription("Show GANI members and resolved references.")
                    .WithEffect("readOnly", studioAllowed: true)
                    .WithHint("file", "file", extensions: [".gani", ".gaf", ".zip", ".assets"])
                    .WithHint("--entry", "packed-entry", archiveParameter: "file", entryType: nameof(AssetTypes.AnimationDefinition))
                    .WithHint("--root", "directory")
                    .WithHint("--credentials", "file", extensions: [".json"], sensitive: true);
                branch.AddCommand<AnimationValidateCommand>("validate").WithDescription("Validate GANI structure and direct references.")
                    .WithEffect("readOnly", studioAllowed: true)
                    .WithHint("file", "file", extensions: [".gani", ".gaf", ".zip", ".assets"])
                    .WithHint("--entry", "packed-entry", archiveParameter: "file", entryType: nameof(AssetTypes.AnimationDefinition))
                    .WithHint("--root", "directory")
                    .WithHint("--credentials", "file", extensions: [".json"], sensitive: true);
            });

        root.AddBranch(
            "scene",
            branch =>
            {
                branch.SetDescription("Inspect and validate Gondwana .gscn files.");
                branch.AddCommand<SceneInfoCommand>("info").WithDescription("Show scenes, layers, sprite placements and authoring references.")
                    .WithEffect("readOnly", studioAllowed: true)
                    .WithHint("file", "file", extensions: [".gscn", ".gaf", ".zip", ".assets"])
                    .WithHint("--entry", "packed-entry", archiveParameter: "file", entryType: nameof(AssetTypes.SceneDefinition))
                    .WithHint("--root", "directory")
                    .WithHint("--credentials", "file", extensions: [".json"], sensitive: true);
                branch.AddCommand<SceneValidateCommand>("validate").WithDescription("Validate GSCN structure and direct references.")
                    .WithEffect("readOnly", studioAllowed: true)
                    .WithHint("file", "file", extensions: [".gscn", ".gaf", ".zip", ".assets"])
                    .WithHint("--entry", "packed-entry", archiveParameter: "file", entryType: nameof(AssetTypes.SceneDefinition))
                    .WithHint("--root", "directory")
                    .WithHint("--credentials", "file", extensions: [".json"], sensitive: true);
            });

        root.AddBranch(
            "sprite",
            branch =>
            {
                branch.SetDescription("Inspect and validate reusable sprite templates (.gspr).");
                branch.AddCommand<SpriteInfoCommand>("info").WithDescription("Show sprite template keys, defaults and authoring references.")
                    .WithEffect("readOnly", studioAllowed: true)
                    .WithHint("file", "file", extensions: [".gspr", ".gaf", ".zip", ".assets"])
                    .WithHint("--entry", "packed-entry", archiveParameter: "file", entryType: nameof(AssetTypes.SpriteDefinition))
                    .WithHint("--root", "directory")
                    .WithHint("--credentials", "file", extensions: [".json"], sensitive: true);
                branch.AddCommand<SpriteValidateCommand>("validate").WithDescription("Validate GSPR structure and direct references.")
                    .WithEffect("readOnly", studioAllowed: true)
                    .WithHint("file", "file", extensions: [".gspr", ".gaf", ".zip", ".assets"])
                    .WithHint("--entry", "packed-entry", archiveParameter: "file", entryType: nameof(AssetTypes.SpriteDefinition))
                    .WithHint("--root", "directory")
                    .WithHint("--credentials", "file", extensions: [".json"], sensitive: true);
            });

        root.AddBranch(
            "audio",
            branch =>
            {
                branch.SetDescription("Inspect and validate Gondwana .gsnd files.");
                branch.AddCommand<AudioInfoCommand>("info").WithDescription("Show GSND members and resolved references.")
                    .WithEffect("readOnly", studioAllowed: true)
                    .WithHint("file", "file", extensions: [".gsnd", ".gaf", ".zip", ".assets"])
                    .WithHint("--entry", "packed-entry", archiveParameter: "file", entryType: nameof(AssetTypes.AudioDefinition))
                    .WithHint("--root", "directory")
                    .WithHint("--credentials", "file", extensions: [".json"], sensitive: true);
                branch.AddCommand<AudioValidateCommand>("validate").WithDescription("Validate GSND structure and direct references.")
                    .WithEffect("readOnly", studioAllowed: true)
                    .WithHint("file", "file", extensions: [".gsnd", ".gaf", ".zip", ".assets"])
                    .WithHint("--entry", "packed-entry", archiveParameter: "file", entryType: nameof(AssetTypes.AudioDefinition))
                    .WithHint("--root", "directory")
                    .WithHint("--credentials", "file", extensions: [".json"], sensitive: true);
            });

        root.AddBranch(
            "new",
            branch =>
            {
                branch.SetDescription(
                    "Create a shared game with one host, a comma-separated list in any order, or all hosts.");

                void AddPlatforms(string selector, string[] platforms, params string[] alternateSpellings)
                {
                    branch.AddCommand<NewMultiPlatformCommand>(selector, alternateSpellings)
                        .WithDescription($"Create one game with {string.Join(", ", platforms)} hosts.")
                        .WithExample("new", selector, "MyGame", "--backbuffer", "gpu")
                        .WithData(platforms)
                        .WithEffect("mutating", studioAllowed: false)
                        .WithHint("--output", "directory")
                        .WithHint("--backbuffer", "choice", choices: ["bitmap", "gpu"]);
                }

                AddPlatforms("all", GameSolution.Platforms,
                    "winforms,avalonia,blazor", "winforms,blazor,avalonia",
                    "avalonia,winforms,blazor", "avalonia,blazor,winforms",
                    "blazor,winforms,avalonia", "blazor,avalonia,winforms");
                AddPlatforms("winforms,avalonia", ["WinForms", "Avalonia"], "avalonia,winforms");
                AddPlatforms("winforms,blazor", ["WinForms", "Blazor"], "blazor,winforms");
                AddPlatforms("avalonia,blazor", ["Avalonia", "Blazor"], "blazor,avalonia");

                branch.AddCommand<NewWinFormsCommand>("winforms")
                    .WithDescription("Create a new WinForms Gondwana project (Windows only).")
                    .WithExample("new", "winforms", "MyGame")
                    .WithEffect("mutating", studioAllowed: false)
                    .WithHint("--output", "directory");

                branch.AddCommand<NewAvaloniaCommand>("avalonia")
                    .WithDescription("Create a new Avalonia Gondwana project (Windows, macOS, Linux).")
                    .WithExample("new", "avalonia", "MyGame")
                    .WithEffect("mutating", studioAllowed: false)
                    .WithHint("--output", "directory");

                branch.AddCommand<NewBlazorCommand>("blazor")
                    .WithDescription("Create a new Blazor WebAssembly Gondwana project using the GPU-backed WebGL path.")
                    .WithExample("new", "blazor", "MyGame")
                    .WithEffect("mutating", studioAllowed: false)
                    .WithHint("--output", "directory");
            });

        root.AddBranch(
            "templates",
            branch =>
            {
                branch.SetDescription("Manage Gondwana dotnet new templates.");

                branch.AddCommand<TemplatesInstallCommand>("install")
                    .WithDescription(
                        "Install stable Gondwana.Templates, or select prereleases with --prerelease / --version.")
                    .WithExample("templates", "install")
                    .WithExample("templates", "install", "--prerelease")
                    .WithExample(
                        "templates",
                        "install",
                        "--version",
                        "2.6.2-beta.1")
                    .WithEffect("mutating", studioAllowed: false);

                branch.AddCommand<TemplatesUpdateCommand>("update")
                    .WithDescription(
                        "Check installed Gondwana templates for updates without downgrading newer local versions.")
                    .WithEffect("mutating", studioAllowed: false);

                branch.AddCommand<TemplatesListCommand>("list")
                    .WithDescription("List installed Gondwana templates.")
                    .WithEffect("external", studioAllowed: false);
            });

        root.AddCommand<AssetsPackCommand>("pack")
            .WithDescription("Pack a directory of files into an asset bundle.")
            .WithExample("pack", "./Assets", "./game.assets")
            .WithExample("pack", "./Fortifications", "./Packs/siege.gaf")
            .WithEffect("mutating", studioAllowed: true)
            .WithHint("source", "directory")
            .WithHint("output", "file", extensions: [".gaf", ".zip", ".assets"])
            .WithAliasOf("assets pack");

        root.AddBranch(
            "publish",
            branch =>
            {
                branch.SetDescription("Publish a Gondwana project for distribution.");

                branch.SetDefaultCommand<PublishDesktopCommand>()
                    .WithEffect("mutating", studioAllowed: false)
                    .WithHint("--project", "file-or-directory", extensions: [".csproj"]);

                branch.AddCommand<PublishItchCommand>("itch")
                    .WithDescription("Package a Blazor WebAssembly/WebGL build as an itch.io-ready zip.")
                    .WithExample("publish", "itch")
                    .WithExample(
                        "publish",
                        "itch",
                        "--project",
                        "./src/MyGame",
                        "--skip-build")
                    .WithEffect("mutating", studioAllowed: false)
                    .WithHint("--project", "file-or-directory", extensions: [".csproj"]);

                branch.AddCommand<PublishBlazorCommand>("blazor")
                    .WithDescription("Publish a Gondwana Blazor WebAssembly/WebGL project for browser deployment.")
                    .WithExample("publish", "blazor")
                    .WithExample(
                        "publish",
                        "blazor",
                        "--project",
                        "./src/MyGame",
                        "--base-href",
                        "/games/mygame/")
                    .WithEffect("mutating", studioAllowed: false)
                    .WithHint("--project", "file-or-directory", extensions: [".csproj"]);
            });

        root.AddBranch(
            "run",
            branch =>
            {
                branch.SetDescription("Run a Gondwana project.");

                branch.SetDefaultCommand<RunDesktopCommand>()
                    .WithEffect("external", studioAllowed: false)
                    .WithHint("--project", "file-or-directory", extensions: [".csproj"]);

                branch.AddCommand<RunBlazorCommand>("blazor")
                    .WithDescription("Build and run the Blazor WebAssembly/WebGL project in the browser.")
                    .WithExample("run", "blazor")
                    .WithExample(
                        "run",
                        "blazor",
                        "--framework",
                        "net10.0-browser")
                    .WithEffect("external", studioAllowed: false)
                    .WithHint("--project", "file-or-directory", extensions: [".csproj"]);
            });

        root.AddBranch(
            "deploy",
            branch =>
            {
                branch.SetDescription("Deploy a Gondwana project to a distribution target.");

                branch.SetDefaultCommand<DeployBlazorCommand>()
                    .WithEffect("external", studioAllowed: false)
                    .WithHint("--project", "file-or-directory", extensions: [".csproj"])
                    .WithAliasOf("deploy blazor");

                branch.AddCommand<DeployBlazorCommand>("blazor")
                    .WithDescription("Deploy a published Blazor WebAssembly/WebGL project to a web server or local path.")
                    .WithExample(
                        "deploy",
                        "blazor",
                        "--web-root",
                        "./dist")
                    .WithExample(
                        "deploy",
                        "blazor",
                        "--remote-host",
                        "user@example.com",
                        "--remote-path",
                        "/var/www/game",
                        "--base-href",
                        "/game/")
                    .WithEffect("external", studioAllowed: false)
                    .WithHint("--project", "file-or-directory", extensions: [".csproj"]);

                branch.AddCommand<DeployItchCommand>("itch")
                    .WithDescription("Deploy a Blazor WebAssembly/WebGL build to itch.io via butler.")
                    .WithExample(
                        "deploy",
                        "itch",
                        "--itch-game",
                        "myuser/mygame")
                    .WithEffect("external", studioAllowed: false)
                    .WithHint("--itch-game", "value", required: true)
                    .WithHint("--project", "file-or-directory", extensions: [".csproj"]);
            });

        return catalog;
    }
}
