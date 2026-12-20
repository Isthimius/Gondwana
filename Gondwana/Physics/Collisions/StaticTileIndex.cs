using System.Drawing;
using Gondwana.Drawing;
using Gondwana.Drawing.Collisions;
using Gondwana.Drawing.Coordinates;
using Gondwana.Drawing.Tilesheets;
using Gondwana.Scenes;

namespace Gondwana.Physics.Collisions;

/// <summary>
/// World-space broad phase for ordinary fixed tiles. Buckets contain ordinals in the
/// original static set, since the order of overlapping solids affects push-out.
/// </summary>
internal sealed class StaticTileIndex
{
    private const int BucketSize = 64;
    private readonly Dictionary<(int X, int Y), List<int>> _buckets = [];
    private readonly List<int> _always = [];
    private readonly List<int> _candidates = [];
    private readonly ICollider[] _colliders;
    private readonly Dictionary<(Tilesheet Sheet, string Region), (Size Size, Spacing Overhang)> _regions = [];
    private readonly (int Width, int Height, Point Origin, ISceneLayerCoordinates Coordinates) _geometry;

    internal StaticTileIndex(SceneLayer layer, HashSet<ICollider> colliders)
    {
        _geometry = (layer.TileWidth, layer.TileHeight, layer.OriginPx, layer.CoordinateSystem);
        _colliders = colliders.ToArray();

        for (int i = 0; i < _colliders.Length; i++)
        {
            // External static colliders can move without notifying the engine.
            if (_colliders[i] is not TileCollider { Owner: SceneLayerTile tile } collider ||
                tile.GetType() != typeof(SceneLayerTile) ||
                !ReferenceEquals(tile.SceneLayer, layer) ||
                !ReferenceEquals(tile.Collider, collider) ||
                !TryGetRange(collider.BoundsWorldPx, out var range))
            {
                _always.Add(i);
                continue;
            }

            var frame = tile.CurrentFrame;

            if (frame.Tilesheet is not null)
                _regions[(frame.Tilesheet, frame.RegionName)] = (frame.TileSize, frame.Overhang);

            for (int y = range.Top; y < range.Bottom; y++)
            {
                for (int x = range.Left; x < range.Right; x++)
                {
                    if (!_buckets.TryGetValue((x, y), out var bucket))
                        _buckets.Add((x, y), bucket = []);

                    bucket.Add(i);
                }
            }
        }
    }

    internal ICollider this[int ordinal] => _colliders[ordinal];

    internal bool Matches(SceneLayer layer)
    {
        if (_geometry != (layer.TileWidth, layer.TileHeight, layer.OriginPx, layer.CoordinateSystem))
            return false;

        // A region can be edited or replaced without reassigning any tile frames.
        foreach (var (key, geometry) in _regions)
        {
            var region = key.Sheet.GetRegion(key.Region);

            if (geometry != (region?.TileSize ?? Size.Empty, region?.Overhang ?? Spacing.None))
                return false;
        }

        return true;
    }

    internal static bool TryGetRange(in Aabb bounds, out Rectangle range)
    {
        range = default;

        // Bound work even for a query covering an entire world or a huge custom inset.
        if (!(bounds.MinX >= int.MinValue && bounds.MinY >= int.MinValue &&
              bounds.MaxX <= int.MaxValue && bounds.MaxY <= int.MaxValue))
            return false;

        range = Rectangle.FromLTRB(
            (int)Math.Floor((double)bounds.MinX / BucketSize),
            (int)Math.Floor((double)bounds.MinY / BucketSize),
            (int)Math.Ceiling((double)bounds.MaxX / BucketSize),
            (int)Math.Ceiling((double)bounds.MaxY / BucketSize));

        return range.Width > 0 && range.Height > 0 && (long)range.Width * range.Height <= 64;
    }

    internal List<int> Candidates(Rectangle range)
    {
        if (_buckets.Count == 0)
            return _always;

        _candidates.Clear();

        for (int y = range.Top; y < range.Bottom; y++)
        {
            for (int x = range.Left; x < range.Right; x++)
            {
                if (_buckets.TryGetValue((x, y), out var bucket))
                    _candidates.AddRange(bucket);
            }
        }

        // Custom and oversized colliders already follow registry order.
        if (_candidates.Count == 0)
            return _always;

        _candidates.AddRange(_always);
        _candidates.Sort();
        int count = 0;

        for (int i = 0; i < _candidates.Count; i++)
        {
            if (i == 0 || _candidates[i] != _candidates[i - 1])
                _candidates[count++] = _candidates[i];
        }

        _candidates.RemoveRange(count, _candidates.Count - count);
        return _candidates;
    }
}
