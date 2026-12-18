using Gondwana.Assets;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Editing;

namespace Gondwana.Tooling.Animations.Editing;

/// <summary>UI-independent editing session for all logical definitions in one GANI document.</summary>
public sealed partial class AnimationDocument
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

        var before = new ModelSnapshot(Definition.TilesheetSources);

        Definition.TilesheetSources.Add(
            AnimationTilesheetSourceDefinition.Packed(
                tilesheet,
                Path.GetRelativePath(BaseDirectory, Path.GetFullPath(archivePath)),
                entryName));

        before.Record(History, "Change tilesheet sources");
    }

    /// <summary>Gets the selected mutable logical definition; direct edits require <see cref="MarkChanged"/>.</summary>
    public AnimationDefinition Definition { get; private set; }

    /// <summary>Gets the full loose-file path, or null for an unsaved or packed document.</summary>
    public string? FilePath { get; private set; }

    /// <summary>Gets the absolute directory used to resolve relative dependencies; for packed documents, the containing archive directory.</summary>
    public string BaseDirectory { get; private set; }

    /// <summary>
    /// Gets whether the document contains unsaved changes.
    /// </summary>
    public bool IsDirty => History.IsDirty;

    /// <summary>Document-local reversible edits and saved checkpoints.</summary>
    public EditHistory History { get; }

    /// <summary>Occurs synchronously when content is marked modified, selection changes, or a save is accepted.</summary>
    public event EventHandler? Changed;

    private AnimationDocument(
        AnimationDefinition definition,
        string? filePath,
        string baseDirectory,
        bool isDirty)
    {
        _definitions = [definition];
        Definition = definition ?? throw new ArgumentNullException(nameof(definition));
        FilePath = filePath;
        BaseDirectory = Path.GetFullPath(baseDirectory);
        History = new(initiallySaved: !isDirty);
        History.Changed += HistoryChanged;
        RememberReferenceOrigins();
    }

    /// <summary>Loads all logical definitions from a loose GANI file and selects the first member.</summary>
    /// <param name="path">Source file path, resolved against the process current directory when relative.</param>
    /// <returns>A clean editing session retaining the file's definition order.</returns>
    /// <exception cref="InvalidDataException">The loaded document contains no definitions.</exception>
    public static AnimationDocument Open(string path)
    {
        path = Path.GetFullPath(path);
        var location = new AssetLocation(AssetTypes.AnimationDefinition, path);
        var version = DocumentSourceVersion.Read(location);
        var loaded = AnimationDefinitionSerializer.Instance.LoadDocument(path);
        var definitions = loaded.Definitions.ToList();
        DocumentSourceSave.Verify(location, version);

        if (definitions.Count == 0 && loaded.StateMachines.Count == 0)
            throw new InvalidDataException("Document contains no definitions.");

        var document = new AnimationDocument(
            definitions.FirstOrDefault() ?? new AnimationDefinition(),
            path,
            Path.GetDirectoryName(path)!,
            false);

        document._definitions = definitions;
        document._animationSources = loaded.AnimationSources;
        document._stateMachines = loaded.StateMachines;
        document.SourceVersion = version;
        document.RememberReferenceOrigins();
        return document;
    }

    /// <summary>Creates an unsaved GANI document with one default definition and marks it dirty.</summary>
    /// <param name="directory">Base directory for dependency resolution; no file or directory is created.</param>
    /// <returns>A new editing session with no loose or packed save location.</returns>
    public static AnimationDocument Create(string directory) =>
        new(
            new AnimationDefinition
            {
                Key = "Untitled",
                ThrottleTime = 0.1,
                CycleType = CycleType.Repeating,
                Source = AnimationDefinitionSource.Generated()
            },
            filePath: null,
            directory,
            isDirty: true);

    /// <summary>
    /// Marks an untracked external mutation dirty and discards history. Use history-aware operations for authoring edits.
    /// </summary>
    public void MarkChanged()
    {
        History.MarkUntracked();
    }

    /// <summary>Validates all logical definitions and their document-level identities without loading runtime resources.</summary>
    /// <returns>The validation errors; an empty collection indicates that validation passed.</returns>
    public IReadOnlyList<string> Validate() =>
        AnimationDefinitionSerializer.Instance.ValidateDocument(new AnimationDefinitionDocument
        {
            Definitions = _definitions,
            AnimationSources = _animationSources,
            StateMachines = _stateMachines
        });

    /// <summary>Replaces the selected definition's matching tilesheet sources with a loose reference and marks it dirty if changed.</summary>
    /// <param name="tilesheet">Nonempty, case-sensitive logical tilesheet name.</param>
    /// <param name="gtsPath">Loose GTS path, normalized against the process current directory and stored relative to the document when possible.</param>
    /// <returns>False if an existing loose source already resolves to that path; otherwise true.</returns>
    /// <exception cref="ArgumentException">A name or path is null, empty, or whitespace.</exception>
    public bool SetLooseTilesheetSource(
        string tilesheet,
        string gtsPath)
    {
        if (string.IsNullOrWhiteSpace(tilesheet))
            throw new ArgumentException("Tilesheet name must be a non-empty string.", nameof(tilesheet));

        if (string.IsNullOrWhiteSpace(gtsPath))
            throw new ArgumentException("GTS path must be a non-empty string.", nameof(gtsPath));

        string fullPath = Path.GetFullPath(gtsPath);
        string persistedPath = MakeReferencePath(fullPath, BaseDirectory);

        var existing = Definition.TilesheetSources.FirstOrDefault(source =>
            string.Equals(
                source.Tilesheet,
                tilesheet,
                StringComparison.Ordinal));

        if (existing is not null &&
            existing.Kind == AnimationTilesheetSourceKind.LooseDefinitionFile &&
            !string.IsNullOrWhiteSpace(existing.GtsPath))
        {
            string existingFullPath = ResolveReferencePath(existing.GtsPath);

            if (string.Equals(
                    existingFullPath,
                    fullPath,
                    StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        var before = new ModelSnapshot(Definition.TilesheetSources);

        Definition.TilesheetSources.RemoveAll(source =>
            string.Equals(
                source.Tilesheet,
                tilesheet,
                StringComparison.Ordinal));

        Definition.TilesheetSources.Add(
            AnimationTilesheetSourceDefinition.Loose(
                tilesheet,
                persistedPath));

        before.Record(History, "Change tilesheet sources");
        return true;
    }

    /// <summary>Registers an external GANI member for the document's shared animation sources.</summary>
    public bool AddAnimationSource(string key, AuthoringResource resource)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        if (resource.AssetType != AssetTypes.AnimationDefinition)
            throw new ArgumentException("Expected an animation definition.", nameof(resource));

        var address = new ResourceAddress(resource);
        var ownLocation = PackedLocation ?? (FilePath is null ? null : new AssetLocation(AssetTypes.AnimationDefinition, FilePath));

        if (ownLocation is not null && address == new ResourceAddress(ownLocation))
            return false;

        foreach (var existing in _animationSources.Where(source =>
                     StringComparer.OrdinalIgnoreCase.Equals(source.AnimationKey, key)))
        {
            if (address == new ResourceAddress(AuthoringResourceResolver.AnimationSource(existing, BaseDirectory)))
                return false;

            throw new InvalidDataException($"Animation '{key}' already has a different source.");
        }

        var path = MakeReferencePath(address.Location.Path, BaseDirectory);
        var reference = resource.EntryName is { } entry
            ? AnimationCycleSourceDefinition.Packed(key, path, entry)
            : AnimationCycleSourceDefinition.Loose(key, path);
        History.Insert("Add animation source", _animationSources, _animationSources.Count, reference);
        return true;
    }

    /// <summary>Removes a shared animation source.</summary>
    public bool RemoveAnimationSource(AnimationCycleSourceDefinition source) =>
        History.Remove("Remove animation source", _animationSources, source);

    /// <summary>Removes all source entries matching a tilesheet name from the selected definition.</summary>
    /// <param name="tilesheet">Case-sensitive logical tilesheet name.</param>
    /// <returns>True if any entries were removed and the document was marked dirty; otherwise false.</returns>
    public bool RemoveTilesheetSource(string tilesheet)
    {
        var before = new ModelSnapshot(Definition.TilesheetSources);

        int removed = Definition.TilesheetSources.RemoveAll(source =>
            string.Equals(
                source.Tilesheet,
                tilesheet,
                StringComparison.Ordinal));

        if (removed == 0)
            return false;

        before.Record(History, "Change tilesheet sources");
        return true;
    }

    /// <summary>Resolves a document-relative resource path to an absolute path without checking existence.</summary>
    /// <param name="path">A dependency path, interpreted relative to <see cref="BaseDirectory"/> unless rooted.</param>
    /// <returns>The normalized absolute resource path.</returns>
    public string ResolveReferencePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Reference path must be a non-empty string.", nameof(path));

        return Path.IsPathRooted(path)
            ? Path.GetFullPath(path)
            : Path.GetFullPath(path, BaseDirectory);
    }

    /// <summary>Saves every logical member to a loose file, rebases dependencies, and adopts that file as the editing location.</summary>
    /// <param name="path">Destination path; missing parent directories are created and existing files may be overwritten.</param>
    /// <param name="allowInvalid">Whether to bypass ordinary validation errors; logical identities must still be nonempty and unique.</param>
    /// <remarks>On success, clears the packed location and dirty flag and raises <see cref="Changed"/>. Saving a packed document leaves its original archive entry unchanged.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty or whitespace.</exception>
    /// <exception cref="InvalidOperationException">Validation fails when <paramref name="allowInvalid"/> is false.</exception>
    /// <exception cref="InvalidDataException">Logical identities are empty or duplicated.</exception>
    public void Save(string path, bool allowInvalid = false) =>
        Save(path, allowInvalid, null);

    internal void Save(string path, bool allowInvalid, DocumentSourceVersion? expectedDestination)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var errors = Validate();

        if (!allowInvalid && errors.Count > 0)
            throw new InvalidOperationException(string.Join(Environment.NewLine, errors));

        // Identity ambiguity is never allowed, even when saving an incomplete authoring draft.
        if (_definitions.Any(member => string.IsNullOrWhiteSpace(member.Key)) ||
            _definitions.Select(member => member.Key).Distinct(StringComparer.Ordinal).Count() != _definitions.Count)
            throw new InvalidDataException("Every definition needs a unique, non-empty logical identity.");

        path = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var location = new AssetLocation(AssetTypes.AnimationDefinition, path);

        var expected = FilePath is not null && string.Equals(
            path,
            FilePath,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
            ? SourceVersion ?? DocumentSourceVersion.Read(location)
            : expectedDestination ?? DocumentSourceVersion.Read(location);

        var snapshots = _definitions.Select(member =>
        {
            var clone = AnimationDefinitionSerializer.Instance.FromJson(AnimationDefinitionSerializer.Instance.ToJson(member));

            clone.Source = PackedLocation is { } packed
                ? AnimationDefinitionSource.PackedDefinitionFile(packed.Path, packed.AssetEntryName!)
                : AnimationDefinitionSource.LooseDefinitionFile(
                    FilePath ?? Path.Combine(BaseDirectory, "Untitled.gani"));

            return clone;
        }).ToList();

        var installed = DocumentSourceSave.Save(
            location,
            expected,
            check => AnimationDefinitionSerializer.Instance.SaveDocument(path,
                new() { Definitions = snapshots, AnimationSources = _animationSources, StateMachines = _stateMachines, ReferenceBaseDirectory = BaseDirectory }, check));

        var saved = AnimationDefinitionSerializer.Instance.LoadDocument(path);
        DocumentSourceSave.Verify(location, installed);
        SourceVersion = installed;

        for (int i = 0; i < _definitions.Count; i++)
        {
            var member = _definitions[i];
            var persisted = saved.Definitions[i];

            for (int j = 0; j < member.TilesheetSources.Count; j++)
            {
                member.TilesheetSources[j].GtsPath = persisted.TilesheetSources[j].GtsPath;
                member.TilesheetSources[j].AssetsFilePath = persisted.TilesheetSources[j].AssetsFilePath;
            }

            member.Source = AnimationDefinitionSource.LooseDefinitionFile(path);
        }

        for (int j = 0; j < _animationSources.Count; j++)
        {
            _animationSources[j].GaniPath = saved.AnimationSources[j].GaniPath;
            _animationSources[j].AssetsFilePath = saved.AnimationSources[j].AssetsFilePath;
        }

        FilePath = path;
        PackedLocation = null;
        BaseDirectory = directory;
        RememberReferenceOrigins();
        History.MarkSaved();
    }

    private static string MakeReferencePath(
        string path,
        string baseDirectory)
    {
        string fullPath = Path.GetFullPath(path);
        string fullBaseDirectory = Path.GetFullPath(baseDirectory);

        string? pathRoot = Path.GetPathRoot(fullPath);
        string? baseRoot = Path.GetPathRoot(fullBaseDirectory);

        if (!string.Equals(
                pathRoot,
                baseRoot,
                StringComparison.OrdinalIgnoreCase))
        {
            return fullPath;
        }

        return Path.GetRelativePath(
            fullBaseDirectory,
            fullPath);
    }

    private List<AnimationDefinition> _definitions;
    private List<AnimationStateMachineDefinition> _stateMachines = [];

    public IReadOnlyList<AnimationStateMachineDefinition> StateMachines => _stateMachines.AsReadOnly();

    internal AnimationStateMachineDefinition ApplyMachine(AnimationStateMachineDefinition? original, AnimationStateMachineDefinition edited,
        string description = "Edit state machine")
    {
        if (_stateMachines.Any(machine => !ReferenceEquals(machine, original) &&
            StringComparer.OrdinalIgnoreCase.Equals(machine.Key, edited.Key)))
            throw new InvalidDataException($"State machine '{edited.Key}' already exists.");

        var errors = AnimationDefinitionSerializer.Instance.ValidateDocument(new() { StateMachines = [edited] });
        if (errors.Count > 0)
            throw new InvalidDataException(string.Join(Environment.NewLine, errors));

        if (original is null)
        {
            History.Insert("Add state machine", _stateMachines, _stateMachines.Count, edited);
            return edited;
        }

        int index = _stateMachines.IndexOf(original);
        if (index < 0)
            throw new InvalidOperationException("The selected state machine has changed.");

        if (Newtonsoft.Json.Linq.JToken.DeepEquals(Newtonsoft.Json.Linq.JToken.FromObject(original),
                Newtonsoft.Json.Linq.JToken.FromObject(edited)))
            return original;

        // Retain both instances as typed history targets. Undo reports the pair in reverse
        // order, so callers can follow a replacement even when the key itself changed.
        using var replacement = History.BeginTransaction(description);
        History.Remove(description, _stateMachines, original);
        History.Insert(description, _stateMachines, index, edited);
        replacement.Commit();
        return edited;
    }

    internal bool AddMachineCycle(AnimationStateMachineDefinition machine, string cycleKey)
    {
        if (!_stateMachines.Contains(machine) || string.IsNullOrWhiteSpace(cycleKey) ||
            machine.ReferencedCycleKeys().Contains(cycleKey, StringComparer.OrdinalIgnoreCase))
            return false;

        string stem = cycleKey[(cycleKey.LastIndexOf('.') + 1)..];

        if (string.IsNullOrWhiteSpace(stem))
            stem = cycleKey;

        var names = machine.States.ToDictionary(state => state.Name, StringComparer.OrdinalIgnoreCase);
        string name = stem;

        for (int suffix = 2; names.TryGetValue(name, out var existing); suffix++)
        {
            if (existing.AnimationKey is null)
            {
                History.Execute("Assign animation to state", () => existing.AnimationKey = cycleKey, () => existing.AnimationKey = null);
                return true;
            }

            name = $"{stem} {suffix}";
        }

        History.Insert("Add state for animation", machine.States, machine.States.Count,
            new AnimationStateDefinition { Name = name, AnimationKey = cycleKey });
        return true;
    }

    internal bool RemoveMachine(AnimationStateMachineDefinition machine) =>
        (_definitions.Count > 0 || _stateMachines.Count > 1) && History.Remove("Remove state machine", _stateMachines, machine);
    private List<AnimationCycleSourceDefinition> _animationSources = [];

    /// <summary>External GANI members shared by all definitions in this file.</summary>
    public IReadOnlyList<AnimationCycleSourceDefinition> AnimationSources => _animationSources.AsReadOnly();

    /// <summary>Gets all logical definitions owned by this physical document.</summary>
    public IReadOnlyList<AnimationDefinition> Definitions => _definitions.AsReadOnly();

    /// <summary>Gets the current logical definition without reconstructing its metadata.</summary>
    public AnimationDefinition SelectedDefinition => Definition;

    /// <summary>Selects an existing member without changing the physical document's dirty state and raises <see cref="Changed"/>.</summary>
    /// <param name="definition">The member instance already owned by this document.</param>
    /// <exception cref="ArgumentException"><paramref name="definition"/> does not belong to this document.</exception>
    public void SelectDefinition(AnimationDefinition definition) => SelectDefinition(definition, EventArgs.Empty);

    internal void SelectDefinition(AnimationDefinition definition, EventArgs selection)
    {
        if (!_definitions.Contains(definition))
            throw new ArgumentException("Definition does not belong to this document.", nameof(definition));

        Definition = definition;
        Changed?.Invoke(this, selection);
    }

    /// <summary>Adds and selects a new logical definition with a unique default identity.</summary>
    /// <returns>The new member.</returns>
    public AnimationDefinition AddDefinition()
    {
        var definition = Create(BaseDirectory).Definition;
        definition.Key = UniqueDefinitionIdentity("animation");
        AddMembers([definition], "Add animation definition");
        return definition;
    }

    /// <summary>Duplicates and selects the current definition with a unique identity.</summary>
    /// <returns>The new independent member.</returns>
    public AnimationDefinition DuplicateDefinition()
    {
        var definition = AnimationDefinitionSerializer.Instance.FromJson(AnimationDefinitionSerializer.Instance.ToJson(Definition));
        definition.Source = Definition.Source;
        definition.Key = UniqueDefinitionIdentity(Definition.Key + "-copy");
        AddMembers([definition], "Duplicate animation definition");
        return definition;
    }

    internal bool CanRemoveCycle => _definitions.Count > 1 || (_definitions.Count == 1 && _stateMachines.Count > 0);

    /// <summary>Removes a member, marks the document dirty, and selects the first remaining member if necessary.</summary>
    /// <param name="definition">The member instance to remove.</param>
    /// <returns>True if removed; false if it is absent or is the document's only member.</returns>
    public bool RemoveDefinition(AnimationDefinition definition)
    {
        int index = _definitions.IndexOf(definition);

        if (!CanRemoveCycle || index < 0)
            return false;

        var selected = Definition;

        History.Execute(
            "Remove definition",
            () =>
            {
                _definitions.RemoveAt(index);

                if (ReferenceEquals(Definition, definition))
                    Definition = _definitions.FirstOrDefault() ?? new AnimationDefinition();
            },
            () =>
            {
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
    public void RenameDefinition(string identity) => RenameDefinition(Definition, identity);

    internal void RenameDefinition(AnimationDefinition member, string identity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identity);

        if (!_definitions.Contains(member))
            throw new InvalidDataException("The animation is no longer in this document.");

        string previous = member.Key;

        if (identity == previous)
            return;

        var comparer = StringComparer.OrdinalIgnoreCase;

        if (_definitions.Any(other => other != member && other.Key == identity))
            throw new InvalidDataException($"Duplicate definition identity '{identity}'.");

        // Only move references that uniquely identified this local cycle before the rename.
        bool unique = !_definitions.Any(other => other != member && comparer.Equals(other.Key, previous)) &&
            !_animationSources.Any(source => comparer.Equals(source.AnimationKey, previous));

        if (unique && _stateMachines.Any(machine => machine.ReferencedCycleKeys().Contains(previous, comparer)) &&
            (_definitions.Any(other => other != member && comparer.Equals(other.Key, identity)) ||
             _animationSources.Any(source => comparer.Equals(source.AnimationKey, identity))))
            throw new InvalidDataException("A machine uses this animation. Choose a key that uniquely identifies it in this GANI.");

        using var edit = History.BeginTransaction("Rename animation definition");
        History.Set("Rename animation definition", () => member.Key, value => member.Key = value, identity);

        if (unique)
        {
            foreach (var machine in _stateMachines)
            {
                foreach (var state in machine.States.Where(state => comparer.Equals(state.AnimationKey, previous)))
                    History.Set("Rename state cycle", () => state.AnimationKey, value => state.AnimationKey = value, identity);

                foreach (var edge in machine.Transitions)
                {
                    for (int i = 0; i < edge.AnimationKeys.Count; i++)
                    {
                        int index = i;

                        if (comparer.Equals(edge.AnimationKeys[index], previous))
                            History.Set("Rename transition clip", () => edge.AnimationKeys[index], value => edge.AnimationKeys[index] = value, identity);
                    }
                }
            }
        }

        edit.Commit();
    }

    /// <summary>Imports selected GANI members as independent copies, rebasing dependencies without copying resources.</summary>
    /// <param name="path">A same-format source file; legacy singletons are supported.</param>
    /// <param name="select">Selects zero-based source indices. Omit to import all; return null or an empty list to cancel.</param>
    /// <returns>The number imported in source order; zero leaves the document unchanged.</returns>
    /// <remarks>Conflicting logical identities receive unique suffixes. The first imported member becomes selected and the document is marked dirty.</remarks>
    /// <exception cref="ArgumentException">The file extension is not .gani, or selection contains duplicate or out-of-range indices.</exception>
    public int ImportDefinitions(
        string path,
        Func<IReadOnlyList<AnimationDefinition>, IReadOnlyList<int>?>? select = null)
    {
        path = Path.GetFullPath(path);

        if (!string.Equals(Path.GetExtension(path), ".gani", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a .gani definition document.", nameof(path));

        var sourceDirectory = Path.GetDirectoryName(path)!;
        string? Rebase(string? value) => DefinitionImport.Rebase(value, sourceDirectory, BaseDirectory);

        var imported = DefinitionImport.Prepare(
            path,
            Definitions,
            AnimationDefinitionSerializer.Instance.LoadAll,
            select,
            member =>
            {
                var clone = AnimationDefinitionSerializer.Instance.FromJson(AnimationDefinitionSerializer.Instance.ToJson(member));

                foreach (var source in clone.TilesheetSources ?? [])
                {
                    source.GtsPath = Rebase(source.GtsPath);
                    source.AssetsFilePath = Rebase(source.AssetsFilePath);
                }

                return clone;
            },
            member => member.Key,
            (member, identity) => member.Key = identity,
            "animation");

        if (imported.Count == 0)
            return 0;

        AddMembers(imported, "Import animation definitions");
        return imported.Count;
    }

    private string UniqueDefinitionIdentity(string basis)
    {
        var candidate = basis;

        for (int i = 2; _definitions.Any(member => member.Key == candidate); i++)
            candidate = basis + "-" + i;

        return candidate;
    }
}
