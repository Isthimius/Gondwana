using System.Drawing;
using System.Numerics;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Collisions;
using Gondwana.Navigation;
using Gondwana.Physics.Collisions;
using Gondwana.Physics.Movement;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;

namespace Gondwana.Drawing.Sprites;

/// <summary>
/// Represents a movable visual element on a scene layer.
/// </summary>
public partial class Sprite : Tile, IMovableOnSceneLayer, ICollisionMovableEntity, IDisposable
{
    /// <summary>Gets the originating template, retained for identity only. Live properties are independent.</summary>
    public SpriteTemplate? Template { get; internal set; }

    internal bool IsScenePlacement { get; set; }

    /// <summary>
    /// Occurs when the sprite position changes.
    /// </summary>
    public event Action<SpriteMovedEventArgs>? SpriteMoved;

    /// <summary>
    /// Occurs when the sprite visual bounds change.
    /// </summary>
    public event Action<Sprite>? VisualBoundsChanged;

    /// <summary>
    /// Occurs when disposal begins.
    /// </summary>
    /// <remarks>
    /// Subscribers run in registration order. Callback failures are collected and reported as
    /// an AggregateException after all subscribers and resource cleanup have completed.
    /// </remarks>
    public event Action<Sprite>? Disposing;

    internal SceneLayer _sceneLayer;

    private HorizontalAlignment _horizAlign;
    private VerticalAlignment _vertAlign;
    private int _nudgeX;
    private int _nudgeY;
    private Size _renderSize;
    private float _rotation;

    internal bool _pendingDispose;
    private bool _disposed;

    private PointF _sceneLayerCoordinates;

    /// <summary>
    /// Initializes a new instance of the <c>Sprite</c> class.
    /// </summary>
    /// <param name="sceneLayer">The scene layer that owns the content.</param>
    /// <param name="frame">The frame.</param>
    protected internal Sprite(SceneLayer sceneLayer, Frame frame)
        : this(
            sceneLayer,
            frame,
            SpriteManager.Instance.DefaultCollisionProfile)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <c>Sprite</c> class.
    /// </summary>
    /// <param name="sceneLayer">The scene layer that owns the content.</param>
    /// <param name="frame">The frame.</param>
    /// <param name="collisionProfileName">The name of the scene collision profile to apply.</param>
    protected internal Sprite(
        SceneLayer sceneLayer,
        Frame frame,
        string collisionProfileName)
        : this(sceneLayer, frame, collisionProfileName, null)
    {
    }

    internal Sprite(
        SceneLayer sceneLayer,
        Frame frame,
        string collisionProfileName,
        string? navigationProfileName)
    {
        _sceneLayer = sceneLayer
                      ?? throw new ArgumentNullException(
                          nameof(sceneLayer),
                          "Sprite must be attached to a SceneLayer.");

        SetNavigationProfile(navigationProfileName);
        animator = new Animator(this);
        pauseAnimation = false;
        _horizAlign = HorizontalAlignment.Center;
        _vertAlign = VerticalAlignment.Bottom;
        _nudgeX = 0;
        _nudgeY = 0;

        Movement = new MovementController(
            this,
            MovementState.ForSceneLayer(),
            SceneLayer);

        AttachCollider(
            new TileCollider(
                this,
                collisionGroup: CollisionMasks.None,
                collidesWith: CollisionMasks.None));

        SetCollisionProfile(collisionProfileName);
        CurrentFrame = frame;

        _renderSize = SpriteManager.Instance.SizeNewSpritesToSceneLayer
            ? new Size(_sceneLayer.TileWidth, _sceneLayer.TileHeight)
            : CurrentFrame.TileSize;

        zOrder = 1;

        _sceneLayer.RefreshQueue.AddWorldRect(VisualBoundsWorld);
        SpriteManager.Instance.AddSprite(this);
    }

