using System.Drawing;
using Gondwana.Rendering.Backbuffers;
using Gondwana.SkiaSharp;
using SkiaSharp;

namespace Gondwana.Rendering;

public sealed partial class RenderSurfaceHost<TBackbuffer>
    where TBackbuffer : BackbufferBase
{
    private int _presentationInvalidated = 1;

    /// <summary>
    /// Gets or sets a value indicating whether only the dirty (changed) regions of the backbuffer
    /// are presented to the adapter each frame.
    /// </summary>
    /// <value>
    /// <see langword="true"/> to present only dirty regions (default); <see langword="false"/> to
    /// present the entire backbuffer every frame.
    /// </value>
    /// <remarks>
    /// Enabling dirty-rectangle-only presentation improves performance by reducing the amount of
    /// data transferred to the UI adapter. Disable this when troubleshooting rendering issues or
    /// when the adapter does not support partial updates.
    /// </remarks>
    public bool RedrawDirtyRectangleOnly { get; set; } = true;

    /// <summary>
    /// Renders the contents of the backbuffer to the associated UI adapter.
    /// Called as part of DoForegroundTasks().
    /// </summary>
    /// <remarks>This method finalizes the current frame on the backbuffer and renders its contents  to the
    /// adapter. If <see cref="RedrawDirtyRectangleOnly"/> is <see langword="true"/>, only the dirty rectangle is
    /// redrawn; otherwise, the entire backbuffer is rendered. After rendering, the dirty rectangle is reset, and the
    /// backbuffer is prepared for the next frame.</remarks>
    internal override void PresentBackbufferToAdapter()
    {
        if (RenderSurfaceAdapter is null)
            return;

        Backbuffer.EndFrame();

        if (RedrawDirtyRectangleOnly && Interlocked.Exchange(ref _presentationInvalidated, 0) == 0)
            PresentBackbufferRect();
        else
            PresentBackbufferAll();

        Backbuffer.ClearDirtyRectangle();
        Backbuffer.BeginFrame();
    }

    internal override void InvalidatePresentation() => Interlocked.Exchange(ref _presentationInvalidated, 1);

    private void PresentBackbufferAll()
    {
        if (Backbuffer == null)
            return;

        var img = Backbuffer.Snapshot();

        var src = new SKRectI(
            0,
            0,
            img.Width,
            img.Height);

        var dst = RenderSurfaceAdapter.Presentation.DestinationRect;

        // Post to UI thread
        Engine.Instance.UiDispatcher!.Post(() => RenderSurfaceAdapter.Present(img, src, dst));
    }

    private void PresentBackbufferRect()
    {
        if (Backbuffer == null)
            return;

        var dirty = Backbuffer.DirtyRectangle;

        if (dirty.IsEmpty)
            return;

        var bounds = new Rectangle(
            0,
            0,
            Backbuffer.Width,
            Backbuffer.Height);

        var clamped = Rectangle.Intersect(dirty, bounds);

        if (clamped.IsEmpty)
            return;

        var img = Backbuffer.Snapshot();

        // Post to UI thread
        Engine.Instance.UiDispatcher!.Post(() =>
            RenderSurfaceAdapter!.Present(
                img,
                clamped.ToSKRectI(),
                PresentationTransform.Fit(
                        img.Width,
                        img.Height,
                        RenderSurfaceAdapter.Width,
                        RenderSurfaceAdapter.Height)
                    .ScreenRectToAdapterRect(clamped).ToSKRect()));
    }
}
