using System.Collections.ObjectModel;
using System.Drawing;
using Gondwana.Rendering;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using Gondwana.SkiaSharp;
using SkiaSharp;

namespace Gondwana.Drawing.Direct;

/// <summary>
/// Shares darkness rendering, reveal tracking, and resource cleanup between the view and
/// scene-layer darkness overlays.
/// </summary>
/// <typeparam name="TSource">The concrete overlay's existing nested reveal-source type.</typeparam>
/// <remarks>
/// The source parameter preserves each overlay's strongly typed, cached live collection and
/// source-returning APIs. Attachment, projection, and fluent configuration remain on the concrete
/// overlays. Tracked lights and light layers are observed, not owned.
/// </remarks>
public abstract class DirectDarknessOverlayBase<TSource> : DirectDrawingBase
    where TSource : DirectDarknessRevealSource
{
    private readonly List<TSource> _revealSources = [];
    private readonly List<TrackedLightReveal> _trackedLightReveals = [];
    private readonly List<TrackedLightLayerReveal> _trackedLightLayers = [];

    private readonly SKPaint _darknessPaint = new()
    {
        IsAntialias = true,
        BlendMode = SKBlendMode.SrcOver,
        Style = SKPaintStyle.Fill
    };

    private Color _darknessColor = Color.Black;
    private byte _darknessOpacity = 190;
    private float _innerClearRadiusRatio = 0.20f;
    private float _midpointRadiusRatio = 0.62f;
    private float _midpointStrength = 0.45f;

    private protected DirectDarknessOverlayBase(
        RenderSurfaceHostBase renderSurfaceHost,
        DirectDrawingMode mode,
        SceneLayer? sceneLayer,
        View? view,
        Rectangle? screenBounds,
        Rectangle? worldBounds,
        string? nickname)
        : base(renderSurfaceHost, mode, sceneLayer, view, screenBounds, worldBounds, nickname)
    {
    }

    private protected abstract TSource CreateRevealSource(PointF centerWorldPx, float radiusWorldPx, string? nickname);

    private protected abstract bool CanTrackLayer(SceneLayer? sceneLayer);

    private protected abstract (PointF Center, float Radius) ProjectRevealSource(TSource source, RectangleF destRectScreen);

    /// <summary>
    /// Gets a cached live read-only view of reveal sources used by this overlay, in insertion order.
    /// </summary>
    public IReadOnlyList<TSource> RevealSources => _readOnlyRevealSources ??= _revealSources.AsReadOnly();

    private ReadOnlyCollection<TSource>? _readOnlyRevealSources;

    /// <summary>
    /// Gets or sets the tint color of the overlay.
    /// </summary>
    public Color DarknessColor
    {
        get => _darknessColor;
        set
        {
            if (_darknessColor == value)
                return;

            _darknessColor = value;
            RebuildDarknessPaint();
            ForceRefresh();
        }
    }

    /// <summary>
    /// Gets or sets the opacity of the darkness overlay.
    /// </summary>
    public byte DarknessOpacity
    {
        get => _darknessOpacity;
        set
        {
            if (_darknessOpacity == value)
                return;

            _darknessOpacity = value;
            RebuildDarknessPaint();
            ForceRefresh();
        }
    }

    /// <summary>
    /// Gets or sets the radius ratio that remains fully revealed before falloff begins.
    /// </summary>
    /// <remarks>
    /// A value of 0 means reveal falloff begins immediately from the center.
    /// A value near 1 means most of the reveal radius remains fully visible before fading.
    /// </remarks>
    public float InnerClearRadiusRatio
    {
        get => _innerClearRadiusRatio;
        set
        {
            float clamped = Math.Clamp(value, 0f, 1f);

            if (Math.Abs(_innerClearRadiusRatio - clamped) < 0.0001f)
                return;

            _innerClearRadiusRatio = clamped;

            if (_midpointRadiusRatio < _innerClearRadiusRatio)
                _midpointRadiusRatio = _innerClearRadiusRatio;

            ForceRefresh();
        }
    }

    /// <summary>
    /// Gets or sets the radius ratio of the midpoint alpha stop used for reveal falloff.
    /// </summary>
    public float MidpointRadiusRatio
    {
        get => _midpointRadiusRatio;
        set
        {
            float clamped = Math.Clamp(value, 0f, 1f);
            clamped = Math.Max(clamped, _innerClearRadiusRatio);

            if (Math.Abs(_midpointRadiusRatio - clamped) < 0.0001f)
                return;

            _midpointRadiusRatio = clamped;
            ForceRefresh();
        }
    }

    /// <summary>
    /// Gets or sets the removal strength at the midpoint stop.
    /// </summary>
    /// <remarks>
    /// 1.0 keeps the reveal strong deep into the radius; lower values produce a faster falloff.
    /// </remarks>
    public float MidpointStrength
    {
        get => _midpointStrength;
        set
        {
            float clamped = Math.Clamp(value, 0f, 1f);

            if (Math.Abs(_midpointStrength - clamped) < 0.0001f)
                return;

            _midpointStrength = clamped;
            ForceRefresh();
        }
    }

    /// <summary>
    /// Adds a new manually controlled reveal source in world-space.
    /// </summary>
    /// <param name="centerWorldPx">The center in world pixels.</param>
    /// <param name="radiusWorldPx">The radius in world pixels.</param>
    /// <param name="nickname">An optional name used to identify the object.</param>
    /// <returns>The reveal source added to this overlay.</returns>
    public TSource AddRevealSource(PointF centerWorldPx, float radiusWorldPx, string? nickname = null)
    {
        var source = CreateRevealSource(
            centerWorldPx,
            radiusWorldPx,
            nickname);

        _revealSources.Add(source);
        ForceRefresh();
        return source;
    }

    /// <summary>
    /// Adds a reveal source that automatically tracks a <see cref="DirectRadialLight"/>.
    /// </summary>
    /// <param name="light">The light whose center/radius/intensity should drive the reveal.</param>
    /// <param name="radiusScale">Multiplier applied to the light radius when calculating reveal radius.</param>
    /// <param name="intensityScale">Multiplier applied to the light intensity when calculating reveal intensity.</param>
    /// <param name="trackIntensity">
    /// When true, the reveal intensity follows <see cref="DirectRadialLight.EffectiveIntensity"/>.
    /// When false, the reveal uses <paramref name="intensityScale"/> as a constant intensity.
    /// </param>
    /// <param name="nickname">Optional friendly name for the reveal source.</param>
    /// <remarks>
    /// Tracking is idempotent per light. If this overlay already tracks <paramref name="light"/>,
    /// this method returns the existing <typeparamref name="TSource"/> and leaves the existing
    /// <paramref name="radiusScale"/>, <paramref name="intensityScale"/>, and
    /// <paramref name="trackIntensity"/> settings unchanged. To change those settings, call
    /// <see cref="UntrackLight(DirectRadialLight)"/> and then call <see cref="TrackLight"/> again.
    /// Scene-layer overlays only accept lights attached to their own scene layer.
    /// </remarks>
    /// <returns>The reveal source linked to the supplied light.</returns>
    public TSource TrackLight(
        DirectRadialLight light,
        float radiusScale = 1f,
        float intensityScale = 1f,
        bool trackIntensity = true,
        string? nickname = null)
    {
        if (light is null)
            throw new ArgumentNullException(nameof(light));

        if (!CanTrackLayer(light.SceneLayer))
            throw new ArgumentException(
                "SceneLayer-bound darkness can only track lights attached to the same SceneLayer.",
                nameof(light));

        if (_trackedLightReveals.Any(t => ReferenceEquals(t.Light, light)))
            return _trackedLightReveals.First(t => ReferenceEquals(t.Light, light)).Source;

        var source = CreateRevealSource(
            light.CenterWorldPx,
            light.RadiusWorldPx * Math.Max(0f, radiusScale),
            nickname ?? light.Nickname);

        _revealSources.Add(source);

        var tracked = new TrackedLightReveal(
            light,
            source,
            Math.Max(0f, radiusScale),
            Math.Max(0f, intensityScale),
            trackIntensity);

        _trackedLightReveals.Add(tracked);

        light.Changed += OnTrackedLightChanged;
        light.Disposing += OnTrackedLightDisposing;

        SyncTrackedLight(tracked);
        ForceRefresh();
        return source;
    }

    /// <summary>
    /// Tracks every current and future light in a <see cref="DirectLightLayer"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is a convenience wrapper for games that want one logical light owner and one darkness overlay.
    /// Existing lights are tracked immediately. Lights added to the layer later are tracked automatically.
    /// </para>
    /// <para>
    /// Tracking is idempotent per light layer. Calling this method again for the same layer leaves
    /// the original tracking options in place. Scene-layer overlays only accept a light owner
    /// attached to their own scene layer.
    /// </para>
    /// </remarks>
    /// <param name="lightLayer">The light layer.</param>
    /// <param name="radiusScale">The multiplier applied to the reveal radius.</param>
    /// <param name="intensityScale">The multiplier applied to the reveal intensity.</param>
    /// <param name="trackIntensity">Whether reveal intensity follows the light intensity.</param>
    public void TrackLightLayer(
        DirectLightLayer lightLayer,
        float radiusScale = 1f,
        float intensityScale = 1f,
        bool trackIntensity = true)
    {
        if (lightLayer is null)
            throw new ArgumentNullException(nameof(lightLayer));

        if (!CanTrackLayer(lightLayer.SceneLayer))
            throw new ArgumentException(
                "SceneLayer-bound darkness can only track a DirectLightLayer attached to the same SceneLayer.",
                nameof(lightLayer));

        if (_trackedLightLayers.Any(t => ReferenceEquals(t.LightLayer, lightLayer)))
            return;

        var trackedLayer = new TrackedLightLayerReveal(
            lightLayer,
            Math.Max(0f, radiusScale),
            Math.Max(0f, intensityScale),
            trackIntensity);

        _trackedLightLayers.Add(trackedLayer);

        foreach (var light in lightLayer.Lights)
            TrackLight(
                light,
                trackedLayer.RadiusScale,
                trackedLayer.IntensityScale,
                trackedLayer.TrackIntensity);

        lightLayer.LightAdded += OnTrackedLayerLightAdded;
        lightLayer.LightRemoving += OnTrackedLayerLightRemoving;
    }

    /// <summary>
    /// Stops tracking a specific light and removes its reveal source.
    /// </summary>
    /// <param name="light">The light.</param>
    /// <returns><see langword="true"/> if the light was being tracked and was removed; otherwise, <see langword="false"/>.</returns>
    public bool UntrackLight(DirectRadialLight light)
    {
        var tracked = _trackedLightReveals.FirstOrDefault(t => ReferenceEquals(t.Light, light));

        if (tracked is null)
            return false;

        UntrackLight(tracked, removeRevealSource: true);
        return true;
    }

    /// <summary>
    /// Removes a reveal source from this overlay.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns><see langword="true"/> if the entry was found and removed; otherwise, <see langword="false"/>.</returns>
    public bool RemoveRevealSource(TSource source)
    {
        if (source is null)
            return false;

        var tracked = _trackedLightReveals.FirstOrDefault(t => ReferenceEquals(t.Source, source));

        if (tracked is not null)
            UntrackLight(tracked, removeRevealSource: false);

        bool removed = _revealSources.Remove(source);

        if (removed)
            ForceRefresh();

        return removed;
    }

    /// <summary>
    /// Removes all reveal sources and stops all automatic tracking.
    /// </summary>
    public void ClearRevealSources()
    {
        if (_revealSources.Count == 0 && _trackedLightReveals.Count == 0 && _trackedLightLayers.Count == 0)
            return;

        foreach (var trackedLayer in _trackedLightLayers.ToArray())
        {
            trackedLayer.LightLayer.LightAdded -= OnTrackedLayerLightAdded;
            trackedLayer.LightLayer.LightRemoving -= OnTrackedLayerLightRemoving;
        }

        _trackedLightLayers.Clear();

        foreach (var tracked in _trackedLightReveals.ToArray())
            UntrackLight(tracked, removeRevealSource: false);

        _revealSources.Clear();
        ForceRefresh();
    }

    /// <inheritdoc />
    protected override void OnDraw(BackbufferBase backbuffer, RectangleF destRectScreen)
    {
        var canvas = backbuffer.Canvas;
        var destRect = destRectScreen.ToSKRect();

        // Work in an isolated layer so "holes" reveal the already-rendered scene beneath,
        // rather than clearing the backbuffer itself.
        canvas.SaveLayer(destRect, null);

        canvas.DrawRect(destRect, _darknessPaint);

        for (int i = 0; i < _revealSources.Count; i++)
        {
            var source = _revealSources[i];

            if (!source.Enabled || source.RadiusWorldPx <= 0.01f || source.Intensity <= 0.001f)
                continue;

            var (centerScreen, screenRadius) = ProjectRevealSource(source, destRectScreen);

            if (screenRadius <= 0.01f)
                continue;

            using var revealShader = BuildRevealShader(centerScreen, screenRadius, source.Intensity);

            using var revealPaint = new SKPaint
            {
                IsAntialias = true,
                BlendMode = SKBlendMode.DstOut,
                Shader = revealShader,
                Style = SKPaintStyle.Fill
            };

            canvas.DrawRect(destRect, revealPaint);
        }

        canvas.Restore();
    }

    private void OnTrackedLightChanged(DirectRadialLight light)
    {
        foreach (var tracked in _trackedLightReveals.Where(t => ReferenceEquals(t.Light, light)).ToArray())
            SyncTrackedLight(tracked);
    }

    private void OnTrackedLightDisposing(object? sender, IDirectDrawable drawing)
    {
        if (drawing is DirectRadialLight light)
            UntrackLight(light);
    }

    private void OnTrackedLayerLightAdded(DirectRadialLight light)
    {
        if (!CanTrackLayer(light.SceneLayer))
            return;

        foreach (var trackedLayer in _trackedLightLayers.Where(t => t.LightLayer.Lights.Contains(light)).ToArray())
            TrackLight(
                light,
                trackedLayer.RadiusScale,
                trackedLayer.IntensityScale,
                trackedLayer.TrackIntensity);
    }

    private void OnTrackedLayerLightRemoving(DirectRadialLight light)
    {
        UntrackLight(light);
    }

    private void SyncTrackedLight(TrackedLightReveal tracked)
    {
        var light = tracked.Light;

        float intensity = tracked.TrackIntensity
            ? light.EffectiveIntensity * tracked.IntensityScale
            : tracked.IntensityScale;

        tracked.Source.SyncFromTrackedLight(
            light.CenterWorldPx,
            light.RadiusWorldPx * tracked.RadiusScale,
            intensity);
    }

    private void UntrackLight(TrackedLightReveal tracked, bool removeRevealSource)
    {
        tracked.Light.Changed -= OnTrackedLightChanged;
        tracked.Light.Disposing -= OnTrackedLightDisposing;
        _trackedLightReveals.Remove(tracked);

        if (removeRevealSource)
            _revealSources.Remove(tracked.Source);

        ForceRefresh();
    }

    private protected void RebuildDarknessPaint()
    {
        _darknessPaint.Color = Color.FromArgb(_darknessOpacity, _darknessColor).ToSKColor();
    }

    private SKShader BuildRevealShader(PointF centerScreenPx, float radiusScreenPx, float intensity)
    {
        byte centerAlpha = (byte)Math.Clamp((int)Math.Round(255f * Math.Clamp(intensity, 0f, 1f)), 0, 255);

        byte midAlpha = (byte)Math.Clamp(
            (int)Math.Round(255f * Math.Clamp(intensity, 0f, 1f) * _midpointStrength),
            0,
            255);

        return SKShader.CreateRadialGradient(
            new SKPoint(centerScreenPx.X, centerScreenPx.Y),
            radiusScreenPx,
            colors:
            [
                new SKColor(
                    255,
                    255,
                    255,
                    centerAlpha),
                new SKColor(
                    255,
                    255,
                    255,
                    centerAlpha),
                new SKColor(
                    255,
                    255,
                    255,
                    midAlpha),
                new SKColor(
                    255,
                    255,
                    255,
                    0)
            ],
            colorPos:
            [
                0f,
                _innerClearRadiusRatio,
                _midpointRadiusRatio,
                1f
            ],
            mode: SKShaderTileMode.Clamp);
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ClearRevealSources();
            _darknessPaint.Dispose();
        }

        base.Dispose(disposing);
    }

    private sealed class TrackedLightReveal(
        DirectRadialLight light,
        TSource source,
        float radiusScale,
        float intensityScale,
        bool trackIntensity)
    {
        /// <summary>
        /// Gets the light.
        /// </summary>
        public DirectRadialLight Light { get; } = light;

        /// <summary>
        /// Gets the source.
        /// </summary>
        public TSource Source { get; } = source;

        /// <summary>
        /// Gets the multiplier applied to the reveal radius.
        /// </summary>
        public float RadiusScale { get; } = radiusScale;

        /// <summary>
        /// Gets the multiplier applied to the reveal intensity.
        /// </summary>
        public float IntensityScale { get; } = intensityScale;

        /// <summary>
        /// Gets whether the reveal intensity follows the light intensity.
        /// </summary>
        public bool TrackIntensity { get; } = trackIntensity;
    }

    private sealed class TrackedLightLayerReveal(
        DirectLightLayer lightLayer,
        float radiusScale,
        float intensityScale,
        bool trackIntensity)
    {
        /// <summary>
        /// Gets the light layer.
        /// </summary>
        public DirectLightLayer LightLayer { get; } = lightLayer;

        /// <summary>
        /// Gets the multiplier applied to the reveal radius.
        /// </summary>
        public float RadiusScale { get; } = radiusScale;

        /// <summary>
        /// Gets the multiplier applied to the reveal intensity.
        /// </summary>
        public float IntensityScale { get; } = intensityScale;

        /// <summary>
        /// Gets whether the reveal intensity follows the light intensity.
        /// </summary>
        public bool TrackIntensity { get; } = trackIntensity;
    }
}
