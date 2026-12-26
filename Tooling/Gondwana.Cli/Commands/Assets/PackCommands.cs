using System.ComponentModel;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Gondwana.Cli.Commands.Assets;

internal sealed class FindPacksCommand : Command<FindPacksCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<directory>")]
        [Description("Local directory containing downloadable GAF files.")]
        public string DirectoryPath { get; init; } = "";
    }

    public override int Execute(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        try
        {
            int errors = 0;

            foreach (var path in Directory.EnumerateFiles(Path.GetFullPath(settings.DirectoryPath), "*.gaf").Order(StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    DefinitionReferenceDiscovery.CheckPath(path);
                    using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);

                    if (AssetPackManifest.Read(archive) is { } pack)
                        AnsiConsole.WriteLine($"{pack.Id} {pack.Version} — {pack.DisplayName} ({path})");
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    AnsiConsole.WriteLine($"Cannot inspect {path}: {ex.Message}");
                    errors++;
                }
            }

            return errors == 0 ? 0 : 1;
        }
        catch (Exception ex)
        {
            return ProjectCommand.Fail(ex);
        }
    }
}

internal sealed class ListPacksCommand : Command<ProjectSettings>
{
    public override int Execute(CommandContext context, ProjectSettings settings, CancellationToken cancellationToken)
    {
        try
        {
            var items = Open(settings.Project, cancellationToken).List().ToArray();

            foreach (var item in items)
                AnsiConsole.WriteLine(item);

            if (items.Length == 0)
                AnsiConsole.WriteLine("No installed packs.");

            return 0;
        }
        catch (Exception ex)
        {
            return ProjectCommand.Fail(ex);
        }
    }

    internal static AssetPackProject Open(string? project, CancellationToken cancellation)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(project ?? Directory.GetCurrentDirectory()));
        var directory = File.Exists(path) ? Path.GetDirectoryName(path)! : path;
        var game = GameSolution.Find(directory) ?? GameSolution.Find(Path.GetDirectoryName(directory) ?? directory);

        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

        if (game is null || (File.Exists(path) && !comparer.Equals(path, game.SolutionPath) && !game.Projects.Contains(path, comparer)) ||
            (!File.Exists(path) && !comparer.Equals(directory, game.Root) && !game.Projects.Any(file => comparer.Equals(Path.GetDirectoryName(file), directory))))
            throw new ArgumentException("Select a generated game solution, its directory or a project with --project.");

        return new(Path.Combine(game.Root, "Shared", "assets", game.Name + ".gaf"), cancellation);
    }
}

internal sealed class ChangePacksCommand : Command<ChangePacksCommand.Settings>
{
    public sealed class Settings : ProjectSettings
    {
        [CommandArgument(0, "<pack>")]
        [Description("Source GAF for install/update, or the installed ID for remove.")]
        public string Pack { get; init; } = "";

        [CommandOption("--commit")]
        [Description("Write the reviewed archive and inventory changes. Default is preview only.")]
        public bool Commit { get; init; }
    }

    public override int Execute(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        try
        {
            var project = ListPacksCommand.Open(settings.Project, cancellationToken);
            var change = context.Name switch
            {
                "install" => project.Install(settings.Pack, cancellation: cancellationToken),
                "update" => project.Install(settings.Pack, update: true, cancellationToken),
                "remove" => project.Remove(settings.Pack, cancellationToken),
                _ => throw new InvalidOperationException("Unknown pack operation.")
            };

            foreach (var line in change.Preview)
                AnsiConsole.WriteLine(line);

            if (change.ChangedFiles == 0)
            {
                AnsiConsole.WriteLine("No changes.");
                return 0;
            }

            if (!settings.Commit)
            {
                AnsiConsole.WriteLine("Preview only. Repeat with --commit to apply these changes.");
                return 0;
            }

            int reviewed = change.Preview.Count;
            change.Commit(cancellationToken);

            foreach (var warning in change.Preview.Skip(reviewed))
                AnsiConsole.WriteLine(warning);

            AnsiConsole.WriteLine($"Updated {change.ChangedFiles} project file(s).");
            return 0;
        }
        catch (Exception ex)
        {
            return ProjectCommand.Fail(ex);
        }
    }
}
