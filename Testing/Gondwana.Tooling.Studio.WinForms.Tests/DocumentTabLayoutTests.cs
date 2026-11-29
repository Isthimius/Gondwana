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

    [Fact]
    public void ToolWindowTabsRetainPreferredWidthsAndShareRemainingSpace()
    {
        var bounds = DocumentTabLayout.ArrangeToolWindows([30, 120, 90], 150, 20);
        Assert.Equal(new Rectangle(0, 0, 30, 20), bounds[0]);
        Assert.Equal(new Rectangle(30, 0, 60, 20), bounds[1]);
        Assert.Equal(new Rectangle(90, 0, 60, 20), bounds[2]);
    }
}
