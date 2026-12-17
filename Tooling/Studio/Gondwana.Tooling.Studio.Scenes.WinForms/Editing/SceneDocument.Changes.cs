using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Editing;

namespace Gondwana.Tooling.Scenes.Editing;

[Flags]
internal enum PlacementChange { Label = 1, Position = 2, Appearance = 4 }

internal enum SceneRefresh { None, Incremental, Structure, Sources }

/// <summary>One history notification, also used to union edits waiting for the UI thread.</summary>
internal sealed class SceneChanges : EventArgs
{
    private bool _rebuild;
    internal bool RefreshMembers => _rebuild;
    internal bool CheckSources { get; private set; }
    internal HashSet<SceneLayerTileDefinition> Tiles { get; } = [];
    internal Dictionary<SpritePlacementDefinition, PlacementChange> Placements { get; } = [];
    internal bool PlacementBoundsChanged => Placements.Values.Any(change => change != PlacementChange.Label);

    internal SceneRefresh RefreshFor(bool sameScene, bool sameSources)
    {
        if (!sameScene || !sameSources)
            return SceneRefresh.Sources;

        if (_rebuild)
            return SceneRefresh.Structure;

        return Tiles.Count == 0 && Placements.Count == 0 ? SceneRefresh.None : SceneRefresh.Incremental;
    }

    internal void Include(EventArgs args)
    {
        if (args is SceneChanges changes)
        {
            _rebuild |= changes._rebuild;
            CheckSources |= changes.CheckSources;
            Tiles.UnionWith(changes.Tiles);

            foreach (var (placement, change) in changes.Placements)
                Placements[placement] = change | Placements.GetValueOrDefault(placement);

            return;
        }

        if (args is not ModelChangesEventArgs operation)
        {
            _rebuild = CheckSources = true;
            return;
        }

        foreach (var (target, property) in operation.Changes)
        {
            switch (target)
            {
                case SceneLayerTileDefinition tile:
                    Tiles.Add(tile);
                    break;
                case SpritePlacementDefinition placement:
                    var change = property switch
                    {
                        nameof(placement.Nickname) => PlacementChange.Label,
                        nameof(placement.Position) => PlacementChange.Position,
                        nameof(placement.Overrides) => PlacementChange.Appearance,
                        _ => (PlacementChange)0
                    };

                    if (change == 0)
                        _rebuild = true;
                    else
                        Placements[placement] = change | Placements.GetValueOrDefault(placement);

                    break;
                case SceneLayerDefinition:
                    _rebuild = true;
                    break;
                default:
                    // Includes sources, Save As, snapshots and untracked edits.
                    _rebuild = CheckSources = true;
                    break;
            }
        }
    }
}

public sealed partial class SceneDocument
{
    private readonly record struct SourceKey(
        SceneDefinition Scene, string Name, int Kind, string? Path, string? Package, string? Entry, bool Machine = false);

    private SourceKey[] _sheets = [];
    private SourceKey[] _animations = [];
    private SourceKey[] _sprites = [];
    private (string Directory, string? Path, Gondwana.Assets.AssetLocation? Location) _origin;
    internal long PreviewRevision { get; private set; }
    internal long SpriteRevision { get; private set; }

    // Only compare declaration values when a command could have changed them. This
    // also covers collection dialogs, direct MarkChanged edits and replay after Save As.
    private void RefreshSourceRevisions()
    {
        var origin = (BaseDirectory, FilePath, PackedLocation);
        bool relocated = _origin != origin;
        _origin = origin;
        bool sheets = Update(ref _sheets, _definitions.SelectMany(d => d.TilesheetSources.Select(s =>
            new SourceKey(d, s.Tilesheet, (int)s.Kind, s.GtsPath, s.AssetsFilePath, s.AssetEntryName))));
        bool animations = Update(ref _animations, _definitions.SelectMany(d => d.AnimationSources.Select(s =>
            new SourceKey(d, s.AnimationKey, (int)s.Kind, s.GaniPath, s.AssetsFilePath, s.AssetEntryName, s.IsStateMachine))));
        bool sprites = Update(ref _sprites, _definitions.SelectMany(d => d.SpriteSources.Select(s =>
            new SourceKey(d, s.TemplateKey, (int)s.Kind, s.GsprPath, s.AssetsFilePath, s.AssetEntryName))));

        if (relocated || sheets || animations)
            PreviewRevision++;

        if (relocated || sprites)
            SpriteRevision++;

        static bool Update(ref SourceKey[] snapshot, IEnumerable<SourceKey> values)
        {
            var current = values.ToArray();

            if (snapshot.AsSpan().SequenceEqual(current))
                return false;

            snapshot = current;
            return true;
        }
    }
}
