using System.Drawing;
using Gondwana.Drawing;
using Gondwana.Drawing.Coordinates;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using SkiaSharp;

namespace Gondwana.Rendering.Backbuffers;

/// <summary>
/// Batches an already ordered grid prefix into horizontal strips shared by the synchronous
/// GPU path and desktop recordings. The cache owns raster snapshots, never a GL context.
/// </summary>
internal sealed class FixedGridCache : IDisposable
{
    internal const int MinimumTileCount = 32;
    private const int Columns = 16;
    private const int MaxEntries = 512;
    private const int MaxBytes = 16 * 1024 * 1024;

    private readonly record struct Key(Guid ViewId, Guid Layer, int X, int Y, int Width, int Height);

    private sealed record Chunk(SKImage Image, SKImage?[] Sources)
    {
        internal int Bytes => Image.Width * Image.Height * 4;
    }

    private readonly Dictionary<Key, Chunk> _chunks = [];
    private readonly Queue<Key> _order = [];
    private readonly HashSet<Key> _reserved = [];
    private readonly List<Key> _strips = [];
    private int _reservedBytes;
    private readonly SKImage?[] _sources = new SKImage?[Columns];
    private int _bytes;

    internal int BuildCount { get; private set; }

    internal void BeginFrame()
    {
        _reserved.Clear();
        _reservedBytes = 0;
    }

    internal int DrawPrefix(SKCanvas canvas, View view, List<IDrawable> items)
    {
        var layer = ((SceneLayerTile)items[0]).SceneLayer;
        int width = layer.TileWidth;
        int height = layer.TileHeight;

        if (layer.GetType() != typeof(SceneLayer) || layer.CoordinateSystem is not OrthogonalCoordinates ||
            layer.WrapHorizontally || layer.WrapVertically || layer.ShowGridLines || layer.ShowCollisionBoxes ||
            layer.TransformedTileCount != 0 || !layer.IsFixedGridSnapshotFastPathEligible ||
            width <= 0 || height <= 0 || width > 256 || height > 1024)
            return 0;

        // Keep the original per-tile sampling and pixel snapping at fractional positions or zoom.
        var origin = view.WorldRectToScreenRect(layer, new RectangleF(-layer.OriginPx.X, -layer.OriginPx.Y, 1, 1));

        if (origin.Width != 1 || origin.Height != 1 ||
            origin.Left != MathF.Round(origin.Left) || origin.Top != MathF.Round(origin.Top))
            return 0;

        int count = ReservePrefix(items, layer, view.Id, width, height);

        if (count == 0)
            return 0;

        int i = 0;

        foreach (var key in _strips)
        {
            int start = i;
            Array.Clear(_sources);

            while (i < count)
            {
                var tile = (SceneLayerTile)items[i];
                var cell = tile.GridCoordinatesAbs;

                if (cell.Y != key.Y || cell.X >= key.X + Columns)
                    break;

                _sources[cell.X - key.X] = tile.CurrentFrame.SkImage;
                i++;
            }

            var chunk = GetChunk(key);

            if (chunk is null)
            {
                // Resume ordinary drawing at this strip if raster allocation failed.
                Array.Clear(_sources);
                return start;
            }

            canvas.DrawImage(chunk.Image, origin.Left + key.X * width, origin.Top + key.Y * height);
        }

        Array.Clear(_sources);
        return count;
    }

    private int ReservePrefix(List<IDrawable> items, SceneLayer layer, Guid viewId, int width, int height)
    {
        // Each view can clip a strip differently. Reserve the whole prefix before
        // drawing, keeping earlier layers and views resident until the next frame.
        _strips.Clear();
        int bytes = width * Columns * height * 4;
        int available = Math.Min(MaxEntries - _reserved.Count, (MaxBytes - _reservedBytes) / bytes);
        int count = 0;
        int previousX = -1;
        int previousY = -1;

        while (count < items.Count && items[count] is SceneLayerTile tile)
        {
            // Do not bypass custom draw behavior, overhang, or changing animation frames.
            if (tile.GetType() != typeof(SceneLayerTile) || !ReferenceEquals(tile.SceneLayer, layer) ||
                !tile.Visible || tile.TileAnimator?.CurrentCycle is not null || !tile.CurrentFrame.Overhang.IsEmpty)
                return 0;

            var cell = tile.GridCoordinatesAbs;

            if (cell.X < 0 || cell.Y < 0 || cell.Y < previousY || (cell.Y == previousY && cell.X <= previousX))
                return 0;

            if (cell.Y != previousY || cell.X / Columns != previousX / Columns)
            {
                int left = cell.X - cell.X % Columns;
                var key = new Key(viewId, layer.TileIdSeed, left, cell.Y, width, height);

                if (!_reserved.Contains(key))
                {
                    if (available == 0)
                        return 0;

                    available--;
                }

                _strips.Add(key);
            }

            previousX = cell.X;
            previousY = cell.Y;
            count++;
        }

        if (count < MinimumTileCount)
            return 0;

        foreach (var key in _strips)
        {
            if (_reserved.Add(key))
                _reservedBytes += bytes;
        }

        return count;
    }

    private Chunk? GetChunk(Key key)
    {
        if (_chunks.TryGetValue(key, out var cached))
        {
            // The tilesheet owns immutable slices. Identity also changes when the
            // sheet is rebuilt. An empty slot captures visibility and erased cells.
            if (Matches(cached))
                return cached;
        }
        else
        {
            int bytes = key.Width * Columns * key.Height * 4;

            while (_chunks.Count >= MaxEntries || _bytes + bytes > MaxBytes)
            {
                var oldest = _order.Dequeue();

                // The incoming strip is already in the reservation, so any
                // excess must include an unreserved entry from an older frame.
                if (_reserved.Contains(oldest))
                {
                    _order.Enqueue(oldest);
                    continue;
                }

                var evicted = _chunks[oldest];
                _chunks.Remove(oldest);
                _bytes -= evicted.Bytes;
                evicted.Image.Dispose();
            }
        }

        using var surface = SKSurface.Create(new SKImageInfo(key.Width * Columns, key.Height));

        if (surface is null)
            return null;

        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        for (int i = 0; i < Columns; i++)
        {
            if (_sources[i] is { } image)
                canvas.DrawImage(image, SKRect.Create(i * key.Width, 0, key.Width, key.Height));
        }

        var chunk = new Chunk(surface.Snapshot(), (SKImage?[])_sources.Clone());

        if (cached is null)
        {
            _order.Enqueue(key);
            _bytes += chunk.Bytes;
        }
        else
        {
            cached.Image.Dispose();
        }

        _chunks[key] = chunk;
        BuildCount++;
        return chunk;
    }

    private bool Matches(Chunk chunk)
    {
        for (int i = 0; i < Columns; i++)
        {
            if (!ReferenceEquals(chunk.Sources[i], _sources[i]))
                return false;
        }

        return true;
    }

    public void Dispose()
    {
        foreach (var chunk in _chunks.Values)
            chunk.Image.Dispose();

        _chunks.Clear();
        _order.Clear();
        _strips.Clear();
        BeginFrame();
        Array.Clear(_sources);
        _bytes = 0;
    }
}
