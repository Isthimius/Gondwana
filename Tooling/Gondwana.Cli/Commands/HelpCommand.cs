using Spectre.Console;
using Spectre.Console.Cli;

namespace Gondwana.Cli.Commands;

internal sealed class HelpCommand : Command
{
    /// <inheritdoc/>
    public override int Execute(CommandContext context, CancellationToken cancellationToken)
    {
        AnsiConsole.MarkupLine("[bold]Gondwana CLI[/] — quick reference\n");

        var table = new Table().BorderColor(Color.Grey).Border(TableBorder.Simple);
        table.AddColumn("[bold]Command[/]");
        table.AddColumn("[bold]Description[/]");

        table.AddRow("[cyan]gondwana help[/]", "Show this help summary.");
        table.AddRow("[cyan]gondwana commands [[--json]][/]", "List registered commands and machine-readable metadata.");
        table.AddRow("[cyan]gondwana doctor[/]", "Validate your local Gondwana development environment.");
        table.AddRow("[cyan]gondwana info[/]", "Show information about the Gondwana project in the current directory.");

        table.AddRow(
            "[cyan]gondwana check [[--fix]][/]",
            "Check project packages, resources, and configuration; optionally align older packages to core.");

        table.AddRow(
            "[cyan]gondwana upgrade[/]",
            "Upgrade referenced Gondwana packages together; supports --version and --dry-run.");

        table.AddRow(
            "[cyan]gondwana add <feature>[/]",
            "Add widgets, audio, midi, gamepad, video, video-widgets, or hosting.");

        table.AddRow(
            "[cyan]gondwana add winforms|avalonia|blazor[/]",
            "Add a platform host to the existing game solution, reusing Shared and its GAF.");

        table.AddRow("[cyan]gondwana packs find <directory>[/]", "Find local asset packs.");
        table.AddRow("[cyan]gondwana packs list[/]", "List installed packs and local edits.");
        table.AddRow("[cyan]gondwana packs install|update <file>[/]", "Preview a project change. Add --commit to apply.");
        table.AddRow("[cyan]gondwana packs remove <id>[/]", "Preview a removal. Add --commit to apply.");

        table.AddRow("[cyan]gondwana serve[/]", "Serve a published browser build with WASM isolation headers.");

        table.AddRow(
            "[cyan]gondwana tilesheet info <file>[/]",
            "Show GTS image, region, frame, and collision metadata.");

        table.AddRow("[cyan]gondwana tilesheet validate <file>[/]", "Check GTS image references and geometry.");
        table.AddRow("[cyan]gondwana animation info <file>[/]", "Inspect GANI members and references.");
        table.AddRow("[cyan]gondwana animation validate <file>[/]", "Validate GANI structure and direct references.");

        table.AddRow("[cyan]gondwana scene info <file>[/]", "Inspect GSCN members and references.");
        table.AddRow("[cyan]gondwana scene validate <file>[/]", "Validate GSCN structure and direct references.");

        table.AddRow("[cyan]gondwana sprite info <file>[/]", "Inspect GSPR members and references.");
        table.AddRow("[cyan]gondwana sprite validate <file>[/]", "Validate GSPR structure and direct references.");

        table.AddRow("[cyan]gondwana audio info <file>[/]", "Inspect GSND members and references.");
        table.AddRow("[cyan]gondwana audio validate <file>[/]", "Validate GSND structure and direct references.");

        table.AddRow("[cyan]gondwana assets inspect <file>[/]", "Show bundle summary, pack metadata and entry sizes.");

        table.AddRow(
            "[cyan]gondwana assets validate <file>[/]",
            "Validate archive integrity, paths, and tilesheet contents.");

        table.AddRow(
            "[cyan]gondwana assets validate <file> --pack --scope <directory> --json[/]",
            "Validate a reusable pack and its declared providers, and report load order.");

        table.AddRow(
            "[cyan]gondwana assets unpack <file> <output>[/]",
            "Extract safely; existing files require --overwrite.");

        table.AddRow("[cyan]gondwana import formats[/]", "List supported external format providers.");

        table.AddRow(
            "[cyan]gondwana import analyze <source> --output <directory>[/]",
            "Preview conversion dependencies, artifacts and diagnostics.");

        table.AddRow(
            "[cyan]gondwana import convert <source> --output <directory>[/]",
            "Convert external assets; existing output files require --overwrite.");

        table.AddRow(
            "[cyan]gondwana new all <name>[/]",
            "Create one game with WinForms, Avalonia and Blazor hosts.");

        table.AddRow(
            "[cyan]gondwana new winforms,blazor <name>[/]",
            "List the hosts you want in any order. Use --backbuffer gpu for desktop hosts.");

        table.AddRow("[cyan]gondwana new winforms <name>[/]", "Scaffold a new WinForms Gondwana project.");

        table.AddRow(
            "[cyan]gondwana new avalonia <name>[/]",
            "Scaffold a new Avalonia Gondwana project (Windows, macOS, Linux).");

        table.AddRow(
            "[cyan]gondwana new blazor <name>[/]",
            "Scaffold a Blazor WebAssembly Gondwana project using GPU-backed WebGL.");

        table.AddRow("[cyan]gondwana run[/]", "Run the desktop build of the project in the current directory.");

        table.AddRow(
            "[cyan]gondwana run blazor[/]",
            "Build and run the Blazor WebAssembly/WebGL project in the browser.");

        table.AddRow(
            "[cyan]gondwana publish blazor[/]",
            "Publish a Gondwana Blazor WebAssembly/WebGL project for browser deployment.");

        table.AddRow("[cyan]gondwana publish[/]", "Publish the desktop project for distribution.");
        table.AddRow("[cyan]gondwana publish itch[/]", "Package published browser output for itch.io.");
        table.AddRow("[cyan]gondwana deploy blazor[/]", "Deploy published browser output locally or over SSH.");
        table.AddRow("[cyan]gondwana deploy itch[/]", "Upload the browser package with butler.");

        table.AddRow(
            "[cyan]gondwana templates install[/]",
            "Install stable Gondwana.Templates, or check for stable updates.");

        table.AddRow(
            "[cyan]gondwana templates install --prerelease[/]",
            "Install newest available templates, including prereleases.");

        table.AddRow(
            "[cyan]gondwana templates install --version <version>[/]",
            "Install an exact template version (stable or prerelease).");

        table.AddRow(
            "[cyan]gondwana templates update[/]",
            "Check installed Gondwana templates for updates without downgrading newer local versions.");

        table.AddRow("[cyan]gondwana templates list[/]", "List installed Gondwana templates.");
        table.AddRow("[cyan]gondwana pack[/]", "Pack a directory of files into an asset bundle (shorthand).");
        table.AddRow("[cyan]gondwana assets pack[/]", "Pack a directory of files into an asset bundle.");
        table.AddRow("[cyan]gondwana assets pack <source> <output> --manifest <file>[/]", "Build and validate a reusable GAF.");
        table.AddRow("[cyan]gondwana assets import <source> <archive>[/]", "Preview or commit a semantic import.");

        table.AddRow("[cyan]gondwana assets replace <source> <archive>[/]", "Preview or commit raw replacement of a typed entry.");

        table.AddRow("[cyan]gondwana assets references --scope <path>[/]", "Inspect scoped asset references.");
        table.AddRow("[cyan]gondwana assets diagnostics --scope <path>[/]", "Validate project content and dependencies.");
        table.AddRow("[cyan]gondwana assets diagnostics --scope <path> --target <file>[/]", "Check a selected definition or archive and dependencies.");

        table.AddRow("[cyan]gondwana assets list[/]", "List all assets in a bundle.");
        table.AddRow("[cyan]gondwana assets extract[/]", "Extract all assets from a bundle to a directory.");

        table.AddRow(
            "[cyan]gondwana assets generate-keys[/]",
            "Generate a C# constants class for all asset keys in a bundle.");

        AnsiConsole.Write(table);

        AnsiConsole.MarkupLine("\nRun [cyan]gondwana <command> --help[/] for detailed usage of any command.");

        return 0;
    }
}
