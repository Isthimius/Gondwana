namespace Gondwana.Testing;

internal static class MidiTestData
{
    // Format 0, 480 ticks per beat: a leading rest, two notes separated by a rest, then a final rest.
    internal static byte[] Music =>
    [
        0x4d, 0x54, 0x68, 0x64, 0, 0, 0, 6, 0, 0, 0, 1, 1, 0xe0,
        0x4d, 0x54, 0x72, 0x6b, 0, 0, 0, 25,
        0x83, 0x60, 0x90, 60, 100,
        0x83, 0x60, 0x80, 60, 0,
        0x83, 0x60, 0x90, 64, 100,
        0x83, 0x60, 0x80, 64, 0,
        0x83, 0x60, 0xff, 0x2f, 0
    ];
}
