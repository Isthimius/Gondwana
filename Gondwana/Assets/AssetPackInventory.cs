using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gondwana.Assets;

/// <summary>One project-local archive. The original hash guards local edits during updates.</summary>
public sealed record InstalledAssetPack(string Id, string Version, string Sha256, bool IsRoot)
{
    /// <summary>Relative path for desktop staging and browser requests, below the assets directory.</summary>
    [JsonIgnore]
    public string RelativePath => $"packs/{Id}.gaf";
}

/// <summary>Portable project inventory, stored alongside the game's own archive when packs are installed.</summary>
public sealed class AssetPackInventory
{
    public const string FileName = "packs.json";
    public int SchemaVersion { get; init; } = 1;
    public List<InstalledAssetPack> Packs { get; init; } = [];

    /// <summary>Reads an inventory without opening or registering the archives it names.</summary>
    public static AssetPackInventory Read(Stream stream)
    {
        var result = JsonSerializer.Deserialize(stream, InventoryJsonContext.Default.AssetPackInventory)
            ?? throw new InvalidDataException("Empty asset pack inventory.");
        result.Validate();
        return result;
    }

    /// <summary>Returns the UTF-8 bytes of a validated inventory.</summary>
    public byte[] ToBytes()
    {
        Validate();
        return JsonSerializer.SerializeToUtf8Bytes(this, InventoryJsonContext.Default.AssetPackInventory);
    }

    private void Validate()
    {
        if (SchemaVersion != 1 || Packs is null)
            throw new InvalidDataException("Expected a schemaVersion 1 asset pack inventory.");

        var ids = new HashSet<string>(StringComparer.Ordinal);

        foreach (var pack in Packs)
        {
            if (pack is null || !AssetPackManifest.IsValidId(pack.Id) || !ids.Add(pack.Id) ||
                string.IsNullOrWhiteSpace(pack.Version) ||
                pack.Sha256 is not { Length: 64 } || !pack.Sha256.All(char.IsAsciiHexDigit))
                throw new InvalidDataException("Invalid or duplicate pack in the project inventory.");
        }

        if (Packs.Count > 0 && !Packs.Any(pack => pack.IsRoot))
            throw new InvalidDataException("The inventory has no selected root packs.");
    }

    /// <summary>Checks the identities and versions of the staged archives before any registrations.</summary>
    public void Verify(IEnumerable<AssetPackManifest> manifests)
    {
        Validate();
        var ordered = AssetPackLoadOrder.Resolve(manifests);

        if (!ordered.Select(pack => (pack.Id, pack.Version)).SequenceEqual(Packs.Select(pack => (pack.Id, pack.Version))))
            throw new InvalidDataException("Staged packs differ from the project inventory or its dependency order.");

        // A stale root flag must not turn an unrelated installed file into a removal candidate.
        var required = Packs.Where(item => item.IsRoot).Select(item => item.Id).ToHashSet(StringComparer.Ordinal);

        foreach (var pack in ordered.Reverse())
        {
            if (!required.Contains(pack.Id))
                throw new InvalidDataException($"Installed pack '{pack.Id}' is unreachable from the selected roots. Review {FileName}.");

            foreach (var dependency in pack.Dependencies)
                required.Add(dependency.Id);
        }
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false,
    WriteIndented = true)]
[JsonSerializable(typeof(AssetPackInventory))]
internal sealed partial class InventoryJsonContext : JsonSerializerContext;
