namespace Gondwana.Tooling.Studio.Core.Extensibility;

internal static class PluginPackagePaths
{
    internal static StringComparer Comparer { get; } =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    internal static void ValidateTree(string directory)
    {
        EnsureNoLinks(directory);

        foreach (var path in Directory.EnumerateFileSystemEntries(directory))
        {
            EnsureNoLinks(path);

            if (Directory.Exists(path))
                ValidateTree(path);
        }
    }

    internal static string RequireContained(string directory, string path)
    {
        path = PackageFullPath(path);
        var relative = Path.GetRelativePath(PackageFullPath(directory), path);

        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(
                ".." + Path.DirectorySeparatorChar,
                StringComparison.Ordinal))
            throw new InvalidDataException($"Dependency path escapes package: {path}");

        EnsureNoLinks(path);
        return path;
    }

    // AssemblyDependencyResolver can return an extended drive or UNC spelling for a long path.
    // GetRelativePath treats that prefix as a different root. Use the same path for checking and loading.
    private static string PackageFullPath(string path)
    {
        path = Path.GetFullPath(path);

        if (!OperatingSystem.IsWindows() || !path.StartsWith(@"\\?\", StringComparison.Ordinal))
            return path;

        string ordinary;

        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            ordinary = @"\\" + path[8..];
        else if (path.Length >= 7 && char.IsAsciiLetter(path[4]) && path[5] == ':' && path[6] == '\\')
            ordinary = path[4..];
        else
            return path;

        // Extended paths bypass normalization. Only accept a prefix change that preserves every component.
        if (!Comparer.Equals(ordinary, Path.GetFullPath(ordinary)))
            throw new InvalidDataException($"Noncanonical dependency path: {path}");

        return ordinary;
    }

    // Reject all links/junctions, including ancestors. This conservative rule also avoids
    // recursive link cycles and works identically before future folder/ZIP installation.
    internal static void EnsureNoLinks(string path)
    {
        for (var current = Path.GetFullPath(path); current is not null; current = Path.GetDirectoryName(current))
        {
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException(
                    $"Symbolic links and junctions are not supported in plugin paths: {current}");
        }
    }
}
