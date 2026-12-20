using System.Collections.ObjectModel;
using Gondwana.Scenes;

namespace Gondwana.Physics.Collisions;

/// <summary>
/// Manages registration and querying of colliders, separating them into static and dynamic collections
/// for efficient collision detection.
/// </summary>
public sealed class ColliderRegistry
{
    internal SceneLayer? SceneLayer { get; set; }

    private StaticTileIndex? _index;
    private bool _usingCandidates;

    internal void InvalidateStaticBounds(SceneLayerTile tile)
    {
        if (_index is not null && tile.Collider is { } collider && _static.Contains(collider))
            _index = null;
    }

    /// <summary>
    /// Queries canonical colliders with translated bounds for every overlapping wrapped instance.
    /// Collision masks and the ignored collider apply to canonical identities.
    /// </summary>
    /// <param name="area">The area.</param>
    /// <param name="layerMask">The layer mask.</param>
    /// <param name="collidesWithMask">The collides with mask.</param>
    /// <param name="results">The results.</param>
    /// <param name="ignore">The ignore.</param>
    public void QueryInstances(
        in Aabb area,
        int layerMask,
        int collidesWithMask,
        List<ColliderInstance> results,
        ICollider? ignore = null)
    {
        results.Clear();

        if (area.Width <= 0 || area.Height <= 0)
            return;

        var layer = SceneLayer;
        var periodic = layer is not null && (layer.WrapHorizontally || layer.WrapVertically);
        var period = periodic ? layer!.GetPeriod() : default;

        var query = new System.Drawing.RectangleF(
            area.MinX,
            area.MinY,
            area.Width,
            area.Height);

        // Keep wrapping and unbounded queries on the original exact traversal. A custom
        // collider can issue a nested query while the outer query owns the scratch list.
        var target = area;

        if (!periodic && !_usingCandidates && layer is not null && _static.Count >= 32 &&
            StaticTileIndex.TryGetRange(area, out var range))
        {
            if (_index is null || !_index.Matches(layer))
                _index = new StaticTileIndex(layer, _static);

            var index = _index;
            _usingCandidates = true;

            try
            {
                foreach (int ordinal in index.Candidates(range))
                    Visit(index[ordinal]);
            }
            finally
            {
                _usingCandidates = false;
            }
        }
        else
        {
            foreach (var collider in _static)
                Visit(collider);
        }

        foreach (var collider in _dynamic)
            Visit(collider);

        void Visit(ICollider collider)
        {
            if (ReferenceEquals(collider, ignore) || (collider.CollisionGroup & collidesWithMask) == 0 ||
                (layerMask & collider.CollidesWith) == 0)
                return;

            var bounds = collider.BoundsWorldPx;

            if (bounds.Width <= 0 || bounds.Height <= 0)
                return;

            if (!periodic)
            {
                if (target.Intersects(bounds))
                    results.Add(new(collider, bounds));

                return;
            }

            foreach (var offset in period.Offsets(
                         new(
                             bounds.MinX,
                             bounds.MinY,
                             bounds.Width,
                             bounds.Height),
                         query))
                results.Add(
                    new(
                        collider,
                        new(
                            bounds.MinX + offset.X,
                            bounds.MinY + offset.Y,
                            bounds.MaxX + offset.X,
                            bounds.MaxY + offset.Y)));
        }
    }

    private readonly HashSet<ICollider> _static = new();
    private readonly HashSet<ICollider> _dynamic = new();

    /// <summary>Creates an empty engine-thread collider registry.</summary>
    public ColliderRegistry()
    {
        StaticColliders = new ReadOnlySet<ICollider>(_static);
        DynamicColliders = new ReadOnlySet<ICollider>(_dynamic);
    }

    /// <summary>
    /// Gets a live read-only view of static colliders. Enumerate on the engine thread.
    /// </summary>
    public IEnumerable<ICollider> StaticColliders { get; }

    /// <summary>
    /// Gets a live read-only view of dynamic colliders. Enumerate on the engine thread.
    /// </summary>
    public IEnumerable<ICollider> DynamicColliders { get; }

    /// <summary>
    /// Registers a collider with the registry. The collider is added to either the static or dynamic
    /// collection based on its <see cref="ICollider.IsStatic"/> property.
    /// </summary>
    /// <param name="collider">The collider to register.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="collider"/> is <c>null</c>.</exception>
    public void Register(ICollider collider)
    {
        if (collider is null)
            throw new ArgumentNullException(nameof(collider));

        if (collider.IsStatic)
        {
            if (_static.Add(collider))
                _index = null;
        }
        else
        {
            _dynamic.Add(collider);
        }
    }

    /// <summary>
    /// Unregisters a collider from the registry, removing it from either the static or dynamic collection
    /// based on its <see cref="ICollider.IsStatic"/> property.
    /// </summary>
    /// <param name="collider">The collider to unregister. If <c>null</c>, no action is taken.</param>
    public void Unregister(ICollider collider)
    {
        if (collider is null)
            return;

        if (collider.IsStatic)
        {
            if (_static.Remove(collider))
                _index = null;
        }
        else
        {
            _dynamic.Remove(collider);
        }
    }

    /// <summary>
    /// Broad-phase query: returns colliders overlapping the given AABB that also
    /// match the provided layer mask (bitwise AND with their LayerMask / CollidesWithMask).
    /// On periodic layers, returns unique canonical identities for overlapping images.
    /// Use <see cref="QueryInstances"/> when translated bounds are needed.
    /// </summary>
    /// <param name="area">The axis-aligned bounding box to query within.</param>
    /// <param name="layerMask">The layer mask to test against each collider's <see cref="ICollider.CollidesWith"/> mask.</param>
    /// <param name="collidesWithMask">The collision mask to test against each collider's <see cref="ICollider.CollisionGroup"/>.</param>
    /// <param name="results">The list to populate with matching colliders. This list is cleared before adding results.</param>
    /// <param name="ignore">An optional collider to exclude from the results.</param>
    public void QueryAabb(
        in Aabb area,
        int layerMask,
        int collidesWithMask,
        List<ICollider> results,
        ICollider? ignore = null)
    {
        var instances = new List<ColliderInstance>();

        QueryInstances(
            area,
            layerMask,
            collidesWithMask,
            instances,
            ignore);

        results.Clear();

        foreach (var instance in instances)
            if (!results.Contains(instance.Collider))
                results.Add(instance.Collider);
    }
}
