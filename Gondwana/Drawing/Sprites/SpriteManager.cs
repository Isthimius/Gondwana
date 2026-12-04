using System.Collections.ObjectModel;
using System.Drawing;
using Gondwana.Drawing.Animation;
using Gondwana.Physics.Collisions;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using Gondwana.Serialization;
using Gondwana.SkiaSharp;
using Gondwana.Timers;

namespace Gondwana.Drawing.Sprites;

/// <summary>
/// Manages the lifecycle, lookup, and per-frame updates of all active <see cref="Sprite"/> instances.
/// </summary>
public sealed class SpriteManager : IDisposable
{
    internal DefinitionProvenance? DefinitionProvenance { get; set; }

    private static readonly Lazy<SpriteManager> _instance = new(() => new SpriteManager());

    /// <summary>
    /// Gets the singleton instance of the sprite manager.
    /// </summary>
    /// <value>The shared <see cref="SpriteManager"/> instance.</value>
    public static SpriteManager Instance => _instance.Value;

    private readonly List<Sprite> _spriteList = new();
    private readonly object _spriteListLock = new();
    private Sprite[]? _movementSnapshot;
    private readonly List<Sprite> _disposalBuffer = new();
    private bool _movingSprites;

    private long _lastTick = EngineSimulationClock.GetCurrentTick();

    /// <summary>
    /// Event raised when a new sprite is created.
    /// </summary>
    public event Action<Sprite>? SpriteCreated;

    private SpriteManager() { }

    /// <summary>
    /// Gets a detached read-only snapshot of all sprites currently managed by the sprite manager.
    /// </summary>
    public ReadOnlyCollection<Sprite> AllSprites
    {
        get
        {
            lock (_spriteListLock)
                return new List<Sprite>(_spriteList).AsReadOnly();
        }
    }

    /// <summary>Gets the registered sprite count, including pending deferred disposals.</summary>
    public int Count
    {
        get
        {
            lock (_spriteListLock)
                return _spriteList.Count;
        }
    }

    /// <summary>Determines whether the sprite is currently registered, including pending disposal.</summary>
    /// <param name="sprite">The sprite to inspect.</param>
    /// <returns>Whether the sprite belongs to this manager.</returns>
    public bool Contains(Sprite sprite)
    {
        lock (_spriteListLock)
            return _spriteList.Contains(sprite);
    }

    /// <summary>
    /// Gets or sets a value indicating whether new sprites should be automatically sized to their scene layer.
    /// </summary>
    public bool SizeNewSpritesToSceneLayer { get; set; } = true;

    private string _defaultCollisionProfile = CollisionProfileNames.Actor;

