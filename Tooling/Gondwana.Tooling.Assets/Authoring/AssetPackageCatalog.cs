using System.Security.Cryptography;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Tilesheets.Sources;

/// <summary>
/// Reusable, non-visual cache for browsing asset packages from authoring controls.
/// Studio may share one catalog across its GAF/GTS/GANI/GSCN surfaces.
/// </summary>
public sealed class AssetPackageCatalog : IDisposable
{
    /// <summary>Optional host override for an exact typed entry in an open document. Return null only for packages not owned by the host; missing entries must throw. Returned streams belong to the caller.</summary>
    public Func<string, AssetTypes, string, Stream?>? OpenAssetOverride { get; set; }

    internal bool EnforcePreviewLimits { get; set; }

    // Only populated during a synchronous host reload. A modal credential prompt
    // may nest another reload, so the caller restores the preceding observer.
    // A null digest means the active stream could not be rewound for hashing.
    internal Action<AssetLocation, string?>? ImageDecoded { get; set; }
    private long _previewPixelsRemaining = 64_000_000;
    private long _previewArchiveBytesRemaining = 512L * 1024 * 1024;

    internal void ReservePreviewImage(int width, int height)
    {
        if (!EnforcePreviewLimits)
            return;

        long pixels = (long)width * height;

        if (pixels > 16_000_000)
            throw new InvalidDataException("Preview image exceeds 16 million pixels.");

        if (pixels > _previewPixelsRemaining)
            throw new InvalidDataException("Preview dependencies exceed the 64 million pixel cache limit. Reselect the asset to clear the cache.");

        _previewPixelsRemaining -= pixels;
    }

    /// <summary>Returns an already authenticated credential without prompting or loading a package.</summary>
    public string? CachedPassword(string path) => _packages.GetValueOrDefault(Path.GetFullPath(path))?.Password;

    /// <summary>Reports a physical package dependency so hosts can indicate stale previews after writes.</summary>
    public event Action<string>? PackageAccessed;

    /// <summary>Reports a successfully authenticated password for an optional host session cache.</summary>
    public event Action<string, string>? PasswordAccepted;

    private readonly Dictionary<string, AssetsFile> _packages =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, AuthoringFileStamp> _stamps = new(StringComparer.OrdinalIgnoreCase);

    // Live previews observe their inputs. No history of previously opened paths is retained.
    internal event Action<string?, bool>? Invalidated;

    private readonly Dictionary<string, Exception> _failures = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets or sets a callback receiving the full archive path after an unauthenticated load fails.</summary>
    /// <remarks>Return a password for one retry, or null to decline. Failures are cached until invalidation or an observed file change. Invoked synchronously on the caller's thread.</remarks>
    public Func<string, string?>? PasswordProvider { get; set; }

    /// <summary>Lists exact entry identities of the requested stored type without extracting files.</summary>
    public IReadOnlyList<Gondwana.Tooling.Assets.AuthoringResource> GetResources(string archivePath, AssetTypes type)
    {
        var fullPath = NormalizeExistingPath(archivePath);
        PackageAccessed?.Invoke(fullPath);

        return GetPackage(fullPath).GetAllEntries()
            .Where(entry => entry.AssetType == type)
            .OrderBy(entry => entry.AssetName, StringComparer.OrdinalIgnoreCase)
            .Select(entry => new Gondwana.Tooling.Assets.AuthoringResource(fullPath, type, entry.AssetName))
            .ToArray();
    }

    /// <summary>Lists image entries from a cached or newly opened package, sorted by entry name without case.</summary>
    /// <param name="assetsFilePath">Existing archive path; relative paths use the process current directory.</param>
    /// <returns>A new list of image identities without extracting their contents.</returns>
    /// <exception cref="FileNotFoundException">The archive does not exist.</exception>
    /// <exception cref="InvalidDataException">The archive cannot be loaded, including when authentication is declined or fails.</exception>
    public IReadOnlyList<PackedImageSource> GetImages(string assetsFilePath)
    {
        var fullPath = NormalizeExistingPath(assetsFilePath);
        var package = GetPackage(fullPath);

        return package.GetAllEntries()
            .Where(entry => entry.AssetType == AssetTypes.Image)
            .OrderBy(entry => entry.AssetName, StringComparer.OrdinalIgnoreCase)
            .Select(entry => new PackedImageSource(fullPath, entry.AssetName))
            .ToArray();
    }

    /// <summary>Opens the exact image entry from the package cache, requesting credentials if needed.</summary>
    /// <param name="source">Archive path and exact image entry name.</param>
    /// <returns>A readable stream owned by the caller, which must dispose it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="InvalidDataException">The archive cannot be loaded or the exact image entry is unavailable.</exception>
    public Stream OpenImage(PackedImageSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return OpenAsset(source.AssetsFilePath, AssetTypes.Image, source.AssetEntryName);
    }

