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
        [Description("Check that the bundle contains all required assets and has unique resource keys.")]
        public bool Pack { get; init; }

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

            if (settings.Credentials is not null)
                throw new ArgumentException("--credentials requires --pack.");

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
        var credentials = AssetCommandCredentials.Load(settings.Credentials);
        var report = AssetPackValidator.Validate(
            settings.File,
            credentials: path => credentials.TryGetValue(path, out var password) ? password : settings.Password,
            cancellation: cancellation);

        return WritePackReport(report, settings.Json, "Asset pack validated.");
    }

    internal static int WritePackReport(AssetPackReport report, bool json, string success)
    {
        if (json)
            Console.WriteLine(JsonSerializer.Serialize(report, JsonOptions));
        else
        {
            foreach (var issue in report.Diagnostics)
                AnsiConsole.WriteLine($"{(issue.IsWarning ? "Warning" : "Error")} [{issue.Code}] {issue.Source} - {issue.Message}");

            if (report.IsValid)
                AnsiConsole.WriteLine($"OK: {success}");
        }

        return report.IsValid ? 0 : 1;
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
