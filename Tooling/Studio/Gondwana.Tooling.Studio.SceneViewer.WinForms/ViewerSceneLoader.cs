using Gondwana.Assets;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Studio.SceneViewer.WinForms;

/// <summary>Resolves local and authored dependencies, then delegates materialization to the runtime.</summary>
internal sealed class ViewerSceneLoader
{
    private sealed record TilesheetSource(
        string Name,
        string Directory,
        string? Path,
        string? Entry,
        LoadedAnimation? Animation = null);

    private readonly List<TilesheetSource> _sheetSources = [];
    private readonly Dictionary<string, ViewerContentCatalog.Source> _tilesheets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AssetsFile> _archives = new(StringComparer.OrdinalIgnoreCase);

    private sealed record LoadedAnimation(ViewerContentCatalog.Source Source, AnimationDefinition Definition);

    private readonly Dictionary<string, LoadedAnimation> _animations = new(StringComparer.OrdinalIgnoreCase);
    private sealed record LoadedMachine(ViewerContentCatalog.Source Source, AnimationStateMachineDefinition Definition)
    {
        internal HashSet<ViewerContentCatalog.SpriteDocument> Templates { get; } = [];
    }

    private readonly Dictionary<string, LoadedMachine> _machines = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<ViewerContentCatalog.Source, AnimationDefinitionDocument> _documents = [];
    private readonly Dictionary<string, Cycle> _cycles = new(StringComparer.OrdinalIgnoreCase);
    private ViewerContentCatalog _catalog = null!;

    /// <summary>Loads a scene member and resolves its explicitly identified dependencies.</summary>
    /// <param name="path">The physical scene document path.</param>
    /// <param name="sceneId">The logical scene identity, or null for singleton compatibility.</param>
    /// <param name="contentRoot">Optional original directory for neighboring GTS/GANI/GSPR discovery.</param>
    /// <returns>The materialized scene.</returns>
    internal Scene Load(string path, string? sceneId = null, string? contentRoot = null)
    {
        var definition = SceneDefinitionSerializer.Instance.Load(path, sceneId);
        Validate(SceneDefinitionValidator.Validate(definition), "GSCN");
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        _catalog = new ViewerContentCatalog(contentRoot ?? directory, Archive);

        foreach (var source in definition.TilesheetSources)
        {
            bool packed = source.Kind == SceneTilesheetSourceKind.PackedDefinitionFile;
            _sheetSources.Add(new(
                source.Tilesheet,
                directory,
                packed ? source.AssetsFilePath : source.GtsPath,
                packed ? source.AssetEntryName : null));
        }

        foreach (var source in definition.AnimationSources)
        {
            var description = source.GaniPath ?? $"{source.AssetsFilePath} :: {source.AssetEntryName}";

            try
            {
                bool packed = source.Kind == SceneAnimationSourceKind.PackedDefinitionFile;
                var selected = source.IsStateMachine ? _catalog.Machine(source.AnimationKey) : _catalog.Animation(source.AnimationKey);
                selected ??= new(Resolve(packed ? source.AssetsFilePath : source.GaniPath, directory),
                    packed ? source.AssetEntryName : null);
                description = selected.ToString();

                if (source.IsStateMachine)
                    LoadMachine(source.AnimationKey, selected);
                else
                    LoadAnimation(source.AnimationKey, selected);
            }
            catch (Exception ex)
            {
                throw new InvalidDataException(
                    $"Animation source '{source.AnimationKey}' could not be loaded: {description}\n{ex.Message}",
                    ex);
            }
        }

        var placements = definition.Layers.SelectMany(layer => layer.Sprites).ToList();
        var templates = new Dictionary<string, ViewerContentCatalog.SpriteDocument>(StringComparer.OrdinalIgnoreCase);

        foreach (var key in placements.Select(placement => placement.TemplateKey).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var authored = definition.SpriteSources.SingleOrDefault(source =>
                string.Equals(source.TemplateKey, key, StringComparison.OrdinalIgnoreCase));

            ViewerContentCatalog.Source? source;

            if (authored is not null)
            {
                var address = AuthoringResourceResolver.SceneSpriteSource(authored, directory).Location;
                source = new ViewerContentCatalog.Source(address.Path, address.AssetEntryName);
            }
            else
                source = _catalog.Template(key);

            if (source is null)
                throw new InvalidDataException($"Scene '{definition.ID}' has no GSPR source for template '{key}'.");

            var member = source.Packed
                ? SpriteDefinitionSerializer.Instance.Load(Archive(source.Path), source.Entry!, key)
                : SpriteDefinitionSerializer.Instance.Load(source.Path, key);
            var document = new ViewerContentCatalog.SpriteDocument(source, member);

            if (member.Frame is { } frame)
                CollectSpriteTilesheet(document, frame.Tilesheet);

            if (member.AnimationKey is { } animation)
                LoadSpriteAnimation(document, animation);

            if (member.AnimationStateMachineKey is { } machineKey)
                LoadSpriteMachine(machineKey, document);

            templates.Add(key, document);
        }

        var tiles = definition.Layers.SelectMany(layer => layer.Tiles).ToList();
        var animations = tiles.Select(tile => tile.AnimationKey).Concat(placements.Select(placement =>
            placement.Overrides?.AnimationKey));

        foreach (var key in animations.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!_animations.ContainsKey(key))
                LoadAnimation(key, _catalog.Animation(key) ?? throw new InvalidDataException($"No GANI source for '{key}'."));
        }

