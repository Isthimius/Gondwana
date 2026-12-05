using System.Drawing;
using System.Numerics;
using Gondwana.Drawing.Direct;
using Gondwana.Timers;
using SkiaSharp;
using static Gondwana.Tests.Drawing.Direct.TextBlockTestFixture;

namespace Gondwana.Tests.Drawing.Direct;

[Collection("Global engine state")]
public sealed class TextBlockRevealCharacterizationTests
{
    [Fact]
    public void TypewriterWarmsUpThenRaisesCumulativeTextBeforeCompletion()
    {
        using var fixture = new TextBlockTestFixture();
        var text = fixture.Text;
        var events = CaptureEvents(text);
        text.SetText("ABC").StartTypewriter(16f, enablePauses: false);
        fixture.ClearDirtyRegions();
        text.Update(Tick(0));
        Assert.Empty(events);
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
        text.Update(Tick(1));
        Assert.Equal(new[] { "reveal:A" }, events);
        Assert.True(fixture.Layer.RefreshQueue.IsDirty);
        fixture.ClearDirtyRegions();
        text.Update(Tick(1));
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
        text.Update(Tick(2));
        text.Update(Tick(3));
        text.Update(Tick(4));
        Assert.Equal(new[] { "reveal:A", "reveal:AB", "reveal:ABC", "complete:ABC" }, events);
        Assert.Equal(TextBlock.TextRevealMode.None, text.TextRevealModeValue);
    }

