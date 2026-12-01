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
using Gondwana.Extensibility;
using Gondwana.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Spectre.Console.Cli;

// Keep stdout available for command reports, including machine-readable JSON.
using var loggerFactory = LoggerFactory.Create(builder => builder
    .SetMinimumLevel(LogLevel.Warning)
    .AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace));
new ServiceCollection().AddSingleton<ILoggerFactory>(loggerFactory).AddEngineLogging();
EngineLogger.Mode = EngineLoggingMode.Synchronous;

var app = new CommandApp();

app.Configure(config =>
{
    config.SetApplicationName("gondwana");
    config.UseAssemblyInformationalVersion();

    config.AddCommand<HelpCommand>("help")
        .WithDescription("Show a summary of all available commands.");

    config.AddCommand<DoctorCommand>("doctor")
        .WithDescription("Validate your local Gondwana development environment.");

    config.AddCommand<InfoCommand>("info")
        .WithDescription("Show information about the Gondwana project in the current directory.");

    config.AddCommand<CheckCommand>("check")
        .WithDescription("Validate a Gondwana project's packages, resources, and configuration.");

    config.AddCommand<UpgradeCommand>("upgrade")
        .WithDescription("Upgrade the referenced Gondwana package family together.");

    config.AddCommand<AddCommand>("add").WithDescription("Add a Gondwana feature at the project's existing version.");

    config.AddCommand<ServeCommand>("serve").WithDescription(
        "Serve an existing published browser build locally with WASM isolation headers.");

    config.AddBranch(
        "assets",
        branch =>
        {
            branch.SetDescription("Pack, inspect, validate, unpack, and edit asset bundles.");

            branch.AddCommand<AssetsImportCommand>("import").WithDescription("Preview or commit a semantic asset import into an existing archive.");
            branch.AddCommand<AssetsReplaceCommand>("replace").WithDescription("Preview or commit replacement of an exact typed archive entry.");
            branch.AddCommand<AssetsReferencesCommand>("references").WithDescription("Inspect scoped local and external asset references.");
            branch.AddCommand<AssetsDiagnosticsCommand>("diagnostics").WithDescription("Validate project content and report cross-document diagnostics.");

            branch.AddCommand<AssetsMoveCommand>("move").WithDescription(
                "Preview or commit a scoped reference-aware move/rename; use --scope and --commit.");

            branch.AddCommand<AssetsDeleteCommand>("delete").WithDescription(
                "Preview scoped deletion; --commit executes and --force explicitly permits known broken references.");

            branch.AddCommand<AssetsPackCommand>("pack")
                .WithDescription("Pack a directory into a bundle (also available as gondwana pack).");

            branch.AddCommand<AssetsListCommand>("list").WithDescription("List bundle entries and byte sizes.");
            branch.AddCommand<AssetsInspectCommand>("inspect").WithDescription("Show bundle summary and entries.");

            branch.AddCommand<AssetsExtractCommand>("unpack")
                .WithDescription("Safely extract bundle entries; use --overwrite to replace files.");

            branch.AddCommand<AssetsExtractCommand>("extract").WithDescription("Alias for assets unpack.");

            branch.AddCommand<AssetsValidateCommand>("validate")
                .WithDescription("Validate bundle integrity and tilesheet contents.");

            branch.AddCommand<AssetsGenerateKeysCommand>("generate-keys")
                .WithDescription("Generate C# asset key constants.");
        });

    config.AddBranch(
        "import",
        branch =>
        {
            branch.SetDescription("Analyze and convert external assets into native Gondwana definitions.");
            branch.AddCommand<ImportFormatsCommand>("formats").WithDescription("List supported external formats.");
            branch.AddCommand<ImportAnalyzeCommand>("analyze").WithDescription("Preview dependencies, outputs, and diagnostics without writing.");
            branch.AddCommand<ImportConvertCommand>("convert").WithDescription("Convert external assets after validating outputs.");
        });

    config.AddBranch(
        "tilesheet",
        branch =>
        {
            branch.SetDescription("Inspect and validate Gondwana .gts files.");

            branch.AddCommand<TilesheetInfoCommand>("info")
                .WithDescription("Show image, region, frame, and collision metadata.");

            branch.AddCommand<TilesheetValidateCommand>("validate")
                .WithDescription("Validate image references, layouts, and frame metadata.");
        });

    config.AddBranch(
        "animation",
        branch =>
        {
            branch.SetDescription("Inspect and validate Gondwana .gani files.");
            branch.AddCommand<AnimationInfoCommand>("info").WithDescription("Show GANI members and resolved references.");
            branch.AddCommand<AnimationValidateCommand>("validate").WithDescription("Validate GANI structure and direct references.");
        });

    config.AddBranch(
        "scene",
        branch =>
        {
            branch.SetDescription("Inspect and validate Gondwana .gscn files.");
            branch.AddCommand<SceneInfoCommand>("info").WithDescription("Show GSCN members and resolved references.");
            branch.AddCommand<SceneValidateCommand>("validate").WithDescription("Validate GSCN structure and direct references.");
        });

    config.AddBranch(
        "sprite",
        branch =>
        {
            branch.SetDescription("Inspect and validate Gondwana .gspr files.");
            branch.AddCommand<SpriteInfoCommand>("info").WithDescription("Show GSPR members and resolved references.");
            branch.AddCommand<SpriteValidateCommand>("validate").WithDescription("Validate GSPR structure and direct references.");
        });

    config.AddBranch(
        "audio",
        branch =>
        {
            branch.SetDescription("Inspect and validate Gondwana .gsnd files.");
            branch.AddCommand<AudioInfoCommand>("info").WithDescription("Show GSND members and resolved references.");
            branch.AddCommand<AudioValidateCommand>("validate").WithDescription("Validate GSND structure and direct references.");
        });

    config.AddBranch(
        "new",
        branch =>
        {
            branch.SetDescription("Scaffold a new Gondwana project.");

            branch.AddCommand<NewWinFormsCommand>("winforms")
                .WithDescription("Create a new WinForms Gondwana project (Windows only).")
                .WithExample("new", "winforms", "MyGame");

            branch.AddCommand<NewAvaloniaCommand>("avalonia")
                .WithDescription("Create a new Avalonia Gondwana project (Windows, macOS, Linux).")
                .WithExample("new", "avalonia", "MyGame");

            branch.AddCommand<NewBlazorCommand>("blazor")
                .WithDescription("Create a new Blazor WebAssembly Gondwana project using the GPU-backed WebGL path.")
                .WithExample("new", "blazor", "MyGame");
        });

    config.AddBranch(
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
                    "2.6.2-beta.1");

            branch.AddCommand<TemplatesUpdateCommand>("update")
                .WithDescription(
                    "Check installed Gondwana templates for updates without downgrading newer local versions.");

            branch.AddCommand<TemplatesListCommand>("list")
                .WithDescription("List installed Gondwana templates.");
        });

    config.AddCommand<AssetsPackCommand>("pack")
        .WithDescription("Pack a directory of files into an asset bundle.")
        .WithExample("pack", "./Assets", "./game.assets");

    config.AddBranch(
        "publish",
        branch =>
        {
            branch.SetDescription("Publish a Gondwana project for distribution.");

            branch.SetDefaultCommand<PublishDesktopCommand>();

            branch.AddCommand<PublishItchCommand>("itch")
                .WithDescription("Package a Blazor WebAssembly/WebGL build as an itch.io-ready zip.")
                .WithExample("publish", "itch")
                .WithExample(
                    "publish",
                    "itch",
                    "--project",
                    "./src/MyGame",
                    "--skip-build");

            branch.AddCommand<PublishBlazorCommand>("blazor")
                .WithDescription("Publish a Gondwana Blazor WebAssembly/WebGL project for browser deployment.")
                .WithExample("publish", "blazor")
                .WithExample(
                    "publish",
                    "blazor",
                    "--project",
                    "./src/MyGame",
                    "--base-href",
                    "/games/mygame/");
        });

    config.AddBranch(
        "run",
        branch =>
        {
            branch.SetDescription("Run a Gondwana project.");

            branch.SetDefaultCommand<RunDesktopCommand>();

            branch.AddCommand<RunBlazorCommand>("blazor")
                .WithDescription("Build and run the Blazor WebAssembly/WebGL project in the browser.")
                .WithExample("run", "blazor")
                .WithExample(
                    "run",
                    "blazor",
                    "--framework",
                    "net10.0-browser");
        });

    config.AddBranch(
        "deploy",
        branch =>
        {
            branch.SetDescription("Deploy a Gondwana project to a distribution target.");

            branch.SetDefaultCommand<DeployBlazorCommand>();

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
                    "/game/");

            branch.AddCommand<DeployItchCommand>("itch")
                .WithDescription("Deploy a Blazor WebAssembly/WebGL build to itch.io via butler.")
                .WithExample(
                    "deploy",
                    "itch",
                    "--itch-game",
                    "myuser/mygame");
        });
});

return app.Run(args);
