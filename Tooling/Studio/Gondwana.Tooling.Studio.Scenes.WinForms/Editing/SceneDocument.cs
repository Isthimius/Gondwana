using Gondwana.Assets;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Editing;

namespace Gondwana.Tooling.Scenes.Editing;

/// <summary>UI-independent editing session for all logical definitions in one GSCN document.</summary>
public sealed partial class SceneDocument
{
    /// <summary>Last successfully opened or saved loose source version.</summary>
    public DocumentSourceVersion? SourceVersion { get; private set; }

    /// <summary>Adds a validated packed tilesheet dependency; rejects conflicting logical identities.</summary>
    public void AddPackedTilesheetSource(string tilesheet, string archivePath, string entryName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tilesheet);
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(entryName);

        if (Definition.TilesheetSources.Any(source => string.Equals(
                source.Tilesheet,
                tilesheet,
                StringComparison.Ordinal)))
            throw new InvalidOperationException(
                $"A tilesheet source named '{tilesheet}' already exists. Remove the existing source before adding another.");

        History.Insert(
            "Add tilesheet source",
            Definition.TilesheetSources,
            Definition.TilesheetSources.Count,
            SceneTilesheetSourceDefinition.Packed(
                tilesheet,
                Path.GetRelativePath(BaseDirectory, Path.GetFullPath(archivePath)),
                entryName));
    }

    /// <summary>Adds a validated packed animation dependency; rejects conflicting logical identities.</summary>
    public void AddPackedAnimationSource(string key, string archivePath, string entryName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(entryName);

        if (Definition.AnimationSources.Any(source => !source.IsStateMachine && string.Equals(
                source.AnimationKey,
                key,
                StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(
                $"An animation source named '{key}' already exists. Remove the existing source before adding another.");

        History.Insert(
            "Add animation source",
            Definition.AnimationSources,
            Definition.AnimationSources.Count,
            SceneAnimationSourceDefinition.Packed(
                key,
                Path.GetRelativePath(BaseDirectory, Path.GetFullPath(archivePath)),
                entryName));
    }

    /// <summary>Gets the selected mutable logical definition; direct edits require <see cref="MarkChanged"/>.</summary>
    public SceneDefinition Definition { get; private set; }

    /// <summary>Gets the full loose-file path, or null for an unsaved or packed document.</summary>
    public string? FilePath { get; private set; }

    /// <summary>Gets the absolute directory used to resolve relative dependencies; for packed documents, the containing archive directory.</summary>
    public string BaseDirectory { get; private set; }

    /// <summary>
    /// Gets whether the document contains unsaved changes.
    /// </summary>
    public bool IsDirty => History.IsDirty;

    /// <summary>Document-local reversible edits and save checkpoints.</summary>
    public EditHistory History { get; }

    /// <summary>Occurs synchronously when content is marked modified, selection changes, or a save is accepted.</summary>
    public event EventHandler? Changed;

    internal event Action? EditingContextChanging;

    private SceneDocument(
        SceneDefinition definition,
        string? filePath,
        string baseDirectory,
        bool isDirty)
    {
        _definitions = [definition];
        Definition = definition;
        FilePath = filePath;
        BaseDirectory = Path.GetFullPath(baseDirectory);
        History = new(initiallySaved: !isDirty);
        History.Changed += HistoryChanged;
        RememberReferenceOrigins();
    }

    /// <summary>Loads all logical definitions from a loose GSCN file and selects the first member.</summary>
    /// <param name="path">Source file path, resolved against the process current directory when relative.</param>
    /// <returns>A clean editing session retaining the file's definition order.</returns>
    /// <exception cref="InvalidDataException">The loaded document contains no definitions.</exception>
    public static SceneDocument Open(string path)
    {
        path = Path.GetFullPath(path);
        var location = new AssetLocation(AssetTypes.SceneDefinition, path);
        var version = DocumentSourceVersion.Read(location);
        var definitions = SceneDefinitionSerializer.Instance.LoadAll(path).ToList();
        DocumentSourceSave.Verify(location, version);

        if (definitions.Count == 0)
            throw new InvalidDataException("Document contains no definitions.");

        var document = new SceneDocument(
            definitions[0],
            path,
            Path.GetDirectoryName(path)!,
            false);

        document._definitions = definitions;
        document.SourceVersion = version;
        document.RememberReferenceOrigins();
        return document;
    }

    /// <summary>Creates an unsaved GSCN document with one default definition and marks it dirty.</summary>
    /// <param name="directory">Base directory for dependency resolution; no file or directory is created.</param>
    /// <returns>A new editing session with no loose or packed save location.</returns>
    public static SceneDocument Create(string directory) =>
        new(
            new SceneDefinition
            {
                ID = "scene",
                Source = SceneDefinitionSource.Generated()
            },
            filePath: null,
            directory,
            isDirty: true);

    /// <summary>Adds a uniquely named 10-by-10 layer with 32-pixel tiles to the selected scene and marks the document dirty.</summary>
    /// <returns>The new layer, with its initial Z order set to the preceding layer count.</returns>
    public SceneLayerDefinition AddLayer()
    {
        EditingContextChanging?.Invoke();

        var layer = new SceneLayerDefinition
        {
            ID = UniqueLayerId(),
            Columns = 10,
            Rows = 10,
            TileWidth = 32,
            TileHeight = 32,
            ZOrder = Definition.Layers.Count
        };

        History.Insert(
            "Add layer",
            Definition.Layers,
            Definition.Layers.Count,
            layer);

        return layer;
    }

    /// <summary>Removes a layer from the selected scene and marks the document dirty if found.</summary>
    /// <param name="layer">Layer instance to remove.</param>
    /// <returns>True if removed; false if the layer was absent.</returns>
    public bool RemoveLayer(SceneLayerDefinition layer)
    {
        EditingContextChanging?.Invoke();
        return History.Remove("Remove layer", Definition.Layers, layer);
    }

    /// <summary>Finds the first explicitly stored tile at the requested coordinates without changing the layer.</summary>
    /// <param name="layer">Layer whose explicit tile overrides are searched.</param>
    /// <param name="x">Zero-based tile column.</param>
    /// <param name="y">Zero-based tile row.</param>
    /// <returns>The stored tile override, or null when the coordinate uses implicit layer defaults.</returns>
    public SceneLayerTileDefinition? FindTile(
        SceneLayerDefinition layer,
        int x,
        int y) =>
        layer.Tiles.FirstOrDefault(tile =>
            tile.X == x &&
            tile.Y == y);

    /// <summary>Gets a stored tile override or adds one at valid layer coordinates and marks the document dirty.</summary>
    /// <param name="layer">Layer to search and, if necessary, modify.</param>
    /// <param name="x">Zero-based column within the layer.</param>
    /// <param name="y">Zero-based row within the layer.</param>
    /// <returns>The existing or newly added mutable tile override.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Either coordinate lies outside the layer grid.</exception>
    public SceneLayerTileDefinition GetOrCreateTile(
        SceneLayerDefinition layer,
        int x,
        int y)
    {
        if (!Owns(layer))
            throw new ArgumentException("Layer does not belong to this document.", nameof(layer));

        if (x < 0 || y < 0 || x >= layer.Columns || y >= layer.Rows)
            throw new ArgumentOutOfRangeException(nameof(x), "Tile coordinates must be inside the selected layer.");

        var existing = FindTile(layer, x, y);

        if (existing is not null)
            return existing;

        var tile = new SceneLayerTileDefinition
        {
            Id = layer.GetDefaultTileId(x, y),
            X = x,
            Y = y
        };

        History.Insert(
            "Create tile",
            layer.Tiles,
            layer.Tiles.Count,
            tile);

        return tile;
    }

    /// <summary>Removes all explicit tile overrides at the coordinates, restoring implicit layer defaults there.</summary>
    /// <param name="layer">Layer whose tile overrides are modified.</param>
    /// <param name="x">Zero-based tile column.</param>
    /// <param name="y">Zero-based tile row.</param>
    /// <returns>True if any overrides were removed and the document was marked dirty; otherwise false.</returns>
    public bool RemoveTile(SceneLayerDefinition layer, int x, int y)
    {
        if (!Owns(layer))
            throw new ArgumentException("Layer does not belong to this document.", nameof(layer));

        return History.RemoveWhere("Erase tile", layer.Tiles, tile => tile.X == x && tile.Y == y) > 0;
    }

    /// <summary>Replaces the selected definition's matching tilesheet sources with a loose reference and marks it dirty if changed.</summary>
    /// <param name="tilesheet">Nonempty, case-sensitive logical tilesheet name.</param>
    /// <param name="gtsPath">Loose GTS path, normalized against the process current directory and stored relative to the document when possible.</param>
    /// <returns>False if an existing loose source already resolves to that path; otherwise true.</returns>
    /// <exception cref="ArgumentException">A name or path is null, empty, or whitespace.</exception>
    public bool SetLooseTilesheetSource(string tilesheet, string gtsPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tilesheet);
        ArgumentException.ThrowIfNullOrWhiteSpace(gtsPath);
        string fullPath = Path.GetFullPath(gtsPath);
        string persisted = MakeReferencePath(fullPath, BaseDirectory);

        var existing = Definition.TilesheetSources.FirstOrDefault(source =>
            string.Equals(source.Tilesheet, tilesheet, StringComparison.Ordinal));

        if (existing is not null &&
            existing.Kind == SceneTilesheetSourceKind.LooseDefinitionFile &&
            !string.IsNullOrWhiteSpace(existing.GtsPath) &&
            string.Equals(
                ResolveReferencePath(existing.GtsPath),
                fullPath,
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        using var transaction = History.BeginTransaction("Change tilesheet source");

        History.RemoveWhere(
            "Remove source",
            Definition.TilesheetSources,
            source =>
                string.Equals(source.Tilesheet, tilesheet, StringComparison.Ordinal));

        History.Insert(
            "Add source",
            Definition.TilesheetSources,
            Definition.TilesheetSources.Count,
            SceneTilesheetSourceDefinition.Loose(tilesheet, persisted));

        transaction.Commit();
        return true;
    }

    /// <summary>Replaces matching animation sources in the selected scene with a loose reference and marks it dirty if changed.</summary>
    /// <param name="animationKey">Nonempty logical animation key, matched without case.</param>
    /// <param name="ganiPath">Loose GANI path, normalized against the process current directory and stored relative to the document when possible.</param>
    /// <returns>False if an existing loose source already resolves to that path; otherwise true.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <exception cref="ArgumentException">Either argument is empty or whitespace.</exception>
    public bool SetLooseAnimationSource(string animationKey, string ganiPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(animationKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(ganiPath);
        string fullPath = Path.GetFullPath(ganiPath);
        string persisted = MakeReferencePath(fullPath, BaseDirectory);

        var existing = Definition.AnimationSources.FirstOrDefault(source => !source.IsStateMachine &&
            string.Equals(source.AnimationKey, animationKey, StringComparison.OrdinalIgnoreCase));

        if (existing is not null &&
            existing.Kind == SceneAnimationSourceKind.LooseDefinitionFile &&
            !string.IsNullOrWhiteSpace(existing.GaniPath) &&
            string.Equals(
                ResolveReferencePath(existing.GaniPath),
                fullPath,
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        using var transaction = History.BeginTransaction("Change animation source");

        History.RemoveWhere(
            "Remove source",
            Definition.AnimationSources,
            source => !source.IsStateMachine &&
                string.Equals(source.AnimationKey, animationKey, StringComparison.OrdinalIgnoreCase));

        History.Insert(
            "Add source",
            Definition.AnimationSources,
            Definition.AnimationSources.Count,
            SceneAnimationSourceDefinition.Loose(animationKey, persisted));

        transaction.Commit();
        return true;
    }

    /// <summary>Removes all source entries matching a tilesheet name from the selected definition.</summary>
    /// <param name="tilesheet">Case-sensitive logical tilesheet name.</param>
    /// <returns>True if any entries were removed and the document was marked dirty; otherwise false.</returns>
    public bool RemoveTilesheetSource(string tilesheet)
    {
        return History.RemoveWhere(
            "Remove tilesheet source",
            Definition.TilesheetSources,
            source =>
                string.Equals(source.Tilesheet, tilesheet, StringComparison.Ordinal)) > 0;
    }

    /// <summary>Removes all animation sources matching the key from the selected scene.</summary>
    /// <param name="animationKey">Logical animation key matched without case.</param>
    /// <returns>True if entries were removed and the document was marked dirty; otherwise false.</returns>
    public bool RemoveAnimationSource(string animationKey)
    {
        return History.RemoveWhere(
            "Remove animation source",
            Definition.AnimationSources,
            source => !source.IsStateMachine &&
                string.Equals(source.AnimationKey, animationKey, StringComparison.OrdinalIgnoreCase)) > 0;
    }

    /// <summary>Resolves a document-relative resource path to an absolute path without checking existence.</summary>
    /// <param name="path">A dependency path, interpreted relative to <see cref="BaseDirectory"/> unless rooted.</param>
    /// <returns>The normalized absolute resource path.</returns>
    public string ResolveReferencePath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return ResolveReferencePath(path, BaseDirectory);
    }

    /// <summary>
    /// Marks an untracked legacy mutation dirty and discards history to prevent an incorrect clean state.
    /// Use history-aware operations for reversible editor changes.
    /// </summary>
    public void MarkChanged()
    {
        History.MarkUntracked();
    }

    /// <summary>Validates all logical definitions and their document-level identities without loading runtime resources.</summary>
    /// <returns>The validation errors; an empty collection indicates that validation passed.</returns>
    public IReadOnlyList<string> Validate() =>
        SceneDefinitionSerializer.Instance.ValidateDocument(new SceneDefinitionDocument { Definitions = _definitions });

    /// <summary>Saves every logical member to a loose file, rebases dependencies, and adopts that file as the editing location.</summary>
    /// <param name="path">Destination path; missing parent directories are created and existing files may be overwritten.</param>
    /// <param name="allowInvalid">Whether to bypass ordinary validation errors; logical identities must still be nonempty and unique.</param>
    /// <remarks>On success, clears the packed location and dirty flag and raises <see cref="Changed"/>. Saving a packed document leaves its original archive entry unchanged.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty or whitespace.</exception>
    /// <exception cref="InvalidOperationException">Validation fails when <paramref name="allowInvalid"/> is false.</exception>
    /// <exception cref="InvalidDataException">Logical identities are empty or duplicated.</exception>
    public void Save(string path, bool allowInvalid = false)
    {
        if (History.InTransaction || History.IsExecuting)
            throw new InvalidOperationException("Finish the current edit before saving.");

        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var errors = SceneDefinitionSerializer.Instance.ValidateDocument(new() { Definitions = _definitions });

        if (!allowInvalid && errors.Count > 0)
            throw new InvalidOperationException(string.Join(Environment.NewLine, errors));

        // Identity ambiguity is never allowed, even when saving an incomplete authoring draft.
        if (_definitions.Any(member => string.IsNullOrWhiteSpace(member.ID)) ||
            _definitions.Select(member => member.ID).Distinct(StringComparer.Ordinal).Count() != _definitions.Count)
            throw new InvalidDataException("Every definition needs a unique, non-empty logical identity.");

        path = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var location = new AssetLocation(AssetTypes.SceneDefinition, path);

        var expected = FilePath is not null && string.Equals(
            path,
            FilePath,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
            ? SourceVersion ?? DocumentSourceVersion.Read(location)
            : DocumentSourceVersion.Read(location);

        var snapshots = _definitions.Select(member =>
        {
            var clone = SceneDefinitionSerializer.Instance.FromJson(SceneDefinitionSerializer.Instance.ToJson(member));

            clone.Source = PackedLocation is { } packed
                ? SceneDefinitionSource.PackedDefinitionFile(packed.Path, packed.AssetEntryName!)
                : SceneDefinitionSource.LooseDefinitionFile(FilePath ?? Path.Combine(BaseDirectory, "Untitled.gscn"));

            return clone;
        }).ToList();

        var installed = DocumentSourceSave.Save(
            location,
            expected,
            check => SceneDefinitionSerializer.Instance.SaveAll(path, snapshots, check));

        var saved = SceneDefinitionSerializer.Instance.LoadAll(path);
        DocumentSourceSave.Verify(location, installed);
        SourceVersion = installed;

        for (int i = 0; i < _definitions.Count; i++)
        {
            var member = _definitions[i];
            var persisted = saved[i];

            for (int j = 0; j < member.TilesheetSources.Count; j++)
            {
                member.TilesheetSources[j].GtsPath = persisted.TilesheetSources[j].GtsPath;
                member.TilesheetSources[j].AssetsFilePath = persisted.TilesheetSources[j].AssetsFilePath;
            }

            for (int j = 0; j < member.AnimationSources.Count; j++)
            {
                member.AnimationSources[j].GaniPath = persisted.AnimationSources[j].GaniPath;
                member.AnimationSources[j].AssetsFilePath = persisted.AnimationSources[j].AssetsFilePath;
            }

            for (int j = 0; j < member.SpriteSources.Count; j++)
            {
                member.SpriteSources[j].GsprPath = persisted.SpriteSources[j].GsprPath;
                member.SpriteSources[j].AssetsFilePath = persisted.SpriteSources[j].AssetsFilePath;
            }

            member.Source = SceneDefinitionSource.LooseDefinitionFile(path);
        }

        FilePath = path;
        PackedLocation = null;
        BaseDirectory = directory;
        RememberReferenceOrigins();
        History.MarkSaved();
    }

    private string UniqueLayerId()
    {
        int n = Definition.Layers.Count + 1;
        string candidate;

        do
            candidate = $"layer-{n++}";
        while (Definition.Layers.Any(layer =>
                   string.Equals(layer.ID, candidate, StringComparison.Ordinal)));

        return candidate;
    }

    private static string ResolveReferencePath(
        string path,
        string baseDirectory) =>
        Path.IsPathRooted(path)
            ? Path.GetFullPath(path)
            : Path.GetFullPath(path, baseDirectory);

    private static string MakeReferencePath(
        string path,
        string baseDirectory)
    {
        string fullPath = Path.GetFullPath(path);
        string fullBase = Path.GetFullPath(baseDirectory);

        if (!string.Equals(
                Path.GetPathRoot(fullPath),
                Path.GetPathRoot(fullBase),
                StringComparison.OrdinalIgnoreCase))
        {
            return fullPath;
        }

        return Path.GetRelativePath(fullBase, fullPath);
    }

    private List<SceneDefinition> _definitions;

    /// <summary>Gets all logical definitions owned by this physical document.</summary>
    public IReadOnlyList<SceneDefinition> Definitions => _definitions.AsReadOnly();

    // Only authoring source declarations affect physical dependency discovery.
    // Include every member and the reference origin, not layer or tile content.
    /// <summary>Gets a signature of the physical authoring references, independent of tile edits.</summary>
    public string SourceReferenceSignature() =>
        Newtonsoft.Json.JsonConvert.SerializeObject(new
        {
            BaseDirectory,
            FilePath,
            PackedLocation,
            Sources = _definitions.Select(definition => new
            {
                definition.TilesheetSources,
                definition.AnimationSources,
                definition.SpriteSources
            })
        });

    /// <summary>Gets the current logical definition without reconstructing its metadata.</summary>
    public SceneDefinition SelectedDefinition => Definition;

    /// <summary>Selects an existing member without changing the physical document's dirty state and raises <see cref="Changed"/>.</summary>
    /// <param name="definition">The member instance already owned by this document.</param>
    /// <exception cref="ArgumentException"><paramref name="definition"/> does not belong to this document.</exception>
    public void SelectDefinition(SceneDefinition definition)
    {
        EditingContextChanging?.Invoke();

        if (!_definitions.Contains(definition))
            throw new ArgumentException("Definition does not belong to this document.", nameof(definition));

        Definition = definition;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Adds and selects a new logical definition with a unique default identity.</summary>
    /// <returns>The new member.</returns>
    public SceneDefinition AddDefinition()
    {
        var definition = Create(BaseDirectory).Definition;
        definition.ID = UniqueDefinitionIdentity("scene");
        AddMembers([definition], "Add definition");
        return definition;
    }

    /// <summary>Duplicates and selects the current definition with a unique identity.</summary>
    /// <returns>The new independent member.</returns>
    public SceneDefinition DuplicateDefinition()
    {
        EditingContextChanging?.Invoke();
        var definition = CopyForInsertion(Definition);
        definition.Source = Definition.Source;
        definition.ID = UniqueDefinitionIdentity(Definition.ID + "-copy");
        AddMembers([definition], "Add definition");
        return definition;
    }

    /// <summary>Removes a member, marks the document dirty, and selects the first remaining member if necessary.</summary>
    /// <param name="definition">The member instance to remove.</param>
    /// <returns>True if removed; false if it is absent or is the document's only member.</returns>
    public bool RemoveDefinition(SceneDefinition definition)
    {
        EditingContextChanging?.Invoke();

        if (_definitions.Count == 1 || !_definitions.Contains(definition))
            return false;

        var selected = Definition;
        int index = _definitions.IndexOf(definition);

        History.Execute(
            "Remove definition",
            () =>
            {
                _definitions.Remove(definition);

                if (ReferenceEquals(Definition, definition))
                    Definition = _definitions[0];
            },
            () =>
            {
                if (!_definitions.Contains(definition))
                    _definitions.Insert(index, definition);

                Definition = selected;
            });

        return true;
    }

    /// <summary>Renames the selected member and marks the document dirty, without rewriting references in other documents.</summary>
    /// <param name="identity">The new case-sensitive logical identity.</param>
    /// <exception cref="ArgumentNullException"><paramref name="identity"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="identity"/> is empty or whitespace.</exception>
    /// <exception cref="InvalidDataException">Another member already uses the identity.</exception>
    public void RenameDefinition(string identity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identity);

        if (_definitions.Any(member => !ReferenceEquals(member, Definition) && member.ID == identity))
            throw new InvalidDataException($"Duplicate definition identity '{identity}'.");

        var member = Definition;

        History.Set(
            "Rename definition",
            () => member.ID,
            value => member.ID = value,
            identity);
    }

    /// <summary>Imports selected GSCN members as independent copies, rebasing dependencies without copying resources.</summary>
    /// <param name="path">A same-format source file; legacy singletons are supported.</param>
    /// <param name="select">Selects zero-based source indices. Omit to import all; return null or an empty list to cancel.</param>
    /// <returns>The number imported in source order; zero leaves the document unchanged.</returns>
    /// <remarks>Conflicting logical identities receive unique suffixes. The first imported member becomes selected and the document is marked dirty.</remarks>
    /// <exception cref="ArgumentException">The file extension is not .gscn, or selection contains duplicate or out-of-range indices.</exception>
    public int ImportDefinitions(string path, Func<IReadOnlyList<SceneDefinition>, IReadOnlyList<int>?>? select = null)
    {
        path = Path.GetFullPath(path);

        if (!string.Equals(Path.GetExtension(path), ".gscn", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a .gscn definition document.", nameof(path));

        var sourceDirectory = Path.GetDirectoryName(path)!;
        string? Rebase(string? value) => DefinitionImport.Rebase(value, sourceDirectory, BaseDirectory);

        var imported = DefinitionImport.Prepare(
            path,
            Definitions,
            SceneDefinitionSerializer.Instance.LoadAll,
            select,
            member =>
            {
                var clone = CopyForInsertion(member);

                foreach (var source in clone.TilesheetSources ?? [])
                {
                    source.GtsPath = Rebase(source.GtsPath);
                    source.AssetsFilePath = Rebase(source.AssetsFilePath);
                }

                foreach (var source in clone.AnimationSources ?? [])
                {
                    source.GaniPath = Rebase(source.GaniPath);
                    source.AssetsFilePath = Rebase(source.AssetsFilePath);
                }

                foreach (var source in clone.SpriteSources ?? [])
                {
                    source.GsprPath = Rebase(source.GsprPath);
                    source.AssetsFilePath = Rebase(source.AssetsFilePath);
                }

                return clone;
            },
            member => member.ID,
            (member, identity) => member.ID = identity,
            "scene");

        if (imported.Count == 0)
            return 0;

        AddMembers(imported, "Import definitions");
        return imported.Count;
    }

    private static SceneDefinition CopyForInsertion(SceneDefinition source)
    {
        var definition = SceneDefinitionSerializer.Instance.FromJson(SceneDefinitionSerializer.Instance.ToJson(source));

        foreach (var layer in definition.Layers)
        {
            layer.TileIdSeed = Guid.NewGuid();

            foreach (var tile in layer.Tiles)
                tile.Id = layer.GetDefaultTileId(tile.X, tile.Y);
        }

        foreach (var placement in definition.Layers.SelectMany(layer => layer.Sprites))
        {
            if (placement.Id != Guid.Empty)
                placement.Id = Guid.NewGuid();
        }

        return definition;
    }

    private string UniqueDefinitionIdentity(string basis)
    {
        var candidate = basis;

        for (int i = 2; _definitions.Any(member => member.ID == candidate); i++)
            candidate = basis + "-" + i;

        return candidate;
    }
}
