using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.SkiaSharp;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Tilesheets.Sources;
using SkiaSharp;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Shared Skia decoding/masking and owned GDI bitmap conversion for authoring controls.</summary>
public static class AuthoringPreviewImage
{
    /// <summary>Decodes a tilesheet image, applies its alpha mask, and copies it into an independent GDI bitmap.</summary>
    /// <param name="definition">Tilesheet providing the image reference and optional mask.</param>
    /// <param name="baseDirectory">Absolute directory for relative dependency paths.</param>
    /// <param name="packages">Borrowed cache for packed images; not disposed by this method.</param>
    /// <param name="containingArchive">Fallback archive for an implicit packed image reference, or null if none.</param>
    /// <returns>A bitmap owned by the caller; no source stream or Skia bitmap remains open.</returns>
    /// <exception cref="InvalidDataException">The image reference, decoding, or pixel conversion fails.</exception>
    public static Bitmap Load(
        TilesheetDefinition definition,
        string baseDirectory,
        AssetPackageCatalog packages,
        string? containingArchive = null) => Load(definition, baseDirectory, packages, containingArchive, null);

    internal static Bitmap Load(TilesheetDefinition definition, string baseDirectory, AssetPackageCatalog packages,
        string? containingArchive, Action<string>? beforeRead)
    {
        using var decoded =
            new AuthoringResourceResolver(packages, beforeRead).DecodeImage(definition, baseDirectory, containingArchive);

        return Convert(decoded, definition);
    }

    internal static Bitmap Decode(Stream stream, AssetPackageCatalog packages)
    {
        using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException("Image format is unsupported or corrupt.");
        packages.ReservePreviewImage(codec.Info.Width, codec.Info.Height);
        using var decoded = SKBitmap.Decode(codec) ?? throw new InvalidDataException("Image pixels are corrupt.");
        return Convert(decoded, null);
    }

    /// <summary>Copies decoded source pixels into an independent GDI bitmap without applying a color mask.</summary>
    /// <param name="decoded">Borrowed source bitmap; its original alpha is preserved and it is not disposed.</param>
    /// <returns>An unmasked preview bitmap owned by the caller, which must dispose it.</returns>
    /// <exception cref="InvalidDataException">The decoded pixels cannot be converted.</exception>
    public static Bitmap FromDecoded(SKBitmap decoded)
    {
        ArgumentNullException.ThrowIfNull(decoded);
        return Convert(decoded, null);
    }

    private static Bitmap Convert(SKBitmap decoded, TilesheetDefinition? definition)
    {

        using var rgba = new SKBitmap(
            new SKImageInfo(
                decoded.Width,
                decoded.Height,
                SKColorType.Bgra8888,
                SKAlphaType.Unpremul));

        using var pixels = decoded.PeekPixels();

        if (!pixels.ReadPixels(
                rgba.Info,
                rgba.GetPixels(),
                rgba.RowBytes,
                0,
                0))
            throw new InvalidDataException("Could not decode image pixels.");

        if (definition?.Mask is { } mask)
            rgba.ApplyAlphaMask(
                new SKColor(
                    mask.Red,
                    mask.Green,
                    mask.Blue,
                    mask.Alpha),
                mask.Tolerance);

        using var encoded = rgba.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = encoded.AsStream();
        using var bitmap = new Bitmap(stream);

        return new Bitmap(bitmap);
    }
}
