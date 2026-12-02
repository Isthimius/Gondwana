using ICSharpCode.SharpZipLib.Zip;

namespace Gondwana.Assets;

/// <summary>Optional bounds for buffering untrusted archives. Normal runtime loads remain unrestricted.</summary>
/// <param name="MaximumEntryBytes">Maximum uncompressed bytes in any one entry.</param>
/// <param name="MaximumTotalBytes">Maximum uncompressed bytes across the archive.</param>
/// <param name="MaximumEntries">Maximum number of archive entries, including directories.</param>
public sealed record AssetsFileReadLimits(long MaximumEntryBytes, long MaximumTotalBytes, int MaximumEntries = 10_000)
{
    internal void Validate(ZipFile archive)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(MaximumEntryBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(MaximumTotalBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(MaximumEntries);

        if (archive.Count > MaximumEntries)
            throw new InvalidDataException($"Archive exceeds the {MaximumEntries:N0}-entry read limit.");

        long total = 0;

        foreach (ZipEntry entry in archive)
        {
            if (!entry.IsFile)
                continue;

            if (entry.Size < 0 || entry.Size > MaximumEntryBytes || entry.Size > MaximumTotalBytes - total)
                throw new InvalidDataException($"Archive entry '{entry.Name}' exceeds the uncompressed read limits.");

            total += entry.Size;
        }
    }
}
