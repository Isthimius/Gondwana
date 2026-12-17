using System.ComponentModel;
using System.Drawing.Design;
using Gondwana.Drawing;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Physics.Collisions;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Scenes.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;

namespace Gondwana.Tooling.Studio.Scenes.WinForms;

/// <summary>
/// PropertyGrid adapter that preserves sparse GSCN tiles: selecting a cell does
/// not create a definition until the user changes a value or assigns content.
/// </summary>
internal sealed class TilePropertyAdapter : IAnimationKeySource, IThumbnailPropertySource
{
    private readonly SceneDocument _document;
    private readonly SceneLayerDefinition _layer;
    private readonly int _x;
    private readonly int _y;
    private readonly Action _changed;
    private readonly Func<(TilesheetRegionDefinition? Region, SceneFrameDefinition? Frame)>? _region;
    private readonly Func<IEnumerable<string>>? _animationKeys;
    private readonly Func<string, SceneFrameDefinition?>? _animationFrame;

    internal (SceneDefinition, SceneLayerDefinition) ProfileContext => (_document.Definition, _layer);
    internal ITileVisualPropertySource? Visuals { get; }
    internal IEnumerable<string> AnimationKeys => _animationKeys?.Invoke() ?? [];
    IEnumerable<string> IAnimationKeySource.AnimationKeys => AnimationKeys;
    bool IThumbnailPropertySource.ThumbnailContextIsCurrent => Visuals?.IsCurrent(this) == true;

    ThumbnailChoices IThumbnailPropertySource.GetThumbnailChoices(string propertyName, object? current) =>
        propertyName == nameof(Frame) ? Visuals!.Frames(current as SceneFrameDefinition) : Visuals!.Animations(current as string);

    FramePreview? IThumbnailPropertySource.GetThumbnailPreview(string propertyName, object? value) =>
        propertyName == nameof(Frame)
            ? Visuals!.FramePreview(value as SceneFrameDefinition, AnimationKey)
            : Visuals!.AnimationPreview(value as string);

    /// <summary>Creates a property-grid view of a sparse cell; setters materialize the cell, mark the document dirty, and notify the editor.</summary>
    /// <param name="document">The scene document containing the cell.</param>
    /// <param name="layer">The layer whose sparse tile collection is edited.</param>
    /// <param name="x">Zero-based cell column.</param>
    /// <param name="y">Zero-based cell row.</param>
    /// <param name="changed">Callback refreshing the editor after a mutation.</param>
    /// <param name="region">Optional resolver for the cell's source region and frame, used to display effective geometry.</param>
    /// <param name="animationKeys">Available animation keys in the current scene.</param>
    /// <param name="animationFrame">Resolves an animation key to a new copy of its first frame.</param>
    /// <param name="visuals">Optional source of frame choices and borrowed thumbnail artwork.</param>
    public TilePropertyAdapter(
        SceneDocument document,
        SceneLayerDefinition layer,
        int x,
        int y,
        Action changed,
        Func<(TilesheetRegionDefinition? Region, SceneFrameDefinition? Frame)>? region = null,
        Func<IEnumerable<string>>? animationKeys = null,
        Func<string, SceneFrameDefinition?>? animationFrame = null,
        ITileVisualPropertySource? visuals = null)
    {
        _document = document;
        _layer = layer;
        _x = x;
        _y = y;
        _changed = changed;
        _region = region;
        _animationKeys = animationKeys;
        _animationFrame = animationFrame;
        Visuals = visuals;
    }

    private SceneLayerTileDefinition? Tile =>
        _document.FindTile(_layer, _x, _y);

    private void Change(Action<SceneLayerTileDefinition> change)
    {
        _document.EditTile(
            _layer,
            _x,
            _y,
            "Change tile properties",
            change);

        _changed();
    }

    /// <summary>Gets the zero-based column of the edited scene-layer cell.</summary>
    [Category("Cell"), ReadOnly(true)]
    [Description("Zero-based column of this cell within the selected scene layer; read-only.")]
    public int X => _x;

    /// <summary>Gets the zero-based row of the edited scene-layer cell.</summary>
    [Category("Cell"), ReadOnly(true)]
    [Description("Zero-based row of this cell within the selected scene layer; read-only.")]
    public int Y => _y;

    /// <summary>Gets whether the sparse layer contains a persisted tile entry for this cell.</summary>
    [Category("Cell"), ReadOnly(true)]
    [Description(
        "True when this cell has a saved tile definition. Editing an empty cell creates one; merely selecting it does not.")]
    public bool HasExplicitDefinition => Tile is not null;

    /// <summary>Gets or sets the persistent identifier of this cell.</summary>
    [Category("Identity")]
    [Description("Persistent ID of this cell, including before it has been painted.")]
    public Guid Id
    {
        get => Tile?.Id ?? _layer.GetDefaultTileId(_x, _y);
        set => Change(tile => tile.Id = value == Guid.Empty ? _layer.GetDefaultTileId(_x, _y) : value);
    }

