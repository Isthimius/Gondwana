using Gondwana.Video;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Preview;

/// <summary>Serializes native controls and shutdown off the UI thread. Callbacks never invoke UI or player controls.</summary>
internal sealed class VideoPreviewPlayback
{
    private readonly object _gate = new();
    private readonly VideoPreviewSource _source;
    private readonly Func<IVideoPlayer> _factory;
    private readonly VideoFramePresenter _presenter;
    private Task _work = Task.CompletedTask;
    private IVideoPlayer? _player;
    private volatile bool _retired;
    private string _state = "Loading";
    private Exception? _error;
    private VideoPreviewStatus _status = new(
        new(VideoMetadataStatus.Unavailable, false, TimeSpan.Zero),
        TimeSpan.Zero,
        Size.Empty,
        "Loading",
        false,
        false,
        null);

    internal VideoPreviewPlayback(VideoPreviewSource source, Func<IVideoPlayer> factory, VideoFramePresenter presenter)
    {
        _source = source;
        _factory = factory;
        _presenter = presenter;
    }

    internal VideoPreviewStatus Status => Volatile.Read(ref _status);

    internal Task ExecuteAsync(Action<IVideoPlayer> action)
    {
        lock (_gate)
        {
            if (_retired)
                return _work;

            _work = _work.ContinueWith(_ =>
            {
                if (_retired)
                    return;

                try
                {
                    EnsureOpen();

                    if (!_retired)
                        action(_player!);

                    CaptureStatus();
                }
                catch (Exception ex)
                {
                    Volatile.Write(ref _error, ex);
                    Volatile.Write(ref _status, Status with { State = "Error", Error = ex.Message });
                    ReleasePlayer();
                }
            }, TaskScheduler.Default);
            return _work;
        }
    }

    internal void Poll()
    {
        lock (_gate)
        {
            // One native query at a time; slow codecs must not accumulate a timer work queue.
            if (!_retired && Status.Error is null && _work.IsCompleted)
                _ = ExecuteAsync(_ => { });
        }
    }

    internal Task PlayAsync(float volume, bool muted) => ExecuteAsync(player =>
    {
        if (_source.Media is null)
        {
            player.Loop = _source.Loop;

            if (_source.Speed is float speed)
                player.SetRate(speed);
        }

        if (player.CanControlAudio)
        {
            player.Volume = volume;
            player.IsMuted = muted;
        }

        if (Volatile.Read(ref _state) == "Ended")
            player.Stop();

        if (!_retired)
            player.Play();
    });

    internal Task SeekAsync(TimeSpan position) => ExecuteAsync(player =>
    {
        if (!player.CanSeek)
            return;

        bool resume = player.IsPlaying;
        player.Pause();
        player.Seek(position);

        if (resume && !_retired)
            player.Play();
    });

    internal Task Retire()
    {
        lock (_gate)
        {
            if (!_retired)
            {
                _retired = true;
                _work = _work.ContinueWith(_ => ReleasePlayer(), TaskScheduler.Default);
            }

            return _work;
        }
    }

    private void EnsureOpen()
    {
        if (_player is not null)
            return;

        Stream? stream = _source.OpenStream?.Invoke();

        try
        {
            if (_retired)
                return;

            _player = _factory();
            _player.FrameReady += FrameReady;
            _player.StateChanged += StateChanged;
            _player.Started += Started;
            _player.Paused += Paused;
            _player.Stopped += Stopped;
            _player.Ended += Ended;
            if (_source.Media is { } media)
                media.Open(_player);
            else
            {
                _player.Open(stream ?? throw new InvalidDataException("Missing video stream."), leaveOpen: false);
                stream = null;
            }
        }
        finally
        {
            stream?.Dispose();
        }
    }

    private void FrameReady(object? sender, VideoFrameReadyEventArgs frame)
    {
        if (_retired)
            return;

        try
        {
            _presenter.Publish(frame);
        }
        catch (Exception ex)
        {
            Volatile.Write(ref _error, ex);
        }
    }

    private void StateChanged(object? sender, VideoStateChangedEventArgs state)
    {
        if (state.State is "MediaOpening" or "MediaOpened")
            _presenter.Reset();
        else if (state.State == "Error")
            Volatile.Write(ref _state, "Error");
    }

    private void Started(object? sender, EventArgs e) => Volatile.Write(ref _state, "Playing");
    private void Paused(object? sender, EventArgs e) => Volatile.Write(ref _state, "Paused");
    private void Stopped(object? sender, EventArgs e) => Volatile.Write(ref _state, "Stopped");
    private void Ended(object? sender, EventArgs e) => Volatile.Write(ref _state, "Ended");

    private void CaptureStatus()
    {
        if (_player is not { } player || _retired)
            return;

        var state = Volatile.Read(ref _state);
        var error = Volatile.Read(ref _error) ?? player.LastError;
        var size = player.NaturalSize;
        Volatile.Write(ref _status, new(
            player.Metadata,
            player.Position,
            new Size(size.width, size.height),
            state,
            player.CanSeek,
            player.CanControlAudio,
            error?.Message ?? (state == "Error" ? "The video could not be decoded." : null)));
    }

    private void ReleasePlayer()
    {
        var player = _player;
        _player = null;

        if (player is null)
            return;

        player.FrameReady -= FrameReady;
        player.StateChanged -= StateChanged;
        player.Started -= Started;
        player.Paused -= Paused;
        player.Stopped -= Stopped;
        player.Ended -= Ended;

        try
        {
            player.Dispose();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning($"Video preview cleanup: {ex.Message}");
        }
    }
}

internal sealed record VideoPreviewStatus(
    VideoMetadata Metadata,
    TimeSpan Position,
    Size Size,
    string State,
    bool CanSeek,
    bool CanControlAudio,
    string? Error);
