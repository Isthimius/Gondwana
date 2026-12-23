using System.Runtime.InteropServices;
using Gondwana.Audio;
using NAudio.Wave;
using static SDL2.SDL;

namespace Gondwana.Games.MazeChase;

/// <summary>Mixes the packed WAV effects on one SDL output shared by all voices.</summary>
internal sealed class SdlAudio : IAudioBackend, IDisposable
{
    private const int Rate = 44100;
    private readonly SDL_AudioCallback _callback;
    private readonly List<Voice> _voices = [];
    private readonly Lock _gate = new();
    private readonly float[] _mix = new float[2048];
    private bool _disposed;

    public string Name => "SDL stereo";

    internal static SdlAudio? TryConfigure(Engine engine)
    {
        SdlAudio backend;

        try
        {
            backend = new SdlAudio();
        }
        catch (Exception error) when (error is InvalidOperationException or DllNotFoundException or EntryPointNotFoundException)
        {
            System.Diagnostics.Trace.TraceWarning("SDL audio unavailable: {0}", error.Message);
            return null;
        }

        try
        {
            engine.Managers.AudioResources.ConfigureBackend(backend);
            return backend;
        }
        catch
        {
            backend.Dispose();
            throw;
        }
    }

    private SdlAudio()
    {
        if (SDL_InitSubSystem(SDL_INIT_AUDIO) < 0)
            throw new InvalidOperationException(SDL_GetError());

        _callback = Fill;
        var spec = new SDL_AudioSpec
        {
            freq = Rate,
            format = AUDIO_F32SYS,
            channels = 2,
            samples = 512,
            callback = _callback
        };

        // This binding marshals a null device name as a string. Use SDL's default
        // output entry point and request conversion to our fixed mixer format.
        if (SDL_OpenAudio(ref spec, IntPtr.Zero) < 0)
        {
            string message = SDL_GetError();
            SDL_QuitSubSystem(SDL_INIT_AUDIO);
            throw new InvalidOperationException(message);
        }

        SDL_PauseAudio(0);
    }

    public IAudioPlaybackHandle CreateFromBytes(string key, byte[] data, string fileNameOrExtension,
        float volume, float pan, float playbackSpeed)
    {
        using var bytes = new MemoryStream(data, writable: false);
        using var wave = new WaveFileReader(bytes);
        var provider = wave.ToSampleProvider();
        int channels = provider.WaveFormat.Channels;

        if (channels is not (1 or 2))
            throw new InvalidDataException($"Use a mono or stereo WAV for {key}.");

        float[] samples = new float[checked((int)wave.SampleCount * channels)];
        int offset = 0;

        while (offset < samples.Length)
        {
            int read = provider.Read(samples, offset, samples.Length - offset);

            if (read == 0)
                throw new InvalidDataException($"Incomplete WAV for {key}.");

            offset += read;
        }

        var voice = new Voice(this, samples, channels, wave.WaveFormat.SampleRate)
        {
            Volume = volume,
            Pan = pan,
            PlaybackSpeed = playbackSpeed
        };

        lock (_gate)
            _voices.Add(voice);

        return voice;
    }

    public IAudioPlaybackHandle CreateFromUri(string key, string uri, float volume, float pan, float playbackSpeed) =>
        throw new NotSupportedException("Maze Chase reads audio from its packed archive.");

    private void Fill(IntPtr userData, IntPtr destination, int length)
    {
        for (int offset = 0; offset < length;)
        {
            int count = Math.Min(_mix.Length, (length - offset) / sizeof(float));
            Array.Clear(_mix, 0, count);

            lock (_gate)
            {
                foreach (var voice in _voices)
                    voice.Mix(_mix, count);
            }

            for (int i = 0; i < count; i++)
                _mix[i] = Math.Clamp(_mix[i], -1, 1);

            Marshal.Copy(_mix, 0, destination + offset, count);
            offset += count * sizeof(float);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        SDL_CloseAudio();
        SDL_QuitSubSystem(SDL_INIT_AUDIO);
        GC.KeepAlive(_callback);
    }

    private sealed class Voice(SdlAudio owner, float[] samples, int channels, int rate) : IAudioPlaybackHandle
    {
        private double _position;
        public AudioPlaybackState State { get; private set; }
        public event EventHandler? PlaybackCompleted;
        public TimeSpan CurrentTime => TimeSpan.FromSeconds(_position / rate);
        public TimeSpan Duration => TimeSpan.FromSeconds((double)samples.Length / channels / rate);
        public bool IsLooping { get; set; }
        public float Volume { get; set; }
        public float Pan { get; set; }
        public float PlaybackSpeed { get; set; }
        public string? TemporaryFilePath => null;

        public void Play(bool fromStart = true)
        {
            lock (owner._gate)
            {
                if (fromStart)
                    _position = 0;

                State = AudioPlaybackState.Playing;
            }
        }

        public void Pause()
        {
            lock (owner._gate)
                State = AudioPlaybackState.Paused;
        }

        public void Resume() => Play(false);

        public void Stop()
        {
            lock (owner._gate)
            {
                _position = 0;
                State = AudioPlaybackState.Stopped;
            }
        }

        public void Seek(TimeSpan position)
        {
            lock (owner._gate)
                _position = Math.Clamp(position.TotalSeconds, 0, Duration.TotalSeconds) * rate;
        }

        internal void Mix(float[] buffer, int count)
        {
            if (State != AudioPlaybackState.Playing || samples.Length == 0)
                return;

            float left = Volume * Math.Min(1, 1 - Pan);
            float right = Volume * Math.Min(1, 1 + Pan);

            for (int i = 0; i < count; i += 2)
            {
                if (_position >= samples.Length / channels)
                {
                    _position = 0;

                    if (!IsLooping)
                    {
                        State = AudioPlaybackState.Stopped;
                        ThreadPool.QueueUserWorkItem(_ => PlaybackCompleted?.Invoke(this, EventArgs.Empty));
                        return;
                    }
                }

                int index = (int)_position * channels;
                buffer[i] += samples[index] * left;
                buffer[i + 1] += samples[index + channels - 1] * right;
                _position += (double)rate / Rate * PlaybackSpeed;
            }
        }

        public void Dispose()
        {
            lock (owner._gate)
                owner._voices.Remove(this);
        }
    }
}
