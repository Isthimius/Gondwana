using System.ComponentModel;
using System.Drawing.Drawing2D;
using Gondwana.Scenes.GSCN;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

internal sealed partial class ScenePreviewControl
{
    private sealed record SpriteGesture(SceneSpriteVisual Visual, Point Start, PointF GrabOffset);

    private IReadOnlyList<SceneSpriteVisual> _sprites = [];
    private SceneSpriteVisual? _selectedSprite;
    private SpriteGesture? _spriteGesture;
    private (SceneSpriteVisual Visual, PointF Position)? _spriteGhost;
    private bool _showSprites = true;
    private bool _placingSprite;

    internal event Func<SceneSpriteVisual?, bool>? SpriteSelected;
    internal event Action<SceneSpriteVisual>? SpriteDoubleClicked;
    internal event Action<SceneSpriteVisual, PointF>? SpriteMoved;
    internal event Action? SpriteMoveCanceled;
    internal bool HasSpriteGesture => _spriteGesture is not null;
    internal event Action<Point, bool>? SpritePlacementHovered;
    internal event Action<Point, bool>? SpritePlacementRequested;
    internal event Action? SpritePlacementCanceled;
    internal bool HasSpritePlacement => _placingSprite;

    internal void BeginSpritePlacement()
    {
        CancelGesture();
        CancelSpriteGesture();
        CancelSpritePlacement();
        _placingSprite = true;
        Cursor = Cursors.Cross;
        Focus();
    }

    internal void CancelSpritePlacement()
    {
        if (!_placingSprite)
            return;

        _placingSprite = false;
        SetSpriteGhost(null);
        Cursor = Cursors.Default;
        SpritePlacementCanceled?.Invoke();
    }

    private void HoverSpritePlacement(Point point, bool snap)
    {
        if (_placingSprite)
            SpritePlacementHovered?.Invoke(point, snap);
    }

    private void UpdateSpritePlacementHover()
    {
        if (_placingSprite && IsHandleCreated)
            HoverSpritePlacement(PointToClient(Cursor.Position), snap: (ModifierKeys & Keys.Alt) == 0);
    }

    private void RequestSpritePlacement(Point point, bool snap)
    {
        if (_placingSprite)
            SpritePlacementRequested?.Invoke(point, snap);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string? SpriteStatus { get; set; }

    // Keep the existing extent and scroll position while the editor replaces borrowed artwork.
    internal void DetachSpriteArtwork()
    {
        _sprites = [];
        _selectedSprite = null;
        _spriteGhost = null;
        Invalidate();
    }

    internal void SetSprites(IReadOnlyList<SceneSpriteVisual> sprites)
    {
        _sprites = sprites;

        if (_selectedSprite is { } selected)
            _selectedSprite = sprites.FirstOrDefault(selected.SameInstance);

        UpdateSceneBounds();
        UpdateExtent();
        Invalidate();
    }

    internal void ShowSprites(bool shown)
    {
        _showSprites = shown;

        if (!shown)
        {
            CancelSpritePlacement();
            CancelSpriteGesture();
            SelectSprite(null);
            SpriteSelected?.Invoke(null);
        }

        UpdateSceneBounds();
        UpdateExtent();
        Invalidate();
    }

    internal void SelectSprite(SceneSpriteVisual? sprite)
    {
        _selectedSprite = sprite;
        Invalidate();
    }

    internal void SetSpriteGhost(SceneSpriteVisual? sprite, PointF position = default)
    {
        _spriteGhost = sprite is null ? null : (sprite, position);
        Invalidate();
    }

    internal bool TryGetSpriteDropPosition(
        SceneLayerDefinition layer,
        Point screen,
        bool snap,
        out PointF position)
    {
        position = default;
        var client = PointToClient(screen);

        if (!ClientRectangle.Contains(client) || _definition?.Layers.Contains(layer) != true ||
            !ReferenceEquals(layer, _selectedLayer) || !IsLayerDisplayed(layer))
            return false;

        UpdateOffset();
        position = PositionAt(layer, ScreenToWorld(client), snap);
        return true;
    }

    internal PointF PositionAt(SceneLayerDefinition layer, PointF world, bool snap)
    {
        var position = GetProjection(layer).WorldPxToContinuousGrid(world);

        return snap
            ? new(
                MathF.Round(position.X, MidpointRounding.AwayFromZero),
                MathF.Round(position.Y, MidpointRounding.AwayFromZero))
            : position;
    }

    private Rectangle SpriteBounds(SceneSpriteVisual visual, PointF position) =>
        visual.Bounds(GetProjection(visual.Layer), position);

    private IEnumerable<SceneSpriteVisual> SpritesInDrawOrder(SceneLayerDefinition layer) => _showSprites
        ? SceneSpriteVisual.InDrawOrder(_sprites, layer, GetProjection(layer))
        : [];

    internal SceneSpriteVisual? HitSprite(Point client)
    {
        if (!_showSprites || _definition is null)
            return null;

        UpdateOffset();
        var world = ScreenToWorld(client);

        var frontToBack = _definition.Layers.Where(IsLayerDisplayed).OrderBy(layer => layer.ZOrder)
            .SelectMany(SpritesInDrawOrder).Reverse();

        foreach (var visual in frontToBack)
        {
            var bounds = SpriteBounds(visual, visual.Placement.Position);
            using var rotation = new Matrix();
            rotation.RotateAt(-visual.Sprite.Rotation, Center(bounds));
            PointF[] points = [world];
            rotation.TransformPoints(points);

            if (((RectangleF)bounds).Contains(points[0]))
                return visual;
        }

        return null;
    }

    /// <summary>Opens the selected sprite's placement editor without starting a move gesture.</summary>
    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);

