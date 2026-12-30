using System.Drawing;
using Gondwana.Navigation;
using Gondwana.Physics.Collisions;
using Gondwana.SkiaSharp;
using SkiaSharp;

namespace Gondwana.Drawing.Tilesheets;

/// <summary>
/// Represents a rectangular region within a tilesheet that contains a grid of frames.
/// </summary>
public sealed class TilesheetRegion : IDisposable
{
    /// <summary>
    /// The default name assigned to tilesheet regions when no name is specified.
    /// </summary>
    public static readonly string DefaultRegionName = "default";

    private TilesheetRegionSlice?[,]? _tileCache;
    private readonly Dictionary<(int x, int y), CollisionAdjust> _frameCollisionAdjustments = [];
    private readonly Dictionary<(int x, int y), TileCollisionType> _frameCollisionTypes = [];
    private readonly Dictionary<(int x, int y), FrameNavigation> _frameNavigation = [];
    private NavigationSettings _defaultNavigation = NavigationSettings.Resolve(null, null, null);
    private CollisionAdjust _collisionAdjust = Gondwana.Physics.Collisions.CollisionAdjust.None;
    private TileCollisionType _collisionType = TileCollisionType.None;
    private bool _disposed;

    private TilesheetRegion() { }

    internal TilesheetRegion(
        Tilesheet tilesheet,
        string name,
        Rectangle area,
        Size tileSize,
        Spacing tilePadding,
        Spacing regionMargin,
        Spacing overhangPixels,
        CollisionAdjust collisionAdjust,
        TileCollisionType collisionType)
    {
        Tilesheet = tilesheet ?? throw new ArgumentNullException(nameof(tilesheet));
        Name = string.IsNullOrWhiteSpace(name) ? DefaultRegionName : name;

        // Assign backing fields directly so construction performs one cache build.
        _area = area;
        _tileSize = tileSize;
        _tilePadding = tilePadding;
        _regionMargin = regionMargin;
        Overhang = overhangPixels;
        _collisionAdjust = collisionAdjust;
        _collisionType = collisionType;

        BuildTileCache();
    }

    private Rectangle _area;
    private Size _tileSize;
    private Spacing _tilePadding = Spacing.None;
    private Spacing _regionMargin = Spacing.None;

    /// <summary>
    /// Gets the tilesheet that owns this region.
    /// </summary>
    public Tilesheet Tilesheet { get; private set; } = null!;

    /// <summary>
    /// Gets the region name.
    /// </summary>
    public string Name { get; private set; } = DefaultRegionName;

    /// <summary>
    /// Gets or sets the region bounds in tilesheet image pixels.
    /// </summary>
    public Rectangle Area
    {
        get => _area;
        set
        {
            _area = value;
            BuildTileCache();
        }
    }

    /// <summary>
    /// Gets or sets the tile dimensions in pixels.
    /// </summary>
    public Size TileSize
    {
        get => _tileSize;
        set
        {
            _tileSize = value;
            BuildTileCache();
        }
    }

    /// <summary>
    /// Gets or sets the spacing around each tile.
    /// </summary>
    public Spacing TilePadding
    {
        get => _tilePadding;
        set
        {
            _tilePadding = value;
            BuildTileCache();
        }
    }

    /// <summary>
    /// Gets or sets the spacing inside the region boundary.
    /// </summary>
    public Spacing RegionMargin
    {
        get => _regionMargin;
        set
        {
            _regionMargin = value;
            BuildTileCache();
        }
    }

    /// <summary>
    /// Gets or sets visual overhang. This affects rendering, not slicing.
    /// </summary>
    public Spacing Overhang { get; set; } = Spacing.None;

    /// <summary>
    /// Gets or sets the collision adjustment inherited by frames that do not have
    /// an explicit frame-level override.
    /// </summary>
    public CollisionAdjust CollisionAdjust
    {
        get => _collisionAdjust;
        set
        {
            ThrowIfDisposed();
            _collisionAdjust = value;
            ApplyDefaultCollisionAdjustToCache();
        }
    }

    /// <summary>
    /// Gets the region-default frame-local collision rectangle.
    /// </summary>
    public Rectangle CollisionArea =>
        _collisionAdjust.ApplyTo(new Rectangle(Point.Empty, _tileSize));

