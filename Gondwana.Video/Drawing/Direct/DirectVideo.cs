using System.Drawing;
using Gondwana.Rendering;
using Gondwana.Rendering.Backbuffers;
using Gondwana.Rendering.Views;
using Gondwana.Scenes;
using Gondwana.Video;
using SkiaSharp;

namespace Gondwana.Drawing.Direct;

/// <summary>
/// Draws video frames provided by IVideoPlayer onto the backbuffer.
/// Audio is handled by the IVideoPlayer implementation (e.g., VLC system output on desktop).
/// Construct, control, update, draw and dispose on the engine/UI thread.
/// </summary>
public sealed class DirectVideo : DirectDrawingMovableBase
{
    private readonly IVideoPlayer _player;
    private readonly VideoFramePresenter _presenter = new();
    private bool _videoDisposed;
    private StretchMode _stretch = StretchMode.Fill;

    // ---- knobs ----

    /// <summary>
    /// Gets or sets the stretch mode that determines how the video frame is scaled 
    /// to fit within the destination bounds.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item><description><see cref="StretchMode.None"/> - Video displays at its native resolution.</description></item>
    /// <item><description><see cref="StretchMode.Fill"/> - Video fills the entire bounds, ignoring aspect ratio.</description></item>
    /// <item><description><see cref="StretchMode.Uniform"/> - Video scales to fit inside bounds while preserving aspect ratio (letterboxing/pillarboxing as needed).</description></item>
    /// <item><description><see cref="StretchMode.UniformToFill"/> - Video scales to fill the entire bounds while preserving aspect ratio (cropping as needed).</description></item>
    /// </list>
    /// </remarks>
    /// <value>The default value is <see cref="StretchMode.Fill"/>.</value>
    public StretchMode Stretch
    {
        get => _stretch;
        set
        {
            if (_stretch != value)
            {
                _stretch = value;
                ForceRefresh();
            }
        }
    }

    private double _playbackRate = 1.0;

