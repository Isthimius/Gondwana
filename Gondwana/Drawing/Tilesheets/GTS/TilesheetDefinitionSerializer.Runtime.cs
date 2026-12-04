using Gondwana.Assets;

namespace Gondwana.Drawing.Tilesheets.GTS;

public sealed partial class TilesheetDefinitionSerializer
{
    /// <summary>
    /// Creates a new tilesheet from a GTS definition file and registers it in the registry.
    /// </summary>
    /// <param name="gtsPath">The file path to the GTS (Gondwana Tilesheet) definition file.</param>
    /// <returns>The newly created and registered <see cref="Tilesheet"/>.</returns>
    public Tilesheet LoadTilesheet(string gtsPath) =>
        TilesheetRegistry.Instance.LoadFromDefinitionFile(gtsPath);

    /// <summary>Loads runtime content with optional source-fidelity tracking; required media resolution is unchanged.</summary>
    /// <param name="gtsPath">The physical GTS document path.</param>
    /// <param name="trackProvenance">Whether to retain optional provenance baselines.</param>
    /// <returns>The loaded runtime content.</returns>
    public Tilesheet LoadTilesheet(string gtsPath, bool trackProvenance) =>
        TilesheetRegistry.Instance.LoadFromDefinitionFile(gtsPath, trackProvenance);

    /// <summary>
    /// Creates a new tilesheet from a tilesheet definition object and registers it in the registry.
    /// </summary>
    /// <param name="definition">The tilesheet definition containing configuration and metadata.</param>
    /// <param name="baseDirectory">The optional dependency base. If null, the actual load location or authoring source is used, falling back to the current directory for anonymous definitions.</param>
    /// <returns>The newly created and registered <see cref="Tilesheet"/>.</returns>
    public Tilesheet ToTilesheet(TilesheetDefinition definition, string? baseDirectory = null) =>
        TilesheetRegistry.Instance.LoadFromDefinition(definition, baseDirectory);

    /// <summary>Loads runtime content with optional source-fidelity tracking; required media resolution is unchanged.</summary>
    /// <param name="definition">The tilesheet definition to materialize.</param>
    /// <param name="baseDirectory">An explicit media directory, or null to use the actual load location followed by source metadata.</param>
    /// <param name="trackProvenance">Whether to retain optional provenance baselines.</param>
    /// <returns>The loaded runtime content.</returns>
    public Tilesheet ToTilesheet(TilesheetDefinition definition, string? baseDirectory, bool trackProvenance) =>
        TilesheetRegistry.Instance.LoadFromDefinition(definition, baseDirectory, trackProvenance);

    /// <summary>
    /// Creates a new tilesheet from a GTS definition stored as an entry in an assets file and registers it in the registry.
    /// </summary>
    /// <param name="assetsFile">The assets file containing the GTS definition entry.</param>
    /// <param name="gtsEntryName">The name of the GTS definition entry within the assets file.</param>
    /// <returns>The newly created and registered <see cref="Tilesheet"/>.</returns>
    public Tilesheet LoadTilesheet(AssetsFile assetsFile, string gtsEntryName) =>
        TilesheetRegistry.Instance.LoadFromDefinitionAsset(assetsFile, gtsEntryName);

    /// <summary>Loads runtime content with optional source-fidelity tracking; required media resolution is unchanged.</summary>
    /// <param name="assetsFile">The containing asset archive.</param>
    /// <param name="gtsEntryName">The typed GTS document entry name.</param>
    /// <param name="trackProvenance">Whether to retain optional provenance baselines.</param>
    /// <returns>The loaded runtime content.</returns>
    public Tilesheet LoadTilesheet(AssetsFile assetsFile, string gtsEntryName, bool trackProvenance) =>
        TilesheetRegistry.Instance.LoadFromDefinitionAsset(assetsFile, gtsEntryName, trackProvenance);

    /// <summary>Loads and registers one selected logical tilesheet.</summary>
    /// <param name="gtsPath">The physical GTS path.</param>
    /// <param name="tilesheetName">The logical tilesheet name.</param>
    /// <returns>The registered tilesheet.</returns>
    public Tilesheet LoadTilesheet(string gtsPath, string tilesheetName) =>
        TilesheetRegistry.Instance.LoadFromDefinitionFile(gtsPath, tilesheetName);

