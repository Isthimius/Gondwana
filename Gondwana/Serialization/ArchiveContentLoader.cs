using Gondwana.Assets;
using Gondwana.Audio;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes;
using Gondwana.Scenes.GSCN;
using Gondwana.Video.GVID;

namespace Gondwana.Serialization;

/// <summary>Coordinates one synchronous load. Each member retains its original entry and load stamp.</summary>
internal sealed class ArchiveContentLoader(EngineSerializers serializers, AssetsFile archive, bool trackProvenance)
{
    private readonly TilesheetDefinitionDocument _sheets = new();
    private readonly AnimationDefinitionDocument _animations = new();
    private readonly SpriteDefinitionDocument _templates = new();
    private readonly SceneDefinitionDocument _scenes = new();
    private readonly AudioDefinitionDocument _audio = new();
    private readonly VideoDefinitionDocument _videos = new();

    internal LoadedContent Load()
    {
        // Sorting stabilizes diagnostics and result order. Dependency order is independent
        // of entry names, including references between separate GANI documents.
        foreach (var entry in archive.GetAllEntries().OrderBy(item => item.AssetName, StringComparer.Ordinal))
        {
            try
            {
                ReadEntry(entry.AssetType, entry.AssetName);
            }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentException or IOException)
            {
                throw new InvalidDataException($"Cannot read '{entry.AssetName}': {ex.Message}", ex);
            }
        }