    /// <summary>
    /// Gets or sets the playback speed multiplier.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This property controls the rate at which the video plays relative to its normal speed.
    /// Setting this value updates the underlying <see cref="IVideoPlayer"/> immediately.
    /// </para>
    /// <para>
    /// Common values:
    /// <list type="bullet">
    /// <item><description>0.5 - Half speed (slow motion)</description></item>
    /// <item><description>1.0 - Normal speed</description></item>
    /// <item><description>1.5 - 50% faster</description></item>
    /// <item><description>2.0 - Double speed</description></item>
    /// </list>
    /// </para>
    /// </remarks>
    /// <value>A multiplier for playback speed. The default value is 1.0 (normal speed).</value>
    public double PlaybackRate
    {
        get => _playbackRate;
        set
        {
            _player.SetRate(value);
            _playbackRate = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the video should automatically restart 
    /// from the beginning when it reaches the end.
    /// </summary>
    /// <remarks>
    /// When set to <c>true</c>, the video will continuously play in a loop. 
    /// When set to <c>false</c>, playback stops when the video reaches its end.
    /// </remarks>
    /// <value><c>true</c> to enable looping; otherwise, <c>false</c>.</value>
    public bool Loop
    {
        get => _player.Loop;
        set => _player.Loop = value;
    }

    /// <summary>Creates a world-space video with required presentation bounds. Owns the player.</summary>
    /// <param name="player">The media player to use.</param>
    /// <param name="source">The source.</param>
    /// <param name="renderSurfaceHost">The render-surface host that owns the drawing.</param>
    /// <param name="sceneLayer">The scene layer that owns the content.</param>
    /// <param name="worldBounds">The bounds in world pixels.</param>
    /// <param name="name">The name.</param>
    public DirectVideo(
        IVideoPlayer player,
        Uri source,
        RenderSurfaceHostBase renderSurfaceHost,
        SceneLayer sceneLayer,
        Rectangle worldBounds,
        string? name = null)
        : this(
            player,
            VideoSource.FromUri(source),
            renderSurfaceHost,
            sceneLayer,
            worldBounds,
            name)
    {
    }

    /// <summary>Creates a screen-space video with required presentation bounds. Owns the player.</summary>
    /// <param name="player">The media player to use.</param>
    /// <param name="source">The source.</param>
    /// <param name="renderSurfaceHost">The render-surface host that owns the drawing.</param>
    /// <param name="view">The view used for presentation and coordinate conversion.</param>
    /// <param name="screenBounds">The bounds in screen pixels.</param>
    /// <param name="name">The name.</param>
    public DirectVideo(
        IVideoPlayer player,
        Uri source,
        RenderSurfaceHostBase renderSurfaceHost,
        View view,
        Rectangle screenBounds,
        string? name = null)
        : this(
            player,
            VideoSource.FromUri(source),
            renderSurfaceHost,
            view,
            screenBounds,
            name)
    {
    }

    /// <summary>Creates a world-space video using an owned player from the factory.</summary>
    /// <param name="playerFactory">The factory used to create the video player.</param>
    /// <param name="source">The source.</param>
    /// <param name="renderSurfaceHost">The render-surface host that owns the drawing.</param>
    /// <param name="sceneLayer">The scene layer that owns the content.</param>
    /// <param name="worldBounds">The bounds in world pixels.</param>
    /// <param name="name">The name.</param>
    public DirectVideo(
        Func<IVideoPlayer> playerFactory,
        Uri source,
        RenderSurfaceHostBase renderSurfaceHost,
        SceneLayer sceneLayer,
        Rectangle worldBounds,
        string? name = null)
        : this(
            playerFactory,
            VideoSource.FromUri(source),
            renderSurfaceHost,
            sceneLayer,
            worldBounds,
            name)
    {
    }

    /// <summary>Creates a screen-space video using an owned player from the factory.</summary>
    /// <param name="playerFactory">The factory used to create the video player.</param>
    /// <param name="source">The source.</param>
    /// <param name="renderSurfaceHost">The render-surface host that owns the drawing.</param>
    /// <param name="view">The view used for presentation and coordinate conversion.</param>
    /// <param name="screenBounds">The bounds in screen pixels.</param>
    /// <param name="name">The name.</param>
    public DirectVideo(
        Func<IVideoPlayer> playerFactory,
        Uri source,
        RenderSurfaceHostBase renderSurfaceHost,
        View view,
        Rectangle screenBounds,
        string? name = null)
        : this(
            playerFactory,
            VideoSource.FromUri(source),
            renderSurfaceHost,
            view,
            screenBounds,
            name)
    {
    }

    /// <summary>Creates a world-space URI/stream/GAF video and starts playback. Owns the player.</summary>
    /// <param name="player">The media player to use.</param>
    /// <param name="source">The source.</param>
    /// <param name="renderSurfaceHost">The render-surface host that owns the drawing.</param>
    /// <param name="sceneLayer">The scene layer that owns the content.</param>
    /// <param name="worldBounds">The bounds in world pixels.</param>
    /// <param name="name">The name.</param>
    public DirectVideo(
        IVideoPlayer player,
        VideoSource source,
        RenderSurfaceHostBase renderSurfaceHost,
        SceneLayer sceneLayer,
        Rectangle worldBounds,
        string? name = null)
        : this(
            () => player,
            source,
            renderSurfaceHost,
            DirectDrawingMode.SceneLayer,
            sceneLayer,
            null,
            null,
            worldBounds,
            name)
    {
    }

    /// <summary>Creates a screen-space URI/stream/GAF video and starts playback. Owns the player.</summary>
    /// <param name="player">The media player to use.</param>
    /// <param name="source">The source.</param>
    /// <param name="renderSurfaceHost">The render-surface host that owns the drawing.</param>
    /// <param name="view">The view used for presentation and coordinate conversion.</param>
    /// <param name="screenBounds">The bounds in screen pixels.</param>
    /// <param name="name">The name.</param>
    public DirectVideo(
        IVideoPlayer player,
        VideoSource source,
        RenderSurfaceHostBase renderSurfaceHost,
        View view,
        Rectangle screenBounds,
        string? name = null)
        : this(
            () => player,
            source,
            renderSurfaceHost,
            DirectDrawingMode.View,
            null,
            view,
            screenBounds,
            null,
            name)
    {
    }

    /// <summary>Creates a world-space URI/stream/GAF video using an owned player from the factory.</summary>
    /// <param name="playerFactory">The factory used to create the video player.</param>
    /// <param name="source">The source.</param>
    /// <param name="renderSurfaceHost">The render-surface host that owns the drawing.</param>
    /// <param name="sceneLayer">The scene layer that owns the content.</param>
    /// <param name="worldBounds">The bounds in world pixels.</param>
    /// <param name="name">The name.</param>
    public DirectVideo(
        Func<IVideoPlayer> playerFactory,
        VideoSource source,
        RenderSurfaceHostBase renderSurfaceHost,
        SceneLayer sceneLayer,
        Rectangle worldBounds,
        string? name = null)
        : this(
            playerFactory,
            source,
            renderSurfaceHost,
            DirectDrawingMode.SceneLayer,
            sceneLayer,
            null,
            null,
            worldBounds,
            name)
    {
    }

    /// <summary>Creates a screen-space URI/stream/GAF video using an owned player from the factory.</summary>
    /// <param name="playerFactory">The factory used to create the video player.</param>
    /// <param name="source">The source.</param>
    /// <param name="renderSurfaceHost">The render-surface host that owns the drawing.</param>
    /// <param name="view">The view used for presentation and coordinate conversion.</param>
    /// <param name="screenBounds">The bounds in screen pixels.</param>
    /// <param name="name">The name.</param>
    public DirectVideo(
        Func<IVideoPlayer> playerFactory,
        VideoSource source,
        RenderSurfaceHostBase renderSurfaceHost,
        View view,
        Rectangle screenBounds,
        string? name = null)
        : this(
            playerFactory,
            source,
            renderSurfaceHost,
            DirectDrawingMode.View,
            null,
            view,
            screenBounds,
            null,
            name)
    {
    }

    private DirectVideo(
        Func<IVideoPlayer> playerFactory,
        VideoSource source,
        RenderSurfaceHostBase renderSurfaceHost,
        DirectDrawingMode mode,
        SceneLayer? sceneLayer,
        View? view,
        Rectangle? screenBounds,
        Rectangle? worldBounds,
        string? name)
        : base(
            renderSurfaceHost,
            mode,
            sceneLayer,
            view,
            screenBounds,
            worldBounds,
            name)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(playerFactory);
            ArgumentNullException.ThrowIfNull(source);

            _player = playerFactory() ?? throw new ArgumentException(
                "The factory returned no video player.",
                nameof(playerFactory));

            HookPlayer();
            source.Open(_player);
            _playbackRate = source.InitialRate ?? _playbackRate;
            _player.Play();
        }
        catch
        {
            _presenter.Dispose();

            if (_player is not null)
            {
                _player.FrameReady -= OnFrameReady;
                _player.StateChanged -= OnPlayerStateChanged;
                _player.Dispose();
            }

            base.Dispose(true); // Construction registered this drawing; undo on failure.
            throw;
        }
    }

