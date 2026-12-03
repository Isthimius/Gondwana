using Newtonsoft.Json.Linq;

namespace Gondwana.Serialization;

// Owned by the materialized object (or collection manager), never by a global name map.
// Source fidelity compares the complete captured representation, including optional authoring sources.
// Runtime equivalence is a separate, weaker question and never authorizes physical-source preservation.
internal sealed class DefinitionProvenance
{
    internal string? FilePath { get; }
    internal string? AssetsFilePath { get; }
    internal string? AssetEntryName { get; }

    /// <summary>Gets the logical member identity within the physical source.</summary>
    internal string? DefinitionIdentity { get; }

    private readonly JToken _baseline;
    private readonly Type _definitionType;
    private JToken? _runtimeBaseline;
    private readonly (string? Directory, string? Archive) _runtimeContext;

    private DefinitionProvenance(
        string? filePath,
        string? assetsFilePath,
        string? entryName,
        object definition,
        string? definitionIdentity)
    {
        FilePath = string.IsNullOrWhiteSpace(filePath) ? null : Path.GetFullPath(filePath);
        AssetsFilePath = string.IsNullOrWhiteSpace(assetsFilePath) ? null : Path.GetFullPath(assetsFilePath);
        AssetEntryName = entryName;
        DefinitionIdentity = definitionIdentity;
        _baseline = JToken.FromObject(definition);
        _definitionType = definition.GetType();
        _runtimeContext = DefinitionRuntimeProjection.Context(definition);
    }

    /// <summary>Captures one runtime member's baseline and physical source.</summary>
    /// <param name="filePath">The loose document path, if any.</param>
    /// <param name="assetsFilePath">The archive path, if any.</param>
    /// <param name="entryName">The typed document entry name.</param>
    /// <param name="capture">Captures the member's complete representable definition, including authoring references.</param>
    /// <param name="definitionIdentity">The logical member identity.</param>
    /// <returns>Owned provenance, or null for an anonymous source.</returns>
    internal static DefinitionProvenance? Capture(
        string? filePath,
        string? assetsFilePath,
        string? entryName,
        Func<object> capture,
        string? definitionIdentity = null)
    {
        if (string.IsNullOrWhiteSpace(filePath) &&
            (string.IsNullOrWhiteSpace(assetsFilePath) || string.IsNullOrWhiteSpace(entryName)))
            return null;

        return new(
            filePath,
            assetsFilePath,
            entryName,
            capture(),
            definitionIdentity);
    }

    /// <summary>Conservatively checks the complete captured representation before reusing a physical source.</summary>
    internal bool MatchesSource(object definition) =>
        definition.GetType() == _definitionType && JToken.DeepEquals(_baseline, JToken.FromObject(definition));

    /// <summary>Compares only runtime-relevant data. This does not establish physical source fidelity.</summary>
    internal bool MatchesRuntime(object definition)
    {
        if (definition.GetType() != _definitionType)
            return false;

        _runtimeBaseline ??= DefinitionRuntimeProjection.Create(_baseline.DeepClone(), _definitionType, _runtimeContext);
        return JToken.DeepEquals(
            _runtimeBaseline,
            DefinitionRuntimeProjection.Create(definition));
    }
}

// Captures the actual input location separately from user-editable authoring provenance.
// Editing a loaded definition before materializing it invalidates source preservation.
internal sealed class DefinitionLoadStamp
{
    private readonly JToken? _definition;
    private readonly string? _filePath;
    private readonly string? _assetsFilePath;
    private readonly string? _entryName;
    private readonly string? _definitionIdentity;

    /// <summary>Gets the actual containing archive path, if loaded from a named archive.</summary>
    internal string? AssetsFilePath => _assetsFilePath;

    /// <summary>Gets the actual physical source directory independently of editable authoring metadata.</summary>
    internal string? ReferenceBaseDirectory => _filePath is not null ? Path.GetDirectoryName(_filePath) :
        _assetsFilePath is not null ? Path.GetDirectoryName(_assetsFilePath) : null;

    /// <summary>Records the parsed member and its actual input location.</summary>
    /// <param name="definition">The parsed member baseline.</param>
    /// <param name="filePath">The loose document path.</param>
    /// <param name="assetsFilePath">The archive path.</param>
    /// <param name="entryName">The typed document entry name.</param>
    /// <param name="definitionIdentity">The logical member identity.</param>
    /// <param name="captureBaseline">Whether to retain a complete fidelity baseline; physical resolution context is always retained.</param>
    internal DefinitionLoadStamp(
        object definition,
        string? filePath = null,
        string? assetsFilePath = null,
        string? entryName = null,
        string? definitionIdentity = null,
        bool captureBaseline = true)
    {
        _filePath = string.IsNullOrWhiteSpace(filePath) ? null : Path.GetFullPath(filePath);
        _assetsFilePath = string.IsNullOrWhiteSpace(assetsFilePath) ? null : Path.GetFullPath(assetsFilePath);
        _entryName = entryName;
        _definitionIdentity = definitionIdentity;

        if (captureBaseline && (_filePath is not null ||
                                (_assetsFilePath is not null && !string.IsNullOrWhiteSpace(_entryName))))
            _definition = JToken.FromObject(definition);
    }

    internal DefinitionProvenance? Materialized(object definition, Func<object> capture) =>
        _definition is not null && JToken.DeepEquals(_definition, JToken.FromObject(definition))
            ? DefinitionProvenance.Capture(
                _filePath,
                _assetsFilePath,
                _entryName,
                capture,
                _definitionIdentity)
            : null;
}
