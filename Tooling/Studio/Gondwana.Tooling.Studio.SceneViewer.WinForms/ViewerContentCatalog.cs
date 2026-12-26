using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;

namespace Gondwana.Tooling.Studio.SceneViewer.WinForms;

/// <summary>A non-recursive, deterministic index of the viewed scene's neighboring definitions.</summary>
internal sealed class ViewerContentCatalog
{
    internal sealed record Source(string Path, string? Entry = null)
    {
        internal bool Packed => Entry is not null;

        public bool Equals(Source? other) => other is not null &&
            StringComparer.OrdinalIgnoreCase.Equals(Path, other.Path) &&
            StringComparer.OrdinalIgnoreCase.Equals(Entry, other.Entry);

        public override int GetHashCode() => HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(Path),
            Entry is null ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(Entry));

        /// <inheritdoc/>
        public override string ToString() => Packed ? $"{Path} :: {Entry}" : Path;
    }

    internal sealed record SpriteDocument(Source Source, SpriteDefinition Definition);

    private readonly Dictionary<string, List<Source>> _sheets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<Source>> _animations = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Source>> _machines = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Source>> _sprites = new(StringComparer.OrdinalIgnoreCase);

    internal ViewerContentCatalog(string directory, Func<string, AssetsFile> archive)
    {
        foreach (var path in Directory.EnumerateFiles(Path.GetFullPath(directory)).OrderBy(path => path, StringComparer.Ordinal))
        {
            var extension = System.IO.Path.GetExtension(path).ToLowerInvariant();

            if (extension == ".gaf")
            {
                try
                {
                    var file = archive(path);

                    foreach (var entry in file.GetAllEntries().OrderBy(entry => entry.AssetName, StringComparer.Ordinal)
                                 .ThenBy(entry => entry.AssetType))
                    {
                        if (entry.AssetType is AssetTypes.TilesheetDefinition or AssetTypes.AnimationDefinition
                            or AssetTypes.SpriteDefinition)
                            Add(new(path, entry.AssetName), entry.AssetType, file);
                    }
                }
                catch (Exception ex)
                {
                    throw new InvalidDataException($"Could not catalog GAF '{path}': {ex.Message}", ex);
                }
            }
            else if (extension is ".gts" or ".gani" or ".gspr")
            {
                Add(
                    new(path),
                    extension == ".gts" ? AssetTypes.TilesheetDefinition :
                    extension == ".gani" ? AssetTypes.AnimationDefinition : AssetTypes.SpriteDefinition,
                    null);
            }
        }
    }

    private void Add(Source source, AssetTypes type, AssetsFile? archive)
    {
        try
        {
            if (type == AssetTypes.TilesheetDefinition)
            {
                using var stream = archive?.Get(type, source.Entry!);

                var definitions = archive is null
                    ? TilesheetDefinitionSerializer.Instance.LoadAll(source.Path)
                    : TilesheetDefinitionSerializer.Instance.LoadAll(archive, source.Entry!);

                foreach (var definition in definitions)
                    AddIdentity(_sheets, definition.Name, source);
            }
            else if (type == AssetTypes.AnimationDefinition)
            {
                var document = archive is null
                    ? AnimationDefinitionSerializer.Instance.LoadDocument(source.Path)
                    : AnimationDefinitionSerializer.Instance.LoadDocument(archive, source.Entry!);

                foreach (var machine in document.StateMachines)
                    AddIdentity(_machines, machine.Key, source);

                foreach (var definition in document.Definitions)
                    AddIdentity(_animations, definition.Key, source);
            }
            else
            {
                var definitions = archive is null
                    ? SpriteDefinitionSerializer.Instance.LoadAll(source.Path)
                    : SpriteDefinitionSerializer.Instance.LoadAll(archive, source.Entry!);

                foreach (var definition in definitions)
                {
                    var errors = SpriteDefinitionValidator.Validate(definition);

                    if (errors.Count > 0)
                        throw new InvalidDataException(string.Join("\n", errors));

                    AddIdentity(_sprites, definition.Key, source);
                }
            }
        }
        catch (Exception ex)
        {
            throw new InvalidDataException($"Could not catalog {type} '{source}': {ex.Message}", ex);
        }
    }

    private static void AddIdentity(Dictionary<string, List<Source>> index, string key, Source source)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new InvalidDataException("Definition logical identity is empty.");

        if (!index.TryGetValue(key, out var candidates))
            index.Add(key, candidates = []);

        candidates.Add(source);
    }

    internal Source? Tilesheet(string name, Func<Source?>? resolveTie = null) => Select(_sheets, name, "GTS", resolveTie);
    internal Source? Machine(string key) => Select(_machines, key, "GANI state machine");
    internal Source? Animation(string key) => Select(_animations, key, "GANI");

    private static Source? Select(Dictionary<string, List<Source>> index, string key, string format, Func<Source?>? resolveTie = null)
    {
        if (!index.TryGetValue(key, out var candidates))
            return null;

        var loose = candidates.Where(source => !source.Packed).ToList();
        var selected = loose.Count > 0 ? loose : candidates;

        if (selected.Count == 1)
            return selected[0];

        // A snapshot can name the exact packed member even when several nearby archives
        // supply the same logical key. Keep loose overrides and all unresolved diagnostics.
        if (loose.Count == 0 && resolveTie?.Invoke() is { Packed: true } authored)
        {
            var matches = candidates.Where(candidate => candidate == authored).ToArray();

            if (matches.Length == 1)
                return matches[0];
        }

        throw new InvalidDataException(
            $"Multiple {(loose.Count > 0 ? "loose" : "packed")} {format} definitions claim '{key}':\n" +
            string.Join("\n", selected));
    }

    internal Source? Template(string key) => Select(_sprites, key, "GSPR");
}
