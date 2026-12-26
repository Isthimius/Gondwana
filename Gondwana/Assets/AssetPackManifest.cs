using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Gondwana.Assets;

/// <summary>Identifies one direct prerequisite of an asset pack, pinned to an exact version.</summary>
public sealed class AssetPackDependency
{
    /// <summary>Gets or sets the supplying pack's stable ID.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the required version, without wildcards or ranges.</summary>
    public string Version { get; set; } = string.Empty;
}

/// <summary>Describes an optional reusable pack inside an ordinary GAF archive.</summary>
/// <remarks>Reading metadata does not register runtime assets, open dependencies or change the archive.</remarks>
public sealed partial class AssetPackManifest
{
    /// <summary>The reserved root entry name in <see cref="AssetTypes.Misc"/>.</summary>
    public const string EntryName = "gondwana.pack.json";

    /// <summary>The supported manifest schema version.</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>Gets or sets the metadata schema version, independent of the pack version.</summary>
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>Gets or sets the stable lowercase ID used by consumers.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets this release's exact version.</summary>
    public string Version { get; set; } = string.Empty;

    /// <summary>Gets or sets the human-readable name.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Gets or sets the creator's name.</summary>
    public string? Author { get; set; }

    /// <summary>Gets or sets the summary of the pack's contents.</summary>
    public string? Description { get; set; }

    /// <summary>Gets or sets a license identifier or notice.</summary>
    public string? License { get; set; }

    /// <summary>Gets or sets the exact Misc entry containing the license.</summary>
    public string? LicenseEntry { get; set; }

    /// <summary>Gets or sets the exact Image entry containing the preview.</summary>
    public string? ThumbnailEntry { get; set; }

    /// <summary>Gets or sets the oldest supported engine version (major.minor.patch).</summary>
    public string? MinimumEngineVersion { get; set; }

    /// <summary>Gets or sets direct dependencies. A pack may be self-contained.</summary>
    public List<AssetPackDependency> Dependencies { get; set; } = [];

    internal static bool IsManifest(AssetsFileEntry entry) =>
        entry.AssetType == AssetTypes.Misc && string.Equals(entry.AssetName, EntryName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads the exact typed root entry and checks local thumbnail and license references.</summary>
    /// <param name="archive">An open, caller-owned archive.</param>
    /// <returns>The validated manifest, or null if the archive has no manifest.</returns>
    /// <exception cref="InvalidDataException">The manifest is invalid, unsupported or references missing entries.</exception>
    public static AssetPackManifest? Read(AssetsFile archive)
    {
        ArgumentNullException.ThrowIfNull(archive);

        // Get permits a basename fallback. Nested entries and other extensions must never opt an archive in.
        if (!archive.GetAllEntries().Any(IsManifest))
            return null;

        using var stream = archive.Get(AssetTypes.Misc, EntryName)!;
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: false);

        try
        {
            var manifest = Parse(reader.ReadToEnd());
            manifest.ValidateEntries(archive);
            return manifest;
        }
        catch (DecoderFallbackException ex)
        {
            throw new InvalidDataException($"{EntryName} must contain valid UTF-8.", ex);
        }
    }

