namespace Gondwana.Tooling.Studio.Shared.WinForms.Dpi;

/// <summary>Calculates the tab rectangles shared by painting, hit testing, and docking feedback.</summary>
internal static class DocumentTabLayout
{
    internal static Rectangle[] ArrangeDocuments(
        IReadOnlyList<int> widths,
        int availableWidth,
        int height,
        int activeIndex,
        ref int firstVisible)
    {
        var result = new Rectangle[widths.Count];

        if (widths.Count == 0 || availableWidth <= 0 || height <= 0)
        {
            firstVisible = 0;
            return result;
        }

        firstVisible = Math.Clamp(firstVisible, 0, widths.Count - 1);

        if (widths.Sum(width => (long)width) <= availableWidth)
            firstVisible = 0;

        if (activeIndex >= 0 && activeIndex < widths.Count)
        {
            if (activeIndex < firstVisible)
                firstVisible = activeIndex;

            long required = 0;

            for (int i = firstVisible; i <= activeIndex; i++)
                required += widths[i];

            while (firstVisible < activeIndex && required > availableWidth)
            {
                required -= widths[firstVisible];
                firstVisible++;
            }
        }

        // Use spare room for earlier tabs when the remaining suffix fits.
        long suffixWidth = 0;

        for (int i = firstVisible; i < widths.Count; i++)
            suffixWidth += widths[i];

        while (firstVisible > 0 && suffixWidth + widths[firstVisible - 1] <= availableWidth)
        {
            firstVisible--;
            suffixWidth += widths[firstVisible];
        }

        int x = 0;

        for (int i = firstVisible; i < widths.Count; i++)
        {
            int width = Math.Min(widths[i], availableWidth - x);

            if (width <= 0 || (i != firstVisible && width < widths[i]))
                break;

            result[i] = new Rectangle(x, 0, width, height);
            x += width;
        }

        return result;
    }

    // Retain the compact, equally constrained tool-window tab layout when an outer
    // pane moves out of the document area. Small tabs get their preferred width first.
    internal static Rectangle[] ArrangeToolWindows(IReadOnlyList<int> widths, int availableWidth, int height)
    {
        var result = new Rectangle[widths.Count];

        if (widths.Count == 0 || availableWidth <= 0 || height <= 0)
            return result;

        var allocated = new int[widths.Count];
        var remaining = Enumerable.Range(0, widths.Count).OrderBy(i => widths[i]).ToArray();
        int space = availableWidth;

        for (int i = 0; i < remaining.Length; i++)
        {
            int index = remaining[i];
            int share = space / (remaining.Length - i);

            if (space % (remaining.Length - i) != 0)
                share++;

            allocated[index] = Math.Min(widths[index], share);
            space -= allocated[index];
        }

        int x = 0;

        for (int i = 0; i < allocated.Length; i++)
        {
            if (allocated[i] > 0)
                result[i] = new Rectangle(x, 0, allocated[i], height);

            x += allocated[i];
        }

        return result;
    }
}
