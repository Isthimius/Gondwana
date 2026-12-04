using System.Drawing;
using Gondwana.Drawing.Direct;
using SkiaSharp;

namespace Gondwana.Tests.Drawing.Direct;

[Collection("Global engine state")]
public sealed class TextBlockLayoutCharacterizationTests
{
    [Fact]
    public void LinesAreALiveReadOnlyViewRebuiltLazilyFromExplicitBreaks()
    {
        using var fixture = new TextBlockTestFixture();
        var text = fixture.Text;
        var lines = text.Lines;
        text.SetText("A\r\n\r\nB\n").EnableWrapping(false);
        Assert.Empty(lines);
        fixture.Render();
        Assert.Equal(new[] { "A", "", "B", "" }, lines);
        Assert.Same(lines, text.Lines);
        Assert.Throws<NotSupportedException>(() => ((IList<string>)lines).Add("C"));
        text.SetText(null!);
        Assert.Equal(4, lines.Count);
        fixture.Render();
        Assert.Equal(new[] { "" }, lines);
        Assert.Equal(string.Empty, text.Text);
    }

    [Fact]
    public void WrappingKeepsWordsAndHardBreaksOverlongWords()
    {
        using var fixture = new TextBlockTestFixture();
        var text = fixture.Text;
        text.SetSize(new Size((int)MathF.Ceiling(Measure("WW")) + 1, 100)).SetText("WW WW");
        fixture.Render();
        Assert.Equal(new[] { "WW", "WW" }, text.Lines);
        text.SetText("WWWWW");
        fixture.Render();
        Assert.Equal(new[] { "WW", "WW", "W" }, text.Lines);
        text.EnableWrapping(false);
        fixture.Render();
        Assert.Equal(new[] { "WWWWW" }, text.Lines);
    }