    /// <summary>
    /// Gets or sets the optional lookup name.
    /// </summary>
    [Category("Identity")]
    [Description("Optional lookup name for finding this specific tile placement.")]
    public string? Nickname
    {
        get => Tile?.Nickname;
        set => Change(tile => tile.Nickname = value);
    }

    /// <summary>
    /// Gets or sets whether this drawable is visible.
    /// </summary>
    [Category("Appearance")]
    [Description("Whether this tile is drawn within the layer; false keeps its saved frame and other settings.")]
    public bool Visible
    {
        get => Tile?.Visible ?? true;
        set => Change(tile => tile.Visible = value);
    }

    /// <summary>Gets or sets a copied logical source frame, clearing animation playback when a static frame is chosen.</summary>
    [Category("Appearance"), TypeConverter(typeof(TileFrameConverter))]
    [Editor(typeof(ThumbnailPropertyEditor), typeof(UITypeEditor))]
    [Description(
        "Choose a frame from the scene's associated GTS sources. Choosing a static frame clears AnimationKey and StartAnimation; (none) clears the frame.")]
    public SceneFrameDefinition? Frame
    {
        get => Tile?.Frame;
        set => Change(tile =>
        {
            tile.Frame = CopyFrame(value);
            tile.AnimationKey = null;
            tile.StartAnimation = false;
        });
    }

    internal static SceneFrameDefinition? CopyFrame(SceneFrameDefinition? frame) => frame is null
        ? null
        : new()
        {
            Tilesheet = frame.Tilesheet,
            RegionName = frame.RegionName,
            XTile = frame.XTile,
            YTile = frame.YTile
        };

    /// <summary>Gets or sets the placement orientation without modifying source atlas metadata.</summary>
    [Category("Appearance"), TypeConverter(typeof(TileTransformConverter))]
    [Description("Orientation of this placement. Source atlas metadata remains unchanged.")]
    public TileTransform Transform
    {
        get => Tile?.Transform ?? TileTransform.Identity;
        set => Change(tile => tile.Transform = value);
    }

    internal void ApplyTransform(TileTransform operation) =>
        Transform = TileTransformGeometry.Compose(Transform, operation);

    /// <summary>
    /// Gets the tile dimensions in pixels.
    /// </summary>
    [Category("Geometry"), ReadOnly(true)]
    [Description("Unrotated source frame width and height in pixels, from the referenced tilesheet region.")]
    public Size TileSize => _region?.Invoke().Region?.TileSize ?? Size.Empty;

    /// <summary>Gets the source tile dimensions after applying the placement orientation.</summary>
    [Category("Geometry"), ReadOnly(true)]
    [Description("Source frame dimensions after the tile's rotation or flip is applied.")]
    public Size EffectiveTileSize => TileTransformGeometry.TransformSize(TileSize, Transform);

    /// <summary>
    /// Gets the current frame's visual overhang beyond its tile bounds.
    /// </summary>
    [Category("Geometry"), ReadOnly(true), TypeConverter(typeof(SceneSpacingConverter))]
    [Description("Pixels of source artwork that extend past the tile footprint on each side.")]
    public Spacing Overhang => _region?.Invoke().Region?.Overhang ?? Spacing.None;

    /// <summary>Gets source overhang edges remapped by the placement orientation.</summary>
    [Category("Geometry"), ReadOnly(true), TypeConverter(typeof(SceneSpacingConverter))]
    [Description("Overhang edges adjusted for this placement's rotation or flip.")]
    public Spacing EffectiveOverhang => TileTransformGeometry.TransformSpacing(Overhang, Transform);

    /// <summary>Gets the source region padding in pixels, or no padding when the region cannot be resolved.</summary>
    [Category("Geometry"), ReadOnly(true), TypeConverter(typeof(SceneSpacingConverter))]
    [Description("Per-edge spacing around frames in the source tilesheet region, before placement transforms.")]
    public Spacing SourceTilePadding => _region?.Invoke().Region?.TilePadding ?? Spacing.None;

    /// <summary>Gets source padding edges remapped by the placement orientation.</summary>
    [Category("Geometry"), ReadOnly(true), TypeConverter(typeof(SceneSpacingConverter))]
    [Description("Source frame padding with its sides remapped by this tile's rotation or flip.")]
    public Spacing EffectiveTilePadding => TileTransformGeometry.TransformSpacing(SourceTilePadding, Transform);

    private CollisionAdjust SourceFrameCollisionAdjust
    {
        get
        {
            var source = _region?.Invoke();
            var region = source?.Region;
            var frame = source?.Frame;

            return region?.Frames
                       .FirstOrDefault(candidate => candidate.XTile == frame?.XTile && candidate.YTile == frame?.YTile)
                       ?.CollisionAdjust
                   ?? region?.CollisionAdjust ?? AdjustCollisionArea;
        }
    }

