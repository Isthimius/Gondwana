using System.Collections.ObjectModel;
using System.Drawing;
using Gondwana.Drawing.Animation;
using Gondwana.Physics.Collisions;
using Gondwana.Rendering;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using Newtonsoft.Json;

namespace Gondwana.Drawing;

/// <summary>
/// Represents an abstract base class for drawable tiles in the Gondwana engine.
/// Provides core functionality for rendering, animation, collision detection, and scene layer integration.
/// </summary>
public abstract class Tile : IDrawable, ICollisionEntity, IComparable<Tile>, IDisposable
{
    #region static members

    private static readonly List<Tile> _tilesAnimating = new();
    private static bool _advancingAnimations;
    private static int _animationIndex;
    private static int _animationEnd;

    /// <summary>
    /// Gets a live read-only view of active animation membership, in registration order.
    /// </summary>
    /// <remarks>
    /// Use the tile's animator to start or stop playback. Inspect and mutate animations on the
    /// engine thread. Registrations added during an update are first advanced on the next update.
    /// </remarks>
    public static ReadOnlyCollection<Tile> TilesAnimating { get; } = _tilesAnimating.AsReadOnly();

    /// <summary>Gets the number of active animation registrations.</summary>
    public static int ActiveAnimationCount => _tilesAnimating.Count;

    internal static void RegisterAnimation(Tile tile)
    {
        if (!_tilesAnimating.Contains(tile))
            _tilesAnimating.Add(tile);
    }

    internal static void UnregisterAnimation(Tile tile)
    {
        int index = _tilesAnimating.IndexOf(tile);

        if (index < 0)
            return;

        _tilesAnimating.RemoveAt(index);

        if (!_advancingAnimations)
            return;

        if (index < _animationEnd)
            _animationEnd--;

        if (index <= _animationIndex)
            _animationIndex--;
    }

    internal static void AdvanceAnimations(long tick)
    {
        if (_advancingAnimations)
            return;

        _advancingAnimations = true;
        _animationEnd = _tilesAnimating.Count;

        try
        {
            // Removal adjusts both cursors. Appended registrations stay beyond the boundary,
            // including a tile stopped and restarted by a callback. No per-update copy is needed.
            for (_animationIndex = 0; _animationIndex < _animationEnd; _animationIndex++)
                _tilesAnimating[_animationIndex].TileAnimator.CycleAnimation(tick);
        }
        finally
        {
            _advancingAnimations = false;
        }
    }

    #endregion static members

    #region fields

    /// <summary>
    /// The z order.
    /// </summary>
    protected internal int zOrder = 0;

    /// <summary>
    /// The visible.
    /// </summary>
    protected internal bool visible;

    /// <summary>
    /// The frame.
    /// </summary>
    protected internal Frame frame;

    /// <summary>
    /// The enable fog.
    /// </summary>
    protected internal bool enableFog = false;

    /// <summary>
    /// The animator.
    /// </summary>
    protected internal Animator? animator;

    /// <summary>
    /// The pause animation.
    /// </summary>
    protected bool pauseAnimation;

    /// <summary>
    /// The collider.
    /// </summary>
    protected ICollider? _collider;

    private CollisionAdjust _adjustCollisionArea = CollisionAdjust.None;
    private bool _adjustCollisionAreaByFrame;
    private bool _hasAssignedFrame;
    private bool _collisionAdjustExplicitlySet;
    private TileCollisionType _collisionType = TileCollisionType.None;
    private bool _collisionTypeByFrame;
    private bool _collisionTypeExplicitlySet;

    internal bool IsDisposed { get; private set; }
    private bool _collisionsEnabled;
    private string? _collisionProfileName;
    private long _sortKeyRenderPassId;
    private TileSortKey _sortKey;

    #endregion fields

    #region abstract properties

    /// <summary>
    /// Gets whether the tile occupies a fixed position in its layer.
    /// </summary>
    public abstract bool IsPositionFixed { get; }

