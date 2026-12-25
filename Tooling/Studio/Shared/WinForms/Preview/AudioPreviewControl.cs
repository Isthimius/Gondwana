using Gondwana.Audio;
using Gondwana.Audio.Midi;
using Gondwana.Audio.NAudio;
using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Preview;

/// <summary>Owns one independent, lazily opened audition handle. It never uses AudioResourceManager.</summary>
internal sealed class AudioPreviewControl : UserControl
{
    private readonly IAudioBackend _backend;
    private readonly PaneToolStrip _bar = new("AudioPreviewToolbar") { ShowItemToolTips = true };
    private readonly ToolStripButton _play;
    private readonly ToolStripButton _pause;
    private readonly Label _identity = new() { Dock = DockStyle.Top, AutoEllipsis = true, Padding = new Padding(8, 0, 8, 0) };
    private readonly Label _status = new() { Dock = DockStyle.Fill, AutoEllipsis = true, Padding = new Padding(8) };
    private readonly TrackBar _position = new() { Dock = DockStyle.Top, AutoSize = false, Maximum = 1000, TickStyle = TickStyle.None, AccessibleName = "Playback position" };
    private readonly TrackBar _volume = new() { Dock = DockStyle.Bottom, AutoSize = false, Maximum = 100, Value = 100, TickStyle = TickStyle.None, AccessibleName = "Preview volume" };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 100 };
    private AudioPreviewSource? _source;
    private IAudioPlaybackHandle? _handle;
    private PendingHandle? _pending;
    private Task? _seekTask;
    private int _generation;
    private bool _loading;

    static AudioPreviewControl()
    {
        // Register decoders only. Auditioning does not initialize the engine or its resource manager.
        if (!NAudioReaderRegistry.Supports(".mid"))
            NAudioReaderRegistry.Register(".mid", MidiFileReader.CreateReader);

        if (!NAudioReaderRegistry.Supports(".midi"))
            NAudioReaderRegistry.Register(".midi", MidiFileReader.CreateReader);
    }

    internal AudioPreviewControl(IAudioBackend? backend = null)
    {
        _backend = backend ?? NAudioAudioBackend.Instance;
        Dock = DockStyle.Fill;
        _play = _bar.AddCommand("Play / Resume", ToolbarGlyphs.EditingCommand.Play, async (_, _) => await PlayAsync());
        _pause = _bar.AddCommand("Pause", ToolbarGlyphs.EditingCommand.Pause, (_, _) => Execute(() => _handle?.Pause()));
        _bar.AddCommand("Stop", ToolbarGlyphs.EditingCommand.Stop, (_, _) => Stop());
        _position.Scroll += async (_, _) =>
        {
            if (_handle is not null)
                await SeekAsync(TimeSpan.FromSeconds(_handle.Duration.TotalSeconds * _position.Value / 1000d));
        };
        _volume.Scroll += (_, _) => Execute(() =>
        {
            if (_handle is not null)
                _handle.Volume = _volume.Value / 100f;
        });
        _timer.Tick += (_, _) => Execute(UpdatePosition);
        Controls.AddRange([_status, _position, _identity, _bar, _volume]);
        Controls.Add(new Label { Text = "Volume", Dock = DockStyle.Bottom, AutoSize = true });
        Layout += (_, _) =>
        {
            _identity.Height = Font.Height + 8;
            _position.Height = Font.Height + 8;
            _volume.Height = Font.Height + 8;
        };
        ToolingAppearance.Apply(this);
        _bar.ShowItemToolTips = true;
        Configure(null);
    }

    internal void Configure(AudioPreviewSource? source)
    {
        Stop();
        _source = source;
        _volume.Value = (int)(Math.Clamp(source?.Volume ?? 1, 0, 1) * 100);
        _play.Enabled = source is not null;
        _identity.Text = source?.Identity ?? "";
        SetStatus(source is null ? "Select an audio resource." : "Press Play to load audio and duration.", MessageSeverity.Info);
    }

    private void SetStatus(string text, MessageSeverity severity)
    {
        MessageColors.SetSeverity(_status, severity);
        _status.Text = text;
    }

    internal void ShowError(string message)
    {
        Configure(null);
        SetStatus("Preview unavailable: " + message, MessageSeverity.Error);
    }

    internal async Task PlayAsync()
    {
        if (_source is null || _loading || _seekTask is not null)
            return;

        int generation = _generation;

        try
        {
            if (_handle is null)
            {
                _loading = true;
                _play.Enabled = false;
                SetStatus("Loading audio…", MessageSeverity.Info);
                var source = _source;
                var pending = new PendingHandle();
                _pending = pending;
                await Task.Run(() => pending.Open(source, _backend));

                if (generation != _generation || IsDisposed)
                {
                    pending.Dispose();
                    return;
                }

                _pending = null;
                _handle = pending.Take();

                if (_handle is null)
                    return;

                _handle.IsLooping = false;
                _handle.Volume = _volume.Value / 100f;
            }

            if (_handle.State == AudioPlaybackState.Paused)
                _handle.Resume();
            else
                _handle.Play();

            MessageColors.SetSeverity(_status, MessageSeverity.Normal);
            _timer.Start();
            UpdatePosition();
        }
        catch (Exception ex)
        {
            if (generation == _generation && !IsDisposed)
            {
                Stop();
                SetStatus($"Playback unavailable: {ex.Message}", MessageSeverity.Error);
            }
        }
        finally
        {
            if (generation == _generation && !IsDisposed)
            {
                _loading = false;
                _play.Enabled = _source is not null;
            }
        }
    }

    internal async Task SeekAsync(TimeSpan position)
    {
        if (_handle is not { } handle || _seekTask is not null)
            return;

        int generation = _generation;

        try
        {
            bool resume = handle.State == AudioPlaybackState.Playing;
            handle.Pause();
            _timer.Stop();
            _play.Enabled = false;
            _pause.Enabled = false;
            _position.Enabled = false;
            _volume.Enabled = false;
            SetStatus("Seeking…", MessageSeverity.Info);
            _seekTask = Task.Run(() => handle.Seek(position));
            await _seekTask;

            if (generation != _generation || IsDisposed)
                return;

            _seekTask = null;

            if (resume)
                handle.Resume();

            MessageColors.SetSeverity(_status, MessageSeverity.Normal);
            UpdatePosition();
            _timer.Start();
            _play.Enabled = _source is not null;
            _volume.Enabled = true;
        }
        catch (Exception ex)
        {
            if (generation == _generation && !IsDisposed)
            {
                Stop();
                SetStatus($"Playback unavailable: {ex.Message}", MessageSeverity.Error);
            }
        }
    }

    internal void Stop()
    {
        if (IsDisposed)
            return;

        _generation++;
        _loading = false;
        _timer.Stop();
        _pending?.Dispose();
        _pending = null;
        var handle = _handle;
        _handle = null;
        var seek = _seekTask;
        _seekTask = null;

        if (_source is not null)
            SetStatus("Stopped", MessageSeverity.Normal);

        if (handle is not null && seek is not null)
        {
            // It is already paused. Release it after the decoder exits, even if the UI loop closes.
            _ = ReleaseAfterSeekAsync(handle, seek);
        }
        else
        {
            try
            {
                handle?.Stop();
            }
            catch (Exception ex)
            {
                SetStatus($"Playback unavailable: {ex.Message}", MessageSeverity.Error);
            }
            finally
            {
                handle?.Dispose();
            }
        }

        _position.Value = 0;
        _position.Enabled = false;
        _pause.Enabled = false;
        _play.Enabled = _source is not null;
        _volume.Enabled = true;
    }

    private void Execute(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Stop();
            SetStatus($"Playback unavailable: {ex.Message}", MessageSeverity.Error);
        }
    }

    private void UpdatePosition()
    {
        if (_handle is null || _seekTask is not null)
            return;

        var current = _handle.CurrentTime;
        var duration = _handle.Duration;
        _position.Enabled = duration > TimeSpan.Zero;
        _position.Value = duration > TimeSpan.Zero
            ? (int)Math.Clamp(current.TotalSeconds / duration.TotalSeconds * 1000, 0, 1000)
            : 0;
        _pause.Enabled = _handle.State == AudioPlaybackState.Playing;
        _status.Text = $"{current:hh\\:mm\\:ss} / {duration:hh\\:mm\\:ss}  ·  {_handle.State}";
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);

        if (!Visible)
            Stop();
    }

    private static async Task ReleaseAfterSeekAsync(IAudioPlaybackHandle handle, Task seek)
    {
        try
        {
            try
            {
                await seek.ConfigureAwait(false);
            }
            finally
            {
                try
                {
                    handle.Stop();
                }
                finally
                {
                    handle.Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning($"Retired audio preview cleanup: {ex.Message}");
        }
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

    /// <summary>Owns a late result even if the UI message loop has already stopped.</summary>
    private sealed class PendingHandle : IDisposable
    {
        private readonly object _gate = new();
        private bool _disposed;
        private IAudioPlaybackHandle? _value;

        internal void Open(AudioPreviewSource source, IAudioBackend backend)
        {
            var value = source.Open(backend);

            lock (_gate)
            {
                if (_disposed)
                    value.Dispose();
                else
                    _value = value;
            }
        }

        internal IAudioPlaybackHandle? Take()
        {
            lock (_gate)
            {
                var value = _value;
                _value = null;
                return value;
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _disposed = true;
                _value?.Dispose();
                _value = null;
            }
        }
    }
}
