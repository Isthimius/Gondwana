using System.ComponentModel;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Gondwana.Cli.Commands.Assets;

/// <summary>Inspects explicit local and external references without changing assets.</summary>
internal sealed class AssetsReferencesCommand : Command<AssetsReferencesCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--scope")]
        [Description("Required recursive directory or single archive.")]
        public string Scope { get; init; } = "";

        [CommandOption("--target")]
        [Description("Optional physical target path; show inbound references only.")]
        public string? Target { get; init; }

        [CommandOption("--entry")]
        [Description("Exact packed target entry; requires --target and --type.")]
        public string? Entry { get; init; }

        [CommandOption("-t|--type")]
        [Description("Target asset type; required for packed entries.")]
        public string? Type { get; init; }

        [CommandOption("--credentials")]
        [Description("JSON object of absolute archive paths to passwords; never printed.")]
        public string? Credentials { get; init; }
    }

    /// <inheritdoc/>
    public override int Execute(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(settings.Scope))
                throw new ArgumentException("An explicit --scope directory or archive is required.");

            if (settings.Target is null && (settings.Entry is not null || settings.Type is not null))
                throw new ArgumentException("--entry and --type require --target.");

            if (settings.Entry is not null && settings.Type is null)
                throw new ArgumentException("Packed targets require --type.");

            AssetLocation? target = null;

            if (settings.Target is not null)
            {
                var path = Path.GetFullPath(settings.Target);
                DefinitionReferenceDiscovery.CheckPath(path);

                if (settings.Entry is null && AssetArchiveFormat.IsArchive(path))
                    throw new ArgumentException("Specify an exact typed entry for an archive target.");

                if (settings.Entry is not null)
                    SafeFilePath.ValidateRelative(settings.Entry);

                target = new(AssetsEntryOperation.ParseType(settings.Type, path), path, settings.Entry);
            }

            var credentials = AssetCommandCredentials.Load(settings.Credentials);
            var scan = DefinitionReferenceDiscovery.Inspect(
                settings.Scope,
                path => credentials.GetValueOrDefault(path),
                cancellationToken);

            if (target is not null && scan.RequiresExplicitArchiveInspection(target))
                scan = DefinitionReferenceDiscovery.InspectIncludingArchive(
                    settings.Scope, target.Path, path => credentials.GetValueOrDefault(path), cancellationToken);

            AnsiConsole.WriteLine($"Scope: {scan.Scope}");
            var references = target is null ? scan.References : scan.FindInbound(target);

            foreach (var reference in references)
            {
                var selector = reference.Selector is null ? "" : $" (member: {reference.Selector})";
                AnsiConsole.WriteLine(
                    $"{reference.Document} [{reference.Member}] {reference.ReferencePath} -> {reference.Target}{selector}");
            }

            if (target is null)
            {
                foreach (var external in scan.ExternalReferences)
                    AnsiConsole.WriteLine($"External: {external.Source} -> {external.Uri}");
            }

            foreach (var problem in scan.Problems)
                AnsiConsole.WriteLine($"{problem.Kind}: {problem.Source}: {problem.Message}");

            AnsiConsole.WriteLine($"References: {references.Count}; inspected files: {scan.InspectedFiles.Count}.");

            if (!scan.IsComplete)
            {
                AnsiConsole.WriteLine("Incomplete scan; results may omit references. Do not use as proof of safe deletion.");
                return 1;
            }

            return 0;
        }
        catch (Exception ex)
        {
            AnsiConsole.WriteLine(ex.Message);
            return 1;
        }
    }
}