    /// <summary>Replaces the source and starts playback. Call on the engine/UI thread.</summary>
    /// <param name="source">The source.</param>
    public void Open(VideoSource source)
    {
        ObjectDisposedException.ThrowIf(_videoDisposed, this);
        ArgumentNullException.ThrowIfNull(source);
        source.Open(_player);
        _playbackRate = source.InitialRate ?? _playbackRate;
        _presenter.Update(); // Clear the prior source immediately on this engine thread.
        ForceRefresh();
        _player.Play();
    }

    /// <summary>Replaces the URI source and starts playback on the engine/UI thread.</summary>
    /// <param name="source">The source.</param>
    public void Open(Uri source) => Open(VideoSource.FromUri(source));

    /// <summary>Metadata snapshot for the active source; Pending values are not authoritative.</summary>
    public VideoMetadata Metadata => _player.Metadata;

    /// <summary>Decoded source dimensions, or (0,0) until known.</summary>
    public (int width, int height) NaturalSize => _player.NaturalSize;

    /// <summary>Whether the backend supports volume and mute controls.</summary>
    public bool CanControlAudio => _player.CanControlAudio;

    /// <summary>Audible output gain from zero to one.</summary>
    public float Volume
    {
        get => _player.Volume;
        set => _player.Volume = value;
    }

    /// <summary>Mutes audio without changing the retained volume.</summary>
    public bool IsMuted
    {
        get => _player.IsMuted;
        set => _player.IsMuted = value;
    }