    /// <summary>Loads runtime content with optional source-fidelity tracking; required media resolution is unchanged.</summary>
    /// <param name="gtsPath">The physical GTS document path.</param>
    /// <param name="tilesheetName">The logical tilesheet name within the document.</param>
    /// <param name="trackProvenance">Whether to retain optional provenance baselines.</param>
    /// <returns>The loaded runtime content.</returns>
    public Tilesheet LoadTilesheet(string gtsPath, string tilesheetName, bool trackProvenance) =>
        TilesheetRegistry.Instance.LoadFromDefinitionFile(gtsPath, tilesheetName, trackProvenance);

    /// <summary>Creates all tilesheets before committing them to the registry.</summary>
    /// <param name="gtsPath">The physical GTS path.</param>
    /// <returns>The registered tilesheets in document order.</returns>
    public IReadOnlyList<Tilesheet> LoadAllTilesheets(string gtsPath) =>
        TilesheetRegistry.Instance.LoadAllFromDefinitionFile(gtsPath);

    /// <summary>Loads runtime content with optional source-fidelity tracking; required media resolution is unchanged.</summary>
    /// <param name="gtsPath">The physical GTS document path.</param>
    /// <param name="trackProvenance">Whether to retain optional provenance baselines.</param>
    /// <returns>The loaded runtime content.</returns>
    public IReadOnlyList<Tilesheet> LoadAllTilesheets(string gtsPath, bool trackProvenance) =>
        TilesheetRegistry.Instance.LoadAllFromDefinitionFile(gtsPath, trackProvenance);

    /// <summary>Loads and registers one selected logical tilesheet.</summary>
    /// <param name="assetsFile">The archive.</param>
    /// <param name="gtsEntryName">The physical entry name.</param>
    /// <param name="tilesheetName">The logical tilesheet name.</param>
    /// <returns>The registered tilesheet.</returns>
    public Tilesheet LoadTilesheet(AssetsFile assetsFile, string gtsEntryName, string tilesheetName) =>
        TilesheetRegistry.Instance.LoadFromDefinitionAsset(assetsFile, gtsEntryName, tilesheetName);

    /// <summary>Loads runtime content with optional source-fidelity tracking; required media resolution is unchanged.</summary>
    /// <param name="assetsFile">The containing asset archive.</param>
    /// <param name="gtsEntryName">The typed GTS document entry name.</param>
    /// <param name="tilesheetName">The logical tilesheet name within the document.</param>
    /// <param name="trackProvenance">Whether to retain optional provenance baselines.</param>
    /// <returns>The loaded runtime content.</returns>
    public Tilesheet LoadTilesheet(
        AssetsFile assetsFile,
        string gtsEntryName,
        string tilesheetName,
        bool trackProvenance) =>
        TilesheetRegistry.Instance.LoadFromDefinitionAsset(assetsFile, gtsEntryName, tilesheetName, trackProvenance);

    /// <summary>Creates all tilesheets before committing them to the registry.</summary>
    /// <param name="assetsFile">The archive.</param>
    /// <param name="gtsEntryName">The physical entry name.</param>
    /// <returns>The registered tilesheets in document order.</returns>
    public IReadOnlyList<Tilesheet> LoadAllTilesheets(AssetsFile assetsFile, string gtsEntryName) =>
        TilesheetRegistry.Instance.LoadAllFromDefinitionAsset(assetsFile, gtsEntryName);

    /// <summary>Loads runtime content with optional source-fidelity tracking; required media resolution is unchanged.</summary>
    /// <param name="assetsFile">The containing asset archive.</param>
    /// <param name="gtsEntryName">The typed GTS document entry name.</param>
    /// <param name="trackProvenance">Whether to retain optional provenance baselines.</param>
    /// <returns>The loaded runtime content.</returns>
    public IReadOnlyList<Tilesheet> LoadAllTilesheets(AssetsFile assetsFile, string gtsEntryName, bool trackProvenance) =>
        TilesheetRegistry.Instance.LoadAllFromDefinitionAsset(assetsFile, gtsEntryName, trackProvenance);
}
