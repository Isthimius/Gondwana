namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Indexes source grids without enumerating frames; counts saturate before native-list or arithmetic limits.</summary>
internal sealed class ThumbnailGridIndex<T>
{
    private sealed record Grid(T Group, long Columns, long Rows, int Start, int Count);

    private readonly List<Grid> _grids = [];
    internal int Count { get; }
    internal bool Truncated { get; }

    internal ThumbnailGridIndex(IEnumerable<(T Group, long Columns, long Rows)> grids,
        int maximumFrames = ThumbnailChoices.MaximumCount - 3)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumFrames);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumFrames, ThumbnailChoices.MaximumCount - 3);
        int count = 0;

        foreach (var (group, columns, rows) in grids)
        {
            if (columns <= 0 || rows <= 0)
                continue;

            long total = columns > long.MaxValue / rows ? long.MaxValue : columns * rows;
            int frames = (int)Math.Min(total, maximumFrames - count);

            if (frames < total)
                Truncated = true;

            if (frames == 0)
                continue;

            _grids.Add(new(group, columns, rows, count, frames));
            count += frames;
        }

        Count = count;
    }

    internal (T Group, int X, int Y) this[int index]
    {
        get
        {
            if (index < 0 || index >= Count)
                throw new ArgumentOutOfRangeException(nameof(index));

            var grid = _grids.First(group => index >= group.Start && index < (long)group.Start + group.Count);
            int local = index - grid.Start;
            return (grid.Group, (int)(local % grid.Columns), (int)(local / grid.Columns));
        }
    }

    internal int FindIndex(Func<T, bool> matchesGroup, int x, int y)
    {
        if (x < 0 || y < 0)
            return -1;

        foreach (var grid in _grids)
        {
            if (x >= grid.Columns || y >= grid.Rows || !matchesGroup(grid.Group) ||
                y > long.MaxValue / grid.Columns)
                continue;

            long offset = y * grid.Columns;

            if (offset < grid.Count && x < grid.Count - offset)
                return grid.Start + (int)(offset + x);
        }

        return -1;
    }
}