    /// <summary>
    /// Gets the tile drawing bounds in world pixels.
    /// </summary>
    public abstract Rectangle DrawLocationWorld { get; }

    /// <summary>
    /// Gets the position in scene-layer grid coordinates.
    /// </summary>
    public abstract PointF SceneLayerCoordinates { get; }

    /// <summary>
    /// Gets the scene layer that owns this tile.
    /// </summary>
    public abstract SceneLayer SceneLayer { get; }

    #endregion abstract properties

    #region IDrawable members

    /// <summary>
    /// Gets the unique identifier.
    /// </summary>
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>
    /// Gets or sets the optional lookup name.
    /// </summary>
    public string? Nickname { get; set; }

    /// <summary>
    /// Gets or sets whether this drawable is visible.
    /// </summary>
    public virtual bool Visible
    {
        get => visible;
        set
        {
            visible = value;
            SceneLayer.RefreshQueue.AddWorldRect(DrawLocationWorld);
        }
    }

    /// <summary>
    /// Gets or sets the drawing order within the layer.
    /// </summary>
    public virtual int ZOrder
    {
        get => zOrder;
        set
        {
            zOrder = value;
            SceneLayer.RefreshQueue.AddWorldRect(DrawLocationWorld);
        }
    }

    /// <summary>
    /// Transforms the drawable bounds into screen pixels for the specified view.
    /// </summary>
    /// <param name="view">The view used for presentation and coordinate conversion.</param>
    /// <returns>The bounds in screen pixels for the supplied view.</returns>
    public virtual RectangleF GetDrawLocationScreen(View view) =>
        view.WorldRectToScreenRect(SceneLayer, DrawLocationWorld);

    /// <summary>
    /// Transforms the collision bounds into screen pixels for the specified view.
    /// </summary>
    /// <param name="view">The view used for presentation and coordinate conversion.</param>
    /// <returns>The bounds in screen pixels for the supplied view.</returns>
    public virtual RectangleF GetCollisionAreaScreen(View view) =>
        view.WorldRectToScreenRect(SceneLayer, CollisionArea);

    /// <summary>
    /// Draws the current content into the backbuffer at the supplied screen-pixel bounds.
    /// </summary>
    /// <param name="backbuffer">The backbuffer receiving the drawing commands.</param>
    /// <param name="destRectScreen">The destination rectangle in screen pixels.</param>
    public virtual void Draw(BackbufferBase backbuffer, RectangleF destRectScreen) =>
        backbuffer.DrawTileFrame(this, destRectScreen);

    #endregion IDrawable members

    /// <summary>
    /// Gets the current frame's visual overhang beyond its tile bounds.
    /// </summary>
    public virtual Spacing Overhang => frame.Overhang;

    /// <summary>
    /// Gets or sets the current frame. The initial frame supplies the tile's default
    /// collision adjustment and collision type. Later frame changes update those values
    /// only when their corresponding by-frame options are enabled.
    /// </summary>
    public virtual Frame CurrentFrame
    {
        get => frame;
        set
        {
            // Animation may change tile size, so bitmap rendering must invalidate
            // the old and new bounds. GPU rendering redraws the full frame and does
            // not consume RefreshQueue, so avoid calculating those bounds entirely.
            bool usesDirtyRegionRendering =
                SceneLayer.Scene?.UsesDirtyRegionRendering ?? true;

            if (usesDirtyRegionRendering)
                SceneLayer.RefreshQueue.AddWorldRect(DrawLocationWorld);

            frame = value;

            bool hasFrame = value.Tilesheet is not null;

            if (hasFrame &&
                (_adjustCollisionAreaByFrame ||
                 (!_hasAssignedFrame && !_collisionAdjustExplicitlySet)))
            {
                SetCollisionAdjustFromFrame(value);
            }

            if (hasFrame &&
                (_collisionTypeByFrame ||
                 (!_hasAssignedFrame && !_collisionTypeExplicitlySet)))
            {
                SetCollisionTypeFromFrame(value);
            }

            _hasAssignedFrame = hasFrame;

            if (usesDirtyRegionRendering)
                SceneLayer.RefreshQueue.AddWorldRect(DrawLocationWorld);
        }
    }