    /// <summary>Parses and validates the metadata independently of any archive.</summary>
    /// <param name="json">The manifest JSON.</param>
    /// <returns>A new, editable manifest.</returns>
    /// <exception cref="InvalidDataException">The JSON or manifest schema is invalid or unsupported.</exception>
    public static AssetPackManifest Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            // Check the schema first so a future pack gets a version diagnostic even if its fields changed.
            using var document = JsonDocument.Parse(
                json.AsMemory(json.StartsWith('\uFEFF') ? 1 : 0),
                new JsonDocumentOptions { AllowDuplicateProperties = false });
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schemaVersion", out var schema) ||
                schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out var version))
                throw new InvalidDataException($"{EntryName} requires an integer schemaVersion.");

            CheckSchema(version);
            var manifest = root.Deserialize(ManifestJsonContext.Default.AssetPackManifest)!;
            manifest.Validate();
            return manifest;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Invalid {EntryName}. {ex.Message}", ex);
        }
    }

    /// <summary>Validates the manifest and serializes it to camel-case JSON.</summary>
    /// <returns>JSON suitable for the reserved Misc entry.</returns>
    public string ToJson()
    {
        Validate();
        return JsonSerializer.Serialize(this, ManifestJsonContext.Default.AssetPackManifest);
    }

    /// <summary>Checks a stable ID for use as a logical prefix and a portable distribution filename.</summary>
    /// <param name="id">The candidate ID.</param>
    /// <returns>True for lowercase ASCII letters and digits with optional dot or hyphen separators.</returns>
    public static bool IsValidId(string? id) =>
        id is { Length: > 0 and <= 251 } && IdPattern().IsMatch(id) && !DeviceName().IsMatch(id);

    /// <summary>Checks the metadata and direct dependency declarations without resolving other packs.</summary>
    /// <exception cref="InvalidDataException">A field is invalid or the schema is unsupported.</exception>
    public void Validate()
    {
        CheckSchema(SchemaVersion);
        CheckIdentity(Id, Version, string.Empty);

        if (string.IsNullOrWhiteSpace(DisplayName))
            throw new InvalidDataException($"{EntryName} requires a displayName.");

        if (MinimumEngineVersion is not null && !IsNumericVersion(MinimumEngineVersion))
            throw new InvalidDataException($"{EntryName} requires minimumEngineVersion in major.minor.patch form.");

        CheckEntryName(LicenseEntry, "licenseEntry");
        CheckEntryName(ThumbnailEntry, "thumbnailEntry");

        if (string.Equals(LicenseEntry, EntryName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{EntryName} cannot be its own licenseEntry.");

        if (Dependencies is null)
            throw new InvalidDataException($"{EntryName} dependencies must be an array.");

        var ids = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < Dependencies.Count; i++)
        {
            var dependency = Dependencies[i] ??
                throw new InvalidDataException($"{EntryName} dependencies[{i}] must be an object.");
            CheckIdentity(dependency.Id, dependency.Version, $"dependencies[{i}].");

            if (dependency.Id == Id)
                throw new InvalidDataException($"{EntryName} pack '{Id}' cannot depend on itself.");

            if (!ids.Add(dependency.Id))
                throw new InvalidDataException($"{EntryName} contains duplicate dependency '{dependency.Id}'.");
        }
    }

    /// <summary>Verifies local entry references using the same full typed keys as the archive.</summary>
    /// <param name="archive">The archive supplying the referenced entries.</param>
    /// <exception cref="InvalidDataException">A named license or thumbnail is missing or has the wrong type.</exception>
    public void ValidateEntries(AssetsFile archive)
    {
        ArgumentNullException.ThrowIfNull(archive);

        if (LicenseEntry is null && ThumbnailEntry is null)
            return;

        var entries = archive.GetAllEntries().ToHashSet();

        if (LicenseEntry is not null && !entries.Contains(new() { AssetType = AssetTypes.Misc, AssetName = LicenseEntry }))
            throw new InvalidDataException($"{EntryName} licenseEntry requires the exact Misc entry '{LicenseEntry}'.");

        if (ThumbnailEntry is not null && !entries.Contains(new() { AssetType = AssetTypes.Image, AssetName = ThumbnailEntry }))
            throw new InvalidDataException($"{EntryName} thumbnailEntry requires the exact Image entry '{ThumbnailEntry}'.");
    }

    private static void CheckSchema(int version)
    {
        if (version != CurrentSchemaVersion)
            throw new InvalidDataException(
                $"Unsupported {EntryName} schemaVersion {version}. This reader supports schemaVersion {CurrentSchemaVersion}.");
    }

    private static void CheckIdentity(string id, string version, string prefix)
    {
        if (!IsValidId(id))
            throw new InvalidDataException(
                $"Invalid {EntryName} {prefix}id '{id}'. Use a portable lowercase ID such as 'siege.fortifications'.");

        if (string.IsNullOrEmpty(version) || VersionPattern().Match(version) is not { Success: true } match ||
            !IsNumericVersion(match.Groups["core"].Value))
            throw new InvalidDataException($"{EntryName} {prefix}version must be exact, for example '1.0.0'.");
    }

    private static bool IsNumericVersion(string value) =>
        System.Version.TryParse(value, out var parsed) && parsed.Build >= 0 && parsed.Revision < 0 && parsed.ToString() == value;

    private static void CheckEntryName(string? entry, string field)
    {
        if (entry is not null && (string.IsNullOrWhiteSpace(entry) || entry.Contains(':') || entry.Contains('\\') ||
            entry.Any(char.IsControl) || entry.Split('/').Any(part => part is "" or "." or "..")))
            throw new InvalidDataException($"{EntryName} {field} must be a relative entry name within this archive.");
    }

    [GeneratedRegex(@"\A[a-z0-9]+(?:[.-][a-z0-9]+)*\z")]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"\A(?:con|prn|aux|nul|com[1-9]|lpt[1-9])(?:\.|\z)")]
    private static partial Regex DeviceName();

    [GeneratedRegex(@"\A(?<core>[0-9]+\.[0-9]+\.[0-9]+)(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?\z")]
    private static partial Regex VersionPattern();
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = true)]
[JsonSerializable(typeof(AssetPackManifest))]
internal sealed partial class ManifestJsonContext : JsonSerializerContext;
