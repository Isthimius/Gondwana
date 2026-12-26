using System.ComponentModel;
using System.Text.Json;
using Gondwana.Tooling.Assets;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Gondwana.Cli.Commands.Assets;

internal sealed class AssetsValidateCommand : Command<AssetsValidateCommand.Settings>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>Options unique to validation, keeping inspection and list commands unchanged.</summary>
    public sealed class Settings : AssetsListCommand.Settings
    {
        [CommandOption("--pack")]
        [Description("Require a pack manifest and validate all content against its declared dependencies.")]
        public bool Pack { get; init; }

        [CommandOption("--scope")]
        [Description("Directory containing declared <id>.gaf providers. Defaults to the pack's directory.")]
        public string? Scope { get; init; }

        [CommandOption("--credentials")]
        [Description("JSON map of absolute archive paths to passwords for pack validation.")]
        public string? Credentials { get; init; }

        [CommandOption("--json")]
        [Description("Print a machine-readable validation report.")]
        public bool Json { get; init; }
    }

    /// <inheritdoc/>
    public override int Execute(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        try
        {
            if (settings.TypeFilter is not null)
                throw new ArgumentException(
                    "assets validate checks the entire bundle; --type is supported only by list, inspect, and unpack.");

            if (settings.Pack)
                return ValidatePack(settings, cancellationToken);

            if (settings.Scope is not null || settings.Credentials is not null)
                throw new ArgumentException("--scope and --credentials require --pack.");

            var errors = BundleHelper.ValidateContents(settings.File, settings.Password);

            if (settings.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { isValid = errors.Count == 0, errors }, JsonOptions));
                return errors.Count == 0 ? 0 : 1;
            }

            foreach (var error in errors)
                AnsiConsole.MarkupLine($"[red]Fail:[/] {Markup.Escape(error)}");

            if (errors.Count == 0)
                AnsiConsole.WriteLine("OK: Bundle structure, integrity, paths, and tilesheet definitions validated.");

            return errors.Count == 0 ? 0 : 1;
        }
        catch (Exception ex)
        {
            if (!settings.Json)
                return ProjectCommand.Fail(ex);

            Console.WriteLine(JsonSerializer.Serialize(new { isValid = false, error = ex.Message }, JsonOptions));
            return 1;
        }
    }

    private static int ValidatePack(Settings settings, CancellationToken cancellation)
    {
        if (settings.Scope is not null && !Directory.Exists(settings.Scope))
            throw new DirectoryNotFoundException($"Choose an existing pack directory for --scope: {settings.Scope}");

        var credentials = AssetCommandCredentials.Load(settings.Credentials);
        var report = AssetPackValidator.Validate(
            settings.File,
            settings.Scope,
            path => credentials.TryGetValue(path, out var password) ? password : settings.Password,
            cancellation);

        if (settings.Json)
            Console.WriteLine(JsonSerializer.Serialize(report, JsonOptions));
        else
            PrintPackReport(report);

        return report.IsValid ? 0 : 1;
    }

    internal static void PrintPackReport(AssetPackReport report)
    {
        foreach (var issue in report.Diagnostics)
            AnsiConsole.WriteLine($"{(issue.IsWarning ? "Warning" : "Error")} [{issue.Code}] {issue.Source} - {issue.Message}");

        if (!report.IsValid)
            return;

        AnsiConsole.WriteLine("OK: Asset pack validated. Load order:");

        foreach (var pack in report.LoadOrder)
            AnsiConsole.WriteLine($"  {pack.Id} {pack.Version} ({pack.Path})");
    }
}

internal sealed class AssetsInspectCommand : Command<AssetsListCommand.Settings>
{
    /// <inheritdoc/>
    public override int Execute(
        CommandContext context,
        AssetsListCommand.Settings settings,
        CancellationToken cancellationToken) => AssetsListCommand.Display(settings, summary: true);
}
