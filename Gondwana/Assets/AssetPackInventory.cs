using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Gondwana.Assets;

/// <summary>One project-local archive. The original hash guards local edits during updates.</summary>
public sealed record InstalledAssetPack(string FileName, string Sha256)
{
    /// <summary>Relative path for desktop staging and browser requests, below the assets directory.</summary>
    [JsonIgnore]
    public string RelativePath => $"packs/{FileName}";
}

/// <summary>Portable project inventory, stored alongside the game's own archive when packs are installed.</summary>
public sealed class AssetPackInventory
{
    public const string FileName = "packs.json";

    [JsonRequired]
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

    /// <summary>Checks a single portable GAF filename for desktop staging and browser requests.</summary>
    public static bool IsValidFileName(string? name) =>
        name is { Length: <= 255 } &&
        Regex.IsMatch(name, @"\A[A-Za-z0-9_-][A-Za-z0-9_. -]*\.[gG][aA][fF]\z") &&
        !Regex.IsMatch(name.ToUpperInvariant(), @"\A(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9]) *\.");

    private void Validate()
    {
        if (Packs is null)
            throw new InvalidDataException("Expected an array of installed GAFs.");

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var pack in Packs)
        {
            if (pack is null || !IsValidFileName(pack.FileName) || !names.Add(pack.FileName) ||
                pack.Sha256 is not { Length: 64 } || !pack.Sha256.All(char.IsAsciiHexDigit))
                throw new InvalidDataException("Invalid or duplicate GAF in the project inventory.");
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
