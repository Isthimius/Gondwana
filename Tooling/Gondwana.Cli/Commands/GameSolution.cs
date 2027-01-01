namespace Gondwana.Cli.Commands;

/// <summary>
/// The template's single game root. Discover only the named projects, never
/// arbitrary subdirectories, build outputs or other projects in a repository.
/// </summary>
internal sealed record GameSolution(string Root, string Name)
{
    internal static readonly string[] Platforms = ["WinForms", "Avalonia", "Blazor"];

    internal string SolutionPath => Path.Combine(Root, $"{Name}.sln");
    internal string SharedProject => ProjectPath("Shared");
    internal string PackInventoryPath => Path.Combine(Root, "Shared", "assets", Gondwana.Assets.AssetPackInventory.FileName);
    internal IEnumerable<string> Hosts => Platforms.Select(ProjectPath).Where(File.Exists);
    internal IEnumerable<string> Projects => Hosts.Prepend(SharedProject);

    internal string ProjectPath(string role) => Path.Combine(Root, role, $"{Name}.{role}.csproj");

    // A game named Gondwana.Example references its own Gondwana.Example.Shared
    // library. That reference is not an engine source dependency.
    internal static bool IsSharedReference(string hostProject, string reference)
    {
        var host = Path.GetFileNameWithoutExtension(hostProject);

        return Platforms.Contains(Path.GetExtension(host).TrimStart('.')) &&
               reference.Replace('\\', '/').Equals(
                   $"../Shared/{Path.ChangeExtension(host, "Shared")}.csproj",
                   StringComparison.OrdinalIgnoreCase);
    }

    // Resolve the same game from its solution, Shared project or any one of its hosts.
    internal static GameSolution? FromSelection(string? project)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(project ?? Directory.GetCurrentDirectory()));
        var isFile = File.Exists(path);
        var directory = isFile ? Path.GetDirectoryName(path)! : path;
        var game = Find(directory) ?? Find(Path.GetDirectoryName(directory) ?? directory);
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

        if (game is null)
            return null;

        var selected = isFile
            ? comparer.Equals(path, game.SolutionPath) || game.Projects.Contains(path, comparer)
            : comparer.Equals(directory, game.Root) || game.Projects.Any(file => comparer.Equals(Path.GetDirectoryName(file), directory));

        return selected ? game : null;
    }

    internal static GameSolution? Find(string? directory)
    {
        var root = Path.GetFullPath(directory ?? Directory.GetCurrentDirectory());
        var shared = Path.Combine(root, "Shared");

        if (!Directory.Exists(shared))
            return null;

        var games = Directory.EnumerateFiles(shared, "*.Shared.csproj")
            .Select(path => new GameSolution(root, Path.GetFileName(path)[..^".Shared.csproj".Length]))
            .Where(game => game.Name.Length > 0 && File.Exists(game.SolutionPath))
            .Take(2)
            .ToArray();

        return games.Length == 1 ? games[0] : null;
    }
}

internal enum ProjectTarget
{
    Any,
    Desktop,
    Browser
}
