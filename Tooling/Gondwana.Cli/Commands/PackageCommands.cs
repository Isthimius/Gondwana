using System.ComponentModel;
using System.Net.Http.Json;
using System.Text.Json;
using Gondwana.Cli.Commands.New;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Gondwana.Cli.Commands;

internal class ProjectSettings : CommandSettings
{
    /// <summary>
    /// Gets or sets the project.
    /// </summary>
    [CommandOption("-p|--project <PATH>")]
    [Description("Project file or directory (default: current directory).")]
    public string? Project { get; init; }
}

internal static class ProjectCommand
{
    /// <summary>
    /// Loads project packages from the supplied source.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The resulting project packages.</returns>
    public static ProjectPackages Load(string? path)
    {
        if (!ProjectHelper.TryResolveProject(path, out var project, out var error))
            throw new InvalidOperationException(error);

        return new ProjectPackages(project!);
    }

    internal static ProjectPackages[] LoadAll(string? path)
    {
        return GameSolution.Find(path) is { } game
            ? game.Projects.Select(project => new ProjectPackages(project)).ToArray()
            : [Load(path)];
    }

    /// <summary>
    /// Writes the command error and returns a failure exit code.
    /// </summary>
    /// <param name="ex">The ex.</param>
    /// <returns>A nonzero command exit code.</returns>
    public static int Fail(Exception ex)
    {
        AnsiConsole.MarkupLine($"[red]Fail:[/] {Markup.Escape(ex.Message)}");
        return 1;
    }

    /// <summary>
    /// Writes the applied project changes to the console.
    /// </summary>
    /// <param name="changes">The changes.</param>
    public static void PrintChanges(IReadOnlyList<string> changes)
    {
        foreach (var change in changes)
            AnsiConsole.WriteLine(change);

        if (changes.Count == 0)
            AnsiConsole.WriteLine("Already up to date. No files changed.");
    }
}

internal sealed class AddCommand : Command<AddCommand.Settings>
{
    /// <summary>
    /// Defines command-line settings for AddCommand.
    /// </summary>
    public sealed class Settings : ProjectSettings
    {
        /// <summary>
        /// Gets or sets the feature.
        /// </summary>
        [CommandArgument(0, "<feature>")]
        [Description(
            "winforms, avalonia, blazor, widgets, audio, midi, gamepad, video, video-widgets, or hosting. Audio selects Browser for Blazor or NAudio for Windows; MIDI requires Windows. Cross-platform desktop audio requires explicit backend selection.")]
        public string Feature { get; init; } = "";

        /// <summary>Gets the rendering backend for a new desktop host.</summary>
        [CommandOption("-b|--backbuffer <TYPE>")]
        [Description("Choose bitmap (default) or gpu for a new WinForms or Avalonia host.")]
        public string? Backbuffer { get; init; }

        /// <summary>Gets whether a new Blazor host should skip the WebAssembly workload check.</summary>
        [CommandOption("--skip-workload")]
        [Description("Add a Blazor host without checking or installing wasm-tools.")]
        public bool SkipWorkload { get; init; }
    }

    /// <inheritdoc/>
    public override int Execute(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        try
        {
            var platform = GameSolution.Platforms.FirstOrDefault(name =>
                name.Equals(settings.Feature, StringComparison.OrdinalIgnoreCase));

            if (platform is not null)
            {
                var game = GameSolution.Find(settings.Project)
                    ?? throw new InvalidOperationException("Run from a generated game root or specify --project <game-directory>.");

                AddGameHost.Add(game, platform, settings.Backbuffer?.ToLowerInvariant(), settings.SkipWorkload);
                AnsiConsole.MarkupLine($"[green]Added {platform} to {Markup.Escape(game.Name)}.[/]");
                AnsiConsole.WriteLine(platform == "Blazor" ? "gondwana run blazor" : $"gondwana run --project {platform}");
                return 0;
            }

            if (settings.SkipWorkload || settings.Backbuffer is not null)
                throw new InvalidOperationException("Host options require winforms, avalonia or blazor.");

            var project = ProjectCommand.Load(settings.Project);
            var changes = project.Add(settings.Feature);
            ProjectCommand.PrintChanges(changes);

            if (changes.Count > 0)
                project.Save();

            return 0;
        }
        catch (Exception ex)
        {
            return ProjectCommand.Fail(ex);
        }
    }
}