    /// <summary>
    /// Gets or sets the scene collision profile assigned to newly created sprites
    /// when no profile is specified explicitly.
    /// </summary>
    public string DefaultCollisionProfile
    {
        get => _defaultCollisionProfile;
        set
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new ArgumentException("Default collision profile cannot be empty.", nameof(value));

            _defaultCollisionProfile = value;
        }
    }

    #region public methods

    /// <summary>
    /// Creates a new sprite on the specified scene layer with the given frame.
    /// </summary>
    /// <param name="sceneLayer">The scene layer on which to create the sprite.</param>
    /// <param name="frame">The frame to use for the sprite.</param>
    /// <param name="id">Optional nickname/identifier for the sprite.</param>
    /// <param name="collisionProfileName">
    /// Optional scene collision profile. When omitted, <see cref="DefaultCollisionProfile"/> is used.
    /// </param>
    /// <returns>The newly created sprite.</returns>
    public Sprite CreateSprite(
        SceneLayer sceneLayer,
        Frame frame,
        string? id = null,
        string? collisionProfileName = null)
    {
        var profileName = string.IsNullOrWhiteSpace(collisionProfileName)
            ? DefaultCollisionProfile
            : collisionProfileName;

        var sprite = new Sprite(sceneLayer, frame, profileName);
        sprite.Nickname = id;
        PublishCreatedSprite(sprite);
        return sprite;
    }

    /// <summary>
    /// Creates a copy of the specified sprite, preserving its current scene layer.
    /// </summary>
    /// <param name="sprite">The sprite to clone. Cannot be null.</param>
    /// <returns>A new Sprite instance that is a copy of the specified sprite, assigned to the same scene layer.</returns>
    public Sprite CloneSprite(Sprite sprite) => CloneSprite(sprite, sprite.SceneLayer);

    /// <summary>
    /// Creates a clone of the specified sprite on the given scene layer.
    /// </summary>
    /// <param name="sprite">The sprite to clone.</param>
    /// <param name="sceneLayer">The scene layer for the cloned sprite.</param>
    /// <returns>The cloned sprite.</returns>
    public Sprite CloneSprite(Sprite sprite, SceneLayer sceneLayer)
    {
        Sprite newSprite = new Sprite(sprite, sceneLayer);

        PublishCreatedSprite(newSprite);
        return newSprite;
    }

    /// <summary>
    /// Creates a clone of the sprite with the specified ID on the given scene layer.
    /// </summary>
    /// <param name="id">The ID/nickname of the sprite to clone.</param>
    /// <param name="sceneLayer">The scene layer for the cloned sprite.</param>
    /// <returns>The cloned sprite, or null if no sprite with the specified ID exists.</returns>
    public Sprite? CloneSprite(string id, SceneLayer sceneLayer)
    {
        Sprite? sprite = GetSpriteByID(id);

        if (sprite != null)
            return CloneSprite(sprite, sceneLayer);

        return null;
    }

    /// <summary>
    /// Removes and disposes the specified sprite.
    /// </summary>
    /// <param name="sprite">The sprite to remove.</param>
    public void Remove(Sprite sprite)
    {
        sprite.Dispose();
    }

    /// <summary>
    /// Removes and disposes the sprite with the specified ID.
    /// </summary>
    /// <param name="ID">The ID/nickname of the sprite to remove.</param>
    public void Remove(string ID)
    {
        Sprite? sprite = GetSpriteByID(ID);

        if (sprite != null)
            Remove(sprite);
    }

    /// <summary>
    /// Removes and disposes all sprites currently managed by the sprite manager.
    /// </summary>
    public void Clear()
    {
        DefinitionProvenance = null;
        List<Sprite> tempSprites;

        lock (_spriteListLock)
            tempSprites = new List<Sprite>(_spriteList);

        foreach (Sprite sprite in tempSprites)
            Remove(sprite);
    }

    /// <summary>
    /// Retrieves a sprite by its ID/nickname.
    /// </summary>
    /// <param name="ID">The ID/nickname of the sprite to retrieve.</param>
    /// <returns>The sprite with the specified ID, or null if not found.</returns>
    public Sprite? GetSpriteByID(string ID)
    {
        List<Sprite> snapshot;

        lock (_spriteListLock)
            snapshot = new List<Sprite>(_spriteList);

        foreach (Sprite sprite in snapshot)
        {
            if (sprite.Nickname == ID)
                return sprite;
        }

        return null;
    }

    internal bool HasVisibleSpriteInWorldRect(
        Rectangle worldRect,
        SceneLayer sceneLayer)
    {
        lock (_spriteListLock)
        {
            for (int i = 0; i < _spriteList.Count; i++)
            {
                var sprite = _spriteList[i];

                if (sprite.Visible &&
                    ReferenceEquals(sprite.SceneLayer, sceneLayer) &&
                    sprite.VisualBoundsWorld.IntersectsWith(worldRect))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // world
    /// <summary>
    /// Gets all sprites within the specified world rectangle range.
    /// </summary>
    /// <param name="worldRect">The world rectangle to search within.</param>
    /// <param name="sceneLayer">Optional scene layer to filter by. If null, searches all layers.</param>
    /// <param name="fullEnclosures">If true, only returns sprites fully contained within the rectangle. If false, returns sprites that intersect with the rectangle.</param>
    /// <returns>A list of sprites within the specified range.</returns>
    public List<Sprite> GetSpritesInWorldRectRange(
        Rectangle worldRect,
        SceneLayer? sceneLayer = null,
        bool fullEnclosures = false)
    {
        List<Sprite> retSprites = new();

        List<Sprite> snapshot;

        lock (_spriteListLock)
            snapshot = new List<Sprite>(_spriteList);

        foreach (Sprite sprite in snapshot)
        {
            if ((sceneLayer is null) || (sprite.SceneLayer == sceneLayer))
            {
                if (fullEnclosures)
                {
                    if (worldRect.Contains(sprite.VisualBoundsWorld))
                        retSprites.Add(sprite);
                }
                else
                {
                    if (sprite.VisualBoundsWorld.IntersectsWith(worldRect))
                        retSprites.Add(sprite);
                }
            }
        }

        return retSprites;
    }

    // screen
    /// <summary>
    /// Gets all sprites within the specified view rectangle range.
    /// </summary>
    /// <param name="view">The view to use for coordinate transformation.</param>
    /// <param name="viewRectPx">The view rectangle in pixels to search within.</param>
    /// <param name="sceneLayer">Optional scene layer to filter by. If null, searches all layers.</param>
    /// <param name="fullEnclosures">If true, only returns sprites fully contained within the rectangle. If false, returns sprites that intersect with the rectangle.</param>
    /// <returns>A list of sprites within the specified view range.</returns>
    public List<Sprite> GetSpritesInViewRectRange(
        View view,
        Rectangle viewRectPx,
        SceneLayer? sceneLayer = null,
        bool fullEnclosures = false)
    {
        var retSprites = new List<Sprite>();

        List<Sprite> snapshot;

        lock (_spriteListLock)
            snapshot = new List<Sprite>(_spriteList);

        foreach (var sprite in snapshot)
        {
            if ((sceneLayer is null) || (sprite.SceneLayer == sceneLayer))
            {
                var rectScreen = sprite.GetVisualBoundsScreen(view).ToPixelAlignedRect();

                if (fullEnclosures)
                {
                    if (viewRectPx.Contains(rectScreen))
                        retSprites.Add(sprite);
                }
                else
                {
                    if (rectScreen.IntersectsWith(viewRectPx))
                        retSprites.Add(sprite);
                }
            }
        }

        return retSprites;
    }

    /// <summary>
    /// Gets all sprites at the specified view pixel coordinate.
    /// </summary>
    /// <param name="view">The view to use for coordinate transformation.</param>
    /// <param name="viewPxlPt">The pixel coordinate in the view to check.</param>
    /// <param name="sceneLayer">Optional scene layer to filter by. If null, searches all layers.</param>
    /// <returns>A list of sprites at the specified pixel location.</returns>
    public List<Sprite> GetSpritesAtViewPixel(
        View view,
        Point viewPxlPt,
        SceneLayer? sceneLayer = null)
    {
        var retSprites = new List<Sprite>();

        List<Sprite> snapshot;

        lock (_spriteListLock)
            snapshot = new List<Sprite>(_spriteList);

        foreach (Sprite sprite in snapshot)
        {
            if ((sceneLayer is null) || (sprite.SceneLayer == sceneLayer))
            {
                if (sprite.GetVisualBoundsScreen(view).Contains(viewPxlPt))
                    retSprites.Add(sprite);
            }
        }

        return retSprites;
    }

    #endregion public methods

    #region internal methods

    internal void AddSprite(Sprite sprite)
    {
        ArgumentNullException.ThrowIfNull(sprite);

        lock (_spriteListLock)
        {
            if (!_spriteList.Contains(sprite))
            {
                _spriteList.Add(sprite);
                _movementSnapshot = null;
            }
        }
    }

    // Materialization rollback and failed creation must finish cleanup before returning.
    // Detach under the membership lock; disposal callbacks must run outside it.
    internal bool RemoveImmediately(Sprite sprite)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        bool removed;

        lock (_spriteListLock)
        {
            removed = _spriteList.Remove(sprite);

            if (removed)
                _movementSnapshot = null;
        }

        // A disposal callback may request immediate cleanup of another sprite already detached
        // into the sweep's buffer. Resource cleanup is idempotent even without membership.
        sprite.DisposeResources();
        return removed;
    }

    internal void RollbackSprites(IEnumerable<Sprite> sprites)
    {
        List<Exception>? errors = null;

        foreach (var sprite in sprites)
        {
            try
            {
                RemoveImmediately(sprite);
            }
            catch (Exception ex)
            {
                (errors ??= new()).Add(ex);
            }
        }

        if (errors is not null)
            throw new AggregateException("Sprite rollback disposal callbacks failed.", errors);
    }

    internal void DetachCycle(Cycle cycle)
    {
        foreach (var sprite in AllSprites)
        {
            if (ReferenceEquals(sprite.TileAnimator.CurrentCycle, cycle))
                sprite.TileAnimator.CurrentCycle = null;
        }
    }

    /// <summary>
    /// Resolves retained collision profile names for sprites whose layer has just
    /// become attached to a scene.
    /// </summary>
    /// <param name="sceneLayer">The scene layer to associate with the sprite or its collision profiles.</param>
    internal void RefreshCollisionProfiles(SceneLayer sceneLayer)
    {
        ArgumentNullException.ThrowIfNull(sceneLayer);

        List<Sprite> snapshot;

        lock (_spriteListLock)
            snapshot = new List<Sprite>(_spriteList);

        foreach (var sprite in snapshot)
        {
            if (ReferenceEquals(sprite.SceneLayer, sceneLayer))
                sprite.RefreshCollisionProfile();
        }
    }

    internal void MoveSprites(long tick)
    {
        if (tick <= _lastTick || _movingSprites)
            return;

        float duration = HighResTimer.GetDuration(_lastTick, tick);
        _movingSprites = true;

        try
        {
            Sprite[] snapshot;

            lock (_spriteListLock)
                snapshot = _movementSnapshot ??= _spriteList.ToArray();

            // Preserve entry order. New sprites wait for the next movement pass, and callbacks
            // can remove sprites without invalidating traversal or running under the list lock.
            // Rebuild only after membership changes, not on every simulation update.
            foreach (var sprite in snapshot)
            {
                if (sprite._pendingDispose)
                    continue;

                sprite.Movement.AdvanceMovement(duration);

                if (sprite._pendingDispose)
                    continue;

                sprite.AdvanceResize(duration);

                if (sprite._pendingDispose)
                    continue;

                sprite.AdvanceJiggle(duration);
            }

            SweepDisposedSprites();
            _lastTick = tick;
        }
        finally
        {
            _movingSprites = false;
        }
    }

    private void SweepDisposedSprites()
    {
        lock (_spriteListLock)
        {
            int i = 0;

            while (i < _spriteList.Count)
            {
                if (!_spriteList[i]._pendingDispose)
                {
                    i++;
                    continue;
                }

                _disposalBuffer.Add(_spriteList[i]);
                int last = _spriteList.Count - 1;
                _spriteList[i] = _spriteList[last];
                _spriteList.RemoveAt(last);
                _movementSnapshot = null;
            }
        }

        List<Exception>? errors = null;

        try
        {
            foreach (var sprite in _disposalBuffer)
            {
                try
                {
                    sprite.DisposeResources();
                }
                catch (Exception ex)
                {
                    (errors ??= new()).Add(ex);
                }
            }
        }
        finally
        {
            _disposalBuffer.Clear();
        }

        if (errors is not null)
            throw new AggregateException("Sprite disposal callbacks failed.", errors);
    }

    private void PublishCreatedSprite(Sprite sprite)
    {
        try
        {
            SpriteCreated?.Invoke(sprite);
        }
        catch
        {
            // The caller cannot roll back an instance that never returned from CreateSprite/CloneSprite.
            RemoveImmediately(sprite);
            throw;
        }
    }

    #endregion internal methods

    /// <summary>
    /// Releases all sprites currently managed by this instance.
    /// </summary>
    public void Dispose()
    {
        Clear();
    }
}
