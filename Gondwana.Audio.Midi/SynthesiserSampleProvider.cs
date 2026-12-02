using MeltySynth;
using NAudio.Wave;

namespace Gondwana.Audio.Midi;

/// <summary>Renders a finite MIDI timeline to interleaved stereo samples, with optional looping and seeking.</summary>
public class SynthesizerSampleProvider : ISampleProvider
{
    private readonly object _gate = new();
    private readonly MidiFileSequencer _sequencer;
    private readonly Synthesizer _synthesizer;
    private readonly MeltySynth.MidiFile _midiFile;
    private readonly bool _loop;
    private readonly long _lengthFrames;
    private readonly float[] _left = new float[8192];
    private readonly float[] _right = new float[8192];
    private long _positionFrames;

    /// <summary>Wraps a sequencer that has already started the supplied MIDI file at its beginning.</summary>
    /// <param name="sequencer">The sequencer controlling MIDI event timing.</param>
    /// <param name="synth">The synthesizer used by the sequencer.</param>
    /// <param name="midiFile">The MIDI timeline to render.</param>
    /// <param name="loop">Whether to restart at the end of the authored timeline.</param>
    public SynthesizerSampleProvider(
        MidiFileSequencer sequencer,
        Synthesizer synth,
        MeltySynth.MidiFile midiFile,
        bool loop)
    {
        _sequencer = sequencer;
        _synthesizer = synth;
        _midiFile = midiFile;
        _loop = loop;
        _lengthFrames = (long)(midiFile.Length.TotalSeconds * synth.SampleRate);
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(synth.SampleRate, 2);
    }

    /// <summary>Gets the synthesizer's sample rate as stereo IEEE float audio.</summary>
    public WaveFormat WaveFormat { get; }

    /// <summary>Reads complete stereo frames; returns zero at EOF, including on subsequent reads.</summary>
    /// <param name="buffer">Destination for interleaved stereo samples.</param>
    /// <param name="offset">First destination sample.</param>
    /// <param name="count">Maximum individual samples, rounded down to complete frames.</param>
    /// <returns>The number of individual samples written.</returns>
    /// <remarks>Silence is music data, not an end marker. Leading and internal rests are preserved.</remarks>
    public int Read(float[] buffer, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        _ = buffer.AsSpan(offset, count);

        lock (_gate)
        {
            int framesRequested = count / 2;
            int framesRendered = 0;

            while (framesRendered < framesRequested && _lengthFrames > 0)
            {
                if (_positionFrames >= _lengthFrames)
                {
                    if (!_loop)
                        break;

                    Restart();
                }

                int renderCount = (int)Math.Min(Math.Min(framesRequested - framesRendered, _left.Length), _lengthFrames - _positionFrames);
                Render(renderCount);

                for (int i = 0; i < renderCount; i++)
                {
                    buffer[offset++] = _left[i];
                    buffer[offset++] = _right[i];
                }

                framesRendered += renderCount;
            }

            return framesRendered * 2;
        }
    }

    /// <summary>Seeks within the timeline, retaining synthesizer state for forward seeks.</summary>
    /// <param name="time">Target time, clamped to the authored duration.</param>
    /// <remarks>
    /// MeltySynth must render intervening samples to reconstruct instrument state. Backward seeks
    /// restart the sequencer; forward seeks render only the remaining distance. Hosts should seek
    /// on a worker thread. Reads and seeks are serialized to protect the synthesizer.
    /// </remarks>
    public void Seek(TimeSpan time)
    {
        long target = (long)(Math.Clamp(time.TotalSeconds, 0, _midiFile.Length.TotalSeconds) * _synthesizer.SampleRate);

        lock (_gate)
        {
            if (target < _positionFrames)
                Restart();

            while (_positionFrames < target)
                Render((int)Math.Min(target - _positionFrames, _left.Length));
        }
    }

    private void Render(int frames)
    {
        _sequencer.Render(_left.AsSpan(0, frames), _right.AsSpan(0, frames));
        _positionFrames += frames;
    }

    private void Restart()
    {
        _sequencer.Play(_midiFile, loop: false);
        _positionFrames = 0;
    }
}