        foreach (var placement in placements)
            if (placement.Overrides?.AnimationStateMachineKey is { } machineKey)
                LoadSpriteMachine(machineKey, templates[placement.TemplateKey!]);

        // Every scene and template declaration is now available, independent of source order.
        foreach (var machine in _machines.Values)
            LoadMachineCycles(machine);

        // Collect every used source before resolving names. An explicit packed address
        // can disambiguate a fallback from an earlier placement or animation.
        foreach (var source in _sheetSources.OrderByDescending(source => source.Entry is not null))
            LoadTilesheet(source);

        var sheets = tiles.Select(tile => tile.Frame?.Tilesheet)
            .Concat(placements.Select(placement => placement.Overrides?.Frame?.Tilesheet))
            .Concat(templates.Values.Select(template => template.Definition.Frame?.Tilesheet))
            .Concat(_animations.Values.SelectMany(loaded => loaded.Definition.Frames.Select(frame => frame.Tilesheet)));

        foreach (var name in sheets.OfType<string>().Distinct(StringComparer.Ordinal))
            if (!_tilesheets.ContainsKey(name))
                LoadTilesheet(new(name, directory, null, null));

        RegisterCycles();
        var registered = SpriteDefinitionSerializer.Instance.ToAllTemplates(new() { Definitions = templates.Values.Select(template => template.Definition).ToList() });

