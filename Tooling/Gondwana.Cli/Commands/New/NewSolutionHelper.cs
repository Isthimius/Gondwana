using System.Text;
using Spectre.Console;

namespace Gondwana.Cli.Commands.New;

internal static class NewSolutionHelper
{
    // Minimal .sln skeleton compatible with all Visual Studio / dotnet versions.
    // Written directly so that the holding solution is always in .sln format,
    // regardless of whether a .NET 9+ SDK is installed (which defaults to .slnx).
    private const string SlnFileSkeleton =
        "Microsoft Visual Studio Solution File, Format Version 12.00\r\n" +
        "# Visual Studio Version 17\r\n" +
        "VisualStudioVersion = 17.0.31903.59\r\n" +
        "MinimumVisualStudioVersion = 10.0.40219.1\r\n" +
        "Global\r\n" +
        "\tGlobalSection(SolutionProperties) = preSolution\r\n" +
        "\t\tHideSolution = False\r\n" +
        "\tEndGlobalSection\r\n" +
        "EndGlobal\r\n";

    /// <summary>
    /// Creates a solution containing the generated game project.
    /// </summary>
    /// <param name="projectName">The project name.</param>
    /// <param name="projectDirectory">The project directory.</param>
    /// <param name="dotnetWorkingDirectory">Optional SDK selection directory for solution commands.</param>
    public static void CreateHoldingSolution(
        string projectName,
        string projectDirectory,
        string? dotnetWorkingDirectory = null)
    {
        var fullProjectDirectory = Path.GetFullPath(projectDirectory);
        // Current templates ship the solution itself, including both project
        // references. Keep the single-project fallback for older installations.
        if (GameSolution.Find(fullProjectDirectory) is { } game && game.Name == projectName)
        {
            AnsiConsole.MarkupLine($"[green]Solution:[/] [dim]{Markup.Escape(game.SolutionPath)}[/]");
            return;
        }

        var projectPath = Path.Combine(fullProjectDirectory, $"{projectName}.csproj");
        var defaultSolutionPath = Path.Combine(fullProjectDirectory, $"{projectName}.sln");
        var createdNewSolution = false;

        if (!Directory.Exists(fullProjectDirectory))
        {
            AnsiConsole.MarkupLine(
                $"[yellow]Warning:[/] Expected project directory [dim]{Markup.Escape(fullProjectDirectory)}[/] was not found.");

            return;
        }

        if (!File.Exists(projectPath))
        {
            var existingProjects = Directory.GetFiles(fullProjectDirectory, "*.csproj", SearchOption.TopDirectoryOnly);

            projectPath = existingProjects.Length switch
            {
                1 => existingProjects[0],
                _ => existingProjects
                         .FirstOrDefault(path => string.Equals(
                             Path.GetFileNameWithoutExtension(path),
                             projectName,
                             StringComparison.OrdinalIgnoreCase))
                     ?? string.Empty,
            };

            if (string.IsNullOrEmpty(projectPath))
            {
                AnsiConsole.MarkupLine(
                    $"[yellow]Warning:[/] Could not locate project file to add in [dim]{Markup.Escape(fullProjectDirectory)}[/].");

                return;
            }
        }

        var existingSolutions = Directory
            .GetFiles(fullProjectDirectory, "*.sln", SearchOption.TopDirectoryOnly)
            .Concat(Directory.GetFiles(fullProjectDirectory, "*.slnx", SearchOption.TopDirectoryOnly))
            .OrderBy(Path.GetFileName)
            .ToArray();

        string solutionPath;

        if (existingSolutions.Length == 0)
        {
            solutionPath = defaultSolutionPath;
        }
        else if (existingSolutions.Length == 1)
        {
            solutionPath = existingSolutions[0];
        }
        else
        {
            solutionPath = existingSolutions.FirstOrDefault(path => string.Equals(
                Path.GetFileNameWithoutExtension(path),
                projectName,
                StringComparison.OrdinalIgnoreCase)) ?? string.Empty;

            if (string.IsNullOrEmpty(solutionPath))
            {
                AnsiConsole.MarkupLine(
                    $"[yellow]Warning:[/] Multiple solution files were found in [dim]{Markup.Escape(fullProjectDirectory)}[/], but none matched [dim]{Markup.Escape(projectName)}[/]. Skipping automatic solution update.");

                return;
            }
        }

        if (!File.Exists(solutionPath))
        {
            try
            {
                File.WriteAllText(solutionPath, SlnFileSkeleton, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                AnsiConsole.MarkupLine(
                    $"[yellow]Warning:[/] Created project, but could not create solution file [dim]{Markup.Escape(solutionPath)}[/]: {Markup.Escape(ex.Message)}");

                return;
            }

            createdNewSolution = true;
        }

        var slnAddExit = ProcessHelper.RunLive(
            "dotnet",
            ["sln", solutionPath, "add", projectPath],
            dotnetWorkingDirectory);

        if (slnAddExit != 0)
        {
            AnsiConsole.MarkupLine(
                $"[yellow]Warning:[/] Could not add project to solution [dim]{Markup.Escape(solutionPath)}[/] automatically.");

            return;
        }

        if (createdNewSolution)
            AnsiConsole.MarkupLine($"[green]Solution created and updated successfully.[/]");
        else
            AnsiConsole.MarkupLine(
                $"[green]Project added to existing solution '{Markup.Escape(Path.GetFileName(solutionPath))}'.[/]");

        AnsiConsole.MarkupLine($"[green]Project file:[/] [dim]{Markup.Escape(projectPath)}[/]");

        AnsiConsole.MarkupLine(
            $"[green]Associated solution:[/] [dim]{Markup.Escape(Path.GetFileName(solutionPath))}[/]");

        if (createdNewSolution)
            AnsiConsole.MarkupLine($"[green]Created solution file:[/] [dim]{Markup.Escape(solutionPath)}[/]");
    }
}
