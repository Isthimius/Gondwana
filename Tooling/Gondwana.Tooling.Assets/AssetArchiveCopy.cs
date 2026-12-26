using Gondwana.Assets;

namespace Gondwana.Tooling.Assets;

/// <summary>Copies an in-memory GAF with portable outbound references, without changing inbound references or the source.</summary>
public static class AssetArchiveCopy
{
    /// <summary>Saves a new archive using its final destination for every reference calculation.</summary>
    /// <param name="source">Borrowed archive, including unsaved entries.</param>
    /// <param name="destination">New file path; existing destinations are rejected.</param>
    /// <param name="password">New archive password.</param>
    /// <param name="encrypt">New archive encryption setting.</param>
    public static void Save(
        AssetsFile source,
        string destination,
        string? password,
        bool encrypt) =>
        SaveVersioned(
            source,
            destination,
            password,
            encrypt);

    /// <summary>Returns the exact installed staging version so a host never accepts an adjacent external write.</summary>
    internal static byte[] SaveVersioned(
        AssetsFile source,
        string destination,
        string? password,
        bool encrypt) =>
        SaveVersioned(Path.GetFullPath(source.SourcePath!), AssetImportPlan.Snapshot(source),
            destination, password, encrypt, null);

    internal static byte[] SaveVersioned(
        string sourcePath,
        IReadOnlyDictionary<AssetsFileEntry, byte[]> contents,
        string destination,
        string? password,
        bool encrypt,
        Action? beforeInstall)
    {
        destination = Path.GetFullPath(destination);
        DefinitionReferenceDiscovery.CheckPath(destination);

        if (File.Exists(destination) || Directory.Exists(destination))
            throw new IOException($"Copy destination exists: {destination}.");

        var transformed = RelocateEntries(sourcePath, contents, destination);
        return AssetArchivePersistence.Commit(transformed, destination, null, password, encrypt, beforeInstall);
    }

    internal static Dictionary<AssetsFileEntry, byte[]> RelocateEntries(
        string sourcePath,
        IReadOnlyDictionary<AssetsFileEntry, byte[]> contents,
        string destination)
    {
        var mappings = contents.Keys.Select(key => new ReferenceRelocation(
            new(key.AssetType, sourcePath, key.AssetName),
            new(key.AssetType, destination, key.AssetName))).ToArray();

        return contents.ToDictionary(
            pair => pair.Key,
            pair =>
                PackDefinitionDocument.Read(pair.Key.AssetType, pair.Value, pair.Key.AssetName)?.Relocate(
                    new(pair.Key.AssetType, sourcePath, pair.Key.AssetName),
                    new(pair.Key.AssetType, destination, pair.Key.AssetName),
                    mappings,
                    false) ?? pair.Value);
    }
}
