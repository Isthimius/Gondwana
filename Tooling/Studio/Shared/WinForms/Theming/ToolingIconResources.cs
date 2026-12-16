using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Theming;

/// <summary>Identifies the artwork collection independently of its packaging.</summary>
public enum IconProvider
{
    Oxygen,
    Icons8,
    Godot,
    VisualStudioCode
}

/// <summary>Loads shared PNG artwork as independently owned, DPI-sized bitmaps.</summary>
public static class ToolingIconResources
{
    public const string GafFileName = "icons8-unpack-luggage.png";

    /// <summary>Shared artwork for sprite files, placements, and authoring commands.</summary>
    public const string SpriteFileName = "icons8-alien-monster.png";

    private const string ResourcePrefix = "Gondwana.Tooling.Studio.Shared.WinForms.Theming.assets.";
    private static readonly int[] NativeSizes = [8, 16, 22, 24, 30, 32, 40, 48, 60, 64, 80, 96, 128, 256];
    private static readonly Dictionary<string, string> EmbeddedIcons = typeof(ToolingIconResources).Assembly
        .GetManifestResourceNames()
        .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal))
        .ToDictionary(name => name[ResourcePrefix.Length..].Replace('\\', '/'), StringComparer.Ordinal);

    /// <summary>Returns an owned bitmap sized for the requesting control's effective DPI.</summary>
    public static Bitmap CreateBitmap(string fileName, int pixels)
    {
        Validate(fileName, pixels);

        // Accept the former embedded resource filenames for existing callers.
        if (fileName.StartsWith("icons8-", StringComparison.Ordinal))
        {
            string logicalName = Regex.Replace(fileName, @"-\d+(?=(_\d+|-loose)?\.png$)", "");
            return CreateBitmap(IconProvider.Icons8, logicalName, pixels);
        }

        using var stream = typeof(ToolingIconResources).Assembly.GetManifestResourceStream(ResourcePrefix + fileName)
                           ?? throw new InvalidOperationException($"Missing embedded tooling icon: {fileName}");

        using var source = Image.FromStream(stream);
        return Resize(source, pixels);
    }

    /// <summary>Loads required artwork from a provider, using its theme and native-size variants.</summary>
    public static Bitmap CreateBitmap(IconProvider provider, string fileName, int pixels) =>
        TryCreateBitmap(provider, fileName, pixels)
        ?? throw new InvalidOperationException($"Missing {provider} tooling icon: {fileName}");

    /// <summary>Loads optional artwork, returning null when no variant is available.</summary>
    public static Bitmap? TryCreateBitmap(IconProvider provider, string fileName, int pixels)
    {
        Validate(fileName, pixels);

        using Stream? stream = provider switch
        {
            IconProvider.Oxygen => OpenOxygen(fileName, pixels),
            IconProvider.Icons8 => OpenEmbedded("icons8", fileName, pixels),
            IconProvider.Godot => OpenEmbedded("godot", fileName, pixels),
            IconProvider.VisualStudioCode => OpenEmbedded("vscode", fileName, pixels),
            _ => throw new ArgumentOutOfRangeException(nameof(provider))
        };

        if (stream is null)
            return null;

        using var source = Image.FromStream(stream);
        return Resize(source, pixels);
    }

    private static Stream? OpenOxygen(string fileName, int pixels)
    {
        var path = FindOxygenIcon(fileName, pixels);
        return path is null ? null : File.OpenRead(path);
    }

    private static Stream? OpenEmbedded(string collection, string fileName, int pixels)
    {
        var relative = FindArtwork(fileName, pixels, ToolingAppearance.Current,
            path => EmbeddedIcons.ContainsKey($"{collection}/{path}"));
        return relative is null
            ? null
            : typeof(ToolingIconResources).Assembly.GetManifestResourceStream(EmbeddedIcons[$"{collection}/{relative}"]);
    }

    private static void Validate(string fileName, int pixels)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        if (pixels <= 0)
            throw new ArgumentOutOfRangeException(nameof(pixels));

        if (fileName.Contains('/') || fileName.Contains('\\') ||
            !string.Equals(Path.GetFileName(fileName), fileName, StringComparison.Ordinal))
            throw new ArgumentException("Expected an icon filename, not a path.", nameof(fileName));
    }

    internal static Bitmap? TryCreateOxygenBitmap(string fileName, int pixels) =>
        TryCreateBitmap(IconProvider.Oxygen, fileName, pixels);

    internal static string? FindOxygenIcon(string fileName, int pixels) =>
        FindOxygenIcon(
            fileName,
            pixels,
            ToolingAppearance.Current,
            Path.Combine(AppContext.BaseDirectory, "assets", "icons", "oxygen"));

    internal static string? FindOxygenIcon(string fileName, int pixels, ToolingTheme theme, string artworkRoot)
    {
        var relative = FindArtwork(fileName, pixels, theme, path => File.Exists(Path.Combine(artworkRoot, path)));
        return relative is null ? null : Path.GetFullPath(Path.Combine(artworkRoot, relative));
    }

    internal static string? FindArtwork(string fileName, int pixels, ToolingTheme theme, Func<string, bool> exists)
    {
        var candidates = NativeSizes.Where(size => size >= pixels)
            .Concat(NativeSizes.Where(size => size < pixels).Reverse());

        foreach (var prefix in new[] { $"themes/{theme}/", "" })
        {
            foreach (int size in candidates)
            {
                string relative = $"{prefix}{size}x{size}/{fileName}";

                if (exists(relative))
                    return relative;
            }
        }

        return null;
    }

    private static Bitmap Resize(Image source, int pixels)
    {
        var bitmap = new Bitmap(pixels, pixels);

        try
        {
            using var graphics = Graphics.FromImage(bitmap);

            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.CompositingQuality = CompositingQuality.HighQuality;

            graphics.DrawImage(
                source,
                new Rectangle(
                    0,
                    0,
                    pixels,
                    pixels),
                0,
                0,
                source.Width,
                source.Height,
                GraphicsUnit.Pixel);

            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }
}
