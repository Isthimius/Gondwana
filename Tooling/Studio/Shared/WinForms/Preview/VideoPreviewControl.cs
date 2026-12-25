using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;
using Gondwana.Video;
using SkiaSharp;
using SkiaSharp.Views.Desktop;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Preview;

/// <summary>Shared, explicitly started video audition. No engine host, registry or game loop is required.</summary>
internal sealed class VideoPreviewControl : UserControl
{
    internal const int MaximumFramePixels = 16_000_000;
    private readonly Func<IVideoPlayer> _factory;
    private readonly PaneToolStrip _bar = new("VideoPreviewToolbar") { ShowItemToolTips = true };
    private readonly ToolStripButton _play;
    private readonly ToolStripButton _pause;
    private readonly ToolStripButton _mute = new("Mute") { CheckOnClick = true, ToolTipText = "Mute video audio" };
    private readonly TrackBar _position = new() { Dock = DockStyle.Bottom, Maximum = 1000, TickStyle = TickStyle.None, AutoSize = false, AccessibleName = "Video position" };
    private readonly TrackBar _volume = new() { Dock = DockStyle.Bottom, Maximum = 100, Value = 100, TickStyle = TickStyle.None, AutoSize = false, AccessibleName = "Video volume" };
    private readonly Label _status = new()
    {
        Dock = DockStyle.Bottom,
        AutoEllipsis = true,
        Padding = new Padding(
            8,
            0,
            8,
            0)
    };
    private readonly SKControl _canvas = new() { Dock = DockStyle.Fill };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 33 };
    private VideoPreviewSource? _source;
    private VideoPreviewPlayback? _playback;
    private VideoFramePresenter? _presenter;

    internal VideoPreviewControl(Func<IVideoPlayer>? factory = null)
    {
        _factory = factory ?? (() => new VlcVideoPlayer(["--no-video-title-show", "--no-osd", "--no-sub-autodetect-file"])
        {
            MaximumFramePixels = MaximumFramePixels
        });
        Dock = DockStyle.Fill;
        _play = _bar.AddCommand("Play / Resume", ToolbarGlyphs.EditingCommand.Play, async (_, _) => await PlayAsync());
        _pause = _bar.AddCommand("Pause", ToolbarGlyphs.EditingCommand.Pause, async (_, _) => await CommandAsync(player => player.Pause()));
        _bar.AddCommand("Stop", ToolbarGlyphs.EditingCommand.Stop, (_, _) => Stop());
        _bar.Items.Add(_mute);
        _mute.Click += async (_, _) => await SetAudioAsync();
        _volume.Scroll += async (_, _) => await SetAudioAsync();
        _position.Scroll += async (_, _) => await SeekAsync(TimeSpan.FromSeconds(
            (_playback?.Status.Metadata.Duration.TotalSeconds ?? 0) * _position.Value / 1000d));
        _timer.Tick += (_, _) => RefreshPreview();
        _canvas.PaintSurface += (_, e) =>
        {
            e.Surface.Canvas.Clear(new SKColor(BackColor.R, BackColor.G, BackColor.B));
            _presenter?.Draw(e.Surface.Canvas, new RectangleF(
                0,
                0,
                e.Info.Width,
                e.Info.Height));
        };
        Controls.AddRange([_canvas, _position, _status, _volume, _bar]);
        Controls.Add(new Label { Text = "Volume", Dock = DockStyle.Bottom, AutoSize = true });
        Layout += (_, _) =>
        {
            _position.Height = Font.Height + 10;
            _volume.Height = Font.Height + 10;
            _status.Height = Font.Height * 2 + 4;
        };
        ToolingAppearance.Apply(this);
        _bar.ShowItemToolTips = true;
        Configure(null);
    }

    internal void Configure(VideoPreviewSource? source)
    {
        Stop();
        _source = source;

        if (source?.Volume is float volume)
            _volume.Value = (int)Math.Round(volume * 100);

        _play.Enabled = source is not null;
        MessageColors.SetSeverity(_status, MessageSeverity.Info);
        _status.Text = source is null ? "Select a video resource." : "Press Play to load video and metadata.";
    }

    internal async Task PlayAsync()
    {
        if (_source is null || !_play.Enabled)
            return;

        if (_playback is null)
        {
            _presenter = new(MaximumFramePixels);
            _playback = new(_source, _factory, _presenter);
        }

        float volume = _volume.Value / 100f;
        bool muted = _mute.Checked;
        MessageColors.SetSeverity(_status, MessageSeverity.Normal);
        _timer.Start();
        await RunAsync(playback => playback.PlayAsync(volume, muted));
    }

    internal Task SeekAsync(TimeSpan position) => RunAsync(playback => playback.SeekAsync(position));

    internal Task SetAudioAsync()
    {
        float volume = _volume.Value / 100f;
        bool muted = _mute.Checked;
        return CommandAsync(player =>
        {
            if (player.CanControlAudio)
            {
                player.Volume = volume;
                player.IsMuted = muted;
            }
        });
    }

    private Task CommandAsync(Action<IVideoPlayer> command) => RunAsync(playback => playback.ExecuteAsync(command));

    private async Task RunAsync(Func<VideoPreviewPlayback, Task> command)
    {
        if (_playback is not { } playback)
            return;

        SetControlsEnabled(false);
        await command(playback);

        if (IsDisposed || playback != _playback)
            return;

        SetControlsEnabled(true);
        RefreshPreview();
    }

    private void SetControlsEnabled(bool enabled)
    {
        _play.Enabled = enabled && _source is not null;
        _pause.Enabled = enabled && _playback?.Status.State == "Playing";
        _position.Enabled = enabled && _playback?.Status.CanSeek == true && _playback.Status.Metadata.Duration > TimeSpan.Zero;
        _volume.Enabled = enabled && (_playback is null || _playback.Status.CanControlAudio);
        _mute.Enabled = _volume.Enabled;
    }

    internal void RefreshPreview()
    {
        if (_playback is not { } playback)
            return;

        var status = playback.Status;

        if (status.Error is { } error)
        {
            Stop();
            MessageColors.SetSeverity(_status, MessageSeverity.Error);
            _status.Text = "Playback unavailable: " + error;
            return;
        }

        if (_presenter!.Update())
            _canvas.Invalidate();

        var duration = status.Metadata.Duration;
        _position.Value = duration > TimeSpan.Zero
            ? (int)Math.Clamp(status.Position.TotalSeconds / duration.TotalSeconds * 1000, 0, 1000)
            : 0;
        _status.Text = $"{status.Position:hh\\:mm\\:ss} / {duration:hh\\:mm\\:ss} · {status.State}";

        if (!status.Size.IsEmpty)
            _status.Text += $" · {status.Size.Width} × {status.Size.Height}";

        if (_play.Enabled)
            SetControlsEnabled(true);

        playback.Poll();
    }

    internal void Stop()
    {
        _timer.Stop();
        var playback = _playback;
        _playback = null;
        _presenter?.Dispose();
        _presenter = null;
        _ = playback?.Retire();
        _position.Value = 0;
        MessageColors.SetSeverity(_status, MessageSeverity.Normal);
        _status.Text = "Stopped";
        SetControlsEnabled(true);
        _canvas.Invalidate();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);

        if (!Visible)
            Stop();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Stop();
            _source = null;
            _timer.Dispose();
        }

        base.Dispose(disposing);
    }
}
