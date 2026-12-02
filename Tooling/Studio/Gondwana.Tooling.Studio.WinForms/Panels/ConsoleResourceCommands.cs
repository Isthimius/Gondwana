using Gondwana.Assets;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Studio.WinForms.Panels;

internal static class ConsoleResourceCommands
{
    internal static bool SupportsInspection(AssetLocation location) =>
        location.AssetEntryName is null && AssetArchiveFormat.IsArchive(location.Path) ||
        location.AssetType is AssetTypes.SceneDefinition or AssetTypes.AnimationDefinition
            or AssetTypes.SpriteDefinition or AssetTypes.AudioDefinition ||
        location.AssetType == AssetTypes.TilesheetDefinition && location.AssetEntryName is null;

    internal static bool SupportsDiagnostics(AssetLocation location) =>
        location.AssetEntryName is null && AssetArchiveFormat.IsArchive(location.Path) ||
        location.AssetType is AssetTypes.TilesheetDefinition or AssetTypes.AnimationDefinition
            or AssetTypes.SceneDefinition or AssetTypes.SpriteDefinition or AssetTypes.AudioDefinition;

    internal static string[] Create(AssetLocation location, string directory, string action)
    {
        string file = location.Path;
        string scope = directory;
        var branch = location.AssetEntryName is null && AssetArchiveFormat.IsArchive(file) ? null : location.AssetType switch
        {
            AssetTypes.SceneDefinition => "scene",
            AssetTypes.AnimationDefinition => "animation",
            AssetTypes.SpriteDefinition => "sprite",
            AssetTypes.AudioDefinition => "audio",
            AssetTypes.TilesheetDefinition when location.AssetEntryName is null => "tilesheet",
            _ => null
        };

        if (action == "Project diagnostics")
            return ["assets", "diagnostics", "--scope", scope];

        if (action == "Diagnostics")
        {
            if (!SupportsDiagnostics(location))
                throw new ArgumentException("Diagnostics requires a native definition or archive.");

            if (!IsWithinDirectory(file, directory))
                scope = Path.GetDirectoryName(file)!;

            var arguments = new List<string> { "assets", "diagnostics", "--scope", scope, "--target", file };

            if (location.AssetEntryName is { } entry)
                arguments.AddRange(["--entry", entry, "--type", location.AssetType.ToString()]);

            return arguments.ToArray();
        }

        if (action == "Delete preview")
        {
            var arguments = new List<string> { "assets", "delete", file, "--scope", scope };

            if (location.AssetEntryName is { } entry)
                arguments.AddRange(["--source-entry", entry, "--type", location.AssetType.ToString()]);
            else if (AssetArchiveFormat.IsArchive(file))
                arguments.Add("--archive");

            return arguments.ToArray();
        }

        if (action == "References" && location.AssetEntryName is null && AssetArchiveFormat.IsArchive(file))
            return ["assets", "references", "--scope", file];

        if (action == "References" || (branch is null && (location.AssetEntryName is not null || !AssetArchiveFormat.IsArchive(file))))
        {
            var arguments = new List<string> { "assets", "references", "--scope", scope, "--target", file };

            if (location.AssetEntryName is { } entry)
                arguments.AddRange(["--entry", entry, "--type", location.AssetType.ToString()]);

            return arguments.ToArray();
        }

        if (branch is null)
            return ["assets", action == "Validate" ? "validate" : "inspect", file];

        var native = new List<string> { branch, action == "Validate" ? "validate" : "info", file };

        if (location.AssetEntryName is { } packed)
            native.AddRange(["--entry", packed]);

        if (branch != "tilesheet" && IsWithinDirectory(file, directory))
            native.AddRange(["--root", directory]);

        return native.ToArray();
    }

    private static bool IsWithinDirectory(string file, string directory)
    {
        string relative = Path.GetRelativePath(Path.GetFullPath(directory), Path.GetFullPath(file));
        return !Path.IsPathRooted(relative) && relative != ".." &&
               !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
               !relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal);
    }
}
