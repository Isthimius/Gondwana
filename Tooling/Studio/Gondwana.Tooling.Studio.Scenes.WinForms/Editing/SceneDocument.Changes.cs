using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Editing;

namespace Gondwana.Tooling.Scenes.Editing;

/// <summary>One history notification, also used to union edits waiting for the UI thread.</summary>
internal sealed class SceneChanges : EventArgs
{
    internal bool Rebuild { get; private set; }
    internal bool CheckSources { get; private set; }
    internal HashSet<SceneLayerTileDefinition> Tiles { get; } = [];
    internal Dictionary<SpritePlacementDefinition, bool> Placements { get; } = [];

    internal void Include(EventArgs args)
    {
        if (args is SceneChanges changes)
        {
            Rebuild |= changes.Rebuild;
            Tiles.UnionWith(changes.Tiles);

            foreach (var (placement, appearance) in changes.Placements)
                Placements[placement] = appearance || Placements.GetValueOrDefault(placement);

            return;
        }

        if (args is not ModelChangesEventArgs operation)
        {
            Rebuild = CheckSources = true;
            return;
        }

        foreach (var (target, property) in operation.Changes)
        {
            switch (target)
            {
                case SceneLayerTileDefinition tile:
                    Tiles.Add(tile);
                    break;
                case SpritePlacementDefinition placement when property is nameof(placement.Position) or nameof(placement.Overrides):
                    Placements[placement] = property == nameof(placement.Overrides) || Placements.GetValueOrDefault(placement);
                    break;
                case SceneLayerDefinition or SpritePlacementDefinition:
                    Rebuild = true;
                    break;
                default:
                    // Includes sources, Save As, snapshots and untracked edits.
                    Rebuild = CheckSources = true;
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