    /// <summary>
    /// Gets or sets the collision type inherited by frames that do not have an
    /// explicit frame-level override.
    /// </summary>
    public TileCollisionType CollisionType
    {
        get => _collisionType;
        set
        {
            ThrowIfDisposed();
            _collisionType = value;
        }
    }

    // Routes visit the same terrain many times. Resolve inherited settings when
    // authors change them, keeping just the explicit values for serialization.
    private readonly record struct FrameNavigation(NavigationSettings Overrides, NavigationSettings Effective);

    /// <summary>Optional navigation defaults for every frame in the region.</summary>
    public NavigationSettings? Navigation
    {
        get;
        set
        {
            ThrowIfDisposed();
            value?.ThrowIfInvalid();
            field = value;
            _defaultNavigation = NavigationSettings.Resolve(null, null, value);

            foreach (var key in _frameNavigation.Keys.ToArray())
            {
                var overrides = _frameNavigation[key].Overrides;
                _frameNavigation[key] = ResolveFrameNavigation(overrides);
            }
        }
    }

    private FrameNavigation ResolveFrameNavigation(NavigationSettings settings) =>
        new(settings, NavigationSettings.Resolve(null, settings, Navigation));

    internal NavigationSettings GetFrameNavigation(int x, int y)
    {
        ThrowIfDisposed();
        return _frameNavigation.TryGetValue((x, y), out var frame) ? frame.Effective : _defaultNavigation;
    }

    /// <summary>Looks up only the settings supplied on a frame, before applying region defaults.</summary>
    /// <param name="x">Frame column.</param>
    /// <param name="y">Frame row.</param>
    /// <returns>Explicit frame settings, or null for an inherited frame.</returns>
    public NavigationSettings? GetFrameNavigationOverride(int x, int y)
    {
        ThrowIfDisposed();
        return _frameNavigation.TryGetValue((x, y), out var frame) ? frame.Overrides : null;
    }

    /// <summary>Replaces the navigation overrides for one frame.</summary>
    /// <param name="x">Frame column.</param>
    /// <param name="y">Frame row.</param>
    /// <param name="settings">Explicit frame settings, or null to restore inheritance.</param>
    public void SetFrameNavigation(int x, int y, NavigationSettings? settings)
    {
        ThrowIfDisposed();

        if (_tileCache is null)
            BuildTileCache();

        if (!IsFrameCoordinateValid(x, y))
            throw new ArgumentOutOfRangeException(nameof(x), $"Frame ({x}, {y}) is outside region '{Name}'.");

        if (settings is null)
        {
            _frameNavigation.Remove((x, y));
            return;
        }

        settings.ThrowIfInvalid();
        _frameNavigation[(x, y)] = ResolveFrameNavigation(settings);
    }

    /// <summary>
    /// Gets the number of tile columns in the region.
    /// </summary>
    public int Columns => _tileCache?.GetLength(0) ?? 0;

    /// <summary>
    /// Gets the number of tile rows in the region.
    /// </summary>
    public int Rows => _tileCache?.GetLength(1) ?? 0;

    /// <summary>
    /// Gets the horizontal tile stride including padding.
    /// </summary>
    public int TileWidthIncludingPadding => _tilePadding.Left + _tileSize.Width + _tilePadding.Right;

    /// <summary>
    /// Gets the vertical tile stride including padding.
    /// </summary>
    public int TileHeightIncludingPadding => _tilePadding.Top + _tileSize.Height + _tilePadding.Bottom;

    /// <summary>
    /// Gets the cached image for the specified frame.
    /// </summary>
    /// <param name="x">The zero-based column in the tile grid.</param>
    /// <param name="y">The zero-based row in the tile grid.</param>
    /// <returns>The cached frame image, or <see langword="null"/> if the frame is unavailable. The tilesheet retains ownership.</returns>
    public SKImage? GetImage(int x, int y)
    {
        ThrowIfDisposed();

        if (_tileCache == null)
            BuildTileCache();

        if (_tileCache == null ||
            (uint)x >= (uint)_tileCache.GetLength(0) ||
            (uint)y >= (uint)_tileCache.GetLength(1))
        {
            return null;
        }

        return _tileCache[x, y]?.Image;
    }