    /// <summary>
    /// Gets the animator associated with this tile.
    /// </summary>
    public virtual Animator TileAnimator => animator!;

    /// <summary>
    /// Gets or sets whether animation is paused.
    /// </summary>
    public virtual bool PauseAnimation { get; set; }

    /// <summary>
    /// Gets the collision shape associated with this tile.
    /// </summary>
    public virtual ICollider? Collider => _collider;

    /// <summary>
    /// Gets the effective collision area in world coordinates.
    /// </summary>
    public virtual Rectangle CollisionArea =>
        AdjustCollisionArea.ApplyTo(DrawLocationWorld);

    /// <summary>
    /// Gets or sets whether scene-layer fog applies to this tile.
    /// </summary>
    public virtual bool EnableFog
    {
        get => enableFog;
        set
        {
            enableFog = value;
            SceneLayer.RefreshQueue.AddWorldRect(DrawLocationWorld);
        }
    }

    /// <summary>
    /// Gets the tile outline vertices in world pixels.
    /// </summary>
    public virtual Point[] OutlinePointsWorld =>
        SceneLayer.CoordinateSystem.GetPolygonPts(this, false);

    /// <summary>
    /// Gets or sets whether frame changes replace the tile's collision adjustment
    /// with the newly selected frame's adjustment.
    /// </summary>
    /// <remarks>
    /// The default is <see langword="false"/>, which keeps the collision area static
    /// across animation frames after the initial frame supplies its default value.
    /// </remarks>
    public virtual bool AdjustCollisionAreaByFrame
    {
        get => _adjustCollisionAreaByFrame;
        set
        {
            _adjustCollisionAreaByFrame = value;

            if (value && frame.Tilesheet is not null)
                SetCollisionAdjustFromFrame(frame);
        }
    }

    /// <summary>
    /// Gets or sets the collision adjustment used to derive <see cref="CollisionArea"/>.
    /// </summary>
    public virtual CollisionAdjust AdjustCollisionArea
    {
        get => _adjustCollisionArea;
        set
        {
            _adjustCollisionArea = value;
            _collisionAdjustExplicitlySet = true;
        }
    }

    /// <summary>
    /// Gets or sets the tile's collision behavior. This is initialized from the
    /// first assigned frame and may subsequently be overridden per tile.
    /// </summary>
    public virtual TileCollisionType CollisionType
    {
        get => _collisionType;
        set
        {
            _collisionTypeExplicitlySet = true;
            SetCollisionTypeCore(value);
        }
    }

    /// <summary>
    /// Gets or sets whether frame changes replace this tile's collision type with
    /// the newly selected frame's effective collision type.
    /// </summary>
    public virtual bool CollisionTypeByFrame
    {
        get => _collisionTypeByFrame;
        set
        {
            _collisionTypeByFrame = value;

            if (value && frame.Tilesheet is not null)
                SetCollisionTypeFromFrame(frame);
        }
    }

    /// <summary>
    /// Gets the scene-level collision profile currently associated with this tile.
    /// </summary>
    public string? CollisionProfileName
    {
        get => _collisionProfileName;
        private set => _collisionProfileName = value;
    }

    /// <summary>
    /// Gets or sets whether this tile participates in collision detection.
    /// </summary>
    public bool CollisionsEnabled
    {
        get => _collisionsEnabled;
        set
        {
            _collisionTypeExplicitlySet = true;

            if (value)
            {
                var enabledType = _collisionType == TileCollisionType.None
                    ? _collider?.ResponseType == CollisionResponseType.Trigger
                        ? TileCollisionType.Trigger
                        : TileCollisionType.Blocking
                    : _collisionType;

                SetCollisionTypeCore(enabledType);
            }
            else
            {
                SetCollisionTypeCore(TileCollisionType.None);
            }
        }
    }

