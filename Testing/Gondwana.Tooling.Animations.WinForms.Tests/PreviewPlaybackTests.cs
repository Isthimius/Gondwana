using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Animation.GANI;

namespace Gondwana.Tooling.Studio.Animations.WinForms.Tests;

public sealed partial class AnimationEditorTests
{
    [Theory]
    [InlineData(CycleType.Simple, new[] { 0, 1, 2, 2, 2 })]
    [InlineData(CycleType.Repeating, new[] { 0, 1, 2, 0, 1 })]
    [InlineData(CycleType.PingPong, new[] { 0, 1, 2, 1, 0 })]
    public void SharedPreviewPlaybackPreservesCycleTraversal(CycleType type, int[] expected) => RunSta(() =>
    {
        using var playback = new AnimationPreviewPlayback();
        playback.Configure(new AnimationDefinition
        {
            Key = "walk",
            CycleType = type,
            ThrottleTime = 0.1,
            Frames = [new(), new(), new()]
        });

        foreach (int frame in expected)
        {
            Assert.Equal(frame, playback.CurrentFrameIndex);
            Assert.False(playback.IsPlaying);
            playback.Step();
        }

        playback.Restart();
        Assert.Equal(0, playback.CurrentFrameIndex);
        Assert.False(playback.IsPlaying);
        playback.Step();
        Assert.Equal(1, playback.CurrentFrameIndex);
    });

    [Fact]
    public void SharedPreviewPlaybackEndsHidesAndRestartsWithoutChangingDefinition() => RunSta(() =>
    {
        var definition = new AnimationDefinition
        {
            Key = "flash",
            CycleType = CycleType.Simple,
            ThrottleTime = 0.1,
            HideTileOnCycleEnd = true,
            Frames = [new(), new()]
        };
        using var playback = new AnimationPreviewPlayback();
        playback.Configure(definition);
        playback.Play();
        Assert.True(playback.IsPlaying);
        Assert.True(playback.Advance());
        Assert.False(playback.Advance());
        Assert.False(playback.IsPlaying);
        Assert.True(playback.IsHiddenAtEnd);
        Assert.Equal(1, playback.CurrentFrameIndex);
        playback.Restart();
        Assert.Equal(0, playback.CurrentFrameIndex);
        Assert.False(playback.IsHiddenAtEnd);
        Assert.False(playback.IsPlaying);
        Assert.Equal(2, definition.Frames.Count);
        Assert.True(definition.HideTileOnCycleEnd);

        playback.Configure(new AnimationDefinition { Key = "idle", Frames = [new()] });
        Assert.Equal(0, playback.CurrentFrameIndex);
        Assert.False(playback.IsPlaying);
    });

    [Fact]
    public void SharedPreviewPlaybackRejectsInvalidFrameTimingAndDisposesAnActiveTimer() => RunSta(() =>
    {
        using var playback = new AnimationPreviewPlayback();
        playback.Configure(new AnimationDefinition
        {
            Key = "invalid",
            ThrottleTime = 0.1,
            Frames = [new() { DurationSeconds = 0 }]
        });
        playback.Play();
        Assert.False(playback.IsPlaying);
        playback.Configure(new AnimationDefinition
        {
            Key = "valid",
            ThrottleTime = 0.1,
            Frames = [new()]
        });
        playback.Play();
        Assert.True(playback.IsPlaying);
        playback.Dispose();
        Assert.False(playback.IsPlaying);
    });
}
