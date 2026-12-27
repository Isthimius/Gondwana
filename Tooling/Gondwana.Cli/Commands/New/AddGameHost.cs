using Spectre.Console;

namespace Gondwana.Cli.Commands.New;

/// <summary>Adds a new platform without regenerating an existing game's shared code or assets.</summary>
internal static class AddGameHost
{
    internal static void Add(GameSolution game, string platform, string? backbuffer, bool skipWorkload)
    {
        if (backbuffer is not null && (platform == "Blazor" || backbuffer is not ("bitmap" or "gpu")))
            throw new InvalidOperationException("Use --backbuffer bitmap or gpu with winforms or avalonia.");

        if (skipWorkload && platform != "Blazor")
            throw new InvalidOperationException("--skip-workload applies only to blazor.");

        var destination = Path.Combine(game.Root, platform);

        if (Path.Exists(destination))
            throw new InvalidOperationException($"The {platform} path already exists. No files changed.");

        var version = GetGameVersion(game);

        // Keep staging on the same volume as the game. The generated Shared
        // project and starter archive are never copied into the existing game.
        var staging = Path.Combine(game.Root, $".gondwana-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging);

        try
        {
            var staged = new GameSolution(staging, game.Name);
            Generate(staged, platform, backbuffer, skipWorkload);
            var host = new ProjectPackages(staged.ProjectPath(platform));
            ConfigurePackages(host, version);

            // The installed host will import from the existing game's Shared directory.
            host.CheckPackTargets(game.ProjectPath(platform));
            Install(game, staged, platform);
        }
        finally
        {
            Directory.Delete(staging, recursive: true);
        }
    }

    // Both new and add generate from the installed template in the destination SDK scope.
    internal static void Generate(GameSolution staged, string platform, string? backbuffer, bool skipWorkload)
    {
        if (platform == "Blazor")
        {
            var prerequisites = NewBlazorCommand.CheckPrerequisites(staged.Root, skipWorkload);

            if (!prerequisites.CanCreate)
                throw new InvalidOperationException(prerequisites.Message);

            AnsiConsole.WriteLine(prerequisites.Message);
        }

        var args = new List<string>
        {
            "new", $"gondwana-{platform.ToLowerInvariant()}", "-n", staged.Name, "-o", staged.Root, "--no-update-check"
        };

        if (backbuffer is not null)
            args.AddRange(["--Backbuffer", backbuffer]);

        if (ProcessHelper.RunLive("dotnet", args, staged.Root) != 0)
            throw new InvalidOperationException("Host generation failed. Check your installed Gondwana templates.");

        if (!File.Exists(staged.ProjectPath(platform)) || !File.Exists(staged.SharedProject))
            throw new InvalidOperationException("A multi-project template is required. Run 'gondwana templates update'.");
    }

    internal static string GetGameVersion(GameSolution game)
    {
        var versions = ProjectPackages.LoadAll(game.Projects)
            .Select(project => project.AlignedVersion().Trim('[', ']'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (versions.Length != 1)
            throw new InvalidOperationException("Align the game projects with 'gondwana upgrade --version <version>' before adding a host.");

        return versions[0];
    }

    internal static void ConfigurePackages(ProjectPackages host, string version)
    {
        var changes = host.Upgrade(version);

        if (host.CentrallyManaged)
        {
            // Keep the pin local to the staged host. A central file may also
            // serve projects outside this game. Include third-party references.
            if (!host.CanOverrideCentralVersion)
                throw new InvalidOperationException(
                    "Central package version overrides are disabled or conditional. Add the host's packages manually.");

            foreach (var item in host.Project.Descendants("PackageReference"))
            {
                if (item.Attribute("Version") is not { } attribute)
                    continue;

                item.SetAttributeValue("VersionOverride", attribute.Value);
                attribute.Remove();
            }
        }

        if (changes.Count > 0 || host.CentrallyManaged)
            host.Save();
    }

    // Edit a copy of the user's solution in an identically shaped directory,
    // so relative project paths survive the move and a failed sln add is safe.
    private static void Install(GameSolution game, GameSolution staged, string platform)
    {
        var original = File.ReadAllBytes(game.SolutionPath);
        File.WriteAllBytes(staged.SolutionPath, original);

        var result = ProcessHelper.RunLive(
            "dotnet",
            ["sln", staged.SolutionPath, "add", staged.ProjectPath(platform), "--in-root"],
            game.Root);

        if (result != 0)
            throw new InvalidOperationException($"Could not add {platform} to the solution.");

        if (!File.ReadAllBytes(game.SolutionPath).SequenceEqual(original))
            throw new IOException("The solution changed during host creation. Retry the command.");

        var source = Path.Combine(staged.Root, platform);
        var destination = Path.Combine(game.Root, platform);
        Directory.Move(source, destination);

        try
        {
            File.Move(staged.SolutionPath, game.SolutionPath, overwrite: true);
        }
        catch
        {
            Directory.Move(destination, source);
            throw;
        }
    }
}
