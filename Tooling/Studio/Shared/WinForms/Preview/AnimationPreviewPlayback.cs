using System.Diagnostics;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;

namespace Gondwana.Tooling.Studio.Animations.WinForms;

/// <summary>Shared, Engine-free playback for definition previews with independently rendered artwork.</summary>
internal sealed class AnimationPreviewPlayback : IDisposable
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 10 };
    private readonly Stopwatch _clock = new();
    private AnimationDefinition? _definition;
    private int _index;
    private int _direction = 1;
    private double _lastAdvanceSeconds;

    internal bool IsPlaying => _timer.Enabled;
    internal int CurrentFrameIndex => _index;
    internal bool IsHiddenAtEnd { get; private set; }
    internal event EventHandler? CurrentFrameChanged;
    internal event EventHandler? PlaybackChanged;
    internal event EventHandler? Completed;

    internal AnimationPreviewPlayback()
    {
        _timer.Tick += (_, _) => Tick();
    }

    internal void Configure(AnimationDefinition definition)
    {
        _definition = definition;
        IsHiddenAtEnd = false;
        ClampFrameIndex();
    }

    internal void ClampFrameIndex()
    {
        if (_definition is { } definition && _index >= definition.Frames.Count)
            _index = Math.Max(0, definition.Frames.Count - 1);
    }

    internal void ClearEndState() => IsHiddenAtEnd = false;

    internal void Play()
    {
        CurrentFrameChanged?.Invoke(this, EventArgs.Empty);

        if (_definition is null || _definition.Frames.Count == 0 ||
            EffectiveDuration <= 0 || !double.IsFinite(EffectiveDuration))
        {
            Pause();
            return;
        }

        IsHiddenAtEnd = false;
        _clock.Restart();
        _lastAdvanceSeconds = 0;
        bool wasPlaying = IsPlaying;
        _timer.Start();

        if (!wasPlaying)
            PlaybackChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void Pause()
    {
        bool wasPlaying = IsPlaying;
        _timer.Stop();
        _clock.Stop();

        if (wasPlaying)
            PlaybackChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void Restart()
    {
        _index = 0;
        _direction = 1;
        IsHiddenAtEnd = false;
        _lastAdvanceSeconds = 0;
        CurrentFrameChanged?.Invoke(this, EventArgs.Empty);

        if (IsPlaying)
            _clock.Restart();
    }

    internal void Step()
    {
        Pause();

        if (!Advance())
            CurrentFrameChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Tick()
    {
        if (_definition is null || _definition.Frames.Count == 0)
        {
            Pause();
            return;
        }

        var throttle = EffectiveDuration;

        if (throttle <= 0 || !double.IsFinite(throttle))
        {
            Pause();
            return;
        }

        var elapsed = _clock.Elapsed.TotalSeconds;
        int guard = 0;

        while (elapsed - _lastAdvanceSeconds >= throttle && guard++ < 100)
        {
            _lastAdvanceSeconds += throttle;

            if (!Advance())
                break;

            throttle = EffectiveDuration;

            if (throttle <= 0 || !double.IsFinite(throttle))
            {
                Pause();
                break;
            }
        }
    }

    private double EffectiveDuration => _definition is null || _definition.Frames.Count == 0
        ? 0
        : _definition.Frames[_index].DurationSeconds ?? _definition.ThrottleTime;

    internal bool Advance()
    {
        if (_definition is null || _definition.Frames.Count == 0)
            return false;

        int count = _definition.Frames.Count;

        switch (_definition.CycleType)
        {
            case CycleType.Simple:
                if (_index < count - 1)
                {
                    _index++;
                }
                else
                {
                    IsHiddenAtEnd = _definition.HideTileOnCycleEnd;
                    Pause();
                    Completed?.Invoke(this, EventArgs.Empty);
                    return false;
                }

                break;

            case CycleType.Repeating:
                _index = (_index + 1) % count;
                break;

            case CycleType.PingPong:
                if (count == 1)
                {
                    _index = 0;
                }
                else
                {
                    _index += _direction;

                    if (_index >= count - 1)
                    {
                        _index = count - 1;
                        _direction = -1;
                    }
                    else if (_index <= 0)
                    {
                        _index = 0;
                        _direction = 1;
                    }
                }

                break;

            default:
                Pause();
                return false;
        }

        IsHiddenAtEnd = false;
        CurrentFrameChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void Dispose()
    {
        _timer.Stop();
        _timer.Dispose();
        _clock.Stop();
        _definition = null;
    }
}