    /// <summary>
    /// Subscribes to the player's events for frame delivery and playback lifecycle.
    /// </summary>
    private void HookPlayer()
    {
        _player.FrameReady += OnFrameReady;
        _player.StateChanged += OnPlayerStateChanged;
    }

    /// <summary>
    /// Renders the current video frame to the backbuffer at the specified destination rectangle.
    /// </summary>
    /// <param name="backbuffer">The backbuffer to draw onto.</param>
    /// <param name="destRectScreen">The destination rectangle in screen coordinates.</param>
    protected override void OnDraw(BackbufferBase backbuffer, RectangleF destRectScreen)
    {
        // DirectDrawingBase.Draw applies opacity and fades once.
        _presenter.Draw(backbuffer.Canvas, destRectScreen, Stretch);
    }

    internal static SKRect ComputeDestRect(
        RectangleF bounds,
        int srcW,
        int srcH,
        StretchMode mode) => VideoFramePresenter.ComputeDestRect(
            bounds,
            srcW,
            srcH,
            mode);

    // The event pointer is valid only during the callback; copy before returning.
    private void OnFrameReady(object? sender, VideoFrameReadyEventArgs e) => _presenter.Publish(e);

    private void OnPlayerStateChanged(object? sender, VideoStateChangedEventArgs e)
    {
        if (e.State is "MediaOpening" or "MediaOpened")
            _presenter.Reset();
    }

    /// <summary>Consumes the latest decoded frame on the engine thread, then advances fades.</summary>
    /// <param name="tick">The current engine tick.</param>
    public override void Update(long tick)
    {
        if (_videoDisposed)
            return;

        if (_presenter.Update())
            ForceRefresh();

        base.Update(tick);
    }
    // --- control surface (thin passthrough to player) ---

    /// <summary>
    /// Starts or resumes video playback.
    /// </summary>
    /// <remarks>
    /// If the video is paused, this method resumes playback from the current position.
    /// If the video has not yet started, this method begins playback from the beginning.
    /// This method is called automatically during initialization.
    /// </remarks>
    public void Play() => _player.Play();

    /// <summary>
    /// Pauses video playback at the current position.
    /// </summary>
    /// <remarks>
    /// While paused, the current frame remains visible on screen. 
    /// Call <see cref="Play"/> to resume playback from the paused position.
    /// </remarks>
    public void Pause() => _player.Pause();

    /// <summary>
    /// Stops video playback and resets the playback position to the beginning.
    /// </summary>
    /// <remarks>
    /// The last consumed frame remains visible until another frame arrives or the source changes.
    /// Call <see cref="Play"/> to start playback again from the beginning.
    /// </remarks>
    public void Stop() => _player.Stop();

    /// <summary>
    /// Seeks to a specific position in the video timeline.
    /// </summary>
    /// <param name="position">
    /// The target position to seek to, specified as a <see cref="TimeSpan"/> 
    /// from the beginning of the video.
    /// </param>
    /// <remarks>
    /// <para>
    /// Seeking may not be frame-accurate depending on the video codec and player implementation.
    /// Most players will seek to the nearest keyframe before or at the specified position.
    /// </para>
    /// <para>
    /// This method can be called while the video is playing or paused.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // Seek to 30 seconds into the video
    /// video.Seek(TimeSpan.FromSeconds(30));
    /// 
    /// // Seek to 2 minutes and 15 seconds
    /// video.Seek(new TimeSpan(0, 2, 15));
    /// </code>
    /// </example>
    public void Seek(TimeSpan position) => _player.Seek(position);

    // --- cleanup ---

    /// <summary>
    /// Releases the unmanaged resources used by the <see cref="DirectVideo"/> and optionally releases the managed resources.
    /// </summary>
    /// <param name="disposing"><c>true</c> to release both managed and unmanaged resources; <c>false</c> to release only unmanaged resources.</param>
    protected override void Dispose(bool disposing)
    {
        if (!disposing)
        {
            base.Dispose(false);
            return;
        }

        if (_videoDisposed)
            return;

        _videoDisposed = true;
        _presenter.Dispose();
        _player.FrameReady -= OnFrameReady;
        _player.StateChanged -= OnPlayerStateChanged;

        try
        {
            _player.Dispose();
        }
        finally
        {
            base.Dispose(true);
        }
    }
}
