using ICSharpCode.SharpZipLib.Zip;
using Microsoft.Extensions.Logging;

namespace Gondwana.Assets;

/// <summary>
/// Represents an asset file used by the engine, providing functionality to load, manage, and save assets.
/// </summary>
/// <remarks>
/// The <see cref="AssetsFile"/> class allows for the creation, loading, and management of
/// asset files used by the engine. It supports encryption, asset retrieval by type and name, and saving assets
/// to a zip file. Instances are registered by default and can be accessed via
/// <see cref="AssetManager.GetAll"/>.
/// </remarks>
public sealed class AssetsFile : IDisposable
{
    private ZipFile? _zipFile;
    private readonly bool _registered;

    // In-memory source of truth.
    // Each entry stores its complete bytes independently of any live ZipFile handle.
    private readonly Dictionary<AssetsFileEntry, byte[]> _zipEntries = new();

    private bool _isLoaded;

    /// <summary>
    /// Strictly validates an existing bundle's entry keys and archive integrity.
    /// Unlike runtime loading, rejects unrecognized and duplicate entries.
    /// </summary>
    /// <param name="path">Existing bundle to inspect.</param>
    /// <param name="password">Optional password for protected entries.</param>
    /// <param name="testData">Whether to decompress and verify all payload data; false checks structure and keys only.</param>
    public static void Validate(string path, string? password = null, bool testData = true) =>
        ValidateKeys(path, password, testData, default);

    /// <summary>Checks archive structure and returns typed keys without opening or authenticating payloads.</summary>
    /// <remarks>Use <see cref="ReadEntryIndex"/> for explicit references that require authenticated access.</remarks>
    public static IReadOnlySet<AssetsFileEntry> ValidateStructure(string path, CancellationToken cancellationToken = default) =>
        ValidateKeys(path, null, false, cancellationToken);

    private static HashSet<AssetsFileEntry> ValidateKeys(string path, string? password, bool testData, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var archive = new ZipFile(File.OpenRead(path));
        archive.Password = password;
        var keys = new HashSet<AssetsFileEntry>();

        foreach (ZipEntry entry in archive)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!entry.IsFile)
                continue;

            var key = AssetsFileEntry.FromString(entry.Name);

            if (key is null || !Enum.IsDefined(key.AssetType) || string.IsNullOrWhiteSpace(key.AssetName))
                throw new InvalidDataException($"Invalid bundle entry key: {entry.Name}");

