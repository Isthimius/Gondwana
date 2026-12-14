using Gondwana.Assets;
using Gondwana.Cli.Commands.Assets;
using Gondwana.Tooling.Assets;

namespace Gondwana.Cli.Commands.Definitions;

/// <summary>Bounded, detached access to a single document and its direct dependencies.</summary>
internal sealed class NativeDefinitionReader : IDisposable
{
    private readonly NativeDefinitionSettings _settings;
    private readonly CancellationToken _token;
    private readonly string _file;
    private readonly string _root;
    private readonly Dictionary<string, string> _credentials;
    private readonly Dictionary<string, AssetsFile> _archives = new(DefinitionReferenceDiscovery.Paths);

    internal NativeDefinitionReader(NativeDefinitionSettings settings, CancellationToken token)
    {
        _settings = settings;
        _token = token;
        _file = Path.GetFullPath(settings.File);
        _root = Path.GetFullPath(settings.Root ?? Path.GetDirectoryName(_file)!);
        _credentials = AssetCommandCredentials.Load(settings.Credentials);

        if (!Directory.Exists(_root))
            throw new DirectoryNotFoundException($"Dependency root not found: {_root}");
    }

    internal AssetLocation Input(AssetTypes type)
    {
        CheckPath(_file);

        if (_settings.Entry is null && AssetImportPlan.InferType(_file) != type)
            throw new ArgumentException("Input filename does not match the selected native definition type. Use --entry for packed content.");

        if (_settings.Entry is null && _settings.Password is not null)
            throw new ArgumentException("--password requires a packed input selected with --entry.");

        return new(type, _file, _settings.Entry);
    }

    internal byte[] Read(AssetLocation location)
    {
        _token.ThrowIfCancellationRequested();
        CheckPath(location.Path);

        if (location.AssetEntryName is null)
        {
            var inferred = AssetImportPlan.InferType(location.Path);

            if (DefinitionReferenceDiscovery.Native(inferred) && inferred != location.AssetType)
                throw new InvalidDataException($"Incompatible dependency type: {location}.");

            return File.ReadAllBytes(location.Path);
        }

        SafeFilePath.ValidateRelative(location.AssetEntryName);
        var archive = OpenArchive(location.Path);
        var entry = archive.GetAllEntries().SingleOrDefault(e =>
                        e.AssetType == location.AssetType &&
                        StringComparer.OrdinalIgnoreCase.Equals(e.AssetName, location.AssetEntryName))
                    ?? throw new FileNotFoundException($"Exact typed entry not found: {location}");

        using var stream = archive.Get(entry.AssetType, entry.AssetName)!;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    internal (AssetLocation Location, byte[] Bytes) Resolve(
        AssetLocation owner,
        AssetLocation? target,
        AssetTypes type,
        string? selector, bool stateMachine)
    {
        if (target is not null)
            return (target, Read(target));

        // The containing archive is an explicit inventory. Loose documents do not
        // implicitly search unrelated files or consult the runtime registry.
        if (owner.AssetEntryName is null)
            throw new InvalidDataException(
                $"No explicit source for {type} '{selector}'. Declare its source or use assets references with a project scope.");

        var archive = OpenArchive(owner.Path);
        var matches = new List<(AssetLocation Location, byte[] Bytes)>();

        foreach (var entry in archive.GetAllEntries().Where(e => e.AssetType == type))
        {
            _token.ThrowIfCancellationRequested();
            var candidate = new AssetLocation(type, owner.Path, entry.AssetName);
            var bytes = Read(candidate);
            var document = PackDefinitionDocument.Read(type, bytes, entry.AssetName);

            if (selector is not null && document is not null && document.ContainsMember(selector,
                    type is AssetTypes.AnimationDefinition or AssetTypes.SpriteDefinition ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal, stateMachine))
                matches.Add((candidate, bytes));
        }

        if (matches.Count != 1)
            throw new InvalidDataException(
                $"Expected one {type} member '{selector}' in the containing archive, found {matches.Count}.");

        return matches[0];
    }

    private void CheckPath(string path)
    {
        // Resolve only within the explicitly authorized root, including link checks.
        var relative = Path.GetRelativePath(_root, Path.GetFullPath(path));
        SafeFilePath.Resolve(_root, relative);
        DefinitionReferenceDiscovery.CheckPath(path);
    }

    private AssetsFile OpenArchive(string path)
    {
        CheckPath(path);

        if (_archives.TryGetValue(path, out var existing))
            return existing;

        var password = DefinitionReferenceDiscovery.Paths.Equals(path, _file)
            ? _settings.Password ?? _credentials.GetValueOrDefault(path)
            : _credentials.GetValueOrDefault(path);

        AssetsFile.Validate(path, password);
        var archive = AssetsFile.LoadOrCreate(path, password, false, register: false);

        try
        {
            foreach (var entry in archive.GetAllEntries())
                SafeFilePath.ValidateRelative(entry.AssetName);

            _archives.Add(path, archive);
            return archive;
        }
        catch
        {
            archive.Dispose();
            throw;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var archive in _archives.Values)
            archive.Dispose();

        _archives.Clear();
    }
}
