using System.ComponentModel;
using Gondwana.Tooling.Importers;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Gondwana.Cli.Commands.Import;

/// <summary>Lists the shared external format providers.</summary>
internal sealed class ImportFormatsCommand : Command
{
    /// <inheritdoc/>
    public override int Execute(CommandContext context, CancellationToken cancellationToken)
    {
        foreach (var provider in ExternalImporterRegistry.CreateProviders())
        {
            cancellationToken.ThrowIfCancellationRequested();
            AnsiConsole.WriteLine($"{provider.Id}: {provider.DisplayName} ({string.Join(", ", provider.SupportedExtensions)})");
        }

        return 0;
    }
}

/// <summary>Shared options for analysis and conversion.</summary>
internal sealed class ExternalImportSettings : CommandSettings
{
    [CommandArgument(0, "<source>")]
    [Description("External source file.")]
    public string Source { get; init; } = "";

    [CommandOption("-o|--output")]
    [Description("Destination directory (required).")]
    public string Output { get; init; } = "";

    [CommandOption("--format")]
    [Description("Importer ID from import formats; omit for automatic detection.")]
    public string? Format { get; init; }

    [CommandOption("--overwrite")]
    [Description("Allow replacing generated output files, never source dependencies.")]
    public bool Overwrite { get; init; }
}

/// <summary>Analyzes external assets without writing files.</summary>
internal sealed class ImportAnalyzeCommand : Command<ExternalImportSettings>
{
    /// <inheritdoc/>
    public override int Execute(CommandContext context, ExternalImportSettings settings, CancellationToken cancellationToken) =>
        ExternalImportCommand.Run(settings, convert: false, cancellationToken);
}

/// <summary>Converts external assets using the shared importer transaction.</summary>
internal sealed class ImportConvertCommand : Command<ExternalImportSettings>
{
    /// <inheritdoc/>
    public override int Execute(CommandContext context, ExternalImportSettings settings, CancellationToken cancellationToken) =>
        ExternalImportCommand.Run(settings, convert: true, cancellationToken);
}

internal static class ExternalImportCommand
{
    internal static int Run(ExternalImportSettings settings, bool convert, CancellationToken cancellationToken)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(settings.Output))
                throw new ArgumentException("An explicit --output directory is required.");

            cancellationToken.ThrowIfCancellationRequested();
            var provider = SelectProvider(settings);
            var request = new ExternalImportRequest(
                Path.GetFullPath(settings.Source),
                Path.GetFullPath(settings.Output),
                settings.Overwrite);

            if (!convert)
            {
                var analysis = provider.Analyze(request, cancellationToken);
                PrintAnalysis(analysis);
                AnsiConsole.WriteLine("Analysis only; no files written.");
                return analysis.CanImport ? 0 : 1;
            }

            var result = provider.Import(request, cancellationToken);
            PrintAnalysis(result.Analysis);

            foreach (var path in result.WrittenFiles)
                AnsiConsole.WriteLine($"Written: {path}");

            return result.Analysis.CanImport ? 0 : 1;
        }
        catch (OperationCanceledException)
        {
            AnsiConsole.WriteLine("Import canceled.");
            return 1;
        }
        catch (Exception ex)
        {
            AnsiConsole.WriteLine(ex.Message);
            return 1;
        }
    }

    private static IExternalAssetImporter SelectProvider(ExternalImportSettings settings)
    {
        var providers = ExternalImporterRegistry.CreateProviders();

        if (settings.Format is not null)
        {
            var selected = providers.FirstOrDefault(p =>
                string.Equals(p.Id, settings.Format, StringComparison.OrdinalIgnoreCase));

            if (selected is null)
                throw new ArgumentException($"Unknown importer '{settings.Format}'. Run gondwana import formats.");

            if (!selected.CanImport(settings.Source))
                throw new ArgumentException($"Importer '{selected.Id}' does not recognize the source extension.");

            return selected;
        }

        return providers.FirstOrDefault(p => p.CanImport(settings.Source))
               ?? throw new ArgumentException("No importer recognizes the source extension. Run gondwana import formats.");
    }

    private static void PrintAnalysis(ExternalImportAnalysis analysis)
    {
        AnsiConsole.WriteLine($"Importer: {analysis.ProviderId}");

        foreach (var dependency in analysis.Dependencies)
            AnsiConsole.WriteLine($"Dependency: {dependency}");

        foreach (var artifact in analysis.Artifacts)
        {
            AnsiConsole.WriteLine($"Output: {artifact.Kind} {artifact.OutputPath}");

            foreach (var key in artifact.LogicalKeys)
                AnsiConsole.WriteLine($"  Member: {key}");
        }

        foreach (var diagnostic in analysis.Diagnostics)
        {
            var source = diagnostic.SourcePath is null ? "" : $" ({diagnostic.SourcePath})";
            AnsiConsole.WriteLine($"{diagnostic.Severity} {diagnostic.Code}: {diagnostic.Message}{source}");
        }
    }
}