    /// <summary>Gets frame or instance collision adjustments with edges remapped by the placement orientation.</summary>
    [Category("Collision"), ReadOnly(true), TypeConverter(typeof(CollisionAdjustConverter))]
    [Description(
        "Read-only collision-box insets after the selected frame or instance settings and the tile transform are applied.")]
    public CollisionAdjust EffectiveCollisionAdjust => TileTransformGeometry.TransformCollisionAdjust(
        AdjustCollisionAreaByFrame ? SourceFrameCollisionAdjust : AdjustCollisionArea,
        Transform);

    /// <summary>Gets or sets whether the materialized tile has animation enabled.</summary>
    [Category("Animation")]
    [Description(
        "Explicitly enable the tile's animation system. A nonblank AnimationKey also enables it when materialized; StartAnimation controls automatic playback.")]
    public bool EnableAnimator
    {
        get => Tile?.EnableAnimator ?? false;
        set => Change(tile => tile.EnableAnimator = value);
    }

    /// <summary>
    /// Gets or sets the lookup key of the referenced animation.
    /// </summary>
    [Category("Animation")]
    [Description("Optional GANI cycle key. Choosing a loaded animation also sets Frame to its first frame; (none) clears the key.")]
    [TypeConverter(typeof(AnimationKeyConverter))]
    [Editor(typeof(ThumbnailPropertyEditor), typeof(UITypeEditor))]
    public string? AnimationKey
    {
        get => Tile?.AnimationKey;
        set => Change(tile =>
        {
            tile.AnimationKey = string.IsNullOrWhiteSpace(value) ? null : value;

            if (tile.AnimationKey is { } key && _animationFrame?.Invoke(key) is { } frame)
                tile.Frame = frame;
        });
    }

    /// <summary>Gets or sets whether the assigned animation starts when the tile is materialized.</summary>
    [Category("Animation")]
    [Description(
        "Whether the assigned animation begins automatically when the tile is materialized; requires a nonblank AnimationKey, which also enables the animator.")]
    public bool StartAnimation
    {
        get => Tile?.StartAnimation ?? false;
        set => Change(tile => tile.StartAnimation = value);
    }

    /// <summary>
    /// Gets or sets whether scene-layer fog applies to this tile.
    /// </summary>
    [Category("Appearance")]
    [Description("Whether scene-layer fog affects this tile.")]
    public bool EnableFog
    {
        get => Tile?.EnableFog ?? false;
        set => Change(tile => tile.EnableFog = value);
    }

    /// <summary>Gets or sets whether collision-area adjustments come from the current frame.</summary>
    [Category("Collision")]
    [Description("Use collision-box insets from the active source frame instead of the values in AdjustCollisionArea.")]
    public bool AdjustCollisionAreaByFrame
    {
        get => Tile?.AdjustCollisionAreaByFrame ?? false;
        set => Change(tile => tile.AdjustCollisionAreaByFrame = value);
    }

    /// <summary>Gets or sets instance collision insets in pixels; negative values expand the area.</summary>
    [Category("Collision")]
    [TypeConverter(typeof(CollisionAdjustConverter))]
    [Description(
        "Collision-box insets: top, right, bottom, left. Applied when AdjustCollisionAreaByFrame is false. Positive shrinks; negative expands.")]
    public CollisionAdjust AdjustCollisionArea
    {
        get => Tile?.AdjustCollisionArea ?? CollisionAdjust.None;
        set => Change(tile => tile.AdjustCollisionArea = value);
    }

    /// <summary>Gets or sets the instance collision behavior used when frame collision types are disabled.</summary>
    [Category("Collision")]
    [Description("Collision behavior for this placement when CollisionTypeByFrame is false; None disables it.")]
    public TileCollisionType CollisionType
    {
        get => Tile?.CollisionType ?? TileCollisionType.None;
        set => Change(tile => tile.CollisionType = value);
    }

    /// <summary>Gets or sets whether collision behavior comes from the current frame.</summary>
    [Category("Collision")]
    [Description("Use collision behavior from the active source frame instead of the instance CollisionType.")]
    public bool CollisionTypeByFrame
    {
        get => Tile?.CollisionTypeByFrame ?? false;
        set => Change(tile => tile.CollisionTypeByFrame = value);
    }

    /// <summary>Gets or sets the collision-profile lookup name; blank input clears the name.</summary>
    [Category("Collision")]
    [Description("Collision rules for this tile. Choose Use layer default to follow the layer’s profile.")]
    [TypeConverter(typeof(SceneProfileConverter))]
    public string? CollisionProfileName
    {
        get => Tile?.CollisionProfileName;
        set => Change(tile => tile.CollisionProfileName = string.IsNullOrWhiteSpace(value) ? null : value);
    }
}
