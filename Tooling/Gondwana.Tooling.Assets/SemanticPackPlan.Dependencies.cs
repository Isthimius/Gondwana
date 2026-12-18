using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Video.GVID;

namespace Gondwana.Tooling.Assets;

internal sealed partial class SemanticPackPlan
{
    private void Analyze(Entry owner)
    {
        if (owner.Document is null)
            return;

        string PackedPath(AssetLocation location) => Path.GetRelativePath(
            Path.GetDirectoryName(owner.Location.Path)!,
            location.Path);

        if (owner.Document.SharedAnimationSources is { } shared)
        {
            _referenceMember = "(document)";
            var label = $"{owner.Location} :: GANI document";
            Sources(
                owner,
                label,
                AssetTypes.AnimationDefinition,
                owner.Document.ExternalMachineCycles(),
                shared,
                source => source.AnimationKey,
                source => Physical(
                    owner,
                    AssetTypes.AnimationDefinition,
                    source.GaniPath,
                    source.AssetsFilePath,
                    source.AssetEntryName,
                    (int)source.Kind,
                    label + " :: Animation '" + source.AnimationKey + "'"),
                (key, location) => location.AssetEntryName is null
                    ? AnimationCycleSourceDefinition.Loose(key, location.Path)
                    : AnimationCycleSourceDefinition.Packed(
                        key, PackedPath(location), location.AssetEntryName));
        }

        foreach (var (identity, member) in owner.Document.Members())
        {
            _referenceMember = identity;
            _cancellation.ThrowIfCancellationRequested();
            var label = $"{owner.Location} :: member '{identity}'";

            try
            {
                switch (member)
                {
                    case TilesheetDefinition sheet:
                        {
                            var image = sheet.Image ?? throw new InvalidDataException($"{label}: missing Image.");

                            var source = Physical(
                                owner,
                                AssetTypes.Image,
                                image.FilePath,
                                image.AssetsFilePath,
                                image.AssetEntryName,
                                null,
                                label + " :: Image");

                            if (Resolve(source, null, label + " :: Image") is { } target)
                                Map(owner, source, target.Destination);

                            break;
                        }
                    case VideoDefinition video:
                        for (int resourceIndex = 0; resourceIndex < video.Resources.Count; resourceIndex++)
                        {
                            var resource = video.Resources[resourceIndex];

                            if (resource.SourceKind == VideoResourceSourceKind.Uri)
                            {
                                _importPreview?.Add($"External URI (unchanged): {resource.SourceUri}");

                                _externalReference?.Invoke(
                                    identity,
                                    resource.SourceUri ?? "",
                                    $"Resources[{resourceIndex}].SourceUri");

                                continue;
                            }

                            var resourceLabel = label + $" :: Resources[{resourceIndex}] video '{resource.Key}'";

                            bool isPacked = resource.SourceKind == VideoResourceSourceKind.PackedAsset;
                            var source = Physical(
                                owner,
                                AssetTypes.Video,
                                isPacked ? null : resource.FilePath,
                                isPacked ? resource.AssetsFilePath : null,
                                isPacked ? resource.AssetEntryName : null,
                                (int)resource.SourceKind,
                                resourceLabel);

                            if (Resolve(source, null, resourceLabel) is { } target)
                                Map(owner, source, target.Destination);
                        }

                        break;
                    case AudioDefinition audio:
                        for (int resourceIndex = 0; resourceIndex < audio.Resources.Count; resourceIndex++)
                        {
                            var resource = audio.Resources[resourceIndex];

                            if (resource.SourceKind == AudioResourceSourceKind.Uri)
                            {
                                _importPreview?.Add($"External URI (unchanged): {resource.SourceUri}");

                                _externalReference?.Invoke(
                                    identity,
                                    resource.SourceUri?.ToString() ?? "",
                                    $"Resources[{resourceIndex}].SourceUri");

                                continue;
                            }

                            var resourceLabel = label + $" :: Resources[{resourceIndex}] audio '{resource.Key}'";

                            var source = Physical(
                                owner,
                                AssetTypes.Audio,
                                resource.FilePath,
                                resource.AssetsFilePath,
                                resource.AssetEntryName,
                                (int)resource.SourceKind,
                                resourceLabel);

                            if (Resolve(source, null, resourceLabel) is { } target)
                                Map(owner, source, target.Destination);
                        }

                        break;
                    case AnimationDefinition animation:
                        Sources(
                            owner,
                            label,
                            AssetTypes.TilesheetDefinition,
                            animation.Frames.Select(frame => frame.Tilesheet),
                            animation.TilesheetSources,
                            source => source.Tilesheet,
                            source => Physical(
                                owner,
                                AssetTypes.TilesheetDefinition,
                                source.GtsPath,
                                source.AssetsFilePath,
                                source.AssetEntryName,
                                (int)source.Kind,
                                label + " :: Tilesheet '" + source.Tilesheet + "'"),
                            (key, location) => location.AssetEntryName is null
                                ? AnimationTilesheetSourceDefinition.Loose(key, location.Path)
                                : AnimationTilesheetSourceDefinition.Packed(
                                    key,
                                    PackedPath(location),
                                    location.AssetEntryName));

                        break;
                    case SceneDefinition scene:
                        {
                            var tiles = scene.Layers.SelectMany(layer => layer.Tiles).ToArray();
                            var placements = scene.Layers.SelectMany(layer => layer.Sprites).ToArray();

                            Sources(
                                owner,
                                label,
                                AssetTypes.TilesheetDefinition,
                                tiles.Select(tile => tile.Frame?.Tilesheet).Concat(placements.Select(sprite =>
                                    sprite.Overrides?.Frame?.Tilesheet)),
                                scene.TilesheetSources,
                                source => source.Tilesheet,
                                source => Physical(
                                    owner,
                                    AssetTypes.TilesheetDefinition,
                                    source.GtsPath,
                                    source.AssetsFilePath,
                                    source.AssetEntryName,
                                    (int)source.Kind,
                                    label + " :: Tilesheet '" + source.Tilesheet + "'"),
                                (key, location) => location.AssetEntryName is null
                                    ? SceneTilesheetSourceDefinition.Loose(key, location.Path)
                                    : SceneTilesheetSourceDefinition.Packed(
                                        key,
                                        PackedPath(location),
                                        location.AssetEntryName));

                            Sources(
                                owner,
                                label,
                                AssetTypes.AnimationDefinition,
                                tiles.Select(tile => tile.AnimationKey).Concat(placements.Select(sprite =>
                                    sprite.Overrides?.AnimationKey)),
                                scene.AnimationSources,
                                source => source.AnimationKey,
                                source => Physical(
                                    owner,
                                    AssetTypes.AnimationDefinition,
                                    source.GaniPath,
                                    source.AssetsFilePath,
                                    source.AssetEntryName,
                                    (int)source.Kind,
                                    label + " :: Animation '" + source.AnimationKey + "'"),
                                (key, location) => location.AssetEntryName is null
                                    ? SceneAnimationSourceDefinition.Loose(key, location.Path)
                                    : SceneAnimationSourceDefinition.Packed(
                                        key,
                                        PackedPath(location),
                                        location.AssetEntryName),
                                placements.Select(sprite => sprite.Overrides?.AnimationStateMachineKey));

                            Sources(
                                owner,
                                label,
                                AssetTypes.SpriteDefinition,
                                placements.Select(sprite => sprite.TemplateKey),
                                scene.SpriteSources,
                                source => source.TemplateKey,
                                source => Physical(
                                    owner,
                                    AssetTypes.SpriteDefinition,
                                    source.GsprPath,
                                    source.AssetsFilePath,
                                    source.AssetEntryName,
                                    (int)source.Kind,
                                    label + " :: Sprite template '" + source.TemplateKey + "'"),
                                (key, location) => location.AssetEntryName is null
                                    ? SceneSpriteSourceDefinition.Loose(key, location.Path)
                                    : SceneSpriteSourceDefinition.Packed(
                                        key,
                                        PackedPath(location),
                                        location.AssetEntryName));

                            break;
                        }
                    case SpriteDefinition sprites:
                        {
                            Sources(
                                owner,
                                label,
                                AssetTypes.TilesheetDefinition,
                                [sprites.Frame?.Tilesheet],
                                sprites.TilesheetSources,
                                source => source.Tilesheet,
                                source => Physical(
                                    owner,
                                    AssetTypes.TilesheetDefinition,
                                    source.GtsPath,
                                    source.AssetsFilePath,
                                    source.AssetEntryName,
                                    (int)source.Kind,
                                    label + " :: Tilesheet '" + source.Tilesheet + "'"),
                                (key, location) => location.AssetEntryName is null
                                    ? SpriteTilesheetSourceDefinition.Loose(key, location.Path)
                                    : SpriteTilesheetSourceDefinition.Packed(
                                        key,
                                        PackedPath(location),
                                        location.AssetEntryName));

                            Sources(
                                owner,
                                label,
                                AssetTypes.AnimationDefinition,
                                [sprites.AnimationKey],
                                sprites.AnimationSources,
                                source => source.AnimationKey,
                                source => Physical(
                                    owner,
                                    AssetTypes.AnimationDefinition,
                                    source.GaniPath,
                                    source.AssetsFilePath,
                                    source.AssetEntryName,
                                    (int)source.Kind,
                                    label + " :: Animation '" + source.AnimationKey + "'"),
                                (key, location) => location.AssetEntryName is null
                                    ? SpriteAnimationSourceDefinition.Loose(key, location.Path)
                                    : SpriteAnimationSourceDefinition.Packed(
                                        key,
                                        PackedPath(location),
                                        location.AssetEntryName),
                                [sprites.AnimationStateMachineKey]);

                            break;
                        }
                }
            }
            catch (Exception ex) when (_discoveryProblem is not null && ex is not OperationCanceledException)
            {
                _discoveryProblem(
                    new InvalidDataException(
                        $"{label}: {ex.Message}. Remaining references in this member may not have been inspected.",
                        ex));
            }
        }
    }