    /// <summary>Opens an exact typed entry without basename or different-type fallback and reports the package dependency.</summary>
    /// <param name="archivePath">Existing archive path, normalized against the process current directory.</param>
    /// <param name="type">Required stored asset type.</param>
    /// <param name="entryName">Full entry name matched without case within that type.</param>
    /// <returns>A readable entry stream owned by the caller, which must dispose it.</returns>
    /// <exception cref="FileNotFoundException">The archive does not exist.</exception>
    /// <exception cref="InvalidDataException">The package cannot be loaded or the exact typed entry cannot be read.</exception>
    public Stream OpenAsset(string archivePath, AssetTypes type, string entryName)
    {
        var normalized = Path.GetFullPath(archivePath);
        PackageAccessed?.Invoke(normalized);

        if (OpenAssetOverride?.Invoke(normalized, type, entryName) is { } borrowed)
            return borrowed;

        var fullPath = NormalizeExistingPath(archivePath);
        var package = GetPackage(fullPath);

        return OpenExactAsset(package, type, entryName);
    }

    /// <summary>Opens an exact typed entry from a borrowed in-memory archive, including unsaved changes, without registering or disposing that archive.</summary>
    public static Stream OpenExactAsset(AssetsFile package, AssetTypes type, string entryName)
    {
        // AssetsFile.Get intentionally falls back to base-name matching when an
        // exact name is absent. Persistent GTS references must not use that fallback:
        // "forest.png" must never silently resolve to "forest.jpg".
        var exactEntry = package.GetAllEntries().FirstOrDefault(entry =>
            entry.AssetType == type &&
            string.Equals(
                entry.AssetName,
                entryName,
                StringComparison.OrdinalIgnoreCase));

        if (exactEntry is null)
        {
            throw new InvalidDataException(
                $"{type} asset '{entryName}' was not found in '{package.SourcePath}' with the expected type.");
        }

        return package.Get(type, exactEntry.AssetName)
               ?? throw new InvalidDataException(
                   $"{type} asset '{entryName}' could not be read from '{package.SourcePath}'.");
    }

