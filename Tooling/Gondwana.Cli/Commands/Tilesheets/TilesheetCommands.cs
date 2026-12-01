using Gondwana.Cli.Commands.Definitions;
using Gondwana.Drawing.Tilesheets.GTS;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Gondwana.Cli.Commands.Tilesheets;

internal sealed class TilesheetSettings : CommandSettings
{
    /// <summary>
    /// Gets or sets the file.
    /// </summary>
    [CommandArgument(0, "<file.gts>")]
    public string File { get; init; } = "";
}

internal sealed class TilesheetValidateCommand : Command<TilesheetSettings>
{
    /// <inheritdoc/>
    public override int Execute(CommandContext context, TilesheetSettings settings, CancellationToken cancellationToken)
    {
        var results = TilesheetInspection.AllFromFile(settings.File);

        foreach (var result in results)
            foreach (var error in result.Errors)
                AnsiConsole.MarkupLine(
                    $"[red]Fail:[/] {Markup.Escape(result.Definition?.Name ?? "document")} :: {Markup.Escape(error)}");

        bool valid = results.All(result => result.Errors.Count == 0);

        if (valid)
            AnsiConsole.WriteLine($"OK: {results.Count} tilesheet definition(s) validated.");

        return valid ? 0 : 1;
    }
}

internal sealed class TilesheetInfoCommand : Command<TilesheetSettings>
{
    /// <inheritdoc/>
    public override int Execute(CommandContext context, TilesheetSettings settings, CancellationToken cancellationToken)
    {
        var results = TilesheetInspection.AllFromFile(settings.File);

        DefinitionConsole.Heading($"Document: {settings.File}");

        foreach (var result in results)
        {
            if (result.Definition is { } definition)
            {
                DefinitionConsole.Heading($"Tilesheet: {definition.Name}");
                DefinitionConsole.Summary(
                    ("Image", definition.Image?.FilePath ?? definition.Image?.AssetsFilePath),
                    ("Packed entry", definition.Image?.AssetEntryName),
                    ("Dimensions", $"{result.Width?.ToString() ?? "unknown"} x {result.Height?.ToString() ?? "unknown"}"),
                    ("Regions", definition.Regions.Count),
                    ("Mask", definition.Mask is not null),
                    ("Premultiply alpha", definition.PremultiplyAlpha));

                var regions = DefinitionConsole.Table("Region", "Area", "Tile size", "Grid", "Frame metadata");
                var collisions = DefinitionConsole.Table("Region", "Collision", "Insets L/T/R/B", "Overhang");

                foreach (var region in definition.Regions.Where(r => r is not null))
                {
                    var grid = TilesheetDefinitionValidator.GridSize(region);
                    DefinitionConsole.Row(
                        regions,
                        region.Name,
                        region.Area,
                        region.TileSize,
                        $"{grid.Columns} x {grid.Rows}",
                        region.Frames.Count);

                    DefinitionConsole.Row(
                        collisions,
                        region.Name,
                        region.CollisionType,
                        $"{region.CollisionAdjust.Left}/{region.CollisionAdjust.Top}/{region.CollisionAdjust.Right}/{region.CollisionAdjust.Bottom}",
                        region.Overhang);
                }

                DefinitionConsole.Heading("Regions");
                DefinitionConsole.Write(regions);
                DefinitionConsole.Heading("Collision and overhang");
                DefinitionConsole.Write(collisions);
            }

            foreach (var error in result.Errors)
                DefinitionConsole.Error(error);
        }

        bool valid = results.All(result => result.Errors.Count == 0);
        DefinitionConsole.Result(valid, results.Count);
        return valid ? 0 : 1;
    }
}
