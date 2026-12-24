using System.ComponentModel;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Gondwana.Cli.Commands.Run;

internal sealed class RunDesktopCommand : Command<RunDesktopCommand.Settings>
{
    /// <summary>
    /// Defines command-line settings for RunDesktopCommand.
    /// </summary>
    public sealed class Settings : CommandSettings
    {
        /// <summary>
        /// Gets or sets the project.
        /// </summary>
        [CommandOption("-p|--project")]
        [Description(
            "Game root, host directory or .csproj file. Defaults to the current directory.")]
        public string? Project { get; init; }

        /// <summary>
        /// Gets or sets the configuration.
        /// </summary>
        [CommandOption("-c|--configuration")]
        [Description("Build configuration. Defaults to 'Debug'.")]
        [DefaultValue("Debug")]
        public string Configuration { get; init; } = "Debug";

        /// <summary>
        /// Gets or sets the framework.
        /// </summary>
        [CommandOption("-f|--framework")]
        [Description(
            "Target framework to run (e.g. 'net10.0'). Required when the project targets multiple frameworks.")]
        public string? Framework { get; init; }
    }

    /// <inheritdoc/>
    public override int Execute(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        if (!ProjectHelper.TryResolveProject(settings.Project, out var csprojPath, out var error, ProjectTarget.Desktop))
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(error)}[/]");
            return 1;
        }

        AnsiConsole.MarkupLine($"Running [bold]{Markup.Escape(Path.GetFileNameWithoutExtension(csprojPath))}[/]...");

        var runArgs = new List<string>
        {
            "run", "--project", csprojPath,
            "-c", settings.Configuration,
        };

        if (settings.Framework is not null)
        {
            runArgs.Add("-f");
            runArgs.Add(settings.Framework);
        }

        return ProcessHelper.RunLive("dotnet", runArgs);
    }
}