internal sealed class UpgradeCommand : AsyncCommand<UpgradeCommand.Settings>
{
    /// <summary>
    /// Defines command-line settings for UpgradeCommand.
    /// </summary>
    public sealed class Settings : ProjectSettings
    {
        /// <summary>
        /// Gets or sets the version.
        /// </summary>
        [CommandOption("--version <VERSION>")]
        [Description(
            "Exact version, including prerelease if explicitly desired. Defaults to latest common stable version on nuget.org.")]
        public string? Version { get; init; }

        /// <summary>
        /// Gets or sets whether dry run is enabled.
        /// </summary>
        [CommandOption("--dry-run")]
        [Description("Print all changes without writing files.")]
        public bool DryRun { get; init; }
    }

    /// <inheritdoc/>
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        try
        {
            var projects = ProjectCommand.LoadAll(settings.Project);

            foreach (var project in projects)
                project.EnsureEditable();

            var packages = projects.SelectMany(project => project.Packages).ToArray();
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };

            var version = settings.Version ?? await PackageVersions.LatestCommonStable(
                packages.Select(p => p.Name),
                async name =>
                {
                    var data = await http.GetFromJsonAsync<JsonElement>(
                        $"https://api.nuget.org/v3-flatcontainer/{name.ToLowerInvariant()}/index.json",
                        cancellationToken);

                    return data.GetProperty("versions").EnumerateArray().Select(v => v.GetString()!).ToArray();
                });

            if (settings.Version is null && packages.Any(p =>
                    PackageVersions.StableNumber(p.Version!) is { } current &&
                    current > PackageVersions.StableNumber(version)))
                throw new InvalidOperationException(
                    "Latest common stable version would downgrade an existing reference. Choose --version explicitly.");

            if (settings.Version is null && packages.Any(p => p.Version!.Contains('-')))
                throw new InvalidOperationException(
                    "Project uses prerelease packages. Choose --version explicitly to change release tracks.");

            var changes = projects.SelectMany(project => project.Upgrade(version)).ToList();
            ProjectCommand.PrintChanges(changes);

            if (settings.DryRun)
                AnsiConsole.WriteLine("No files changed (--dry-run).");
            else if (changes.Count > 0)
                ProjectPackages.SaveAll(projects);

            return 0;
        }
        catch (Exception ex)
        {
            return ProjectCommand.Fail(ex);
        }
    }
}

internal static class PackageVersions
{
    /// <summary>
    /// Parses a stable package version, excluding prerelease versions.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The requested version, or <see langword="null"/> when unavailable.</returns>
    public static Version? StableNumber(string value)
    {
        if (value.Contains('-') || !Version.TryParse(value.Split('+')[0], out var version))
            return null;

        return new Version(
            version.Major,
            version.Minor,
            Math.Max(0, version.Build),
            Math.Max(0, version.Revision));
    }

    // Network seam: tests supply a deterministic package index.
    /// <summary>
    /// Finds the newest stable version available for every requested package.
    /// </summary>
    /// <param name="names">The names.</param>
    /// <param name="getVersions">The get versions.</param>
    /// <returns>A task whose result is the newest stable version shared by all requested packages.</returns>
    public static async Task<string> LatestCommonStable(
        IEnumerable<string> names,
        Func<string, Task<string[]>> getVersions)
    {
        HashSet<string>? common = null;

        foreach (var name in names.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var versions = (await getVersions(name)).Where(v => StableNumber(v) is not null)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (common is null)
                common = versions;
            else
                common.IntersectWith(versions);
        }

        return common?.OrderByDescending(StableNumber).FirstOrDefault()
               ?? throw new InvalidOperationException(
                   "No common stable version found on nuget.org for the referenced Gondwana packages. Use --version for a private feed or explicit version.");
    }
}