    /// <summary>Attempts to open and dispose an exact image entry, using the cache and password callback as needed.</summary>
    /// <param name="source">Archive path and exact image entry name to probe.</param>
    /// <returns>True if the stream opens; false for handled path, access, load, or entry errors. Image pixels are not decoded.</returns>
    public bool ContainsImage(PackedImageSource source)
    {
        try
        {
            using var stream = OpenImage(source);
            return true;
        }
        catch (Exception ex) when (
            ex is IOException or
                InvalidDataException or
                ArgumentException or
                UnauthorizedAccessException or
                NotSupportedException or
                InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Disposes the cached package and forgets its file stamp and cached failure.</summary>
    /// <param name="assetsFilePath">Archive path to invalidate, normalized against the process current directory.</param>
    public void Invalidate(string assetsFilePath) => Invalidate(assetsFilePath, verifyEntries: false);

    // An observed write may touch only an unrelated typed entry. Each live
    // preview must prove its inputs before borrowing the artwork again.
    internal void ObserveWrite(string path) => Invalidate(path, verifyEntries: true);

    private void Invalidate(string assetsFilePath, bool verifyEntries)
    {
        var fullPath = Path.GetFullPath(assetsFilePath);

        // A reader without a stamp can only lend its credential for a fresh
        // noninteractive verification. Explicit invalidation forgets both.
        if (verifyEntries && _packages.GetValueOrDefault(fullPath)?.Password is not null)
            _stamps.Remove(fullPath);
        else
            ForgetPackage(fullPath);

        Invalidated?.Invoke(fullPath, verifyEntries);
    }

    private void ForgetPackage(string fullPath)
    {
        if (_packages.Remove(fullPath, out var package))
            package.Dispose();

        _stamps.Remove(fullPath);
        _failures.Remove(fullPath);
    }

    /// <summary>Disposes all cached packages and clears file stamps and failures, retaining callbacks and subscribers.</summary>
    public void Clear()
    {
        foreach (var package in _packages.Values)
            package.Dispose();

        _packages.Clear();
        _stamps.Clear();
        _failures.Clear();
        Invalidated?.Invoke(null, false);
    }

    // A preview owns its pixels independently of the package. Fingerprint only
    // the exact, already materialized entries used to create them. Never attribute
    // a host override, or a different revision of a package, to the observed file.
    internal string? PreviewEntryHash(AuthoringResource resource, AuthoringFileStamp observed, bool refresh)
    {
        if (resource.EntryName is null || OpenAssetOverride is not null)
            return null;

        var package = refresh ? GetPackage(resource.Path, allowPrompt: false) : _packages.GetValueOrDefault(resource.Path);

        if (package is null || !_stamps.TryGetValue(resource.Path, out var loaded) || loaded != observed)
            return null;

        using var entry = OpenExactAsset(package, resource.AssetType, resource.EntryName);
        return Convert.ToHexString(SHA256.HashData(entry));
    }

    private AssetsFile GetPackage(string fullPath, bool allowPrompt = true)
    {
        var stamp = AuthoringFileStamp.Read(fullPath)
            ?? throw new InvalidDataException($"Could not read asset package '{fullPath}'.");

        // An observed package change differs from an explicit invalidate. Live
        // previews can recheck their typed entries against the replacement.
        var credential = allowPrompt ? null : _packages.GetValueOrDefault(fullPath)?.Password;

        if (!_stamps.TryGetValue(fullPath, out var previous) || previous != stamp)
            ForgetPackage(fullPath);

        _stamps[fullPath] = stamp;

        if (_failures.TryGetValue(fullPath, out var failure))
            throw new InvalidDataException($"Could not open asset package '{fullPath}': {failure.Message}", failure);

        if (_packages.TryGetValue(fullPath, out var existing))
            return existing;

        AssetsFile? package = null;
        Exception? firstFailure = null;

        try
        {
            using var stream = OpenPackageRead(fullPath);

            package = LoadPackage(stream, credential, fullPath);

            _ = package.GetAllEntries().ToList();
        }
        catch (Exception ex) when (!allowPrompt)
        {
            // Cache validation must never pump the UI or cache an authentication
            // failure. The ordinary load path can still ask for a new password.
            package?.Dispose();
            throw new InvalidDataException($"Could not verify asset package '{fullPath}'.", ex);
        }
        catch (InvalidDataException ex) when (EnforcePreviewLimits)
        {
            package?.Dispose();
            _failures[fullPath] = ex;
            throw;
        }
        catch (Exception ex)
        {
            firstFailure = ex;
            package?.Dispose();
            package = null;
        }

        if (package is null)
        {
            var password = PasswordProvider?.Invoke(fullPath);

            // A credential dialog can pump a newer load, invalidation or disposal.
            if (_packages.ContainsKey(fullPath))
                return CurrentAfterCallback(fullPath);

            if (!_stamps.TryGetValue(fullPath, out var requested) || requested != stamp ||
                AuthoringFileStamp.Read(fullPath) != stamp)
                throw new InvalidDataException($"Loading asset package '{fullPath}' was superseded.");

            if (password is null)
            {
                _failures[fullPath] = firstFailure!;

                throw new InvalidDataException(
                    $"Could not open asset package '{fullPath}' (corrupt, unreadable, or password-protected): {firstFailure?.Message}",
                    firstFailure);
            }

            try
            {
                using var stream = OpenPackageRead(fullPath);

                package = LoadPackage(stream, password, fullPath);

                _ = package.GetAllEntries().ToList();
            }
            catch (Exception ex)
            {
                package?.Dispose();
                _failures[fullPath] = ex;

                throw new InvalidDataException(
                    $"Could not open asset package '{fullPath}' with the supplied password: {ex.Message}",
                    ex);
            }

            // A nested request may have failed while the outer dialog remained
            // open. Publish only the successful result to subsequent readers.
            _failures.Remove(fullPath);
            _packages.Add(fullPath, package);
            PasswordAccepted?.Invoke(fullPath, password);
            return CurrentAfterCallback(fullPath);
        }

        _packages.Add(fullPath, package);
        return package;
    }

    private AssetsFile CurrentAfterCallback(string fullPath)
    {
        // A nested reader may already own a newer revision than the original
        // request. Compare the published reader's own stamp with disk.
        if (_packages.TryGetValue(fullPath, out var package) &&
            _stamps.TryGetValue(fullPath, out var loaded) && AuthoringFileStamp.Read(fullPath) == loaded)
            return package;

        ForgetPackage(fullPath);
        throw new InvalidDataException($"Loading asset package '{fullPath}' was superseded.");
    }

    private AssetsFile LoadPackage(Stream stream, string? password, string path)
    {
        var limits = EnforcePreviewLimits
            ? new AssetsFileReadLimits(256L * 1024 * 1024, _previewArchiveBytesRemaining)
            : null;
        var package = AssetsFile.Load(
            stream,
            password,
            register: false,
            sourcePath: path,
            limits: limits);

        if (EnforcePreviewLimits)
        {
            foreach (var entry in package.GetAllEntries())
            {
                using var contents = package.Get(entry.AssetType, entry.AssetName)!;
                _previewArchiveBytesRemaining -= contents.Length;
            }
        }

        return package;
    }

    // A background preview may finish reading its snapshot while an authoring
    // save atomically replaces the file. In-place writers remain excluded.
    private static FileStream OpenPackageRead(string path) => new(
        path,
        FileMode.Open,
        FileAccess.Read,
        FileShare.Read | FileShare.Delete);

    private static string NormalizeExistingPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException(
                "Asset package path must be a non-empty string.",
                nameof(path));

        var fullPath = Path.GetFullPath(path);

        if (!File.Exists(fullPath))
            throw new FileNotFoundException(
                $"Asset package not found: {fullPath}",
                fullPath);

        return fullPath;
    }

    /// <summary>Clears and disposes cached packages; the catalog holds no runtime registrations.</summary>
    public void Dispose() => Clear();
}