            if (!keys.Add(key))
                throw new InvalidDataException($"Duplicate bundle entry key: {entry.Name}");
        }

        if (!archive.TestArchive(testData))
            throw new InvalidDataException("Bundle integrity check failed. Check the password and archive contents.");

        return keys;
    }

    /// <summary>Reads the typed entry names for browsing an existing archive.</summary>
    /// <remarks>Unencrypted payloads are skipped. Encrypted entries are read to authenticate the supplied password.</remarks>
    /// <param name="stream">Readable, seekable archive stream. The caller retains ownership.</param>
    /// <param name="password">Optional password for protected entries.</param>
    /// <param name="cancellationToken">Cancels an obsolete directory scan.</param>
    /// <returns>Distinct entry identities using the runtime's name and type comparison.</returns>
    public static IReadOnlySet<AssetsFileEntry> ReadEntryIndex(
        Stream stream,
        string? password = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var archive = new ZipFile(stream, leaveOpen: true) { Password = password };
        var entries = new HashSet<AssetsFileEntry>();
        byte[]? buffer = null;
        Engine.Logger.LogInformation("Reading assets file index.");

        foreach (ZipEntry entry in archive)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!entry.IsFile)
                continue;

            if (entry.IsCrypted)
            {
                using var content = archive.GetInputStream(entry);
                buffer ??= new byte[81920];

                while (content.Read(buffer, 0, buffer.Length) > 0)
                    cancellationToken.ThrowIfCancellationRequested();
            }

            if (AssetsFileEntry.FromString(entry.Name) is { } key && !entries.Add(key) && AssetPackManifest.IsManifest(key))
                throw new InvalidDataException($"Duplicate asset pack manifest '{AssetPackManifest.EntryName}'.");
        }

        // Check local headers as well as the central directory, without inflating media.
        if (!archive.TestArchive(testData: false))
            throw new InvalidDataException("Invalid asset archive structure.");

        return entries;
    }

    private AssetsFile(bool register)
    {
        _registered = register;

        if (register)
            AssetManager.Instance.Register(this);
    }

    /// <summary>
    /// Loads an existing asset file from the specified path or creates a new one if the file does not exist.
    /// </summary>
    /// <param name="path">The file path of the asset file to load or create. Cannot be null, empty, or whitespace.</param>
    /// <param name="password">An optional password used to secure the asset file. Can be null if no password is required.</param>
    /// <param name="encrypt">A value indicating whether the asset file should use encryption. Defaults to <see langword="false"/>.</param>
    /// <returns>An <see cref="AssetsFile"/> instance representing the loaded or newly created asset file.</returns>
    /// <exception cref="ArgumentException">Thrown if <paramref name="path"/> is null, empty, or consists only of whitespace.</exception>
    public static AssetsFile LoadOrCreate(string path, string? password = null, bool encrypt = false)
        => LoadOrCreate(
            path,
            password,
            encrypt,
            register: true);

    /// <summary>
    /// Loads or creates an asset file, optionally without adding it to the runtime
    /// collection. Authoring hosts can own detached packages without changing runtime state.
    /// </summary>
    /// <param name="path">The asset file path to load or create.</param>
    /// <param name="password">The optional archive password.</param>
    /// <param name="encrypt">Whether saves use encryption.</param>
    /// <param name="register">Whether to add this instance to <see cref="AssetManager.GetAll"/>.</param>
    /// <returns>The loaded or newly created package, owned by the caller.</returns>
    public static AssetsFile LoadOrCreate(
        string path,
        string? password,
        bool encrypt,
        bool register)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("path cannot be null or empty.", nameof(path));

        var assetFile = new AssetsFile(register)
        {
            FilePath = path,
            Password = password,
            UseEncryption = encrypt
        };

        try
        {
            if (File.Exists(path))
                assetFile.LoadZip();
            else
                assetFile._isLoaded = true;

            return assetFile;
        }
        catch
        {
            assetFile.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Loads an existing asset file from a readable stream.
    /// </summary>
    /// <remarks>
    /// The stream is consumed immediately and is not retained or disposed by the returned
    /// <see cref="AssetsFile"/>. Archive contents are buffered in memory, so the caller may
    /// dispose the source stream as soon as this method returns.
    /// </remarks>
    /// <param name="stream">The stream containing the GAF archive.</param>
    /// <param name="password">The optional archive password.</param>
    /// <param name="register">Whether to add this instance to <see cref="AssetManager.GetAll"/>.</param>
    /// <returns>The loaded package, owned by the caller.</returns>
    public static AssetsFile Load(Stream stream, string? password = null, bool register = true)
        => Load(
            stream,
            password,
            register,
            sourcePath: null);

    /// <summary>Loads a buffered archive with an optional reconstructible source path.</summary>
    /// <param name="stream">The readable archive stream.</param>
    /// <param name="password">The optional archive password.</param>
    /// <param name="register">Whether to register the archive.</param>
    /// <param name="sourcePath">A path identifying the stream origin. Does not open or write that path.</param>
    /// <returns>The buffered archive.</returns>
    public static AssetsFile Load(
        Stream stream,
        string? password,
        bool register,
        string? sourcePath)
        => Load(
            stream,
            password,
            register,
            sourcePath,
            limits: null);

    /// <summary>Loads an archive with optional bounds checked before and during decompression.</summary>
    /// <param name="stream">The readable archive stream; bounded reads require a seekable stream.</param>
    /// <param name="password">The optional archive password.</param>
    /// <param name="register">Whether to register the archive.</param>
    /// <param name="sourcePath">Optional path identifying the stream origin.</param>
    /// <param name="limits">Uncompressed entry, total and entry-count limits, or null for unrestricted loading.</param>
    /// <returns>The buffered archive, owned by the caller.</returns>
    public static AssetsFile Load(
        Stream stream,
        string? password,
        bool register,
        string? sourcePath,
        AssetsFileReadLimits? limits)
    {
        ArgumentNullException.ThrowIfNull(stream);

        if (!stream.CanRead)
            throw new ArgumentException("Stream must be readable.", nameof(stream));

        var assetFile = new AssetsFile(register)
        {
            Password = password,
            SourcePath = string.IsNullOrWhiteSpace(sourcePath) ? null : sourcePath
        };

        try
        {
            assetFile.LoadZip(stream, limits);
            return assetFile;
        }
        catch
        {
            assetFile.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Gets the file path associated with the current instance.
    /// </summary>
    public string FilePath { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the password associated with the current instance.
    /// </summary>
    public string? Password { get; private set; }

    /// <summary>
    /// Gets a value indicating whether encryption is enabled for the current operation.
    /// </summary>
    public bool UseEncryption { get; private set; }

    /// <summary>Gets the archive's reconstructible origin, including an optional stream origin.</summary>
    /// <remarks>File-backed archives use FilePath. Anonymous streams have no source path.</remarks>
    public string? SourcePath
    {
        get => string.IsNullOrWhiteSpace(FilePath) ? _sourcePath : FilePath;
        private set => _sourcePath = value;
    }

    private string? _sourcePath;

    private void EnsureLoaded()
    {
        if (!_isLoaded)
            LoadZip();
    }

    private void LoadZip()
    {
        if (_isLoaded)
            return;

        if (!File.Exists(FilePath))
        {
            _isLoaded = true;
            return;
        }

        using var stream = File.OpenRead(FilePath);
        LoadZip(stream);
    }

    private void LoadZip(Stream stream, AssetsFileReadLimits? limits = null)
    {
        if (_isLoaded)
            return;

        if (limits is not null && !stream.CanSeek)
            throw new ArgumentException("Bounded archive reads require a seekable stream.", nameof(stream));

        try
        {
            Engine.Logger.LogInformation("Loading assets file.");

            _zipFile?.Close();
            _zipFile = null;
            _zipEntries.Clear();

            // SharpZipLib's ZipFile expects seekable input. Buffering here also gives
            // stream-loaded GAFs the same lifetime semantics as path-loaded GAFs:
            // the source stream is needed only for the duration of this call.
            MemoryStream? bufferedStream = stream.CanSeek ? null : new MemoryStream();
            Stream archiveStream = stream;

            if (bufferedStream is not null)
            {
                stream.CopyTo(bufferedStream);
                bufferedStream.Position = 0;
                archiveStream = bufferedStream;
            }

            _zipFile = new ZipFile(archiveStream) { IsStreamOwner = false };
            limits?.Validate(_zipFile);
            long totalBytes = 0;
            byte[]? copyBuffer = limits is null ? null : new byte[81920];

            if (!string.IsNullOrEmpty(Password))
                _zipFile.Password = Password;

            // Force decryption on the first entry so a bad password fails early.
            var testEntry = _zipFile.Cast<ZipEntry>().FirstOrDefault(e => e.IsFile);

            if (testEntry != null)
            {
                using var testStream = _zipFile.GetInputStream(testEntry);
                testStream.ReadByte();
            }

            foreach (ZipEntry entry in _zipFile)
            {
                if (!entry.IsFile)
                    continue;

                // Preserve the loaded archive's encryption policy when tooling stages a replacement.
                if (string.IsNullOrEmpty(FilePath))
                    UseEncryption |= entry.IsCrypted;

                var key = AssetsFileEntry.FromString(entry.Name);

                if (key == null)
                {
                    Engine.Logger.LogWarning("Invalid entry in assets file: {EntryName}", entry.Name);
                    continue;
                }

                // Never lose an earlier manifest to the normal last-entry-wins behavior.
                if (AssetPackManifest.IsManifest(key) && _zipEntries.ContainsKey(key))
                    throw new InvalidDataException($"Duplicate asset pack manifest '{AssetPackManifest.EntryName}'.");

                using var entryStream = _zipFile.GetInputStream(entry);
                using var ms = new MemoryStream();

                if (limits is null)
                    entryStream.CopyTo(ms);
                else
                {
                    int count;

                    while ((count = entryStream.Read(copyBuffer!, 0, copyBuffer!.Length)) > 0)
                    {
                        if (count > limits.MaximumEntryBytes - ms.Length ||
                            count > limits.MaximumTotalBytes - totalBytes || count > entry.Size - ms.Length)
                            throw new InvalidDataException($"Archive entry '{entry.Name}' exceeds the uncompressed read limits.");

                        ms.Write(copyBuffer!, 0, count);
                        totalBytes += count;
                    }
                }

                _zipEntries[key] = ms.ToArray();
            }

            _isLoaded = true;
        }
        catch (ZipException zex)
        {
            Engine.Logger.LogError(zex, "Decryption failed — check password or file integrity.");
            throw;
        }
        catch (Exception ex)
        {
            Engine.Logger.LogError(ex, "Failed to load asset file.");
            throw;
        }
        finally
        {
            // Once contents are buffered, no need to keep the archive or source stream open.
            _zipFile?.Close();
            _zipFile = null;
        }
    }

    /// <summary>
    /// Adds an asset file entry to the collection with the specified type, name, and stream factory.
    /// </summary>
    /// <remarks>
    /// If an entry with the same type and name already exists, it will be replaced with the new stream data.
    /// The provided factory is invoked immediately and its contents are buffered in memory.
    /// </remarks>
    /// <param name="type">The type of the asset file to add.</param>
    /// <param name="name">The name of the asset file to add. Cannot be null or empty.</param>
    /// <param name="streamFactory">A factory method that provides a <see cref="Stream"/> for the asset file.</param>
    public void Add(AssetTypes type, string name, Func<Stream> streamFactory)
    {
        if (streamFactory == null)
            throw new ArgumentNullException(nameof(streamFactory));

        EnsureLoaded();

        using var stream = streamFactory();
        Add(type, name, stream);
    }

    /// <summary>
    /// Adds an asset file to the engine with the specified type and file path.
    /// </summary>
    /// <remarks>
    /// The asset is stored using its full file name, including extension, unless an explicit name is provided.
    /// </remarks>
    /// <param name="type">The type of the asset file to add.</param>
    /// <param name="filePath">The full path to the asset file. Must not be null or empty.</param>
    /// <param name="name">The name to use for the asset file. If null, the file name will be used.</param>
    public void Add(AssetTypes type, string filePath, string? name = null)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("File path cannot be null or empty.", nameof(filePath));

        var nameToUse = name ?? Path.GetFileName(filePath);
        using var stream = File.OpenRead(filePath);
        Add(type, nameToUse, stream);
    }

    /// <summary>
    /// Adds an asset file entry to the collection with the specified type, name, and source stream.
    /// </summary>
    /// <remarks>
    /// The provided <paramref name="stream"/> is read immediately and buffered in memory.
    /// Subsequent access returns a new read-only stream over the buffered bytes.
    /// </remarks>
    /// <param name="type">The type of the asset file to add.</param>
    /// <param name="name">The name of the asset file to add. Cannot be null or empty.</param>
    /// <param name="stream">The source stream containing the asset data. Must be readable.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown if <paramref name="name"/> is null or empty.</exception>
    public void Add(AssetTypes type, string name, Stream stream)
    {
        if (type == AssetsFileEntry.RetiredCursorType)
            throw new ArgumentOutOfRangeException(nameof(type), type, "The Cursor asset type was retired. Use Misc.");

        if (stream == null)
            throw new ArgumentNullException(nameof(stream));

        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Asset name cannot be null or empty.", nameof(name));

        if (!stream.CanRead)
            throw new ArgumentException("Stream must be readable.", nameof(stream));

        EnsureLoaded();

        var key = new AssetsFileEntry
        {
            AssetType = type,
            AssetName = name
        };

        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        _zipEntries[key] = ms.ToArray();
    }

    /// <summary>
    /// Removes the specified asset file entry from the collection.
    /// </summary>
    /// <param name="type">The type of the asset file to remove.</param>
    /// <param name="name">The name of the asset file to remove. Cannot be null or empty.</param>
    public void Remove(AssetTypes type, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Asset name cannot be null or empty.", nameof(name));

        EnsureLoaded();

        var key = new AssetsFileEntry
        {
            AssetType = type,
            AssetName = name
        };

        _zipEntries.Remove(key);
    }

    /// <summary>
    /// Gets the stream associated with the specified asset type and name.
    /// </summary>
    /// <param name="type">The type of the asset file to retrieve.</param>
    /// <param name="name">The name of the asset within the specified type.</param>
    /// <returns>A readable stream if found; otherwise, <see langword="null"/>.</returns>
    public Stream? this[AssetTypes type, string name] => Get(type, name);

    /// <summary>
    /// Retrieves a stream for the specified asset type and name.
    /// </summary>
    /// <remarks>
    /// Attempts exact match first, then falls back to base-name matching without extension.
    /// </remarks>
    /// <param name="type">The type of the asset to retrieve.</param>
    /// <param name="name">The name of the asset to retrieve. May include or omit the file extension.</param>
    /// <returns>
    /// A <see cref="Stream"/> containing the asset data if a match is found; otherwise, <see langword="null"/>.
    /// </returns>
    public Stream? Get(AssetTypes type, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;

        EnsureLoaded();

        var exactKey = new AssetsFileEntry
        {
            AssetType = type,
            AssetName = name
        };

        if (_zipEntries.TryGetValue(exactKey, out var exactData))
            return new MemoryStream(exactData, writable: false);

        var requestedBaseName = Path.GetFileNameWithoutExtension(name);

        var match = _zipEntries.Keys.FirstOrDefault(k =>
            k.AssetType == type &&
            string.Equals(
                Path.GetFileNameWithoutExtension(k.AssetName),
                requestedBaseName,
                StringComparison.OrdinalIgnoreCase));

        return match != null && _zipEntries.TryGetValue(match, out var fallbackData)
            ? new MemoryStream(fallbackData, writable: false)
            : null;
    }

    /// <summary>
    /// Retrieves all entries from the asset file.
    /// </summary>
    /// <returns>An <see cref="IEnumerable{T}"/> containing all entries in the asset file.</returns>
    public IEnumerable<AssetsFileEntry> GetAllEntries()
    {
        EnsureLoaded();
        return _zipEntries.Keys.ToList();
    }

    /// <summary>
    /// Saves the current set of entries to a zip file at the specified file path.
    /// </summary>
    public void Save()
    {
        EnsureLoaded();

        _zipFile?.Close();
        _zipFile = null;
        _isLoaded = false;

        using (var fs = File.Create(FilePath))
        using (var zipStream = new ZipOutputStream(fs) { IsStreamOwner = true })
        {
            if (!string.IsNullOrEmpty(Password))
                zipStream.Password = Password;

            foreach (var (key, data) in _zipEntries)
            {
                var entry = new ZipEntry(key.ToString())
                {
                    DateTime = DateTime.Now
                };

                if (UseEncryption && !string.IsNullOrEmpty(Password))
                    entry.AESKeySize = 256;

                zipStream.PutNextEntry(entry);

                using var inputStream = new MemoryStream(data, writable: false);
                inputStream.CopyTo(zipStream);
                zipStream.CloseEntry();
            }

            zipStream.Finish();
        }

        if (Engine.Logger.IsEnabled(LogLevel.Information))
            Engine.Logger.LogInformation("Assets file saved.");

        // Keep the in-memory copy as the source of truth.
        _isLoaded = true;
    }

    /// <summary>
    /// Releases all resources used by the <see cref="AssetsFile"/> instance.
    /// </summary>
    public void Dispose()
    {
        _zipFile?.Close();
        _zipFile = null;
        _isLoaded = false;
        _zipEntries.Clear();

        if (_registered)
            AssetManager.Instance.Unregister(this);
    }
}
