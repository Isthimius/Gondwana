using Gondwana.Assets;
using ICSharpCode.SharpZipLib.Zip;

namespace Gondwana.Tooling.Assets;

/// <summary>Shared recognition of supported GAF package paths and discovery candidates.</summary>
public static class AssetArchiveFormat
{
    /// <summary>Recognizes GAF and ZIP package paths, without opening the archive.</summary>
    /// <param name="path">Physical package path.</param>
    /// <returns>Whether the path has a supported archive extension.</returns>
    public static bool IsArchive(string path) => Path.GetExtension(path).ToLowerInvariant() is ".gaf" or ".zip";

    /// <summary>Identifies automatically discovered Gondwana package candidates without extracting entries.</summary>
    /// <remarks>
    /// A GAF extension declares intent, whereas a ZIP needs at least one recognized typed entry prefix.
    /// A candidate still requires full validation; unreadable ZIP metadata is an error, not an ordinary ZIP.
    /// Explicit package references and operations must bypass this heuristic.
    /// </remarks>
    /// <param name="path">Physical package path.</param>
    /// <param name="cancellation">Cancellation token.</param>
    /// <returns>Whether the path declares or suggests a Gondwana bundle.</returns>
    public static bool IsDiscoveryCandidate(string path, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        var extension = Path.GetExtension(path).ToLowerInvariant();

        if (extension == ".gaf")
            return true;

        if (extension != ".zip")
            return false;

        using var stream = File.OpenRead(path);

        // A valid ZIP contains at least the end-of-central-directory record.
        if (stream.Length < 22)
            throw new InvalidDataException($"Cannot inspect ZIP directory: '{path}'.");

        using var zip = new ZipFile(stream);

        foreach (ZipEntry entry in zip)
        {
            cancellation.ThrowIfCancellationRequested();

            if (!entry.IsFile)
                continue;

            // Match the existing typed-key parser's prefix rules without logging
            // ordinary ZIP filenames or treating malformed suffixes as proof of validity.
            int separator = entry.Name.IndexOf('_');

            if (separator > 0 &&
                Enum.TryParse<AssetTypes>(entry.Name[..separator], ignoreCase: true, out var type) &&
                Enum.IsDefined(type))
                return true;
        }

        return false;
    }
}