        try
        {
            return SceneDefinitionSerializer.Instance.ToScene(definition);
        }
        catch
        {
            foreach (var template in registered)
                SpriteManager.Instance.RemoveTemplate(template);

            throw;
        }
    }

    private void LoadSpriteAnimation(ViewerContentCatalog.SpriteDocument document, string key)
    {
        var authored = document.Definition.AnimationSources.SingleOrDefault(source => !source.IsStateMachine &&
            string.Equals(source.AnimationKey, key, StringComparison.OrdinalIgnoreCase));

        var selected = _catalog.Animation(key);

        if (selected is null && authored is not null)
            selected = SpriteAnimationSource(authored, document.Source);

        if (selected is null && _animations.TryGetValue(key, out var loaded))
            selected = loaded.Source;

        if (selected is null)
            throw new InvalidDataException($"GSPR source '{document.Source}' has no GANI source for '{key}'.");

        var animation = LoadAnimation(key, selected);

        foreach (string name in animation.Frames.Select(frame => frame.Tilesheet).Distinct(StringComparer.Ordinal))
            if (!animation.TilesheetSources.Any(source => source.Tilesheet == name))
                CollectSpriteTilesheet(document, name);
    }

    private static ViewerContentCatalog.Source SpriteAnimationSource(SpriteAnimationSourceDefinition authored,
        ViewerContentCatalog.Source owner)
    {
        bool packed = authored.Kind == SpriteAnimationSourceKind.PackedDefinitionFile;
        return new(Resolve(packed ? authored.AssetsFilePath : authored.GaniPath, Path.GetDirectoryName(owner.Path)!),
            packed ? authored.AssetEntryName : null);
    }

    private ViewerContentCatalog.Source MachineCycleSource(string clip, ViewerContentCatalog.Source owner,
        LoadedMachine machine)
    {
        if (_catalog.Animation(clip) is { } local)
            return local;

        var document = ReadGani(owner);
        if (document.Definitions.Any(cycle => StringComparer.OrdinalIgnoreCase.Equals(cycle.Key, clip)))
            return owner;

        var authored = document.AnimationSources.SingleOrDefault(item =>
            StringComparer.OrdinalIgnoreCase.Equals(item.AnimationKey, clip));
        if (authored is not null)
        {
            var source = AuthoringResourceResolver.AnimationSource(authored, Path.GetDirectoryName(owner.Path)!);
            return new(source.Path, source.EntryName);
        }

        var sources = machine.Templates.SelectMany(template => template.Definition.AnimationSources
            .Where(item => !item.IsStateMachine && StringComparer.OrdinalIgnoreCase.Equals(item.AnimationKey, clip))
            .Select(item => SpriteAnimationSource(item, template.Source))).Distinct().ToArray();

        if (sources.Length > 1)
            throw new InvalidDataException($"Conflicting template sources for animation '{clip}': {string.Join(", ", sources.AsEnumerable())}.");

        return sources.FirstOrDefault() ?? (_animations.TryGetValue(clip, out var loaded) ? loaded.Source :
            throw new InvalidDataException($"No GANI cycle source for '{clip}' referenced by {owner}."));
    }

    private void LoadSpriteMachine(string key, ViewerContentCatalog.SpriteDocument template)
    {
        var source = _catalog.Machine(key);
        if (source is null)
        {
            var authored = template.Definition.AnimationSources.SingleOrDefault(item =>
                item.IsStateMachine && StringComparer.OrdinalIgnoreCase.Equals(item.AnimationKey, key));
            source = authored is not null ? SpriteAnimationSource(authored, template.Source) :
                _machines.TryGetValue(key, out var loaded) ? loaded.Source :
                throw new InvalidDataException($"No GANI state machine source for '{key}'.");
        }

        LoadMachine(key, source).Templates.Add(template);
    }

    private AnimationDefinitionDocument ReadGani(ViewerContentCatalog.Source source)
    {
        if (!_documents.TryGetValue(source, out var document))
        {
            document = source.Packed
                ? AnimationDefinitionSerializer.Instance.LoadDocument(Archive(source.Path), source.Entry!)
                : AnimationDefinitionSerializer.Instance.LoadDocument(source.Path);
            _documents.Add(source, document);
        }

        return document;
    }

    private LoadedMachine LoadMachine(string key, ViewerContentCatalog.Source source)
    {
        if (_machines.TryGetValue(key, out var existing))
        {
            if (existing.Source != source)
                throw new InvalidDataException($"Conflicting sources for state machine '{key}': {existing.Source} and {source}.");
            return existing;
        }

        var definition = ReadGani(source).StateMachines.SingleOrDefault(item => StringComparer.OrdinalIgnoreCase.Equals(item.Key, key))
            ?? throw new InvalidDataException($"No state machine '{key}' in {source}.");
        var machine = new LoadedMachine(source, definition);
        _machines.Add(key, machine);
        return machine;
    }

    private void LoadMachineCycles(LoadedMachine machine)
    {
        foreach (var clip in machine.Definition.ReferencedCycleKeys().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var owner = MachineCycleSource(clip, machine.Source, machine);
            var cycle = LoadAnimation(clip, owner);

            foreach (var name in cycle.Frames.Select(frame => frame.Tilesheet).Distinct(StringComparer.Ordinal))
            {
                if (cycle.TilesheetSources.Any(sheet => sheet.Tilesheet == name))
                    continue;
                foreach (var template in machine.Templates.Where(template => template.Definition.TilesheetSources.Any(sheet => sheet.Tilesheet == name)))
                    CollectSpriteTilesheet(template, name);
            }
        }
    }

    private AnimationDefinition LoadAnimation(string key, ViewerContentCatalog.Source source)
    {
        if (_animations.TryGetValue(key, out var previous))
        {
            if (previous.Source != source)
                throw new InvalidDataException(
                    $"Conflicting sources for animation '{key}':\n{previous.Source}\n{source}");

            return previous.Definition;
        }

        var animation = ReadGani(source).Definitions.SingleOrDefault(cycle => StringComparer.OrdinalIgnoreCase.Equals(cycle.Key, key))
            ?? throw new InvalidDataException($"No animation cycle '{key}' in {source}.");
        Validate(AnimationDefinitionValidator.Validate(animation), "GANI");

        var loaded = new LoadedAnimation(source, animation);

        foreach (var sheet in animation.TilesheetSources)
        {
            bool packed = sheet.Kind == AnimationTilesheetSourceKind.PackedDefinitionFile;
            _sheetSources.Add(new(
                sheet.Tilesheet,
                Path.GetDirectoryName(source.Path)!,
                packed ? sheet.AssetsFilePath : sheet.GtsPath,
                packed ? sheet.AssetEntryName : null,
                loaded));
        }

        _animations.Add(animation.Key, loaded);
        return animation;
    }

    private void CollectSpriteTilesheet(ViewerContentCatalog.SpriteDocument document, string name)
    {
        var source = document.Definition.TilesheetSources.SingleOrDefault(source => source.Tilesheet == name);

        if (source is null)
            return;

        bool packed = source.Kind == SpriteTilesheetSourceKind.PackedDefinitionFile;
        _sheetSources.Add(new(
            name,
            Path.GetDirectoryName(document.Source.Path)!,
            packed ? source.AssetsFilePath : source.GtsPath,
            packed ? source.AssetEntryName : null));
    }

    private void RegisterCycles()
    {
        var definitions = _animations.Values.Select(loaded => loaded.Definition).ToList();

        foreach (var cycle in AnimationDefinitionSerializer.Instance.ToAllCycles(
                     new AnimationDefinitionDocument { Definitions = definitions, StateMachines = _machines.Values.Select(item => item.Definition).ToList() }))
            _cycles.Add(cycle.CycleKey, cycle);
    }

    private void LoadTilesheet(TilesheetSource request)
    {
        var name = request.Name;
        var description = request.Entry is null ? request.Path : $"{request.Path} :: {request.Entry}";

        try
        {
            _tilesheets.TryGetValue(name, out var previous);

            ViewerContentCatalog.Source AuthoredSource()
            {
                if (string.IsNullOrWhiteSpace(request.Path))
                    throw new InvalidDataException(
                        $"No local GTS or explicit authored source exists for tilesheet '{name}'.");

                return new(Resolve(request.Path, request.Directory), request.Entry);
            }

            // Resolve authored paths only for a packed tie or when discovery has no match.
            // A stale loose path may reuse a previous choice, but cannot override it.
            var selected = _catalog.Tilesheet(name, () => request.Entry is null ? previous : AuthoredSource())
                ?? AuthoredSource();
            description = selected.ToString();

            if (previous is not null)
            {
                if (previous != selected)
                    throw new InvalidDataException(
                        $"Conflicting sources for tilesheet '{name}':\n{previous}\n{selected}");

                return;
            }

            var (location, entry) = selected;
            bool packed = selected.Packed;
            TilesheetDefinition definition;

            if (packed)
            {
                using var stream = Archive(location).Get(AssetTypes.TilesheetDefinition, entry!)
                                   ?? throw new FileNotFoundException(
                                       $"GTS entry '{entry}' was not found in '{location}'.");

                definition = TilesheetDefinitionSerializer.Instance.Load(Archive(location), entry!, name);
            }
            else
            {
                definition = TilesheetDefinitionSerializer.Instance.Load(location, name);
            }

            Validate(TilesheetDefinitionValidator.Validate(definition), "GTS");

            if (!string.Equals(definition.Name, name, StringComparison.Ordinal))
                throw new InvalidDataException($"Expected tilesheet '{name}', found '{definition.Name}'.");

            var sheet = packed
                ? TilesheetRegistry.Instance.LoadFromDefinitionAsset(Archive(location), entry!, name)
                : TilesheetRegistry.Instance.LoadFromDefinition(definition, Path.GetDirectoryName(location));

            Validate(
                TilesheetDefinitionValidator.Validate(definition, sheet.SkBitmap.Width, sheet.SkBitmap.Height),
                "GTS");

            _tilesheets.Add(name, selected);
        }
        catch (Exception ex)
        {
            var message = $"Tilesheet source '{name}' could not be loaded: {description}\n{ex.Message}";

            if (request.Animation is { } animation)
                message = $"Animation source '{animation.Definition.Key}' could not be loaded: {animation.Source}\n{message}";

            throw new InvalidDataException(message, ex);
        }
    }

    private AssetsFile Archive(string path)
    {
        if (_archives.TryGetValue(path, out var archive))
            return archive;

        // Never use LoadOrCreate on a missing authored dependency.
        if (!File.Exists(path))
            throw new FileNotFoundException($"Assets file not found: {path}", path);

        archive = AssetManager.Instance.GetAll().FirstOrDefault(file =>
                      string.Equals(file.SourcePath, path, StringComparison.OrdinalIgnoreCase))
                  ?? AssetsFile.LoadOrCreate(path);

        _archives.Add(path, archive);
        return archive;
    }

    private static string Resolve(string? path, string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Path.GetFullPath(path, directory);
    }

    private static void Validate(IReadOnlyList<string> errors, string format)
    {
        if (errors.Count > 0)
            throw new InvalidDataException($"{format} validation failed:\n" + string.Join("\n", errors));
    }
}