    private void Sources<T>(
        Entry owner,
        string label,
        AssetTypes type,
        IEnumerable<string?> required,
        List<T> sources,
        Func<T, string> identity,
        Func<T, AssetLocation> physical,
        Func<string, AssetLocation, T> create,
        IEnumerable<string?>? requiredMachines = null)
    {
        var comparer = Identities(type);
        var declared = new HashSet<string>(comparer);
        var declaredMachines = new HashSet<string>(comparer);

        for (int sourceIndex = 0; sourceIndex < sources.Count; sourceIndex++)
        {
            var source = sources[sourceIndex];
            var key = identity(source);

            bool machine = source is SceneAnimationSourceDefinition { IsStateMachine: true } or SpriteAnimationSourceDefinition { IsStateMachine: true };
            if (!(machine ? declaredMachines : declared).Add(key))
                throw new InvalidDataException($"{label}: duplicate/conflicting {type} source '{key}'.");

            var location = physical(source);

            var collection = type == AssetTypes.TilesheetDefinition ? "TilesheetSources" :
                type == AssetTypes.AnimationDefinition ? "AnimationSources" : "SpriteSources";

            if (Resolve(location, key, label + $" :: {collection}[{sourceIndex}] {type} '{key}'", machine) is { } target)
                Map(owner, location, target.Destination);
        }

        Infer(required, declared, false);
        if (requiredMachines is not null)
            Infer(requiredMachines, declaredMachines, true);

        void Infer(IEnumerable<string?> keys, HashSet<string> explicitKeys, bool machine)
        {
            foreach (var key in keys.Where(key => !string.IsNullOrWhiteSpace(key)).Select(key => key!)
                         .Distinct(comparer))
            {
                // An explicit source owns its key even if inspection could not resolve it.
                if (explicitKeys.Contains(key))
                    continue;

                if (Logical(type, key, label, machine) is not { } target)
                    continue;

                var inferred = create(key, target.Location);
                if (inferred is SpriteAnimationSourceDefinition sprite)
                    sprite.IsStateMachine = machine;
                else if (inferred is SceneAnimationSourceDefinition scene)
                    scene.IsStateMachine = machine;

                sources.Add(inferred);
                owner.NeedsRewrite = true;
                Map(owner, target.Location, target.Destination);
            }
        }
    }
}