    /// <summary>
    /// Gets the custom typed values associated with this object.
    /// </summary>
    [JsonIgnore]
    public TypedValueBag ValueBag { get; } = new();

    /// <summary>
    /// Applies a named profile from this tile's parent scene. If the layer has not
    /// yet been attached to a scene, the name is retained and resolved later when
    /// the collider is attached or the profile is reapplied.
    /// </summary>
    /// <param name="profileName">The name of the scene collision profile.</param>
    public void SetCollisionProfile(string profileName)
    {
        if (string.IsNullOrWhiteSpace(profileName))
            throw new ArgumentException("Collision profile name cannot be empty.", nameof(profileName));

        var scene = SceneLayer.Scene;

        if (scene is not null)
        {
            var profile = scene.CollisionProfiles.Get(profileName);
            _ = profile.ResolveCollisionGroup(scene.CollisionGroups);
            _ = profile.ResolveCollidesWith(scene.CollisionGroups);
        }

        CollisionProfileName = profileName;
        ApplyCollisionProfileToCollider();
    }

    /// <summary>
    /// Resolves the retained profile name again after the tile's layer becomes
    /// attached to a scene.
    /// </summary>
    internal void RefreshCollisionProfile() => ApplyCollisionProfileToCollider();

    /// <summary>
    /// Copies collision behavior, profile, and effective frame metadata from another tile.
    /// </summary>
    /// <param name="source">The source.</param>
    protected void CopyCollisionSettingsFrom(Tile source)
    {
        ArgumentNullException.ThrowIfNull(source);

        _adjustCollisionArea = source._adjustCollisionArea;
        _adjustCollisionAreaByFrame = source._adjustCollisionAreaByFrame;
        _hasAssignedFrame = frame.Tilesheet is not null;
        _collisionAdjustExplicitlySet = source._collisionAdjustExplicitlySet;
        _collisionType = source._collisionType;
        _collisionTypeByFrame = source._collisionTypeByFrame;
        _collisionTypeExplicitlySet = source._collisionTypeExplicitlySet;
        _collisionsEnabled = source._collisionsEnabled;
        _collisionProfileName = source._collisionProfileName;
    }

    private void SetCollisionAdjustFromFrame(Frame value)
    {
        // Deliberately bypass the public setter: following a frame should not mark
        // the adjustment as an explicit tile-level override.
        _adjustCollisionArea = value.CollisionAdjust;
    }

    private void SetCollisionTypeFromFrame(Frame value)
    {
        // Deliberately bypass the public setter: following a frame should not mark
        // the collision type as an explicit tile-level override.
        SetCollisionTypeCore(value.CollisionType);
    }

    private void SetCollisionTypeCore(TileCollisionType collisionType)
    {
        _collisionType = collisionType;
        ApplyCollisionTypeToCollider();
        SetCollisionsEnabledCore(collisionType != TileCollisionType.None);
    }

    private void ApplyCollisionTypeToCollider()
    {
        if (_collider is null)
            return;

        switch (_collisionType)
        {
            case TileCollisionType.Blocking:
                _collider.ResponseType = CollisionResponseType.Solid;
                break;
            case TileCollisionType.Trigger:
                _collider.ResponseType = CollisionResponseType.Trigger;
                break;
        }
    }

    private void SetCollisionsEnabledCore(bool enabled)
    {
        _collisionsEnabled = enabled;
        SynchronizeColliderRegistration();
    }

    private void SynchronizeColliderRegistration()
    {
        if (_collider is null)
            return;

        if (_collisionsEnabled)
            SceneLayer.ColliderRegistry.Register(_collider);
        else
            SceneLayer.ColliderRegistry.Unregister(_collider);
    }

