using System.Drawing;
using Gondwana.Drawing.Direct;
using Gondwana.Rendering;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using Gondwana.Timers;
using SkiaSharp;

namespace Gondwana.Tests.Drawing.Direct;

internal sealed class TextBlockTestFixture : IDisposable
{
    private readonly TestRenderSurfaceHost _host = new();
    internal SceneLayer Layer { get; }
    internal View View { get; }
    internal TextProbe Text { get; }
    internal static long Tick(int frame) => HighResTimer.TicksPerSecond + frame * (HighResTimer.TicksPerSecond / 16);

    // Match the linear metrics and aliased glyphs of the paint used by TextBlock layout.
    internal static SKFont CreateMeasurementFont(float size) => new(SKTypeface.Default, size)
    {
        LinearMetrics = true,
        Edging = SKFontEdging.Alias
    };

    internal TextBlockTestFixture(DirectDrawingMode mode = DirectDrawingMode.SceneLayer)
    {
        Engine.Instance.EngineDispatcher.BindToCurrentThread();
        Engine.Instance.EngineDispatcher.Drain();
        Layer = _host.Scene.AddLayer(1, 1, 256, 192);
        _host.ViewManager.AddView(new Rectangle(0, 0, 256, 192), zOrder: 0);
        View = _host.ViewManager.Views.Single();
        Text = mode == DirectDrawingMode.SceneLayer
            ? new TextProbe(_host, Layer, View)
            : new TextProbe(_host, View);
        Text.SetFont(SKTypeface.Default, 16f).SetColors(SKColors.White, SKColors.Transparent);
        ClearDirtyRegions();
    }

    internal void ClearDirtyRegions() => Layer.RefreshQueue.ClearRefreshQueue();

    internal SKColor[] Render(float zoom = 1f, bool recorded = false)
    {
        View.Viewport.Zoom = zoom;
        var bounds = Text.Mode == DirectDrawingMode.SceneLayer ? Text.WorldBounds : Text.ScreenBounds;
        float scale = Text.Mode == DirectDrawingMode.SceneLayer ? zoom : 1f;
        var destination = new RectangleF(bounds.X, bounds.Y, bounds.Width * scale, bounds.Height * scale);
        using var buffer = new BitmapBackbuffer(256, 192);
        buffer.Canvas.Clear(SKColors.Transparent);
        RenderContext.Push(View, 0);

        try
        {
            if (recorded)
            {
                using var recording = new RecordingBackbuffer();
                recording.Start(buffer);
                Text.Draw(recording, destination);
                using var picture = recording.Complete();
                buffer.Canvas.DrawPicture(picture);
            }
            else
            {
                Text.Draw(buffer, destination);
            }
        }
        finally
        {
            RenderContext.Pop();
        }

        using var snapshot = buffer.Snapshot();
        using var bitmap = SKBitmap.FromImage(snapshot);
        return bitmap.Pixels;
    }

    public void Dispose()
    {
        Text.Dispose();
        Layer.Dispose();
        _host.Scene.Dispose();
        _host.Dispose();
    }

    internal sealed class TextProbe : TextBlock
    {
        internal TextProbe(TestRenderSurfaceHost host, SceneLayer layer, View view)
            : base(host, layer, view, new Rectangle(4, 4, 100, 70))
        {
            _lastTick = 0;
        }

        internal TextProbe(TestRenderSurfaceHost host, View view)
            : base(host, view, new Rectangle(4, 4, 100, 70))
        {
            _lastTick = 0;
        }

        internal long LastTick => _lastTick;
    }
}