    [Fact]
    public void LargeDeltaIsCappedAndBackwardTickUpdatesTheRevealClock()
    {
        using var fixture = new TextBlockTestFixture();
        var text = fixture.Text;
        var events = CaptureEvents(text);
        text.SetText("ABCDEFGHIJ").StartTypewriter(32f, enablePauses: false);
        text.Update(Tick(0));
        text.Update(Tick(1));
        text.Update(Tick(0));
        Assert.Equal(Tick(1), text.LastTick);
        text.Update(Tick(1));
        text.Update(Tick(2));
        Assert.Equal(new[] { "reveal:AB", "reveal:ABCDE" }, events);
        text.Update(100 * HighResTimer.TicksPerSecond);
        Assert.Equal("reveal:ABCDEFGH", events[^1]);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    public void NonpositiveRatesStayActiveUntilExplicitlyStopped(float rate)
    {
        using var fixture = new TextBlockTestFixture();
        var text = fixture.Text;
        var events = CaptureEvents(text);
        text.SetText("A").StartTypewriter(rate);
        text.Update(Tick(0));
        text.Update(Tick(1));
        Assert.Equal(0f, text.TextRevealRate);
        Assert.Equal(TextBlock.TextRevealMode.CharactersPerSecond, text.TextRevealModeValue);
        Assert.Empty(events);
        Assert.Same(text, text.RevealStop());
        Assert.Equal(new[] { "reveal:A", "complete:A" }, events);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void CharacterCapCompletesWithFullTextAndReturnsToFullRendering(int cap)
    {
        using var fixture = new TextBlockTestFixture();
        var text = fixture.Text;
        text.SetText("ABCD");
        var fullPixels = fixture.Render();
        var events = CaptureEvents(text);
        text.StartTypewriter(32f, maxChars: cap, enablePauses: false);
        text.Update(Tick(0));
        Assert.Empty(events);
        text.Update(Tick(1));
        Assert.Equal(cap == 0 ? new[] { "complete:ABCD" } : new[] { "reveal:AB", "complete:ABCD" }, events);
        Assert.Equal(TextBlock.TextRevealMode.None, text.TextRevealModeValue);
        Assert.Equal(fullPixels, fixture.Render());
    }

    [Theory]
    [InlineData('.', 2)]
    [InlineData('!', 2)]
    [InlineData('?', 2)]
    [InlineData(',', 1)]
    [InlineData(';', 1)]
    [InlineData(':', 1)]
    [InlineData('X', 0)]
    public void PunctuationDelaysLaterCharacters(char punctuation, int pausedFrames)
    {
        using var fixture = new TextBlockTestFixture();
        var text = fixture.Text;
        string content = "A" + punctuation + "B";
        var events = CaptureEvents(text);
        text.SetText(content).StartTypewriter(16f, longPauseSec: 0.125f, shortPauseSec: 0.0625f);
        text.Update(Tick(0));
        text.Update(Tick(1));
        text.Update(Tick(2));

        for (int frame = 3; frame < 3 + pausedFrames; frame++)
            text.Update(Tick(frame));

        Assert.Equal(new[] { "reveal:A", "reveal:A" + punctuation }, events);
        text.Update(Tick(3 + pausedFrames));
        Assert.Equal("reveal:" + content, events[^2]);
        Assert.Equal("complete:" + content, events[^1]);
    }

    [Fact]
    public void WordRevealIncludesLeadingAndTrailingWhitespaceAndUsesTheFinalCharacterForPauses()
    {
        using var fixture = new TextBlockTestFixture();
        var text = fixture.Text;
        var events = CaptureEvents(text);
        text.SetText("  one,\t two!\nlast").StartWordReveal(16f, longPauseSec: 1f, shortPauseSec: 1f);
        text.Update(Tick(0));
        text.Update(Tick(1));
        text.Update(Tick(2));
        text.Update(Tick(3));
        Assert.Equal(new[]
        {
            "reveal:  one,\t ",
            "reveal:  one,\t two!\n",
            "reveal:  one,\t two!\nlast",
            "complete:  one,\t two!\nlast"
        }, events);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EmptyTextCompletesOnlyAfterAProgressingUpdate(bool words)
    {
        using var fixture = new TextBlockTestFixture();
        var events = CaptureEvents(fixture.Text);

        if (words)
            fixture.Text.StartWordReveal(16f);
        else
            fixture.Text.StartTypewriter(16f);

        fixture.Text.Update(Tick(0));
        Assert.Empty(events);
        fixture.Text.Update(Tick(1));
        Assert.Equal(new[] { "complete:" }, events);
    }

    [Fact]
    public void ManualCountClampsAndStopRaisesEventsEvenWhenAlreadyStopped()
    {
        using var fixture = new TextBlockTestFixture();
        var text = fixture.Text;
        text.SetText("ABC");
        var fullPixels = fixture.Render();
        var events = CaptureEvents(text);
        Assert.Same(text, text.RevealSetCount(-1));
        Assert.DoesNotContain(fixture.Render(), pixel => pixel.Alpha > 0);
        text.RevealSetCount(999);
        Assert.Equal(fullPixels, fixture.Render());
        Assert.Empty(events);
        text.RevealStop();
        text.RevealStop();
        Assert.Equal(new[] { "reveal:ABC", "complete:ABC", "reveal:ABC", "complete:ABC" }, events);
    }

    [Fact]
    public void ReplacingTypewriterTextKeepsProgressButWarmsUpAndResetsTheTarget()
    {
        using var fixture = new TextBlockTestFixture();
        var text = fixture.Text;
        var events = CaptureEvents(text);
        text.SetText("ABCDE").StartTypewriter(16f, maxChars: 2, enablePauses: false);
        text.Update(Tick(0));
        text.Update(Tick(1));
        text.SetText("XYZ");
        text.Update(Tick(2));
        Assert.Equal(new[] { "reveal:A" }, events);
        text.Update(Tick(3));
        text.Update(Tick(4));
        Assert.Equal(new[] { "reveal:A", "reveal:XY", "reveal:XYZ", "complete:XYZ" }, events);
    }

    [Fact]
    public void RevealCallbackCanRestartAnimationBeforeCompletionIsChecked()
    {
        using var fixture = new TextBlockTestFixture();
        var text = fixture.Text;
        var events = CaptureEvents(text);
        text.SetText("A").StartTypewriter(16f, enablePauses: false);
        text.TextRevealed += value =>
        {
            if (value == "A")
                text.SetText("BC").StartTypewriter(16f, enablePauses: false);
        };
        text.Update(Tick(0));
        text.Update(Tick(1));
        text.Update(Tick(2));
        text.Update(Tick(3));
        text.Update(Tick(4));
        Assert.Equal(new[] { "reveal:A", "reveal:B", "reveal:BC", "complete:BC" }, events);
    }

    [Fact]
    public void ThrowingRevealCallbackDelaysCompletionAndBaseTickCommit()
    {
        using var fixture = new TextBlockTestFixture();
        var text = fixture.Text;
        var events = CaptureEvents(text);
        text.SetText("A").StartTypewriter(16f, enablePauses: false);
        text.TextRevealed += _ => throw new InvalidOperationException("callback");
        text.Update(Tick(0));
        Assert.Throws<InvalidOperationException>(() => text.Update(Tick(1)));
        Assert.Equal(Tick(0), text.LastTick);
        Assert.Equal(TextBlock.TextRevealMode.CharactersPerSecond, text.TextRevealModeValue);
        text.Update(Tick(2));
        Assert.Equal(new[] { "reveal:A", "complete:A" }, events);
    }

    [Fact]
    public void DisposingInRevealCallbackClearsCompletionSubscribers()
    {
        using var fixture = new TextBlockTestFixture();
        var text = fixture.Text;
        var events = CaptureEvents(text);
        text.SetText("A").StartTypewriter(16f, enablePauses: false);
        text.TextRevealed += _ => text.Dispose();
        text.Update(Tick(0));
        text.Update(Tick(1));
        Assert.Equal(new[] { "reveal:A" }, events);
        Assert.DoesNotContain(text, DirectDrawingManager.Instance.GetDrawingsForLayer(fixture.Layer));
    }

    [Fact]
    public void UpdatePreservesPulseRevealMovementFadeAndGeometricRevealOrdering()
    {
        using var fixture = new TextBlockTestFixture();
        var text = fixture.Text;
        var events = new List<string>();
        text.SetText("A").StartTypewriter(16f, enablePauses: false);
        text.Update(Tick(0));
        text.PulseColor(Color.Red, Color.Red, 1f);
        text.Movement.SetVelocity(new Vector2(16f, 0f));
        text.FadeTo(0.5f, 0.0625f).SetReveal(0f).RevealTo(1f, 1f, value =>
        {
            events.Add("geometric");
            return value;
        });
        text.TextRevealed += _ =>
        {
            events.Add("text");
            Assert.Equal(SKColors.Red, text.ResolvedForeColor);
            Assert.Equal(4, text.WorldBounds.X);
            Assert.Equal(1f, text.Opacity);
            Assert.Equal(Tick(0), text.LastTick);
        };
        text.TextRevealComplete += _ => events.Add("complete");
        text.FadeToCompleted += (_, _) =>
        {
            events.Add("fade");
            Assert.Equal(5, text.WorldBounds.X);
            Assert.Equal(0.5f, text.Opacity);
            Assert.Equal(Tick(0), text.LastTick);
        };
        text.Update(Tick(1));
        Assert.Equal(new[] { "text", "complete", "fade", "geometric" }, events);
        Assert.Equal(Tick(1), text.LastTick);
    }

    [Fact]
    public void ReplacingWordRevealTextRebuildsBoundariesAndCompletesSafely()
    {
        using var fixture = new TextBlockTestFixture();
        var text = fixture.Text;
        var events = CaptureEvents(text);
        text.SetText("one two").StartWordReveal(16f, enablePauses: false);
        text.Update(Tick(0));
        text.Update(Tick(1));
        text.SetText("x");
        text.Update(Tick(2));
        text.Update(Tick(3));
        Assert.Equal(new[] { "reveal:one ", "complete:x" }, events);
        Assert.Equal(TextBlock.TextRevealMode.None, text.TextRevealModeValue);
    }

    private static List<string> CaptureEvents(TextBlock text)
    {
        var events = new List<string>();
        text.TextRevealed += value => events.Add("reveal:" + value);
        text.TextRevealComplete += value => events.Add("complete:" + value);
        return events;
    }
}
