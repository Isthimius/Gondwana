using System.Diagnostics;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Opens an exact authored source in Studio, preserving typed archive entries and logical members.</summary>
internal static class StudioSourceLauncher
{
    internal const string Component = "Gondwana.Tooling.Studio.WinForms";

    internal static void Launch(ResourceAddress address)
    {
        using var process = Process.Start(CreateStartInfo(Locate(AppContext.BaseDirectory), address))
            ?? throw new InvalidOperationException("Gondwana Studio could not be started.");
    }

    internal static ProcessStartInfo CreateStartInfo(string executable, ResourceAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var start = new ProcessStartInfo(executable) { UseShellExecute = false };
        start.ArgumentList.Add("--source");
        start.ArgumentList.Add(address.Location.Path);
        start.ArgumentList.Add("--source-type");
        start.ArgumentList.Add(address.Location.AssetType.ToString());

        if (address.Location.AssetEntryName is { } entry)
        {
            start.ArgumentList.Add("--source-entry");
            start.ArgumentList.Add(entry);
        }

        if (address.Member is { } member)
        {
            start.ArgumentList.Add("--source-member");
            start.ArgumentList.Add(member);
        }

        return start;
    }

    internal static ResourceAddress? ParseArguments(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 0)
            return null;

        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        for (int index = 0; index < arguments.Count; index++)
        {
            string option = arguments[index];

            // WorkspaceSessionController owns this existing one-shot option.
            if (string.Equals(option, "--empty-workspace", StringComparison.OrdinalIgnoreCase))
                continue;

            if (option is not ("--source" or "--source-type" or "--source-entry" or "--source-member") ||
                index + 1 == arguments.Count || string.IsNullOrWhiteSpace(arguments[index + 1]) ||
                !values.TryAdd(option, arguments[index + 1]))
                throw new ArgumentException($"Invalid or repeated source option '{option}'.");

            index++;
        }

        if (values.Count == 0)
            return null;

        if (!values.TryGetValue("--source", out var path) ||
            !values.TryGetValue("--source-type", out var kind) ||
            !Enum.TryParse<AssetTypes>(kind, out var type) || !Enum.IsDefined(type))
            throw new ArgumentException("Opening a source requires --source and a valid --source-type.");

        return new(new AssetLocation(type, path, values.GetValueOrDefault("--source-entry")),
            values.GetValueOrDefault("--source-member"));
    }

    internal static string Locate(string baseDirectory)
    {
        string root = Path.GetFullPath(baseDirectory);
        var candidates = new List<string>
        {
            Path.Combine(root, Component + ".exe"),
            Path.Combine(root, "Studio", Component + ".exe"),
            Path.Combine(root, Component, Component + ".exe"),
            Path.GetFullPath(Path.Combine(root, "..", Component, Component + ".exe"))
        };

        // Match the running tool's exact build configuration/framework/RID, like SceneViewerLauncher.
        for (var directory = new DirectoryInfo(root); directory is not null; directory = directory.Parent)
        {
            var tooling = directory.Parent?.Parent;

            if (directory.Name != "bin" || tooling is null ||
                (tooling.Name != "Tooling" && (tooling.Name != "Studio" || tooling.Parent?.Name != "Tooling")))
                continue;

            candidates.Add(Path.Combine(tooling.FullName, Component, "bin", Path.GetRelativePath(directory.FullName, root),
                Component + ".exe"));
            break;
        }

        return candidates.FirstOrDefault(IsCompleteInstallation)
            ?? throw new FileNotFoundException(
                "Opening this source requires a complete Gondwana Studio installation. " +
                "Build Studio in the same configuration as this tool, or deploy its complete output in the Studio subfolder beside it.");
    }

    private static bool IsCompleteInstallation(string executable) => File.Exists(executable) &&
        File.Exists(Path.ChangeExtension(executable, ".dll")) &&
        File.Exists(Path.ChangeExtension(executable, ".deps.json")) &&
        File.Exists(Path.ChangeExtension(executable, ".runtimeconfig.json"));
}
