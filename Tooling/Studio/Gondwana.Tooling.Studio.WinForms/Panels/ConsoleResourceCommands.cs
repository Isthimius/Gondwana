using Gondwana.Assets;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Studio.WinForms.Panels;

internal static class ConsoleResourceCommands
{
    internal static string[] Create(AssetLocation location, string directory, string action)
    {
        string file = location.Path;
        string scope = directory;
        var branch = location.AssetType switch
        {
            AssetTypes.SceneDefinition => "scene",
            AssetTypes.AnimationDefinition => "animation",
            AssetTypes.SpriteDefinition => "sprite",
            AssetTypes.AudioDefinition => "audio",
            AssetTypes.TilesheetDefinition when location.AssetEntryName is null => "tilesheet",
            _ => null
        };

        if (action == "Diagnostics")
            return ["assets", "diagnostics", "--scope", scope];

        if (action == "Delete preview")
        {
            var arguments = new List<string> { "assets", "delete", file, "--scope", scope };

            if (location.AssetEntryName is { } entry)
                arguments.AddRange(["--source-entry", entry, "--type", location.AssetType.ToString()]);

            else if (AssetArchiveFormat.IsArchive(file))
                arguments.Add("--archive");

            return arguments.ToArray();
        }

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

        return native.ToArray();
    }
}