    /// <summary>
    /// Copy constructor used by <see cref="SpriteManager.CloneSprite(Sprite)"/>.
    /// </summary>
    /// <param name="sprite">The sprite whose state is copied.</param>
    /// <param name="sceneLayer">The scene layer to associate with the sprite or its collision profiles.</param>
    internal Sprite(Sprite sprite, SceneLayer sceneLayer)
    {
        ArgumentNullException.ThrowIfNull(sprite);

        _sceneLayer = sceneLayer
                      ?? throw new ArgumentNullException(
                          nameof(sceneLayer),
                          "Sprite must be attached to a SceneLayer.");

        // Clones share a name, but their destination scenes can define different rules.
        SetNavigationProfile(sprite.NavigationProfileName);
        animator = new Animator(this);

        Template = sprite.Template;
        frame = sprite.frame;
        CopyCollisionSettingsFrom(sprite);
        _horizAlign = sprite._horizAlign;
        _vertAlign = sprite._vertAlign;
        _nudgeX = sprite._nudgeX;
        _nudgeY = sprite._nudgeY;
        _renderSize = sprite._renderSize;
        _rotation = sprite._rotation;
        ZOrder = sprite.zOrder;
        visible = sprite.visible;
        _sceneLayerCoordinates = sprite.SceneLayerCoordinates;

        Movement = new MovementController(
            this,
            MovementState.ForSceneLayer(),
            SceneLayer);

        AttachCollider(
            new TileCollider(
                this,
                collisionGroup: CollisionMasks.None,
                collidesWith: CollisionMasks.None));

        if (string.IsNullOrWhiteSpace(CollisionProfileName))
            SetCollisionProfile(SpriteManager.Instance.DefaultCollisionProfile);

        if (sprite.StateMachine is { } machine)
            BindStateMachine(machine.Definition, machine.CurrentState, machine.BindingFrame, machine.StartOnBind, machine.Activated);
        else if (sprite.ValidStates.Count != 0)
            ConfigureStates(sprite.ValidStates, sprite.CurrentState);

        _sceneLayer.RefreshQueue.AddWorldRect(VisualBoundsWorld);
        SpriteManager.Instance.AddSprite(this);
    }

    ~Sprite()
    {
        Dispose();
    }

    /// <summary>
    /// Gets the coordinate space used by the position API.
    /// </summary>
    public MovementSpace PositionSpace => MovementSpace.Grid;

    /// <summary>
    /// Gets the sprite position in scene-layer grid coordinates.
    /// </summary>
    /// <returns>The sprite position in scene-layer grid coordinates.</returns>
    public Vector2 GetPosition() =>
        new(_sceneLayerCoordinates.X, _sceneLayerCoordinates.Y);

    /// <summary>
    /// Sets the sprite position in scene-layer grid coordinates and invalidates its old and new bounds.
    /// </summary>
    /// <param name="pos">The new position in scene-layer grid coordinates.</param>
    public void SetPosition(Vector2 pos)
    {
        PointF oldCoord = _sceneLayerCoordinates;
        var oldDraw = DirtyBounds();
        _sceneLayerCoordinates = new PointF(pos.X, pos.Y);

        if (oldDraw.HasValue)
        {
            Rectangle movementWorldRect = Rectangle.Union(oldDraw.Value, VisualBoundsWorld);
            movementWorldRect.Inflate(5, 5);
            _sceneLayer.RefreshQueue.AddWorldRect(movementWorldRect);
        }

        SpriteMoved?.Invoke(
            new SpriteMovedEventArgs(this, oldCoord, _sceneLayerCoordinates));
    }

    /// <summary>
    /// Gets or sets the clockwise visual rotation, in degrees, around the
    /// center of the sprite's render rectangle.
    /// </summary>
    /// <remarks>
    /// Rotation affects rendering and dirty-region bounds. Collision geometry
    /// remains axis-aligned and continues to use <see cref="Tile.CollisionArea"/>.
    /// </remarks>
    public float Rotation
    {
        get => _rotation;
        set
        {
            if (!float.IsFinite(value))
                throw new ArgumentOutOfRangeException(nameof(value), "Rotation must be a finite number of degrees.");

            float normalized = value % 360f;

            if (normalized < 0f)
                normalized += 360f;

            if (_rotation.Equals(normalized))
                return;

            var oldBounds = DirtyBounds();
            _rotation = normalized;
            InvalidateVisualChange(oldBounds);
        }
    }

