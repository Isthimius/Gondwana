using System.Globalization;
using System.Text.Json;
using Color = System.Drawing.Color;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Application preferences, deliberately separate from native document serialization.</summary>
internal sealed class OverlaySettings
{
    private static readonly Lazy<OverlaySettings> Shared = new(() => LoadWithLegacyFallback(
        Path.Combine(
            AppContext.BaseDirectory,
            "Gondwana.Tooling.Studio.Tilesheets.WinForms.settings.json")));

    /// <summary>Gets the shared settings loaded lazily from the application directory.</summary>
    public static OverlaySettings Default => Shared.Value;

    private readonly Dictionary<OverlayKind, Color> _colors = new()
    {
        [OverlayKind.Regions] = Color.SlateBlue,
        [OverlayKind.SelectedRegion] = Color.DeepSkyBlue,
        [OverlayKind.Frames] = Color.SeaGreen,
        [OverlayKind.SelectedFrame] = Color.White,
        [OverlayKind.Margin] = Color.Goldenrod,
        [OverlayKind.Padding] = Color.DimGray,
        [OverlayKind.Overhang] = Color.Orchid,
        [OverlayKind.Collision] = Color.Tomato,
        [OverlayKind.Origin] = Color.SlateGray,
        [OverlayKind.Anchor] = Color.Gold
    };

    /// <summary>Gets the full path used to load and save these application preferences.</summary>
    public string FilePath { get; }

    /// <summary>Gets a settings-load warning, or null after a successful load or save.</summary>
    public string? Warning { get; private set; }

    /// <summary>Occurs synchronously after an overlay color is successfully persisted and updated in memory.</summary>
    public event EventHandler? Changed;

    private OverlaySettings(string path) => FilePath = Path.GetFullPath(path);

    /// <summary>Gets the configured color for an overlay.</summary>
    /// <param name="kind">The overlay whose color is requested.</param>
    public Color this[OverlayKind kind] => _colors[kind];

    /// <summary>Loads recognized overlay colors from JSON, retaining defaults for missing or invalid values.</summary>
    /// <param name="path">Settings file path; a missing file uses defaults without a warning.</param>
    /// <returns>Settings with a warning for malformed content or read failures.</returns>
    public static OverlaySettings Load(string path)
    {
        var settings = new OverlaySettings(path);

        try
        {
            if (!File.Exists(settings.FilePath))
                return settings;

            var data = JsonSerializer.Deserialize<SettingsData>(File.ReadAllText(settings.FilePath));

            if (data?.OverlayColors is null)
                throw new JsonException("OverlayColors is missing.");

            foreach (var (key, value) in data.OverlayColors)
            {
                if (!Enum.TryParse<OverlayKind>(key, out var kind) || !Enum.IsDefined(kind))
                    continue;

                if (value is { Length: 7 } && value[0] == '#' &&
                    int.TryParse(
                        value.AsSpan(1),
                        NumberStyles.HexNumber,
                        CultureInfo.InvariantCulture,
                        out int rgb))
                    settings._colors[kind] = Color.FromArgb(
                        255,
                        (rgb >> 16) & 255,
                        (rgb >> 8) & 255,
                        rgb & 255);
                else
                    settings.Warning =
                        "Some overlay colors in the settings file are invalid; defaults are being used for those colors.";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            settings.Warning = "Could not load overlay settings; using defaults. " + ex.Message;
        }

        return settings;
    }

    /// <summary>Reads the previous standalone editor's color preferences if the renamed file does not exist.</summary>
    /// <remarks>The current filename takes precedence; legacy data remains untouched as a backup.
    /// On the next color change, preferences are saved under the new filename.</remarks>
    internal static OverlaySettings LoadWithLegacyFallback(string path)
    {
        var current = Load(path);

        if (File.Exists(current.FilePath))
            return current;

        var legacyPath = Path.Combine(
            Path.GetDirectoryName(current.FilePath)!,
            "Gondwana.Tooling.Tilesheets.WinForms.settings.json");

        if (!File.Exists(legacyPath))
            return current;

        var legacy = Load(legacyPath);

        foreach (var (kind, color) in legacy._colors)
            current._colors[kind] = color;

        current.Warning = legacy.Warning;
        return current;
    }

    /// <summary>Persists an opaque RGB color before updating memory, clears the warning, and raises the change event.</summary>
    /// <param name="kind">The overlay to recolor.</param>
    /// <param name="color">The new color; its alpha component is ignored.</param>
    /// <remarks>Write failures propagate without changing the in-memory setting.</remarks>
    public void SetColor(OverlayKind kind, Color color)
    {
        // Persist first so failures cannot silently leave the UI claiming a saved preference.
        var colors = _colors.ToDictionary(pair => pair.Key.ToString(), pair => Hex(pair.Value));
        colors[kind.ToString()] = Hex(color);
        string temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            File.WriteAllText(
                temporary,
                JsonSerializer.Serialize(
                    new SettingsData { OverlayColors = colors },
                    new JsonSerializerOptions { WriteIndented = true }));

            File.Move(temporary, FilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }

        _colors[kind] = Color.FromArgb(color.R, color.G, color.B);
        Warning = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    private sealed class SettingsData
    {
        /// <summary>Gets or sets the serialized map from overlay-kind names to hexadecimal RGB colors.</summary>
        public Dictionary<string, string>? OverlayColors { get; set; }
    }
}
