using System.Drawing;
using Gondwana.Drawing.Direct;
using Gondwana.Rendering;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Rendering.Views;
using SkiaSharp;

namespace Gondwana.Games.MazeChase;

/// <summary>The engine draws the scene. This view drawing owns the cabinet and status overlays.</summary>
internal sealed class ArcadeDrawing(
    RenderSurfaceHostBase surface, View view, MazeContent content, ArcadeGame game)
    : DirectDrawingBase(surface, DirectDrawingMode.View, null, view,
        new Rectangle(0, 0, MazeRuntime.Width, MazeRuntime.Height), null, "maze-hud")
{
    private readonly Cabinet _cabinet = new(content);

    internal void Refresh() => ForceRefresh();

    protected override void OnDraw(BackbufferBase backbuffer, RectangleF destRectScreen)
    {
        var canvas = backbuffer.Canvas;
        using var state = new SKAutoCanvasRestore(canvas);
        canvas.Translate(destRectScreen.Left, destRectScreen.Top);
        canvas.Scale(destRectScreen.Width / MazeRuntime.Width, destRectScreen.Height / MazeRuntime.Height);
        _cabinet.Draw(canvas, game);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _cabinet.Dispose();

        base.Dispose(disposing);
    }
}