    /// <summary>
    /// Gets the axis-aligned world-pixel bounds enclosing the rotated sprite.
    /// </summary>
    public Rectangle VisualBoundsWorld =>
        GetRotatedBounds(DrawLocationWorld, Rotation);

    /// <summary>
    /// Gets the axis-aligned screen-pixel bounds enclosing the rotated sprite.
    /// </summary>
    /// <param name="view">The view used for presentation and coordinate conversion.</param>
    /// <returns>The bounds in screen pixels for the supplied view.</returns>
    public RectangleF GetVisualBoundsScreen(View view) =>
        GetRotatedBounds(GetDrawLocationScreen(view), Rotation);

    internal RectangleF GetVisualBoundsScreen(RectangleF renderRectScreen) =>
        GetRotatedBounds(renderRectScreen, Rotation);

    /// <inheritdoc />
    public override void Draw(
        BackbufferBase backbuffer,
        RectangleF destRectScreen)
    {
        if (Rotation == 0f)
        {
            base.Draw(backbuffer, destRectScreen);
            return;
        }

        float centerX = destRectScreen.Left + destRectScreen.Width * 0.5f;
        float centerY = destRectScreen.Top + destRectScreen.Height * 0.5f;
        var canvas = backbuffer.Canvas;

        canvas.Save();

        try
        {
            canvas.RotateDegrees(Rotation, centerX, centerY);
            base.Draw(backbuffer, destRectScreen);
        }
        finally
        {
            canvas.Restore();
        }
    }

    /// <summary>
    /// Applies a world-pixel translation without rebuilding the absolute position
    /// from an integer rectangle, preserving fractional coordinates on the other axis.
    /// </summary>
    /// <param name="dx">The horizontal displacement in world pixels.</param>
    /// <param name="dy">The vertical displacement in world pixels.</param>
    public void TranslateWorldPx(int dx, int dy)
    {
        if (dx == 0 && dy == 0)
            return;

        var originalRect = CollisionArea;
        var translatedRect = originalRect;
        translatedRect.X += dx;
        translatedRect.Y += dy;

        var originalSceneCoord =
            GetSceneLayerCoordsFromSpriteWorldRect(originalRect);

        var translatedSceneCoord =
            GetSceneLayerCoordsFromSpriteWorldRect(translatedRect);

        var sceneDelta = new Vector2(
            translatedSceneCoord.X - originalSceneCoord.X,
            translatedSceneCoord.Y - originalSceneCoord.Y);

        SetPosition(GetPosition() + sceneDelta);
    }

    /// <summary>
    /// Clears the requested horizontal and vertical velocity components.
    /// </summary>
    /// <param name="cancelX">Whether to clear the horizontal velocity component.</param>
    /// <param name="cancelY">Whether to clear the vertical velocity component.</param>
    public void CancelVelocityComponent(bool cancelX, bool cancelY)
    {
        Movement.ZeroVelocityComponent(cancelX, cancelY);
    }

    /// <summary>
    /// Gets the controller that manages sprite movement.
    /// </summary>
    public MovementController Movement { get; private set; } = null!;

    /// <summary>Gets the name used for new navigation commands, or null for the grid's own terrain rules.</summary>
    public string? NavigationProfileName { get; private set; }

    /// <summary>Resolves the selected profile in the sprite's current scene, or returns null when none is selected.</summary>
    /// <exception cref="InvalidOperationException">A named profile requires a layer attached to a scene.</exception>
    /// <exception cref="KeyNotFoundException">The current scene does not define the selected profile.</exception>
    public NavigationProfile? NavigationProfile
    {
        get
        {
            if (NavigationProfileName is not { } name)
                return null;

            var scene = _sceneLayer.Scene
                ?? throw new InvalidOperationException($"Navigation profile '{name}' requires a scene.");

            return scene.NavigationProfiles.Get(name);
        }
    }

    /// <summary>
    /// Chooses the scene profile for future navigation commands. A trip already
    /// underway keeps its original rules, including for any detours.
    /// </summary>
    /// <param name="name">A scene profile name. Pass null or whitespace to clear the selection.</param>
    /// <exception cref="KeyNotFoundException">The attached scene does not define the requested profile.</exception>
    public void SetNavigationProfile(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            NavigationProfileName = null;
            return;
        }

