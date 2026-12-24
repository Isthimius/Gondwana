using System.ComponentModel;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Gondwana.Cli.Commands.New;

/// <summary>Scaffolds a single shared game with multiple platform hosts.</summary>
internal sealed class NewMultiPlatformCommand : Command<NewMultiPlatformCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<name>")]
        [Description("The game and solution name.")]
        public string Name { get; init; } = string.Empty;

        [CommandOption("-o|--output <PATH>")]
        [Description("Directory for the whole solution. Defaults to the game name.")]
        public string? Output { get; init; }

        [CommandOption("-b|--backbuffer <TYPE>")]
        [Description("Use bitmap (default) or gpu for all desktop hosts. Blazor uses WebGL.")]
        public string? Backbuffer { get; init; }

        [CommandOption("--skip-workload")]
        [Description("Skip the wasm-tools check when the selection includes Blazor.")]
        public bool SkipWorkload { get; init; }
    }

    /// <inheritdoc/>
    public override int Execute(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        try
        {
            var platforms = (string[])context.Data!;
            var game = Create(settings, platforms, cancellationToken);
            AnsiConsole.WriteLine($"Created {game.SolutionPath} with {string.Join(", ", platforms)}.");
            AnsiConsole.WriteLine($"cd \"{game.Root}\"");

            foreach (var platform in platforms)
                AnsiConsole.WriteLine(platform == "Blazor" ? "gondwana run blazor" : $"gondwana run -p {platform}");

            return 0;
        }
        catch (Exception ex)
        {
            return ProjectCommand.Fail(ex);
        }
    }

    internal static GameSolution Create(Settings settings, string[] platforms, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.Name) || settings.Name is "." or ".." ||
            settings.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || settings.Name.Contains('\\'))
            throw new InvalidOperationException("Use a game name without a path. Choose a directory with --output.");

        var backbuffer = settings.Backbuffer?.ToLowerInvariant();

        if (backbuffer is not (null or "bitmap" or "gpu"))
            throw new InvalidOperationException("Invalid --backbuffer value. Use 'bitmap' or 'gpu'.");

        if (settings.SkipWorkload && !platforms.Contains("Blazor"))
            throw new InvalidOperationException("--skip-workload requires a Blazor host.");

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(settings.Output ?? settings.Name));
        var game = new GameSolution(root, settings.Name);
        var existing = Directory.Exists(root);

        if (File.Exists(root) || Path.Exists(game.SolutionPath) || Path.Exists(Path.Combine(root, "Shared")) ||
            platforms.Any(platform => Path.Exists(Path.Combine(root, platform))))
            throw new IOException("Game output already exists. Choose another --output or use 'gondwana add'.");

        // Generate in the same SDK scope and on the same volume. A failed second
        // or third template must not leave an incomplete game at the destination.
        var parent = existing ? root : Path.GetDirectoryName(root)!;
        var staging = Path.Combine(parent, $".gondwana-{Guid.NewGuid():N}");
        var staged = new GameSolution(staging, settings.Name);
        Directory.CreateDirectory(staging);

        try
        {
            // Run the Blazor preflight once, before generating any desktop hosts.
            var first = platforms.Contains("Blazor") ? "Blazor" : platforms[0];
            cancellationToken.ThrowIfCancellationRequested();
            AddGameHost.Generate(staged, first, first == "Blazor" ? null : backbuffer, settings.SkipWorkload);

            if (!File.Exists(staged.SolutionPath))
                throw new InvalidOperationException("The template did not create a solution. Run 'gondwana templates update'.");

            // Use the same local pins for Shared and the first host as for added hosts.
            foreach (var project in ProjectPackages.LoadAll(staged.Projects).Where(project => project.CentrallyManaged))
                AddGameHost.ConfigurePackages(project, project.AlignedVersion().Trim('[', ']'));

            foreach (var platform in platforms.Where(platform => platform != first))
            {
                cancellationToken.ThrowIfCancellationRequested();
                AddGameHost.Add(staged, platform, backbuffer, skipWorkload: false);
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (existing)
                InstallIntoExistingDirectory(staging, root);
            else
                Directory.Move(staging, root);

            return game;
        }
        finally
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
        }
    }

    // Support --output . in an existing repository. Never replace unrelated files.
    internal static void InstallIntoExistingDirectory(string staging, string root)
    {
        var entries = new DirectoryInfo(staging).GetFileSystemInfos();

        foreach (var entry in entries)
        {
            if (Path.Exists(Path.Combine(root, entry.Name)))
                throw new IOException($"The output already contains '{entry.Name}'. No files changed.");
        }

        var moved = new Stack<FileSystemInfo>();

        try
        {
            foreach (var entry in entries)
            {
                Move(entry, root);
                moved.Push(entry);
            }
        }
        catch
        {
            foreach (var entry in moved)
                Move(entry, staging);

            throw;
        }
    }

    private static void Move(FileSystemInfo entry, string directory)
    {
        var destination = Path.Combine(directory, entry.Name);

        if (entry is DirectoryInfo folder)
            folder.MoveTo(destination);
        else
            ((FileInfo)entry).MoveTo(destination);
    }
}