        CheckDependencies();
        return Materialize();
    }

    private void ReadEntry(AssetTypes type, string name)
    {
        switch (type)
        {
            case AssetTypes.TilesheetDefinition:
                _sheets.Definitions.AddRange(serializers.Tilesheets.LoadDocumentCore(archive, name, trackProvenance).Definitions);
                break;
            case AssetTypes.AnimationDefinition:
                var document = AnimationDefinitionSerializer.LoadDocumentCore(archive, name, runtimeOnly: true, trackProvenance);
                _animations.Definitions.AddRange(document.Definitions);
                _animations.StateMachines.AddRange(document.StateMachines);
                break;
            case AssetTypes.SpriteDefinition:
                _templates.Definitions.AddRange(SpriteDefinitionSerializer.LoadDocumentCore(archive, name, runtimeOnly: true, trackProvenance).Definitions);
                break;
            case AssetTypes.SceneDefinition:
                _scenes.Definitions.AddRange(SceneDefinitionSerializer.LoadDocumentCore(archive, name, runtimeOnly: true, trackProvenance).Definitions);
                break;
            case AssetTypes.AudioDefinition:
                _audio.Definitions.AddRange(serializers.Audio.LoadDocumentCore(archive, name, trackProvenance).Definitions);
                break;
            case AssetTypes.VideoDefinition:
                _videos.Definitions.AddRange(serializers.Video.LoadDocument(archive, name).Definitions);
                break;
        }
    }

    private void CheckDependencies()
    {
        // Match the individual managers' key comparers. Some single-document APIs
        // allow replacement, so check for collisions before any manager is changed.
        var sheets = TilesheetRegistry.Instance.Names.ToHashSet(StringComparer.Ordinal);

        foreach (var sheet in _sheets.Definitions)
            RequireNew(sheets.Add(sheet.Name), "tilesheet", sheet.Name);

        DefinitionDocumentJson.Check(_animations.Definitions, cycle => cycle.Key, identityComparer: StringComparer.OrdinalIgnoreCase);
        DefinitionDocumentJson.Check(_animations.StateMachines, machine => machine.Key, identityComparer: StringComparer.OrdinalIgnoreCase);
        DefinitionDocumentJson.Check(_templates.Definitions, template => template.Key, identityComparer: StringComparer.OrdinalIgnoreCase);
        DefinitionDocumentJson.Check(_scenes.Definitions, scene => scene.ID);
        var animations = AnimationManager.Instance;

        foreach (var cycle in _animations.Definitions)
            RequireNew(!animations.TryGetRegisteredCycle(cycle.Key, out _), "cycle", cycle.Key);

        foreach (var machine in _animations.StateMachines)
            RequireNew(animations.FindStateMachine(machine.Key) is null, "state machine", machine.Key);

        foreach (var template in _templates.Definitions)
            RequireNew(SpriteManager.Instance.GetTemplate(template.Key) is null, "sprite template", template.Key);

        foreach (var scene in _scenes.Definitions)
        {
            RequireNew(SceneManager.Instance.Get(scene.ID) is null, "scene", scene.ID);

            foreach (var layer in scene.Layers)
            {
                foreach (var tile in layer.Tiles)
                {
                    if (tile?.Frame is { } frame && !sheets.Contains(frame.Tilesheet))
                    {
                        // Authoring hints can explain a missing sheet but are never opened as runtime inputs.
                        var hint = scene.TilesheetSources.FirstOrDefault(source => source?.Tilesheet == frame.Tilesheet);
                        var entry = scene.Source.AssetEntryName ?? scene.ID;
                        var sourceName = hint?.GtsPath ?? hint?.AssetEntryName;
                        var advice = string.IsNullOrWhiteSpace(sourceName) ? "a GTS defining this sheet" : $"'{sourceName}'";
                        throw new InvalidDataException(
                            $"GSCN '{entry}' (scene '{scene.ID}') references missing tilesheet '{frame.Tilesheet}'. " +
                            $"Pack {advice} in the archive or register the sheet before LoadAll.");
                    }
                }
            }
        }

        var errors = serializers.Audio.ValidateDocument(_audio).Concat(serializers.Video.ValidateDocument(_videos)).ToArray();

        if (errors.Length != 0)
            throw new InvalidDataException(string.Join(Environment.NewLine, errors));

        var keys = AudioResourceManager.Instance.GetAllKeys().ToHashSet(StringComparer.Ordinal);

        foreach (var resource in _audio.Definitions.SelectMany(group => group.Resources))
            RequireNew(keys.Add(resource.Key), "audio resource", resource.Key);
    }

    private static void RequireNew(bool available, string kind, string key)
    {
        if (!available)
            throw new InvalidDataException($"Duplicate or already registered {kind} '{key}'.");
    }

    private LoadedContent Materialize()
    {
        var animations = AnimationManager.Instance;
        AssetsFile[] openedArchives = [];
        AnimationStateMachine[] machines = [];
        IReadOnlyList<Tilesheet> sheets = [];
        IReadOnlyList<Cycle> cycles = [];
        IReadOnlyList<SpriteTemplate> templates = [];
        IReadOnlyList<Scene> scenes = [];

        try
        {
            var directory = string.IsNullOrWhiteSpace(archive.SourcePath) ? null : Path.GetDirectoryName(Path.GetFullPath(archive.SourcePath));
            // The GTS factory can open another GAF for a required image. Track
            // only archives added during this stage, including a failed read.
            var archives = AssetManager.Instance.GetAll();
            int priorCount = archives.Count;

            try
            {
                sheets = TilesheetRegistry.Instance.LoadAllDefinitions(_sheets, directory, archive, trackProvenance);
            }
            finally
            {
                openedArchives = archives.Skip(priorCount).ToArray();
            }

            // ToAllCycles publishes all cycles before resolving any state machine.
            cycles = serializers.Animations.ToAllCycles(_animations, trackProvenance);
            machines = _animations.StateMachines.Select(machine => animations.GetStateMachine(machine.Key)).ToArray();
            templates = serializers.Sprites.ToAllTemplates(_templates, trackProvenance);
            scenes = serializers.Scenes.ToAllScenes(_scenes, trackProvenance);
            var byId = scenes.ToDictionary(scene => scene.ID, StringComparer.Ordinal);

            // Audio has its own transactional loader. Run it last so no later
            // materialization can invalidate a successful backend registration.
            IReadOnlyList<AudioResource> audio = [];

            if (_audio.Definitions.Count != 0 && AudioResourceManager.Instance.IsBackendConfigured)
                audio = serializers.Audio.LoadDocumentIntoManager(_audio, overwriteExisting: false, trackProvenance, archive)
                    .SelectMany(group => group).ToArray();

            return new LoadedContent
            {
                OpenedArchives = openedArchives,
                Scenes = byId,
                Tilesheets = sheets,
                Cycles = cycles,
                StateMachines = machines,
                SpriteTemplates = templates,
                AudioDefinitions = _audio.Definitions,
                AudioResources = audio,
                Videos = _videos.Definitions,
                BaseDirectory = directory
            };
        }
        catch (Exception failure)
        {
            try
            {
                SceneDefinitionSerializer.RollbackScenes(scenes, failure);
            }
            finally
            {
                foreach (var template in templates)
                    SpriteManager.Instance.RemoveTemplate(template);

                foreach (var machine in machines)
                    animations.UnregisterStateMachine(machine);

                foreach (var cycle in cycles)
                    animations.RollbackRegistration(cycle, previous: null);

                foreach (var sheet in sheets)
                    TilesheetRegistry.Instance.Remove(sheet.Name, sheet, dispose: true);

                foreach (var opened in openedArchives)
                    opened.Dispose();
            }

            throw;
        }
    }
}
