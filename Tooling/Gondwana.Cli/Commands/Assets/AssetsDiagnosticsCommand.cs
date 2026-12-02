using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using Gondwana.Assets;
using Gondwana.Cli.Commands.Definitions;
using Gondwana.Tooling.Assets;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Gondwana.Cli.Commands.Assets;

/// <summary>Runs read-only diagnostics across a project content directory or archive.</summary>
internal sealed class AssetsDiagnosticsCommand : Command<AssetsDiagnosticsCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--scope")]
        [Description("Required recursive content directory or single GAF/ZIP archive.")]
        public string Scope { get; init; } = "";

        [CommandOption("--target")]
        [Description("Optional native definition or archive to check, including its reachable dependencies.")]
        public string? Target { get; init; }

        [CommandOption("--entry")]
        [Description("Exact packed definition entry; requires --target and --type.")]
        public string? Entry { get; init; }

        [CommandOption("-t|--type")]
        [Description("Asset type for a packed target.")]
        public string? Type { get; init; }

        [CommandOption("--credentials")]
        [Description("JSON map of absolute archive paths to passwords.")]
        public string? Credentials { get; init; }

        [CommandOption("--json")]
        [Description("Emit a machine-readable JSON report instead of console tables.")]
        public bool Json { get; init; }
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <inheritdoc/>
    public override int Execute(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(settings.Scope))
                throw new ArgumentException("An explicit --scope directory or archive is required.");

            var scope = Path.GetFullPath(settings.Scope);

            if (File.Exists(scope) && !AssetArchiveFormat.IsArchive(scope))
                throw new ArgumentException("A file scope must be a GAF or ZIP archive.");

            if (settings.Target is null && (settings.Entry is not null || settings.Type is not null))
                throw new ArgumentException("--entry and --type require --target.");

            AssetLocation? target = null;

            if (settings.Target is { } targetPath)
            {
                var path = Path.GetFullPath(targetPath);
                bool archive = AssetArchiveFormat.IsArchive(path);

                if (settings.Entry is not null && (!archive || settings.Type is null))
                    throw new ArgumentException("Packed targets require an archive --target and --type.");

                if (settings.Entry is null && settings.Type is not null)
                    throw new ArgumentException("--type requires --entry.");

                if (settings.Entry is not null)
                    SafeFilePath.ValidateRelative(settings.Entry);

                var type = archive && settings.Entry is null
                    ? AssetTypes.Misc
                    : AssetsEntryOperation.ParseType(settings.Type, path);

                if ((!archive || settings.Entry is not null) && !DefinitionReferenceDiscovery.Native(type))
                    throw new ArgumentException("Target must be a native definition or archive.");

                target = new(type, path, settings.Entry);
            }

            var credentials = AssetCommandCredentials.Load(settings.Credentials);
            var report = target is null
                ? ProjectContentDiagnostics.Scan(scope, path => credentials.GetValueOrDefault(path), cancellationToken)
                : ProjectContentDiagnostics.ScanTarget(scope, target, path => credentials.GetValueOrDefault(path), cancellationToken);

            if (settings.Json)
                Console.WriteLine(JsonSerializer.Serialize(report, JsonOptions));
            else
                Print(report);

            return report.IsValid ? 0 : 1;
        }
        catch (Exception ex)
        {
            if (settings.Json)
                Console.WriteLine(JsonSerializer.Serialize(new { isValid = false, error = ex.Message }, JsonOptions));
            else
                DefinitionConsole.Error(ex.Message);

            return 1;
        }
    }

    private static void Print(ProjectContentReport report)
    {
        DefinitionConsole.Heading($"Project content diagnostics: {report.Scope}");

        if (report.Target is { } target)
            DefinitionConsole.Summary(("Target", target));

        DefinitionConsole.Summary(
            ("Archives discovered", report.ArchiveCount),
            ("Native documents inventoried", report.DefinitionDocumentCount),
            ("Native documents checked", report.CheckedDocumentCount),
            ("Members inspected", report.ValidatedMemberCount),
            ("Physical files inspected", report.InspectedFileCount),
            ("Resolved references", report.ReferenceCount),
            ("External URIs (not fetched)", report.ExternalReferences.Count),
            ("Problems", report.Problems.Count));

        if (report.Problems.Count > 0)
        {
            DefinitionConsole.Heading("Diagnostics");
            var table = DefinitionConsole.Table("Kind", "Source", "Problem");

            foreach (var problem in report.Problems)
                DefinitionConsole.Row(table, problem.Kind, problem.Source, problem.Message);

            DefinitionConsole.Write(table);
        }

        if (report.ExternalReferences.Count > 0)
        {
            DefinitionConsole.Heading("External URIs (not fetched)");
            var table = DefinitionConsole.Table("Source", "URI");

            foreach (var reference in report.ExternalReferences)
                DefinitionConsole.Row(table, reference.Source, reference.Uri);

            DefinitionConsole.Write(table);
        }

        if (report.IsCancelled)
            DefinitionConsole.Error("Scan cancelled; results are incomplete.");
        else if (report.IsValid)
            AnsiConsole.MarkupLine("[green]OK:[/] Project content checks passed.");
        else
            DefinitionConsole.Error("Project content checks failed; results may be incomplete.");
    }
}