        // Validate before changing the current selection. A detached layer can
        // retain the name until the next trip resolves it in the new scene.
        _sceneLayer.Scene?.NavigationProfiles.Get(name);
        NavigationProfileName = name;
    }

    /// <inheritdoc/>
    public override Frame CurrentFrame
    {
        get => base.CurrentFrame;
        set
        {
            var oldBounds = DirtyBounds();
            base.CurrentFrame = value;
            InvalidateVisualChange(oldBounds);
        }
    }

    /// <inheritdoc/>
    public override bool Visible
    {
        get => visible;
        set
        {
            if (visible == value)
                return;

            visible = value;

            if (_sceneLayer.Scene?.UsesDirtyRegionRendering != false)
                _sceneLayer.RefreshQueue.AddWorldRect(VisualBoundsWorld);
        }
    }

    /// <summary>
    /// Gets or sets the horiz align.
    /// </summary>
    public HorizontalAlignment HorizAlign
    {
        get => _horizAlign;
        set => SetVisualProperty(ref _horizAlign, value);
    }

    /// <summary>
    /// Gets or sets the vert align.
    /// </summary>
    public VerticalAlignment VertAlign
    {
        get => _vertAlign;
        set => SetVisualProperty(ref _vertAlign, value);
    }

    /// <summary>
    /// Gets or sets the nudge x.
    /// </summary>
    public int NudgeX
    {
        get => _nudgeX;
        set => SetVisualProperty(ref _nudgeX, value);
    }

    /// <summary>
    /// Gets or sets the nudge y.
    /// </summary>
    public int NudgeY
    {
        get => _nudgeY;
        set => SetVisualProperty(ref _nudgeY, value);
    }

    /// <summary>
    /// Gets or sets the render size.
    /// </summary>
    public Size RenderSize
    {
        get => _renderSize;
        set => SetVisualProperty(ref _renderSize, value);
    }

    /// <inheritdoc/>
    public override Rectangle DrawLocationWorld =>
        GetPlacementBounds(
            _sceneLayer,
            SceneLayerCoordinates,
            _renderSize,
            HorizAlign,
            VertAlign,
            new(NudgeX, NudgeY));

    /// <summary>Computes the unrotated drawable bounds for a sprite position without materializing a sprite.</summary>
    public static Rectangle GetPlacementBounds(
        SceneLayer layer,
        PointF position,
        Size size,
        HorizontalAlignment horizontal,
        VerticalAlignment vertical,
        Point nudge)
    {
        var anchor = layer.CoordinateSystem.GetAnchorPixelAtSceneLayerCoordinates(layer, position);

        int x = horizontal switch
        {
            HorizontalAlignment.Center => (layer.TileWidth - size.Width) / 2,
            HorizontalAlignment.Right => layer.TileWidth - size.Width,
            _ => 0
        };

        int y = vertical switch
        {
            VerticalAlignment.Middle => (layer.TileHeight - size.Height) / 2,
            VerticalAlignment.Bottom => layer.TileHeight - size.Height,
            _ => 0
        };

        return new Rectangle(
            anchor.X + x + nudge.X,
            anchor.Y + y + nudge.Y,
            size.Width,
            size.Height);
    }

    /// <inheritdoc/>
    public override bool IsPositionFixed => false;

    /// <inheritdoc/>
    public override PointF SceneLayerCoordinates => _sceneLayerCoordinates;

    /// <inheritdoc/>
    public override SceneLayer SceneLayer => _sceneLayer;

    /// <inheritdoc/>
    public override int ZOrder
    {
        get => zOrder;
        set
        {
            value = Math.Max(1, value);

            if (zOrder == value)
                return;

            zOrder = value;

            if (_sceneLayer.Scene?.UsesDirtyRegionRendering != false)
                _sceneLayer.RefreshQueue.AddWorldRect(VisualBoundsWorld);
        }
    }

    internal PointF GetSceneLayerCoordsFromSpriteWorldRect(Rectangle worldRectPx)
    {
        worldRectPx.X -= NudgeX;
        worldRectPx.Y -= NudgeY;

        switch (HorizAlign)
        {
            case HorizontalAlignment.Center:
                worldRectPx.X -= (_sceneLayer.TileWidth - worldRectPx.Width) / 2;
                break;
            case HorizontalAlignment.Right:
                worldRectPx.X -= _sceneLayer.TileWidth - worldRectPx.Width;
                break;
        }

        switch (VertAlign)
        {
            case VerticalAlignment.Middle:
                worldRectPx.Y -= (_sceneLayer.TileHeight - worldRectPx.Height) / 2;
                break;
            case VerticalAlignment.Bottom:
                worldRectPx.Y -= _sceneLayer.TileHeight - worldRectPx.Height;
                break;
        }

        return _sceneLayer.CoordinateSystem.GetSceneLayerCoordinatesAtPixel(
            _sceneLayer,
            worldRectPx.Location);
    }

    /// <inheritdoc/>
    public override void Dispose()
    {
        _pendingDispose = true;
    }

    internal void DisposeResources()
    {
        if (_disposed)
            return;

        _disposed = true;
        _pendingDispose = true;
        GC.SuppressFinalize(this);
        List<Exception>? errors = null;

        try
        {
            foreach (var subscriber in Delegate.EnumerateInvocationList(Disposing))
            {
                try
                {
                    subscriber(this);
                }
                catch (Exception ex)
                {
                    (errors ??= new()).Add(ex);
                }
            }
        }
        finally
        {
            if (_sceneLayer != null)
                _sceneLayer.RefreshQueue.AddWorldRect(VisualBoundsWorld);

            Movement.Dispose();
            SpriteMoved = null;
            VisualBoundsChanged = null;
            StateChanged = null;
            Disposing = null;
            ClearStateBinding();
            base.Dispose();
        }

        if (errors is not null)
            throw new AggregateException("Sprite disposal callbacks failed.", errors);
    }

    // GPU surfaces redraw the viewport, but subscribers still need actual visual changes.
    private Rectangle? DirtyBounds() =>
        _sceneLayer.Scene?.UsesDirtyRegionRendering == false ? null : VisualBoundsWorld;

    private void SetVisualProperty<T>(ref T fieldValue, T value)
    {
        if (EqualityComparer<T>.Default.Equals(fieldValue, value))
            return;

        if (_sceneLayer is null)
        {
            fieldValue = value;
            return;
        }

        var oldBounds = DirtyBounds();
        fieldValue = value;
        InvalidateVisualChange(oldBounds);
    }

    private void InvalidateVisualChange(Rectangle? oldBounds)
    {
        if (oldBounds.HasValue)
        {
            Rectangle dirtyBounds = Rectangle.Union(oldBounds.Value, VisualBoundsWorld);
            dirtyBounds.Inflate(2, 2);
            _sceneLayer.RefreshQueue.AddWorldRect(dirtyBounds);
        }

        VisualBoundsChanged?.Invoke(this);
    }

    private static Rectangle GetRotatedBounds(Rectangle rect, float degrees)
    {
        RectangleF bounds = GetRotatedBounds(
            new RectangleF(
                rect.X,
                rect.Y,
                rect.Width,
                rect.Height),
            degrees);

        return Rectangle.FromLTRB(
            (int)MathF.Floor(bounds.Left),
            (int)MathF.Floor(bounds.Top),
            (int)MathF.Ceiling(bounds.Right),
            (int)MathF.Ceiling(bounds.Bottom));
    }

    private static RectangleF GetRotatedBounds(RectangleF rect, float degrees)
    {
        if (rect.IsEmpty || degrees % 360f == 0f)
            return rect;

        float radians = degrees * MathF.PI / 180f;
        float sin = MathF.Abs(MathF.Sin(radians));
        float cos = MathF.Abs(MathF.Cos(radians));
        float width = rect.Width * cos + rect.Height * sin;
        float height = rect.Width * sin + rect.Height * cos;
        float centerX = rect.Left + rect.Width * 0.5f;
        float centerY = rect.Top + rect.Height * 0.5f;

        return new RectangleF(
            centerX - width * 0.5f,
            centerY - height * 0.5f,
            width,
            height);
    }
}
