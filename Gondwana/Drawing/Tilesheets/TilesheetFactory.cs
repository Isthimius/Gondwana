using Gondwana.Assets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Serialization;
using SkiaSharp;

namespace Gondwana.Drawing.Tilesheets;

/// <summary>
/// Provides factory methods for creating <see cref="Tilesheet"/> instances from supported sources.
/// </summary>
internal static class TilesheetFactory
{
    #region factory methods

    internal static Tilesheet FromBitmap(string name, SKBitmap bitmap) => new(name, bitmap);

    internal static Tilesheet FromStream(string name, Stream stream) => new(name, stream);

    internal static Tilesheet FromImageFile(string name, string imageFilePath) => new(name, imageFilePath);

    internal static Tilesheet FromAssetsFile(AssetsFile assetsFile, string entryName) => new(assetsFile, entryName);

    /// <summary>Materializes a logical member from a loose tilesheet document.</summary>
    /// <param name="gtsPath">The document path.</param>
    /// <param name="name">The member name, or null for a singleton.</param>
    /// <param name="trackProvenance">Whether to capture optional source-fidelity baselines.</param>
    /// <returns>The materialized tilesheet.</returns>
    internal static Tilesheet FromDefinitionFile(string gtsPath, string? name = null, bool trackProvenance = true)
    {
        if (string.IsNullOrWhiteSpace(gtsPath))
            throw new ArgumentException("GTS path must be a non-empty string.", nameof(gtsPath));

        var fullPath = Path.GetFullPath(gtsPath);

        if (!File.Exists(fullPath))
            throw new FileNotFoundException($"GTS file not found: {fullPath}", fullPath);

        var definition = DefinitionDocumentJson.Select(
            TilesheetDefinitionSerializer.Instance.LoadDocumentCore(fullPath, trackProvenance).Definitions,
            definition => definition.Name,
            name);
        return FromDefinition(definition, Path.GetDirectoryName(fullPath), trackProvenance: trackProvenance);
    }

    /// <summary>Materializes a tilesheet and disposes incomplete content on failure.</summary>
    /// <param name="definition">The logical definition.</param>
    /// <param name="baseDirectory">An explicit dependency base, or null to use the actual load location followed by authoring source metadata.</param>
    /// <param name="defaultAssetsFile">The archive for implicit packed image sources.</param>
    /// <param name="trackProvenance">Whether to capture optional source-fidelity baselines.</param>
    /// <returns>The materialized tilesheet.</returns>
    internal static Tilesheet FromDefinition(
        TilesheetDefinition definition,
        string? baseDirectory = null,
        AssetsFile? defaultAssetsFile = null,
        bool trackProvenance = true)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var origin = definition.Source.GtsFilePath ?? definition.Source.AssetsFilePath;

        baseDirectory ??= definition.LoadStamp?.ReferenceBaseDirectory ??
                          (string.IsNullOrWhiteSpace(origin) || !Path.IsPathFullyQualified(origin)
                              ? null
                              : Path.GetDirectoryName(origin));

        var archivePath = definition.LoadStamp?.AssetsFilePath ?? definition.Source.AssetsFilePath;

        if (defaultAssetsFile is null && !string.IsNullOrWhiteSpace(archivePath) &&
            string.IsNullOrWhiteSpace(definition.Image?.FilePath) &&
            string.IsNullOrWhiteSpace(definition.Image?.AssetsFilePath) &&
            !string.IsNullOrWhiteSpace(definition.Image?.AssetEntryName))
            defaultAssetsFile = LoadExistingAssetsFile(ResolvePath(archivePath, baseDirectory));

        var tilesheet = CreateTilesheet(
            definition,
            addDefaultRegion: false,
            baseDirectory,
            defaultAssetsFile);

