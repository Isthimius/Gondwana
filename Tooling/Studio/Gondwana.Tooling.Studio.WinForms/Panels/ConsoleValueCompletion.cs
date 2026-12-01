using Gondwana.Assets;
using Gondwana.Tooling.Studio.Core.Commands;
using ICSharpCode.SharpZipLib;
using ICSharpCode.SharpZipLib.Zip;

namespace Gondwana.Tooling.Studio.WinForms.Panels;

internal static class ConsoleValueCompletion
{
    internal static IEnumerable<ConsoleSuggestion> Complete(
        ConsoleValueContext context, string directory, CancellationToken cancellationToken)
    {
        try
        {
            return context.Kind switch
            {
                "file" or "directory" or "directory-or-archive" or "file-or-directory" =>
                    Paths(context, directory, cancellationToken),
                "packed-entry" => Entries(context, directory, cancellationToken),
                _ => []
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                                   ArgumentException or NotSupportedException or SharpZipBaseException)
        {
            return [];
        }
    }

    private static ConsoleSuggestion[] Paths(
        ConsoleValueContext context, string directory, CancellationToken cancellationToken)
    {
        string prefix = context.Prefix;
        int split = prefix.LastIndexOfAny(['/', '\\']);
        string parent = split < 0 ? "" : prefix[..(split + 1)];
        string fragment = split < 0 ? prefix : prefix[(split + 1)..];
        var folder = Path.GetFullPath(parent.Length == 0 ? "." : parent, directory);
        var results = new List<ConsoleSuggestion>();
        int inspected = 0;

        foreach (string path in Directory.EnumerateFileSystemEntries(folder))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (++inspected > 5000 || results.Count >= 100)
                break;

            string name = Path.GetFileName(path);

            if (!name.StartsWith(fragment, StringComparison.OrdinalIgnoreCase))
                continue;

            bool isDirectory = Directory.Exists(path);

            if (!isDirectory && (context.Kind == "directory" ||
                (context.Extensions.Length > 0 &&
                 !context.Extensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase))))
                continue;

            string value = parent + name + (isDirectory ? Path.DirectorySeparatorChar.ToString() : "");
            results.Add(new(value, isDirectory ? "Directory" : "File", ConsoleCompletion.Quote(value), !isDirectory));
        }

        return results.OrderByDescending(r => !r.AppendSpace).ThenBy(r => r.Text, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static ConsoleSuggestion[] Entries(
        ConsoleValueContext context, string directory, CancellationToken cancellationToken)
    {
        string[] keys = context.Parameter == "--destination-entry"
            ? ["destination"]
            : ["file", "archive", "source", "--target"];
        var source = keys.Select(key => context.Values.GetValueOrDefault(key))
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

        if (source is null)
            return [];

        string path = Path.GetFullPath(source, directory);

        if (!new[] { ".gaf", ".zip", ".assets" }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase) ||
            !File.Exists(path))
            return [];

        AssetTypes? expected = context.Command.Split(' ')[0] switch
        {
            "scene" => AssetTypes.SceneDefinition,
            "animation" => AssetTypes.AnimationDefinition,
            "sprite" => AssetTypes.SpriteDefinition,
            "audio" => AssetTypes.AudioDefinition,
            _ => null
        };

        if (context.Values.TryGetValue("--type", out var type) && Enum.TryParse<AssetTypes>(type, true, out var parsed))
            expected = parsed;

        // Central-directory metadata only. Never decompress payloads or prompt for credentials.
        using var zip = new ZipFile(File.OpenRead(path));
        var results = new List<ConsoleSuggestion>();
        int inspected = 0;

        foreach (ZipEntry entry in zip)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (++inspected > 5000)
                return [];

            if (entry.IsCrypted)
                return [];

            if (!entry.IsFile || results.Count >= 100)
                continue;

            int separator = entry.Name.IndexOf('_');

            if (separator <= 0 || !Enum.TryParse<AssetTypes>(entry.Name[..separator], true, out var kind) ||
                !Enum.IsDefined(kind) || (expected.HasValue && expected.Value != kind))
                continue;

            string name = entry.Name[(separator + 1)..];

            if (name.StartsWith(context.Prefix, StringComparison.OrdinalIgnoreCase))
                results.Add(new(name, kind.ToString(), ConsoleCompletion.Quote(name)));
        }

        return results.OrderBy(r => r.Text, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