    /// <summary>
    /// Gets the cached bitmap for the specified frame.
    /// </summary>
    /// <param name="x">The zero-based column in the tile grid.</param>
    /// <param name="y">The zero-based row in the tile grid.</param>
    /// <returns>The cached frame bitmap, or <see langword="null"/> if the frame is unavailable. The tilesheet retains ownership.</returns>
    public SKBitmap? GetBitmap(int x, int y)
    {
        ThrowIfDisposed();

        if (_tileCache == null)
            BuildTileCache();

        if (_tileCache == null ||
            (uint)x >= (uint)_tileCache.GetLength(0) ||
            (uint)y >= (uint)_tileCache.GetLength(1))
        {
            return null;
        }

        return _tileCache[x, y]?.Bitmap;
    }

    /// <summary>
    /// Collects the cached frame bitmaps indexed by their tile coordinates.
    /// </summary>
    /// <returns>A dictionary of cached bitmaps keyed by frame coordinates. The tilesheet retains ownership of the bitmaps.</returns>
    public Dictionary<(int x, int y), SKBitmap> GetAllBitmaps()
    {
        ThrowIfDisposed();

        if (_tileCache == null)
            BuildTileCache();

        var bitmaps = new Dictionary<(int x, int y), SKBitmap>();

        if (_tileCache == null)
            return bitmaps;

        for (int y = 0; y < _tileCache.GetLength(1); y++)
        {
            for (int x = 0; x < _tileCache.GetLength(0); x++)
            {
                if (_tileCache[x, y] is { } slice)
                    bitmaps[(x, y)] = slice.Bitmap;
            }
        }

        return bitmaps;
    }

    /// <summary>
    /// Collects the cached frame images indexed by their tile coordinates.
    /// </summary>
    /// <returns>A dictionary of cached images keyed by frame coordinates. The tilesheet retains ownership of the images.</returns>
    public Dictionary<(int x, int y), SKImage> GetAllImages()
    {
        ThrowIfDisposed();

        if (_tileCache == null)
            BuildTileCache();

        var images = new Dictionary<(int x, int y), SKImage>();

        if (_tileCache == null)
            return images;

        for (int y = 0; y < _tileCache.GetLength(1); y++)
        {
            for (int x = 0; x < _tileCache.GetLength(0); x++)
            {
                if (_tileCache[x, y] is { } slice)
                    images[(x, y)] = slice.Image;
            }
        }

        return images;
    }

    /// <summary>
    /// Gets the effective collision adjustment for one frame.
    /// </summary>
    /// <param name="x">The zero-based column in the tile grid.</param>
    /// <param name="y">The zero-based row in the tile grid.</param>
    /// <returns>The frame override, or the region default when no override is present.</returns>
    public CollisionAdjust GetFrameCollisionAdjust(int x, int y)
    {
        ThrowIfDisposed();

        if (!IsFrameCoordinateValid(x, y))
            return _collisionAdjust;

        if (_tileCache is not null && _tileCache[x, y] is { } slice)
            return slice.CollisionAdjust;

        return GetStoredFrameCollisionAdjust(x, y);
    }

    /// <summary>
    /// Attempts to get the explicit collision adjustment assigned to one frame.
    /// </summary>
    /// <remarks>
    /// Returns <see langword="true"/> when an explicit frame-level override exists.
    /// When <see langword="false"/>, no override exists (the frame inherits <see cref="CollisionAdjust"/>).
    /// The <paramref name="collisionAdjust"/> out parameter is only meaningful when the method returns <see langword="true"/>.
    /// </remarks>
    /// <param name="x">The zero-based column in the tile grid.</param>
    /// <param name="y">The zero-based row in the tile grid.</param>
    /// <param name="collisionAdjust">When this method returns, contains the collision adjust.</param>
    /// <returns><see langword="true"/> if the operation succeeded; otherwise, <see langword="false"/>.</returns>
    public bool TryGetFrameCollisionAdjustOverride(
        int x,
        int y,
        out CollisionAdjust collisionAdjust)
    {
        ThrowIfDisposed();

        if (_tileCache is null)
            BuildTileCache();

        if (!IsFrameCoordinateValid(x, y))
        {
            collisionAdjust = default;
            return false;
        }

        return _frameCollisionAdjustments.TryGetValue(
            (x, y),
            out collisionAdjust);
    }

