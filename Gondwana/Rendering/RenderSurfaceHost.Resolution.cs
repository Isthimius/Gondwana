using System.Drawing;
using Gondwana.Rendering.Backbuffers;

namespace Gondwana.Rendering;

public sealed partial class RenderSurfaceHost<TBackbuffer>
    where TBackbuffer : BackbufferBase
{
    private bool _resolutionEstablished;
    private int _logicalWidth, _logicalHeight;
    private float _deferredRenderScale = float.NaN;

    private void OnRenderSurfaceAdapterResized(RenderSurfaceAdapterResizedEventArgs args)
    {
        Interlocked.Exchange(ref _presentationInvalidated, 1);

        if (float.IsFinite(_deferredRenderScale) && args.NewWidth > 0 && args.NewHeight > 0)
            RequestRenderScale(_deferredRenderScale);

        if (!_resolutionEstablished && args.NewWidth > 0 && args.NewHeight > 0)
        {
            _resolutionEstablished = true;
            RequestRenderScale(Engine.Instance.Configuration.RenderScale);
        }
    }

    /// <summary>
    /// Explicitly requests a new logical backbuffer resolution without changing the global
    /// <see cref="Gondwana.Configuration.EngineConfiguration.RenderScale"/> setting.
    /// </summary>
    /// <remarks>
    /// Normal adapter resizes intentionally preserve logical resolution. Applications with
    /// a fluid viewport can opt in to a new resolution after a layout change. Bitmap
    /// backbuffers apply the request on the next frame; GPU backbuffers apply it on the
    /// owning GL thread. Existing view rectangles are resized with the backbuffer.
    /// </remarks>
    /// <param name="width">The requested logical width, in pixels.</param>
    /// <param name="height">The requested logical height, in pixels.</param>
    /// <exception cref="ArgumentOutOfRangeException">Either dimension is not positive.</exception>
    /// <exception cref="ObjectDisposedException">The render surface host has been disposed.</exception>
    public void RequestLogicalResolution(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ObjectDisposedException.ThrowIf(_disposed, this);

        // Keep the normal adapter-resize policy unchanged: only callers invoking
        // this API opt in to a new resolution. The backbuffer coalesces pending
        // requests and applies them on its own rendering thread.
        _deferredRenderScale = float.NaN;
        Backbuffer.RequestResize(width, height);
    }

    internal override void RequestRenderScale(float scale)
    {
        if (!_resolutionEstablished || _disposed)
            return;

        var adapter = RenderSurfaceAdapter;

        // Zero-size requests are deferred until a valid presentation size exists.
        if (adapter.Width <= 0 || adapter.Height <= 0)
        {
            _deferredRenderScale = scale;
            return;
        }

        _deferredRenderScale = float.NaN;

        Backbuffer.RequestResize(
            PresentationTransform.ScaleDimension(adapter.Width, scale),
            PresentationTransform.ScaleDimension(adapter.Height, scale));
    }

    private void OnBackbufferSizeChanged(int width, int height)
    {
        float scaleX = (float)width / _logicalWidth;
        float scaleY = (float)height / _logicalHeight;
        _logicalWidth = width;
        _logicalHeight = height;
        RenderSurfaceAdapter.SetBackbufferSize(width, height);

        foreach (var view in ViewManager.Views)
        {
            var old = view.Viewport.TargetRectPx;

            view.Viewport.TargetRectPx = Rectangle.FromLTRB(
                (int)Math.Round(old.Left * scaleX),
                (int)Math.Round(old.Top * scaleY),
                (int)Math.Round(old.Right * scaleX),
                (int)Math.Round(old.Bottom * scaleY));
        }

        Scene.FullRefreshNeeded = true;
        Interlocked.Exchange(ref _presentationInvalidated, 1);
    }
}
