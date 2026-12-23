using System.Drawing;
using Gondwana.Drawing;
using Gondwana.Drawing.Coordinates;
using Gondwana.Drawing.Direct;
using Gondwana.Rendering;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Scenes;
using SkiaSharp;

namespace Gondwana.Games.MazeChase;

/// <summary>Batch the browser's fixed maze into rows. Eating a dot only invalidates its row.</summary>
internal sealed class BoardDrawing : DirectDrawingBase
{
    private const int Width = Maze.Width * Maze.Pixels;
    private readonly SKImage?[] _rows = new SKImage?[Maze.Height];
    private readonly bool[] _cellVisible = new bool[Maze.Width * Maze.Height];
    private readonly SceneLayer _layer;

    private BoardDrawing(RenderSurfaceHostBase surface, SceneLayer layer)
        : base(surface, DirectDrawingMode.SceneLayer, layer, null, null,
            new Rectangle(0, 0, Width, MazeRuntime.Height), "maze-board")
    {
        _layer = layer;

        for (int cell = 0; cell < _cellVisible.Length; cell++)
        {
            var tile = layer[cell % Maze.Width, cell / Maze.Width]!;
            _cellVisible[cell] = tile.Visible;
            tile.Visible = false;
        }
    }

    internal static BoardDrawing? TryCreate(RenderSurfaceHostBase surface, MazeContent content)
    {
        // Let the normal scene renderer handle edits that need per-tile drawing or ordering.
        var layer = content.Layer;

        if (layer.CoordinateSystemType != CoordinateSystemTypes.Orthogonal || layer.OriginPx != Point.Empty ||
            layer.WrapHorizontally || layer.WrapVertically || layer.ShowGridLines || layer.ShowCollisionBoxes ||
            content.Actors.Values.Any(actor => actor.ZOrder <= 0) ||
            layer.Any(tile => tile.ZOrder != 0 || tile.Transform != TileTransform.Identity ||
                tile.EnableFog || tile.TileAnimator?.CurrentCycle is not null ||
                tile.DrawLocationWorld.Size != new Size(Maze.Pixels, Maze.Pixels)))
            return null;

        return new BoardDrawing(surface, layer);
    }

    internal void SetPickup(int cell, bool visible)
    {
        if (_cellVisible[cell] == visible)
            return;

        _cellVisible[cell] = visible;
        int row = cell / Maze.Width;
        _rows[row]?.Dispose();
        _rows[row] = null;
    }

    internal SKImage GetRow(int y)
    {
        if (_rows[y] is { } row)
            return row;

        // The board is always drawn against the same black background as the game view.
        using var surface = SKSurface.Create(new SKImageInfo(Width, Maze.Pixels,
            SKImageInfo.PlatformColorType, SKAlphaType.Opaque));
        surface.Canvas.Clear(SKColors.Black);

        for (int x = 0; x < Maze.Width; x++)
        {
            if (_cellVisible[y * Maze.Width + x] && _layer[x, y]!.CurrentFrame.SkImage is { } image)
                surface.Canvas.DrawImage(image, SKRect.Create(x * Maze.Pixels, 0, Maze.Pixels, Maze.Pixels));
        }

        return _rows[y] = surface.Snapshot();
    }

    protected override void OnDraw(BackbufferBase backbuffer, RectangleF destRectScreen)
    {
        using var state = new SKAutoCanvasRestore(backbuffer.Canvas);
        backbuffer.Canvas.Translate(destRectScreen.Left, destRectScreen.Top);
        backbuffer.Canvas.Scale(destRectScreen.Width / Width, destRectScreen.Height / MazeRuntime.Height);

        for (int y = 0; y < _rows.Length; y++)
            backbuffer.Canvas.DrawImage(GetRow(y), 0, y * Maze.Pixels);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var row in _rows)
                row?.Dispose();
        }

        base.Dispose(disposing);
    }
}