    /// <summary>
    /// Sets the collision adjustment for one frame and updates its cache entry.
    /// </summary>
    /// <param name="x">The zero-based column in the tile grid.</param>
    /// <param name="y">The zero-based row in the tile grid.</param>
    /// <param name="collisionAdjust">The adjustment applied to the frame's collision bounds.</param>
    public void SetFrameCollisionAdjust(int x, int y, CollisionAdjust collisionAdjust)
    {
        ThrowIfDisposed();

        if (_tileCache is null)
            BuildTileCache();

        if (!IsFrameCoordinateValid(x, y))
        {
            throw new ArgumentOutOfRangeException(
                nameof(x),
                $"Frame coordinates ({x}, {y}) are outside region '{Name}'.");
        }

        _frameCollisionAdjustments[(x, y)] = collisionAdjust;

        if (_tileCache![x, y] is { } slice)
            _tileCache[x, y] = slice.WithCollisionAdjust(collisionAdjust);
    }

    /// <summary>
    /// Removes a frame-level collision adjustment so the frame once again inherits
    /// <see cref="CollisionAdjust"/>.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> when an explicit frame override was removed;
    /// otherwise, <see langword="false"/>.
    /// </returns>
    /// <param name="x">The zero-based column in the tile grid.</param>
    /// <param name="y">The zero-based row in the tile grid.</param>
    public bool ClearFrameCollisionAdjustOverride(int x, int y)
    {
        ThrowIfDisposed();

        if (_tileCache is null)
            BuildTileCache();

        if (!IsFrameCoordinateValid(x, y))
        {
            throw new ArgumentOutOfRangeException(
                nameof(x),
                $"Frame coordinates ({x}, {y}) are outside region '{Name}'.");
        }

        if (!_frameCollisionAdjustments.Remove((x, y)))
            return false;

        if (_tileCache![x, y] is { } slice)
            _tileCache[x, y] = slice.WithCollisionAdjust(_collisionAdjust);

        return true;
    }

    /// <summary>
    /// Gets the frame-local collision rectangle for one frame.
    /// </summary>
    /// <param name="x">The zero-based column in the tile grid.</param>
    /// <param name="y">The zero-based row in the tile grid.</param>
    /// <returns>The frame collision rectangle after applying its effective collision adjustment.</returns>
    public Rectangle GetFrameCollisionArea(int x, int y) =>
        GetFrameCollisionAdjust(x, y)
            .ApplyTo(new Rectangle(Point.Empty, _tileSize));

    /// <summary>
    /// Gets the effective collision type for one frame.
    /// </summary>
    /// <param name="x">The zero-based column in the tile grid.</param>
    /// <param name="y">The zero-based row in the tile grid.</param>
    /// <returns>The frame collision type override, or the inherited region default.</returns>
    public TileCollisionType GetFrameCollisionType(int x, int y)
    {
        ThrowIfDisposed();

        if (!IsFrameCoordinateValid(x, y))
            return _collisionType;

        return _frameCollisionTypes.TryGetValue((x, y), out var collisionType)
            ? collisionType
            : _collisionType;
    }

    /// <summary>
    /// Attempts to get the explicit collision type assigned to one frame.
    /// </summary>
    /// <param name="x">The zero-based column in the tile grid.</param>
    /// <param name="y">The zero-based row in the tile grid.</param>
    /// <param name="collisionType">When this method returns, contains the collision type.</param>
    /// <returns><see langword="true"/> if the operation succeeded; otherwise, <see langword="false"/>.</returns>
    public bool TryGetFrameCollisionTypeOverride(
        int x,
        int y,
        out TileCollisionType collisionType)
    {
        ThrowIfDisposed();

        if (_tileCache is null)
            BuildTileCache();

        if (!IsFrameCoordinateValid(x, y))
        {
            collisionType = default;
            return false;
        }

        return _frameCollisionTypes.TryGetValue((x, y), out collisionType);
    }

