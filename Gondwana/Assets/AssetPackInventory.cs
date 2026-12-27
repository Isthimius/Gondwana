using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Gondwana.Assets;

/// <summary>A startup archive relative to assets/. Only CLI installs carry an edit check.</summary>
public sealed record InstalledAssetPack(
    [property: JsonPropertyName("fileName")] string RelativePath,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Sha256 = null)
{
    [JsonIgnore]
    public string FileName => Path.GetFileName(RelativePath);
}

/// <summary>The ordered list of GAFs to load at startup, including the game's own GAF.</summary>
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
            throw new InvalidDataException("Expected an array of startup GAFs.");

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var pack in Packs)
        {
            if (pack is null || !IsValidFileName(pack.FileName) ||
                (pack.RelativePath != pack.FileName && pack.RelativePath != $"packs/{pack.FileName}") ||
                !names.Add(pack.RelativePath))
                throw new InvalidDataException("Expected a unique GAF filename or packs/<filename>.gaf.");

            if (pack.Sha256 is { } hash &&
                (pack.RelativePath == pack.FileName || hash.Length != 64 || !hash.All(char.IsAsciiHexDigit)))
                throw new InvalidDataException($"Invalid install hash for '{pack.RelativePath}'.");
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