    private void ApplyCollisionProfileToCollider()
    {
        if (_collider is null || string.IsNullOrWhiteSpace(_collisionProfileName))
            return;

        var scene = SceneLayer.Scene;

        if (scene is null)
            return;

        var profile = scene.CollisionProfiles.Get(_collisionProfileName);
        _collider.CollisionGroup = profile.ResolveCollisionGroup(scene.CollisionGroups);
        _collider.CollidesWith = profile.ResolveCollidesWith(scene.CollisionGroups);
    }

    /// <summary>
    /// Detaches the current collider from its scene-layer registry without otherwise
    /// changing this tile's collision settings.
    /// </summary>
    protected void DetachCollider()
    {
        if (_collider is null)
            return;

        SceneLayer.ColliderRegistry.Unregister(_collider);
        _collider = null;
    }

    /// <summary>
    /// Attaches this tile's collider and applies any collision state that was set
    /// before the collider became available.
    /// </summary>
    /// <param name="collider">The collider.</param>
    protected void AttachCollider(ICollider collider)
    {
        ArgumentNullException.ThrowIfNull(collider);

        if (_collider is not null)
            SceneLayer.ColliderRegistry.Unregister(_collider);

        _collider = collider;
        ApplyCollisionProfileToCollider();
        ApplyCollisionTypeToCollider();
        SynchronizeColliderRegistration();
    }

    #region IComparable<Tile> Members

    /// <summary>
    /// Compares this tile with another tile using their render ordering.
    /// </summary>
    /// <param name="tile">The tile.</param>
    /// <returns>A negative value, zero, or a positive value when this tile sorts before, with, or after the other tile. A null tile sorts after this instance.</returns>
    public int CompareTo(Tile? tile)
    {
        if (tile is null)
            return -1;

        var thisKey = GetSortKeyForCompare();
        var tileKey = tile.GetSortKeyForCompare();

        if (thisKey.IsPositionFixed && !tileKey.IsPositionFixed)
            return -1;

        if (!thisKey.IsPositionFixed && tileKey.IsPositionFixed)
            return 1;

        return (thisKey.Location, thisKey.ZOrder, thisKey.SceneLayerX)
            .CompareTo((tileKey.Location, tileKey.ZOrder, tileKey.SceneLayerX));
    }

    private TileSortKey GetSortKeyForCompare()
    {
        var renderContext = RenderContext.Current;

        // Outside an active render pass preserve the historical live comparison
        // semantics. During rendering, capture the expensive virtual/property values
        // once per tile and reuse them for every comparison in this sort pass.
        if (renderContext is null)
            return CaptureSortKey();

        long renderPassId = renderContext.PassId;

        if (_sortKeyRenderPassId != renderPassId)
        {
            _sortKey = CaptureSortKey();
            _sortKeyRenderPassId = renderPassId;
        }

        return _sortKey;
    }

    private TileSortKey CaptureSortKey()
    {
        bool isPositionFixed = IsPositionFixed;
        Rectangle drawLocationWorld = DrawLocationWorld;
        Spacing overhang = Overhang;

        float location = isPositionFixed
            ? drawLocationWorld.Top + overhang.Top
            : drawLocationWorld.Bottom - overhang.Bottom - 1;

        return new TileSortKey(
            isPositionFixed,
            location,
            zOrder,
            SceneLayerCoordinates.X);
    }

    private readonly record struct TileSortKey(
        bool IsPositionFixed,
        float Location,
        int ZOrder,
        float SceneLayerX);

    #endregion IComparable<Tile> Members

    #region IDisposable Members

    /// <summary>
    /// Releases the resources owned by this instance.
    /// </summary>
    public virtual void Dispose()
    {
        IsDisposed = true;
        UnregisterAnimation(this);

        animator?.Dispose();

        if (_collider is not null)
            SceneLayer.ColliderRegistry.Unregister(_collider);

        _collider = null;
        GC.SuppressFinalize(this);
    }

    #endregion IDisposable Members
}
