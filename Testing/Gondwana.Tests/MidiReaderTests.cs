using Gondwana.Audio.Midi;
using Gondwana.Audio.NAudio;
using Gondwana.Testing;
using MeltySynth;
using NAudio.Wave;

namespace Gondwana.Tests;

public sealed class MidiReaderTests
{
    [Fact]
    public void ReaderPreservesRestsAndStopsAtAuthoredDuration()
    {
        using var input = new MemoryStream(MidiTestData.Music);
        using var reader = MidiFileReader.CreateReader(input);
        Assert.Equal(TimeSpan.FromSeconds(2.5), reader.TotalTime);
        var buffer = new byte[reader.Length];
        Assert.Equal(buffer.Length, reader.Read(buffer, 0, buffer.Length));
        Assert.All(buffer.Take(44100 * 8 / 4), value => Assert.Equal(0, value));
        Assert.Contains(buffer.Skip(44100 * 8 / 2).Take(44100 * 8 / 2), value => value != 0);
        Assert.Contains(buffer.Skip(44100 * 8 * 3 / 2).Take(44100 * 8 / 2), value => value != 0);
        Assert.Equal(reader.Length, reader.Position);
        Assert.Equal(0, reader.Read(buffer, 0, buffer.Length));
        Assert.Equal(0, reader.Read(buffer, 0, buffer.Length));
        Assert.True(input.CanRead);
        reader.Position = 0;
        Assert.Equal(800, reader.Read(buffer, 0, 800));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SampleProviderUsesTimelineForEofAndLooping(bool loop)
    {
        var (provider, _) = Provider(loop);
        var samples = new float[44100 * 5 + 100];
        Assert.Equal(loop ? samples.Length : 44100 * 5, provider.Read(samples, 0, samples.Length));
        Assert.Equal(loop ? samples.Length : 0, provider.Read(samples, 0, samples.Length));
    }

    [Fact]
    public void ForwardSeekDoesNotReplayEarlierEventsAndBackwardSeekReconstructsState()
    {
        var (provider, sequencer) = Provider(false);
        int notes = 0;
        sequencer.OnSendMessage = (_, channel, command, data1, data2) =>
        {
            if (command == 0x90)
                notes++;
        };
        provider.Seek(TimeSpan.FromSeconds(.75));
        Assert.Equal(1, notes);
        provider.Seek(TimeSpan.FromSeconds(1.75));
        Assert.Equal(2, notes);
        provider.Seek(TimeSpan.FromSeconds(.75));
        Assert.Equal(3, notes);
        provider.Seek(TimeSpan.MaxValue);
        Assert.Equal(0, provider.Read(new float[100], 0, 100));
        provider.Seek(TimeSpan.MinValue);
        Assert.Equal(100, provider.Read(new float[100], 0, 100));
    }

    [Fact]
    public void SeekingProducesTheSameSamplesAsSequentialRendering()
    {
        using var input = new MemoryStream(MidiTestData.Music);
        using var reader = MidiFileReader.CreateReader(input);
        var reference = new byte[reader.Length];
        Assert.Equal(reference.Length, reader.Read(reference, 0, reference.Length));

        foreach (double seconds in new[] { .75, 1.75, .75, 0 })
        {
            reader.CurrentTime = TimeSpan.FromSeconds(seconds);
            var position = (int)reader.Position;
            var actual = new byte[1024];
            Assert.Equal(actual.Length, reader.Read(actual, 0, actual.Length));
            Assert.Equal(reference.AsSpan(position, actual.Length).ToArray(), actual);
        }
    }

    [Fact]
    public void WaveStreamBoundsAnUnendingProviderAndCommitsOnlySuccessfulSeeks()
    {
        var source = new EndlessProvider();
        using var reader = new WaveProviderToWaveStream(source, 1, _ => throw new InvalidOperationException("seek"));
        var buffer = new byte[reader.Length + 100];
        Assert.Equal(reader.Length, reader.Read(buffer, 0, buffer.Length));
        Assert.Equal(0, reader.Read(buffer, 0, buffer.Length));
        Assert.Throws<InvalidOperationException>(() => reader.Position = 0);
        Assert.Equal(reader.Length, reader.Position);
    }

    [Theory]
    [InlineData(".mid")]
    [InlineData(".MIDI")]
    public void RegistryOpensMidiWithoutTemporaryFiles(string extension)
    {
        MidiFileReader.RegisterDefaultReaders();
        var (reader, temporaryFile) = NAudioReaderRegistry.Open(MidiTestData.Music, extension);

        using (reader)
        {
            Assert.Null(temporaryFile);
            Assert.Equal(TimeSpan.FromSeconds(2.5), reader.TotalTime);
        }
    }

    private static (SynthesizerSampleProvider Provider, MidiFileSequencer Sequencer) Provider(bool loop)
    {
        using var input = new MemoryStream(MidiTestData.Music);
        var midi = new MeltySynth.MidiFile(input);
        var synth = new Synthesizer(MidiFileReader.SoundFont, 44100);
        var sequencer = new MidiFileSequencer(synth);
        sequencer.Play(midi, false);
        var provider = new SynthesizerSampleProvider(
            sequencer,
            synth,
            midi,
            loop);
        return (provider, sequencer);
    }

    private sealed class EndlessProvider : IWaveProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);
        public int Read(byte[] buffer, int offset, int count) => count;
    }
}
