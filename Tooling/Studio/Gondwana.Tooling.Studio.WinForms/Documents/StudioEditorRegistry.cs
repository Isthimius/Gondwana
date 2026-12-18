using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.WinForms.Extensibility;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.WinForms.Documents;

/// <summary>One editor registration per format, scoped to the owning Studio window.</summary>
internal sealed class StudioEditorRegistry
{
    private sealed record Registration(string Format, string Kind, string Label, AssetTypes Type,
        Func<EditorOpenRequest, StudioDocument> Open, Func<bool>? Enabled = null, StudioDirectoryCategory? Category = null);

    private static readonly Registration[] BuiltIns =
    [
        new("gaf", "asset", "Asset file / GAF…", AssetTypes.Misc, BuiltInEditors.Archive),
        new("gts", "tilesheet", "Tilesheet / GTS", AssetTypes.TilesheetDefinition, BuiltInEditors.Tilesheet),
        new("gani", "animation", $"{ToolingBranding.GaniMenuText} / GANI", AssetTypes.AnimationDefinition, BuiltInEditors.Animation),
        new("gsnd", "sound", "Sound / GSND", AssetTypes.AudioDefinition, BuiltInEditors.Audio),
        new("gscn", "scene", "Scene / GSCN", AssetTypes.SceneDefinition, BuiltInEditors.Scene),
        new("gspr", "sprite", "Sprite / GSPR", AssetTypes.SpriteDefinition, BuiltInEditors.Sprite)
    ];

    private readonly Dictionary<string, Registration> _entries = BuiltIns.ToDictionary(e => e.Format, StringComparer.OrdinalIgnoreCase);

    internal static (string Format, string Label)[] BuiltInMenu => BuiltIns.Select(e => (e.Format, e.Label)).ToArray();
    internal IReadOnlyCollection<string> Formats => _entries.Keys;

    internal IEnumerable<(string Format, string Label)> Menu => _entries.Values.Select(entry => (entry.Format, entry.Label));

    internal Dictionary<string, StudioDirectoryCategory> DirectoryCategories =>
        _entries.Values.Where(entry => entry.Category is not null)
            .ToDictionary(entry => entry.Format, entry => entry.Category!, StringComparer.OrdinalIgnoreCase);

    internal AssetTypes RegisteredType(string format) => _entries.GetValueOrDefault(format)?.Type ?? AssetTypes.Misc;

    internal string OpenFilter =>
        "Gondwana authoring files|*.gaf;*.zip;" + string.Join(";", Formats.Where(f => f != "gaf").Select(f => "*." + f)) +
        "|All files|*.*";

    internal void Register(StudioEditorRegistration editor, Func<bool> enabled)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentException.ThrowIfNullOrWhiteSpace(editor.Extension);
        ArgumentException.ThrowIfNullOrWhiteSpace(editor.Label);
        ArgumentNullException.ThrowIfNull(editor.Open);
        string format = editor.Extension.ToLowerInvariant();

        if (format == "zip" ||
            !format.All(char.IsAsciiLetterOrDigit) || _entries.ContainsKey(format))
            throw new ArgumentException($"Invalid or already registered editor extension '{editor.Extension}'.");

        var category = editor.DirectoryCategory;

        if (category is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(category.Label);
            ArgumentException.ThrowIfNullOrWhiteSpace(category.ItemName);

            if (format is "misc" or "directory" or "application")
            {
                throw new ArgumentException($"Reserved Working Directory key '{format}'.");
            }

            if (category.AssetType != AssetTypes.Misc &&
                (AssetImportPlan.InferType("file." + format) != category.AssetType ||
                 _entries.Values.Any(entry => entry.Type == category.AssetType)))
            {
                throw new ArgumentException($"Invalid or already registered asset type for '.{format}'.");
            }
        }

        _entries.Add(format, new(format, "plugin", editor.Label, category?.AssetType ?? AssetTypes.Misc, request =>
        {
            if (!enabled())
                throw new InvalidOperationException($"The plugin for '.{format}' is disabled.");

            return editor.Open(request.Directory, request.Path)
                ?? throw new InvalidOperationException($"The plugin for '.{format}' returned no document.");
        }, enabled, category));
    }

    internal bool RemoveDisabled()
    {
        var disabled = _entries.Values.Where(entry => entry.Enabled?.Invoke() == false).ToArray();

        foreach (var entry in disabled)
            _entries.Remove(entry.Format);

        return disabled.Length != 0;
    }

    internal static AssetTypes TypeFor(string format) =>
        BuiltIns.FirstOrDefault(e => e.Format == format)?.Type ?? AssetTypes.Misc;

    internal static string? FormatFor(AssetTypes type) =>
        type == AssetTypes.Misc ? null : BuiltIns.FirstOrDefault(e => e.Type == type)?.Format;

    internal static string? BuiltInFormat(string path)
    {
        if (AssetArchiveFormat.IsArchive(path))
            return "gaf";

        var extension = Path.GetExtension(path).TrimStart('.');
        return BuiltIns.FirstOrDefault(e => extension.Equals(e.Format, StringComparison.OrdinalIgnoreCase))?.Format;
    }

    internal string? Resolve(string path) => AssetArchiveFormat.IsArchive(path)
        ? "gaf"
        : _entries.GetValueOrDefault(Path.GetExtension(path).TrimStart('.'))?.Format;

    internal StudioDocument Create(string format, string directory, string? path = null,
        AssetPackageCatalog? packages = null, string? password = null, bool encrypt = false,
        AssetsFile? archive = null, string? entryName = null)
    {
        if (!_entries.TryGetValue(format, out var registration))
            throw new NotSupportedException($"Unsupported authoring format: {format}");

        var result = registration.Open(new(directory, path, packages, password, encrypt, archive, entryName));
        result.Kind = registration.Kind;
        result.PluginAssetType = registration.Category?.AssetType;
        result.Extension = registration.Format == "gaf" ? Path.GetExtension(path!).TrimStart('.') : registration.Format;
        result.SaveDirectoryHint = directory;
        return result;
    }
}