        try
        {
            foreach (var region in definition.Regions)
            {
                var runtimeRegion = tilesheet.AddRegion(
                    region.Name,
                    region.Area,
                    region.TileSize,
                    region.TilePadding,
                    region.RegionMargin,
                    region.Overhang,
                    region.CollisionAdjust,
                    region.CollisionType);
                runtimeRegion.Navigation = region.Navigation;

                // A missing frame value inherits the region default. A present value is
                // an explicit override, even when it currently equals that default.
                foreach (var frame in region.Frames ?? [])
                {
                    if (frame.Navigation is { } navigation)
                        runtimeRegion.SetFrameNavigation(frame.XTile, frame.YTile, navigation);

                    if (frame.CollisionAdjust is { } adjust)
                    {
                        runtimeRegion.SetFrameCollisionAdjust(
                            frame.XTile,
                            frame.YTile,
                            adjust);
                    }

                    if (frame.CollisionType is { } collisionType)
                    {
                        runtimeRegion.SetFrameCollisionType(
                            frame.XTile,
                            frame.YTile,
                            collisionType);
                    }
                }
            }

            if (definition.Mask is not null)
            {
                tilesheet.ApplyMask(
                    new SKColor(
                        definition.Mask.Red,
                        definition.Mask.Green,
                        definition.Mask.Blue,
                        definition.Mask.Alpha),
                    definition.Mask.Tolerance);
            }
            else if (definition.PremultiplyAlpha)
            {
                tilesheet.ApplyPremultiplyAlpha();
            }

            if (trackProvenance)
                tilesheet.DefinitionProvenance = definition.LoadStamp?.Materialized(
                    definition,
                    () => TilesheetDefinitionSerializer.Instance.FromTilesheet(tilesheet));

            return tilesheet;
        }
        catch
        {
            tilesheet.Dispose();
            throw;
        }
    }

    /// <summary>Materializes a logical member from a typed archive document.</summary>
    /// <param name="assetsFile">The containing archive.</param>
    /// <param name="gtsEntryName">The physical document entry.</param>
    /// <param name="name">The member name, or null for a singleton.</param>
    /// <param name="trackProvenance">Whether to capture optional source-fidelity baselines.</param>
    /// <returns>The materialized tilesheet.</returns>
    internal static Tilesheet FromDefinitionAsset(
        AssetsFile assetsFile,
        string gtsEntryName,
        string? name = null,
        bool trackProvenance = true)
    {
        ArgumentNullException.ThrowIfNull(assetsFile);

        if (string.IsNullOrWhiteSpace(gtsEntryName))
        {
            throw new ArgumentException(
                "GTS asset entry name must be a non-empty string.",
                nameof(gtsEntryName));
        }

        var definition = DefinitionDocumentJson.Select(
            TilesheetDefinitionSerializer.Instance.LoadDocumentCore(assetsFile, gtsEntryName, trackProvenance).Definitions,
            definition => definition.Name,
            name);

        var baseDirectory = string.IsNullOrWhiteSpace(assetsFile.SourcePath)
            ? null
            : Path.GetDirectoryName(Path.GetFullPath(assetsFile.SourcePath));

        return FromDefinition(
            definition,
            baseDirectory,
            defaultAssetsFile: assetsFile,
            trackProvenance: trackProvenance);
    }

    #endregion factory methods

    #region private methods

    private static Tilesheet CreateTilesheet(
        TilesheetDefinition definition,
        bool addDefaultRegion,
        string? baseDirectory = null,
        AssetsFile? defaultAssetsFile = null)
    {
        var image = definition.Image
                    ?? throw new InvalidOperationException(
                        "TilesheetDefinition must specify an image source.");

        ValidateImageDefinition(image, defaultAssetsFile);

        if (!string.IsNullOrWhiteSpace(image.FilePath))
        {
            return new Tilesheet(
                definition.Name,
                ResolvePath(image.FilePath, baseDirectory),
                addDefaultRegion);
        }

        AssetsFile assetsFile;

        if (!string.IsNullOrWhiteSpace(image.AssetsFilePath))
        {
            assetsFile = LoadExistingAssetsFile(
                ResolvePath(image.AssetsFilePath, baseDirectory), defaultAssetsFile);
        }
        else
        {
            assetsFile = defaultAssetsFile!;
        }

        var tilesheet = new Tilesheet(
            assetsFile,
            image.AssetEntryName!,
            addDefaultRegion);

        // The asset entry identifies the image; it is not necessarily the logical
        // name assigned to the tilesheet by the GTS definition.
        tilesheet.Name = definition.Name;

        return tilesheet;
    }

    private static void ValidateImageDefinition(TilesheetImageDefinition image, AssetsFile? defaultAssetsFile)
    {
        var hasFilePath = !string.IsNullOrWhiteSpace(image.FilePath);
        var hasAssetsFilePath = !string.IsNullOrWhiteSpace(image.AssetsFilePath);
        var hasAssetEntryName = !string.IsNullOrWhiteSpace(image.AssetEntryName);

        if (hasFilePath && (hasAssetsFilePath || hasAssetEntryName))
        {
            throw new InvalidOperationException(
                "TilesheetDefinition image source is ambiguous. Image.FilePath cannot be combined with Image.AssetsFilePath or Image.AssetEntryName.");
        }

        if (hasAssetsFilePath && !hasAssetEntryName)
        {
            throw new InvalidOperationException(
                "TilesheetDefinition image specifies an AssetsFilePath but does not specify an AssetEntryName.");
        }

        if (hasFilePath)
            return;

        if (!hasAssetEntryName)
        {
            throw new InvalidOperationException(
                "TilesheetDefinition must specify either Image.FilePath or Image.AssetEntryName.");
        }

        if (!hasAssetsFilePath && defaultAssetsFile is null)
        {
            throw new InvalidOperationException(
                "TilesheetDefinition image specifies an AssetEntryName but does not specify an AssetsFilePath, and no default AssetsFile was provided.");
        }
    }

    private static AssetsFile LoadExistingAssetsFile(string path, AssetsFile? preferred = null)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Assets file path must be a non-empty string.", nameof(path));

        var fullPath = Path.GetFullPath(path);

        var loaded = AssetManager.Instance.FindBySourcePath(fullPath, preferred);

        if (loaded is not null)
            return loaded;

        if (!File.Exists(fullPath))
            throw new FileNotFoundException($"Assets file not found: {fullPath}", fullPath);

        return AssetsFile.LoadOrCreate(fullPath);
    }

    private static string ResolvePath(string path, string? baseDirectory)
    {
        if (Path.IsPathRooted(path) || string.IsNullOrWhiteSpace(baseDirectory))
            return path;

        return Path.GetFullPath(Path.Combine(baseDirectory, path));
    }

    #endregion private methods
}
