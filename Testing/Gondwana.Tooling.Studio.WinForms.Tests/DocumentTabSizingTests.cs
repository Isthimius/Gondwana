using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed class DocumentTabSizingTests
{
    [Theory]
    [InlineData(96, 32, 300, 16, 6, 8, 12)]
    [InlineData(120, 40, 375, 20, 8, 10, 15)]
    [InlineData(144, 48, 450, 24, 9, 12, 18)]
    [InlineData(192, 64, 600, 32, 12, 16, 24)]
    public void LogicalDimensionsScaleToDevicePixels(
        int dpi,
        int tabHeight,
        int maximumTabWidth,
        int fileIconSize,
        int iconTextGap,
        int horizontalPadding,
        int closeIconSize)
    {
        var expected = new DocumentTabMetrics(
            tabHeight,
            maximumTabWidth,
            fileIconSize,
            iconTextGap,
            horizontalPadding,
            closeIconSize);

        Assert.Equal(expected, DocumentTabSizing.ForDpi(dpi));
        Assert.Equal("Segoe UI", DocumentTabSizing.FontFamilyName);
        Assert.Equal(11f, DocumentTabSizing.FontPoints);
    }

    [Fact]
    public void DpiTransitionsAlwaysScaleFromLogicalDimensions()
    {
        var baseline = DocumentTabSizing.ForDpi(96);
        var highDpi = DocumentTabSizing.ForDpi(192);
        var intermediate = DocumentTabSizing.ForDpi(144);
        Assert.Equal(new DocumentTabMetrics(64, 600, 32, 12, 16, 24), highDpi);
        Assert.Equal(new DocumentTabMetrics(48, 450, 24, 9, 12, 18), intermediate);
        Assert.Equal(baseline, DocumentTabSizing.ForDpi(96));
        Assert.Equal(highDpi, DocumentTabSizing.ForDpi(192));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-96)]
    public void InvalidDpiIsRejected(int dpi)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DocumentTabSizing.ForDpi(dpi));
    }
}
