using Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed class DocumentTabLayoutTests
{
    [Fact]
    public void DocumentsUsePreferredWidthsWhenSpaceAllows()
    {
        int first = 1;
        var bounds = DocumentTabLayout.ArrangeDocuments([100, 160, 90], 350, 32, 2, ref first);
        Assert.Equal(0, first);
        Assert.Equal(new Rectangle(0, 0, 100, 32), bounds[0]);
        Assert.Equal(new Rectangle(100, 0, 160, 32), bounds[1]);
        Assert.Equal(new Rectangle(260, 0, 90, 32), bounds[2]);
    }

    [Fact]
    public void OverflowKeepsActiveTabVisibleAndCanReturnToEarlierTabs()
    {
        int first = 0;
        var bounds = DocumentTabLayout.ArrangeDocuments([100, 100, 100, 100], 220, 32, 3, ref first);
        Assert.Equal(2, first);
        Assert.Equal(Rectangle.Empty, bounds[0]);
        Assert.Equal(Rectangle.Empty, bounds[1]);
        Assert.Equal(new Rectangle(0, 0, 100, 32), bounds[2]);
        Assert.Equal(new Rectangle(100, 0, 100, 32), bounds[3]);

        bounds = DocumentTabLayout.ArrangeDocuments([100, 100, 100, 100], 220, 32, 0, ref first);
        Assert.Equal(0, first);
        Assert.Equal(new Rectangle(0, 0, 100, 32), bounds[0]);
        Assert.Equal(Rectangle.Empty, bounds[3]);
    }

    [Fact]
    public void NarrowStripClipsFirstVisibleTabWithoutOverlappingOverflowControl()
    {
        int first = 0;
        var bounds = DocumentTabLayout.ArrangeDocuments([300, 100], 50, 32, 0, ref first);
        Assert.Equal(new Rectangle(0, 0, 50, 32), bounds[0]);
        Assert.Equal(Rectangle.Empty, bounds[1]);
    }

    [Fact]
    public void EmptyOrZeroWidthLayoutReturnsNoVisibleTabs()
    {
        int first = 2;
        Assert.Empty(DocumentTabLayout.ArrangeDocuments([], 100, 32, -1, ref first));
        Assert.Equal(0, first);
        var bounds = DocumentTabLayout.ArrangeDocuments([100, 100], 0, 32, 1, ref first);
        Assert.All(bounds, bound => Assert.Equal(Rectangle.Empty, bound));
    }

    [Theory]
    [InlineData(96)]
    [InlineData(120)]
    [InlineData(144)]
    [InlineData(192)]
    public void EveryActiveTabFitsAcrossOverflowAndResize(int dpi)
    {
        var metrics = DocumentTabSizing.ForDpi(dpi);
        var widths = new[] { 70, 300, 120, 90, 250, 180 }
            .Select(width => ToolbarSizing.Pixels(width, dpi))
            .ToArray();
        int first = 0;

        foreach (int available in new[] { 45, 130, 320, 700, 1400, 130 })
        {
            int width = ToolbarSizing.Pixels(available, dpi);

            foreach (int active in Enumerable.Range(0, widths.Length).Concat(Enumerable.Range(0, widths.Length).Reverse()))
            {
                var bounds = DocumentTabLayout.ArrangeDocuments(widths, width, metrics.TabHeight, active, ref first);
                Assert.True(bounds[active].Width > 0);
                int right = 0;

                foreach (var tab in bounds.Where(tab => !tab.IsEmpty))
                {
                    Assert.Equal(right, tab.Left);
                    Assert.Equal(metrics.TabHeight, tab.Height);
                    Assert.InRange(tab.Right, 1, width);
                    right = tab.Right;
                }
            }
        }
    }

    [Fact]
    public void ToolWindowTabsRetainPreferredWidthsAndShareRemainingSpace()
    {
        var bounds = DocumentTabLayout.ArrangeToolWindows([30, 120, 90], 150, 20);
        Assert.Equal(new Rectangle(0, 0, 30, 20), bounds[0]);
        Assert.Equal(new Rectangle(30, 0, 60, 20), bounds[1]);
        Assert.Equal(new Rectangle(90, 0, 60, 20), bounds[2]);
    }
}