    /// <summary>
    /// Sets an explicit collision type for one frame.
    /// </summary>
    /// <param name="x">The zero-based column in the tile grid.</param>
    /// <param name="y">The zero-based row in the tile grid.</param>
    /// <param name="collisionType">The collision type.</param>
    public void SetFrameCollisionType(int x, int y, TileCollisionType collisionType)
    {
        ThrowIfDisposed();

        if (_tileCache is null)
            BuildTileCache();

        if (!IsFrameCoordinateValid(x, y))
        {
            throw new ArgumentOutOfRangeException(
                nameof(x),
                $"Frame coordinates ({x}, {y}) are outside region '{Name}'.");
        }

        _frameCollisionTypes[(x, y)] = collisionType;
    }

    /// <summary>
    /// Removes a frame-level collision type so the frame once again inherits
    /// <see cref="CollisionType"/>.
    /// </summary>
    /// <param name="x">The zero-based column in the tile grid.</param>
    /// <param name="y">The zero-based row in the tile grid.</param>
    /// <returns><see langword="true"/> if the frame had a collision type override that was cleared; otherwise, <see langword="false"/>.</returns>
    public bool ClearFrameCollisionTypeOverride(int x, int y)
    {
        ThrowIfDisposed();

        if (_tileCache is null)
            BuildTileCache();

        if (!IsFrameCoordinateValid(x, y))
        {
            throw new ArgumentOutOfRangeException(
                nameof(x),
                $"Frame coordinates ({x}, {y}) are outside region '{Name}'.");
        }

        return _frameCollisionTypes.Remove((x, y));
    }

    /// <summary>
    /// Builds the internal image/cache slices while preserving valid frame metadata.
    /// </summary>
    internal void BuildTileCache()
    {
        ThrowIfDisposed();
        ClearTileCache();

        if (Tilesheet == null ||
            Tilesheet.SkBitmap == null ||
            Tilesheet.SkBitmap.IsEmpty ||
            _tileSize.Width <= 0 ||
            _tileSize.Height <= 0 ||
            _area.Width <= 0 ||
            _area.Height <= 0)
        {
            _frameNavigation.Clear();
            return;
        }

        if (_tilePadding.Left < 0 || _tilePadding.Top < 0 ||
            _tilePadding.Right < 0 || _tilePadding.Bottom < 0)
        {
            throw new InvalidOperationException("Tilesheet region tile padding cannot be negative.");
        }

        if (_regionMargin.Left < 0 || _regionMargin.Top < 0 ||
            _regionMargin.Right < -_tilePadding.Right || _regionMargin.Bottom < -_tilePadding.Bottom)
        {
            throw new InvalidOperationException(
                "Leading region margins cannot be negative; trailing margins may only cancel trailing tile padding.");
        }

        if (TileWidthIncludingPadding <= 0 || TileHeightIncludingPadding <= 0)
        {
            _frameNavigation.Clear();
            return;
        }

        int xTiles = (_area.Width - _regionMargin.Left - _regionMargin.Right) /
                     TileWidthIncludingPadding;

        int yTiles = (_area.Height - _regionMargin.Top - _regionMargin.Bottom) /
                     TileHeightIncludingPadding;

        if (xTiles <= 0 || yTiles <= 0)
        {
            // Restoring the old tile size must not bring back deleted overrides.
            _frameNavigation.Clear();
            return;
        }

        PruneFrameCollisionAdjustments(xTiles, yTiles);
        PruneFrameCollisionTypes(xTiles, yTiles);

        foreach (var key in _frameNavigation.Keys.ToArray())
        {
            if (key.x >= xTiles || key.y >= yTiles)
                _frameNavigation.Remove(key);
        }

        _tileCache = new TilesheetRegionSlice?[xTiles, yTiles];

        var regionArea = Area;
        var bitmapBounds = Tilesheet.SkBitmap.Info.Rect;

        for (int y = 0; y < yTiles; y++)
        {
            for (int x = 0; x < xTiles; x++)
            {
                var srcRect = GetTileBounds(x, y);

                // Prevent this region from bleeding into another region or outside the image.
                if (!regionArea.Contains(srcRect) ||
                    !bitmapBounds.Contains(srcRect.ToSKRectI()))
                {
                    continue;
                }

                var slice = CreateSlice(
                    srcRect,
                    GetStoredFrameCollisionAdjust(x, y));

                if (slice.HasValue)
                    _tileCache[x, y] = slice.Value;
            }
        }
    }