    [Theory]
    [InlineData("WW WW")]
    [InlineData("WW\nWW")]
    public void ManualRevealCountsLaidOutCharactersAcrossLines(string content)
    {
        using var fixture = new TextBlockTestFixture();
        using var reference = new TextBlockTestFixture();
        var size = new Size((int)MathF.Ceiling(Measure("WW")) + 1, 100);
        fixture.Text.SetSize(size).SetText(content).RevealSetCount(3);
        reference.Text.SetSize(size).SetText("WW\nW");
        Assert.Equal(reference.Render(), fixture.Render());
        Assert.Equal(new[] { "WW", "WW" }, fixture.Text.Lines);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MaxLinesOnlyAddsEllipsisWhenTheLastDrawnLineExceedsWidth(bool fits)
    {
        using var fixture = new TextBlockTestFixture();
        using var reference = new TextBlockTestFixture();
        var size = new Size((int)MathF.Ceiling(Measure("WW...")) + 1, 80);
        fixture.Text.SetSize(size).EnableWrapping(false).SetText(fits ? "WW\nB" : "WWWWWW\nB").SetMaxLines(1);
        reference.Text.SetSize(size).EnableWrapping(false).SetText(fits ? "WW" : "WW...");
        Assert.Equal(reference.Render(), fixture.Render());
        Assert.Equal(2, fixture.Text.Lines.Count);
        fixture.Text.SetMaxLines(0);
        Assert.DoesNotContain(fixture.Render(), pixel => pixel.Alpha > 0);
    }

    [Fact]
    public void PaddingSizeFontAndWrappingChangesInvalidateLayoutAndKeepPosition()
    {
        using var fixture = new TextBlockTestFixture();
        var text = fixture.Text;
        int width = (int)MathF.Ceiling(Measure("WW")) + 1;
        text.SetSize(new Size(width, 100)).SetText("WW WW");
        fixture.Render();
        Assert.Equal(2, text.Lines.Count);
        fixture.ClearDirtyRegions();
        Assert.Same(text, text.SetSize(new Size(width * 3, 100)));
        Assert.Equal(new Point(4, 4), text.WorldBounds.Location);
        Assert.True(fixture.Layer.RefreshQueue.IsDirty);
        fixture.Render();
        Assert.Single(text.Lines);
        text.SetPadding(width, 0);
        fixture.Render();
        Assert.Equal(2, text.Lines.Count);
        text.SetPadding(0, 0).SetFont(SKTypeface.Default, 32f);
        fixture.Render();
        Assert.InRange(text.LineHeight, NaturalLineHeight(32f) - 0.001f, NaturalLineHeight(32f) + 0.001f);
        Assert.Throws<ArgumentOutOfRangeException>(() => text.SetPadding(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => text.SetSize(Size.Empty));
    }

    [Fact]
    public void ScrollMeasurementUsesDrawableLinesSpacingAndOverflowPadding()
    {
        using var fixture = new TextBlockTestFixture();
        var text = fixture.Text;
        text.SetSize(new Size(100, 10)).SetText("A\nB\nC");
        text.LineSpacingMultiplier = 1.5f;
        text.VerticalScrollEndPaddingPx = 7f;
        float maximum = text.MeasureMaximumVerticalScrollOffsetPx();
        Assert.Equal(3 * text.LineHeight - 10 + 7, maximum);
        text.SetMaxLines(1);
        Assert.Equal(text.LineHeight - 10 + 7, text.MeasureMaximumVerticalScrollOffsetPx());
        text.SetSize(new Size(100, 100));
        Assert.Equal(0f, text.MeasureMaximumVerticalScrollOffsetPx());
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void InvalidScrollValuesDoNotChangeOrInvalidateTheDrawing(float value)
    {
        using var fixture = new TextBlockTestFixture();
        fixture.Text.VerticalScrollOffsetPx = 3f;
        fixture.Text.VerticalScrollEndPaddingPx = 4f;
        fixture.ClearDirtyRegions();
        Assert.Throws<ArgumentOutOfRangeException>(() => fixture.Text.VerticalScrollOffsetPx = value);
        Assert.Throws<ArgumentOutOfRangeException>(() => fixture.Text.VerticalScrollEndPaddingPx = value);
        Assert.Equal(3f, fixture.Text.VerticalScrollOffsetPx);
        Assert.Equal(4f, fixture.Text.VerticalScrollEndPaddingPx);
        Assert.False(fixture.Layer.RefreshQueue.IsDirty);
    }

    [Theory]
    [InlineData(DirectDrawingMode.SceneLayer)]
    [InlineData(DirectDrawingMode.View)]
    public void ZoomRebuildsWorldLayoutAndReturningToOneRetainsTheExistingCache(DirectDrawingMode mode)
    {
        // The world-mode return-to-one cache behavior is an existing documented defect.
        using var fixture = new TextBlockTestFixture(mode);
        fixture.Text.SetText("A");
        fixture.Render();
        float nativeHeight = fixture.Text.LineHeight;
        fixture.Render(zoom: 2f);
        float zoomedHeight = fixture.Text.LineHeight;
        Assert.Equal(mode == DirectDrawingMode.SceneLayer ? nativeHeight * 2f : nativeHeight, zoomedHeight);
        fixture.Render();
        Assert.Equal(zoomedHeight, fixture.Text.LineHeight);
        fixture.Text.SetText("A");
        fixture.Render();
        Assert.Equal(nativeHeight, fixture.Text.LineHeight);
    }

    [Fact]
    public void AutoShrinkDrawStopsAboveMinimumWhileMeasurementReachesMinimum()
    {
        // Existing minimum-size stopping behavior is documented separately from this refactor.
        using var fixture = new TextBlockTestFixture();
        fixture.Text.SetSize(new Size(100, 1)).SetText("W").SetFont(SKTypeface.Default, 20f, minSize: 10f);
        fixture.Render();
        Assert.Equal(NaturalLineHeight(11f), fixture.Text.LineHeight);
        fixture.Text.MeasureMaximumVerticalScrollOffsetPx();
        Assert.Equal(NaturalLineHeight(10f), fixture.Text.LineHeight);
        fixture.Render();
        Assert.Equal(NaturalLineHeight(11f), fixture.Text.LineHeight);
        Assert.Equal(20f, fixture.Text.FontSize);
    }

    [Fact]
    public void AlignmentMovesGlyphsWithinTheContentArea()
    {
        using var fixture = new TextBlockTestFixture();
        fixture.Text.SetText("A").SetPadding(4f, 3f);
        var positions = new List<(int X, int Y)>();

        foreach (var alignment in new[]
        {
            (SKTextAlign.Left, TextBlock.VerticalAlign.Top),
            (SKTextAlign.Center, TextBlock.VerticalAlign.Center),
            (SKTextAlign.Right, TextBlock.VerticalAlign.Bottom)
        })
        {
            fixture.Text.SetAlignment(alignment.Item1, alignment.Item2);
            var pixels = fixture.Render();
            var visible = Enumerable.Range(0, pixels.Length).Where(index => pixels[index].Alpha > 0).ToArray();
            Assert.NotEmpty(visible);
            positions.Add((visible.Min(index => index % 256), visible.Min(index => index / 256)));
        }

        Assert.True(positions[0].X < positions[1].X && positions[1].X < positions[2].X);
        Assert.True(positions[0].Y < positions[1].Y && positions[1].Y < positions[2].Y);
    }

    [Theory]
    [InlineData(false, false, 1f)]
    [InlineData(true, false, 1f)]
    [InlineData(false, true, 1f)]
    [InlineData(true, true, 1f)]
    [InlineData(true, true, 2f)]
    public void RecordedTextMatchesBitmapWithLayoutRevealShadowAndOutline(bool shadow, bool outline, float zoom)
    {
        using var fixture = new TextBlockTestFixture();
        fixture.Text.SetText("Alpha beta\ngamma delta").SetPadding(3f, 2f)
            .SetAlignment(SKTextAlign.Center, TextBlock.VerticalAlign.Center)
            .UseShadow(shadow).SetShadow(2f, 3f, 150, 1f).UseOutline(outline).RevealSetCount(13);
        fixture.Text.VerticalScrollOffsetPx = 3f;
        var expected = fixture.Render(zoom);
        Assert.Contains(expected, pixel => pixel.Alpha > 0);
        Assert.Equal(expected, fixture.Render(zoom, recorded: true));
    }

    [Fact]
    public void PublicNestedEnumsKeepTheirIdentityAndValues()
    {
        Assert.Equal(typeof(TextBlock), typeof(TextBlock.VerticalAlign).DeclaringType);
        Assert.Equal(new[] { 0, 1, 2 }, Enum.GetValues<TextBlock.VerticalAlign>().Select(value => (int)value));
        Assert.Equal(typeof(TextBlock), typeof(TextBlock.TextRevealMode).DeclaringType);
        Assert.Equal(new[] { 0, 1, 2, 3 }, Enum.GetValues<TextBlock.TextRevealMode>().Select(value => (int)value));
    }

    private static float Measure(string text)
    {
        using var paint = new SKPaint { Typeface = SKTypeface.Default, TextSize = 16f };
        return paint.MeasureText(text);
    }

    private static float NaturalLineHeight(float size)
    {
        using var paint = new SKPaint { Typeface = SKTypeface.Default, TextSize = size };
        var metrics = paint.FontMetrics;
        return metrics.Descent - metrics.Ascent + metrics.Leading;
    }
}
