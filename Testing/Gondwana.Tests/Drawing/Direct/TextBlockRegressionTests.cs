using System.Drawing;
using Gondwana.Drawing.Direct;
using SkiaSharp;
using static Gondwana.Tests.Drawing.Direct.TextBlockTestFixture;

namespace Gondwana.Tests.Drawing.Direct;

[Collection("Global engine state")]
public sealed class TextBlockRegressionTests
{
    [Theory]
    [InlineData("x", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("   \t\n", null)]
    [InlineData("abcdefgh ij", "abcdefgh ")]
    [InlineData("a b c d", "a b c ")]
    [InlineData("  xy z", "  xy ")]
    public void WordReplacementKeepsCharacterProgressAndContinuesAtNewBoundaries(string? replacement, string? nextReveal)
    {
        using var fixture = new TextBlockTestFixture();
        using var reference = new TextBlockTestFixture();
        var text = fixture.Text;
        var events = new List<string>();
        text.TextRevealed += value => events.Add("reveal:" + value);
        text.TextRevealComplete += value => events.Add("complete:" + value);
        text.SetText("one two").StartWordReveal(16f, enablePauses: false, longPauseSec: 0.125f, shortPauseSec: 0.0625f);
        text.Update(Tick(0));
        text.Update(Tick(1));
        Assert.Equal(new[] { "reveal:one " }, events);
        events.Clear();
        fixture.ClearDirtyRegions();
        text.SetText(replacement!);
        Assert.True(fixture.Layer.RefreshQueue.IsDirty);
        Assert.Empty(events);
        reference.Text.SetText(replacement!).RevealSetCount(4);
        Assert.Equal(reference.Render(), fixture.Render());
        Assert.Equal(16f, text.TextRevealRate);
        Assert.False(text.PuctuationPauseEnabled);
        Assert.Equal(0.125f, text.PunctuationPauseLongSec);
        Assert.Equal(0.0625f, text.PunctuationPauseShortSec);
        text.Update(Tick(2));
        Assert.Empty(events);
        text.Update(Tick(3));
        Assert.Equal(nextReveal is null ? "complete:" + replacement : "reveal:" + nextReveal, events[0]);

        for (int frame = 4; frame < 12; frame++)
            text.Update(Tick(frame));

        Assert.Equal(TextBlock.TextRevealMode.None, text.TextRevealModeValue);
        Assert.Equal("complete:" + replacement, events[^1]);
        Assert.Single(events, value => value.StartsWith("complete:"));
    }

    [Theory]
    [InlineData("x")]
    [InlineData("abcdefgh ij")]
    public void ReplacementInWordCallbackWarmsUpBeforeCompletingNewText(string replacement)
    {
        using var fixture = new TextBlockTestFixture();
        var text = fixture.Text;
        var events = new List<string>();
        text.SetText("one two").StartWordReveal(16f);
        text.TextRevealed += value =>
        {
            events.Add("reveal:" + value);

            if (value == "one ")
                text.SetText(replacement);
        };
        text.TextRevealComplete += value => events.Add("complete:" + value);
        text.Update(Tick(0));
        text.Update(Tick(1));
        text.Update(Tick(2));
        Assert.Equal(new[] { "reveal:one " }, events);

        for (int frame = 3; frame < 8; frame++)
            text.Update(Tick(frame));

        Assert.Equal("complete:" + replacement, events[^1]);
        Assert.Single(events, value => value.StartsWith("complete:"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WordCallbackCanSwitchToTypewriterOrStopWithoutStaleCompletion(bool stop)
    {
        using var fixture = new TextBlockTestFixture();
        var text = fixture.Text;
        var completions = new List<string>();
        text.SetText("one two").StartWordReveal(16f);
        text.TextRevealed += value =>
        {
            if (value != "one ")
                return;

            if (stop)
                text.RevealStop();
            else
                text.SetText("AB").StartTypewriter(16f, enablePauses: false);
        };
        text.TextRevealComplete += completions.Add;

        for (int frame = 0; frame < 6; frame++)
            text.Update(Tick(frame));

        Assert.Equal(new[] { stop ? "one two" : "AB" }, completions);
    }

    [Theory]
    [InlineData(DirectDrawingMode.SceneLayer, false)]
    [InlineData(DirectDrawingMode.SceneLayer, true)]
    [InlineData(DirectDrawingMode.View, false)]
    [InlineData(DirectDrawingMode.View, true)]
    public void ZoomTransitionsAndMeasurementPreserveWrappingAndPixels(DirectDrawingMode mode, bool recorded)
    {
        using var fixture = new TextBlockTestFixture(mode);
        fixture.Text.SetSize(new Size(65, 100)).SetText("Alpha beta gamma delta");
        var native = fixture.Render(recorded: recorded);
        var lines = fixture.Text.Lines.ToArray();
        float lineHeight = fixture.Text.LineHeight;
        fixture.Render(zoom: 2f, recorded: recorded);
        fixture.Render(zoom: 0.75f, recorded: recorded);
        Assert.Equal(native, fixture.Render(recorded: recorded));
        Assert.Equal(lines, fixture.Text.Lines);
        Assert.Equal(lineHeight, fixture.Text.LineHeight);
        fixture.Text.MeasureMaximumVerticalScrollOffsetPx();
        fixture.Render(zoom: 2f, recorded: recorded);
        Assert.Equal(native, fixture.Render(recorded: recorded));
    }

    [Theory]
    [InlineData(1f, 10f)]
    [InlineData(2f, 10f)]
    [InlineData(0.75f, 10.5f)]
    public void MinimumShrinkSizeControlsMetricsAndPixelsOnEveryDraw(float zoom, float minimum)
    {
        using var fixture = new TextBlockTestFixture();
        using var reference = new TextBlockTestFixture();
        var size = new Size(100, 8);
        fixture.Text.SetSize(size).SetText("W").SetFont(SKTypeface.Default, 20f, minimum);
        reference.Text.SetSize(size).SetText("W").SetFont(SKTypeface.Default, minimum);
        var expected = reference.Render(zoom);
        Assert.Contains(expected, pixel => pixel.Alpha > 0);
        Assert.Equal(expected, fixture.Render(zoom));
        Assert.Equal(reference.Text.LineHeight, fixture.Text.LineHeight);
        Assert.Equal(expected, fixture.Render(zoom));
        fixture.Text.MeasureMaximumVerticalScrollOffsetPx();
        Assert.Equal(expected, fixture.Render(zoom, recorded: true));
        Assert.Equal(20f, fixture.Text.FontSize);
    }

    [Fact]
    public void ShrinkingToFitAboveMinimumKeepsPaintAndMetricsStableOnRepeatedDraws()
    {
        using var fixture = new TextBlockTestFixture();
        fixture.Text.SetSize(new Size(100, 20)).SetText("W").SetFont(SKTypeface.Default, 20f, 10f);
        var first = fixture.Render();
        float lineHeight = fixture.Text.LineHeight;
        Assert.InRange(lineHeight, 15f, 20f);
        Assert.Equal(first, fixture.Render());
        Assert.Equal(lineHeight, fixture.Text.LineHeight);
        fixture.Text.MeasureMaximumVerticalScrollOffsetPx();
        Assert.Equal(first, fixture.Render());
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(2f)]
    [InlineData(0.75f)]
    public void UnchangedShrunkDrawReusesLayoutAndRestoresTheFinalPaintSize(float zoom)
    {
        using var fixture = new TextBlockTestFixture();
        fixture.Text.SetSize(new Size(100, 8)).SetText("W\nW").SetFont(SKTypeface.Default, 20f, 10f);
        var expected = fixture.Render(zoom);
        using var lines = fixture.Text.Lines.GetEnumerator();
        Assert.True(lines.MoveNext());
        Assert.Equal(expected, fixture.Render(zoom, recorded: true));
        // A rebuild would mutate the live line collection and invalidate this enumerator.
        Assert.True(lines.MoveNext());
        Assert.Equal("W", lines.Current);
    }

    [Theory]
    [InlineData("height")]
    [InlineData("maximum lines")]
    [InlineData("padding")]
    public void ShrinkCacheInvalidatesWhenAvailableHeightOrMaximumLinesChange(string change)
    {
        using var fixture = new TextBlockTestFixture();
        using var reference = new TextBlockTestFixture();
        fixture.Text.SetSize(new Size(100, 30)).SetText("W\nW").SetFont(SKTypeface.Default, 20f, 10f);
        reference.Text.SetSize(new Size(100, 30)).SetText("W\nW").SetFont(SKTypeface.Default, 20f, 10f);
        fixture.Render();

        if (change == "height")
        {
            fixture.Text.WorldBounds = new Rectangle(4, 4, 100, 100);
            reference.Text.WorldBounds = fixture.Text.WorldBounds;
        }
        else if (change == "maximum lines")
        {
            fixture.Text.SetMaxLines(1);
            reference.Text.SetMaxLines(1);
        }
        else
        {
            fixture.Text.VerticalPadding = 8f;
            reference.Text.VerticalPadding = 8f;
        }

        Assert.Equal(reference.Render(), fixture.Render());
        Assert.Equal(reference.Text.LineHeight, fixture.Text.LineHeight);
    }

    [Theory]
    [InlineData(DirectDrawingMode.SceneLayer)]
    [InlineData(DirectDrawingMode.View)]
    public void LayoutCacheTracksAvailableWidthAndLineSpacing(DirectDrawingMode mode)
    {
        using var fixture = new TextBlockTestFixture(mode);
        using var reference = new TextBlockTestFixture(mode);
        fixture.Text.SetText("Alpha beta gamma delta");
        fixture.Render(zoom: 2f);

        if (mode == DirectDrawingMode.SceneLayer)
            fixture.Text.WorldBounds = new Rectangle(4, 4, 65, 100);
        else
            fixture.Text.ScreenBounds = new Rectangle(4, 4, 65, 100);

        fixture.Text.HorizontalPadding = 3f;
        fixture.Text.LineSpacingMultiplier = 1.5f;
        reference.Text.SetSize(new Size(65, 100)).SetText("Alpha beta gamma delta").SetPadding(3f, 0f);
        reference.Text.LineSpacingMultiplier = 1.5f;
        Assert.Equal(reference.Render(zoom: 2f), fixture.Render(zoom: 2f));
        Assert.Equal(reference.Text.Lines, fixture.Text.Lines);
        fixture.Text.LineSpacingMultiplier = 1f;
        reference.Text.LineSpacingMultiplier = 1f;
        Assert.Equal(reference.Render(zoom: 2f), fixture.Render(zoom: 2f));
    }

    [Theory]
    [InlineData("WW WW", 3, "WW")]
    [InlineData("WW WW", 4, "WW\nW")]
    [InlineData("WW\nWW", 3, "WW")]
    [InlineData("WW\r\nWW", 3, "WW")]
    [InlineData("WW\r\nWW", 4, "WW")]
    [InlineData("WW\r\nWW", 5, "WW\nW")]
    [InlineData("WW\n\nWW", 5, "WW\n\nW")]
    [InlineData("  WW WW", 2, "")]
    [InlineData("  WW WW", 5, "WW")]
    [InlineData("WW   WW", 5, "WW")]
    [InlineData("WW   WW", 6, "WW\nW")]
    [InlineData("WWWWW", 3, "WW\nW")]
    public void RevealUsesRawOffsetsAcrossWhitespaceAndHardWraps(string content, int count, string expectedText)
    {
        using var fixture = new TextBlockTestFixture();
        using var reference = new TextBlockTestFixture();
        using var paint = new SKPaint { Typeface = SKTypeface.Default, TextSize = 16f };
        var size = new Size((int)MathF.Ceiling(paint.MeasureText("WW")) + 1, 100);
        fixture.Text.SetSize(size).SetText(content).RevealSetCount(count);
        reference.Text.SetSize(size).SetText(expectedText).EnableWrapping(false);
        var expected = reference.Render();
        Assert.Equal(expected, fixture.Render());
        Assert.Equal(expected, fixture.Render(recorded: true));
    }

    [Fact]
    public void TypewriterEventsAndPixelsUseTheSameRawCountAcrossCrLf()
    {
        using var fixture = new TextBlockTestFixture();
        using var reference = new TextBlockTestFixture();
        var revealed = new List<string>();
        fixture.Text.SetText("A\r\nB").EnableWrapping(false).StartTypewriter(16f, enablePauses: false);
        fixture.Text.TextRevealed += revealed.Add;
        fixture.Text.Update(Tick(0));
        fixture.Text.Update(Tick(1));
        fixture.Text.Update(Tick(2));
        fixture.Text.Update(Tick(3));
        reference.Text.SetText("A");
        Assert.Equal(new[] { "A", "A\r", "A\r\n" }, revealed);
        Assert.Equal(reference.Render(), fixture.Render());
        fixture.Text.Update(Tick(4));
        reference.Text.SetText("A\nB");
        Assert.Equal(reference.Render(), fixture.Render());
    }
}