    internal void ClearTileCache()
    {
        if (_tileCache == null)
            return;

        for (int y = 0; y < _tileCache.GetLength(1); y++)
        {
            for (int x = 0; x < _tileCache.GetLength(0); x++)
            {
                _tileCache[x, y]?.Bitmap.Dispose();
                _tileCache[x, y]?.Image.Dispose();
                _tileCache[x, y] = null;
            }
        }

        _tileCache = null;
    }

    internal Rectangle GetFrameSourceBounds(int xTile, int yTile)
    {
        ThrowIfDisposed();

        if (_tileCache is null)
            BuildTileCache();

        return IsFrameCoordinateValid(xTile, yTile)
            ? GetTileBounds(xTile, yTile)
            : Rectangle.Empty;
    }

    private Rectangle GetTileBounds(int xTile, int yTile)
    {
        int x = _area.X + _regionMargin.Left + (xTile * TileWidthIncludingPadding);
        int y = _area.Y + _regionMargin.Top + (yTile * TileHeightIncludingPadding);

        return new Rectangle(
            x + _tilePadding.Left,
            y + _tilePadding.Top,
            _tileSize.Width,
            _tileSize.Height);
    }

    private TilesheetRegionSlice? CreateSlice(
        Rectangle srcRect,
        CollisionAdjust collisionAdjust)
    {
        var srcInfo = Tilesheet.SkBitmap.Info;

        var sliceInfo = new SKImageInfo(
            srcRect.Width,
            srcRect.Height,
            srcInfo.ColorType,
            srcInfo.AlphaType);

        var bmp = new SKBitmap(sliceInfo);
        bmp.Erase(SKColors.Transparent);

        if (!Tilesheet.SkBitmap.ExtractSubset(bmp, srcRect.ToSKRectI()))
        {
            bmp.Dispose();
            return null;
        }

        var img = SKImage.FromBitmap(bmp);
        return new TilesheetRegionSlice(bmp, img, collisionAdjust);
    }

    private CollisionAdjust GetStoredFrameCollisionAdjust(int x, int y) =>
        _frameCollisionAdjustments.TryGetValue((x, y), out var collisionAdjust)
            ? collisionAdjust
            : _collisionAdjust;

    private bool IsFrameCoordinateValid(int x, int y) =>
        _tileCache is not null &&
        (uint)x < (uint)_tileCache.GetLength(0) &&
        (uint)y < (uint)_tileCache.GetLength(1);

    private void ApplyDefaultCollisionAdjustToCache()
    {
        if (_tileCache is null)
            return;

        for (int y = 0; y < _tileCache.GetLength(1); y++)
        {
            for (int x = 0; x < _tileCache.GetLength(0); x++)
            {
                if (!_frameCollisionAdjustments.ContainsKey((x, y)) &&
                    _tileCache[x, y] is { } slice)
                {
                    _tileCache[x, y] = slice.WithCollisionAdjust(_collisionAdjust);
                }
            }
        }
    }

    private void PruneFrameCollisionAdjustments(int columns, int rows)
    {
        foreach (var key in _frameCollisionAdjustments.Keys.ToArray())
        {
            if ((uint)key.x >= (uint)columns || (uint)key.y >= (uint)rows)
                _frameCollisionAdjustments.Remove(key);
        }
    }

    private void PruneFrameCollisionTypes(int columns, int rows)
    {
        foreach (var key in _frameCollisionTypes.Keys.ToArray())
        {
            if ((uint)key.x >= (uint)columns || (uint)key.y >= (uint)rows)
                _frameCollisionTypes.Remove(key);
        }
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(TilesheetRegion));
    }

    /// <summary>
    /// Releases the resources owned by this instance.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        ClearTileCache();
        _frameCollisionAdjustments.Clear();
        _frameCollisionTypes.Clear();
        _frameNavigation.Clear();
    }
}
