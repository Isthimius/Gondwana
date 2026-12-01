namespace Gondwana.Tooling.Studio.Core.Commands;

/// <summary>Locates the Studio-owned CLI without searching PATH or the working directory.</summary>
public static class CliInstallation
{
    /// <summary>The directory reserved for the independent CLI distribution.</summary>
    public const string FolderName = "cli";

    /// <summary>The CLI apphost name for the current platform.</summary>
    public static string ExecutableName => OperatingSystem.IsWindows() ? "Gondwana.Cli.exe" : "Gondwana.Cli";

    /// <summary>Finds the bundled apphost, or the corresponding CLI output of a repository build.</summary>
    /// <param name="studioDirectory">The Studio application's own base directory, not a project directory.</param>
    /// <returns>The absolute executable path.</returns>
    public static string Locate(string studioDirectory)
    {
        if (TryLocate(studioDirectory, out string executable, out string? error))
            return executable;

        throw new FileNotFoundException(error, executable);
    }

    /// <summary>Checks for the matching CLI without throwing when installation files are absent.</summary>
    internal static bool TryLocate(string studioDirectory, out string executable, out string? error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(studioDirectory);
        error = null;
        var root = Path.GetFullPath(studioDirectory);
        var bundled = Path.Combine(root, FolderName);
        executable = Path.Combine(bundled, ExecutableName);

        if (Directory.Exists(bundled))
        {
            if (File.Exists(executable))
                return true;

            error = "The bundled Gondwana CLI installation is incomplete. Extract the entire Studio distribution.";
            return false;
        }

        // Only recognize the known Studio project/build layout. Never search
        // parent game directories, alternate configurations or global tools.
        for (var directory = new DirectoryInfo(root); directory is not null; directory = directory.Parent)
        {
            if (!StringComparer.Ordinal.Equals(directory.Name, "bin"))
                continue;

            var project = directory.Parent;
            var studio = project?.Parent;
            var tooling = studio?.Parent;
            var repository = tooling?.Parent;

            if (project?.Name != "Gondwana.Tooling.Studio.WinForms" ||
                studio?.Name != "Studio" ||
                tooling?.Name != "Tooling" ||
                repository is null ||
                !File.Exists(Path.Combine(repository.FullName, "Gondwana.sln")))
                break;

            var parts = Path.GetRelativePath(directory.FullName, root)
                .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (parts.Length < 2 || parts[1] != "net10.0-windows")
                break;

            executable = Path.Combine(tooling.FullName, "Gondwana.Cli", "bin", parts[0], "net10.0", ExecutableName);

            if (File.Exists(executable))
                return true;

            break;
        }

        error = "Gondwana CLI was not found. Extract the complete Studio distribution or build Tooling/Gondwana.Cli in the same configuration as Studio.";
        return false;
    }
}