        if (e.Button != MouseButtons.Left || PaintingNavigation || _placingSprite || _spriteGhost is not null)
            return;

        var sprite = HitSprite(e.Location);

        if (sprite is null)
            return;

        CancelSpriteGesture();
        SelectSprite(sprite);
        SpriteSelected?.Invoke(sprite);
        SpriteDoubleClicked?.Invoke(sprite);
    }

    private bool TryStartSpriteGesture(Point point)
    {
        var sprite = HitSprite(point);

        if (sprite is null)
        {
            SelectSprite(null);
            SpriteSelected?.Invoke(null);
            return false;
        }

        CancelGesture();
        Focus();
        SelectSprite(sprite);

        if (SpriteSelected?.Invoke(sprite) == true)
        {
            var mouse = ScreenToWorld(point);
            var anchor = GetProjection(sprite.Layer).GridToWorldPx(sprite.Placement.Position);
            _spriteGesture = new(sprite, point, new(mouse.X - anchor.X, mouse.Y - anchor.Y));
            Capture = true;

            if (!Capture)
                CancelSpriteGesture();
        }

        return true;
    }

    private void ContinueSpriteGesture(Point point, bool snap)
    {
        if (_spriteGesture is not { } gesture)
            return;

        var size = SystemInformation.DragSize;

        var threshold = new Rectangle(
            gesture.Start.X - size.Width / 2,
            gesture.Start.Y - size.Height / 2,
            size.Width,
            size.Height);

        if (_spriteGhost is null && threshold.Contains(point))
            return;

        if (!ClientRectangle.Contains(point) || !IsLayerDisplayed(gesture.Visual.Layer))
        {
            SetSpriteGhost(null);
            return;
        }

        UpdateOffset();
        var mouse = ScreenToWorld(point);
        var world = new PointF(mouse.X - gesture.GrabOffset.X, mouse.Y - gesture.GrabOffset.Y);

        var position = point == gesture.Start
            ? gesture.Visual.Placement.Position
            : PositionAt(gesture.Visual.Layer, world, snap);

        SetSpriteGhost(gesture.Visual, position);
    }

    private void FinishSpriteGesture(Point point, bool snap)
    {
        ContinueSpriteGesture(point, snap);
        var gesture = _spriteGesture;
        var candidate = _spriteGhost;
        _spriteGesture = null;
        SetSpriteGhost(null);
        Capture = false;

        if (gesture is not null && candidate is { } ghost && ghost.Position != gesture.Visual.Placement.Position)
            SpriteMoved?.Invoke(gesture.Visual, ghost.Position);
        else
            SpriteMoveCanceled?.Invoke();
    }

    internal void CancelSpriteGesture()
    {
        if (_spriteGesture is null)
            return;

        _spriteGesture = null;
        SetSpriteGhost(null);
        Capture = false;
        SpriteMoveCanceled?.Invoke();
    }

    private static PointF Center(RectangleF bounds) => new(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);

    private void DrawSprite(
        Graphics graphics,
        SceneSpriteVisual sprite,
        PointF position,
        bool ghost = false)
    {
        if (!ghost && _spriteGesture?.Visual.SameInstance(sprite) == true && _spriteGhost is not null)
            return;

        sprite.Draw(graphics, ToScreen(SpriteBounds(sprite, position)), _selectedSprite?.SameInstance(sprite) == true, ghost);
    }

    private void IncludeSpriteBounds(IEnumerable<SceneLayerDefinition> layers)
    {
        if (!_showSprites)
            return;

        foreach (var layer in layers)
        {
            var projection = GetProjection(layer);

            foreach (var sprite in _sprites)
            {
                if (!ReferenceEquals(sprite.Layer, layer))
                    continue;

                var bounds = sprite.RotatedBounds(projection);
                _spriteBounds = _spriteBounds.IsEmpty ? bounds : RectangleF.Union(_spriteBounds, bounds);
            }
        }
    }
}
