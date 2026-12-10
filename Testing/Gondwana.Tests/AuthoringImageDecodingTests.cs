using Gondwana.Assets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Tilesheets.Sources;
using SkiaSharp;

namespace Gondwana.Tests;

/// <summary>Guards authoring pixel sampling without premultiplication or resource identity changes.</summary>
public sealed class AuthoringImageDecodingTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "gondwana-authoring-pixels-" + Guid.NewGuid().ToString("N"));

    // A 4x1 RGBA PNG encoded directly from these bytes, without a graphics API
    // that might discard RGB at alpha zero or round low-alpha colors first.
    private static readonly byte[] SourcePng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAQAAAABCAYAAAD5PA/NAAAAGUlEQVR4nGNQTb/MIJ77kTF1+skG4eDl/wE1OwcnISYp8wAAAABJRU5ErkJggg==");

    private static readonly SKColor[] SourcePixels =
    [
        new(37, 103, 211, 0),
        new(23, 109, 241, 1),
        new(101, 151, 201, 128),
        new(19, 83, 167, 255)
    ];

    /// <summary>Creates an isolated source directory for each test.</summary>
    public AuthoringImageDecodingTests() => Directory.CreateDirectory(_root);

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_root, true);

    /// <summary>Preserves stored RGBA through loose, explicit packed, and containing-archive image references.</summary>
    /// <param name="packed">Whether the source image is stored in a GAF.</param>
    /// <param name="implicitArchive">Whether the GTS relies on its containing archive.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void UnpremultipliedDecodePreservesTransparentAndLowAlphaSourcePixels(
        bool packed,
        bool implicitArchive)
    {
        var definition = CreateDefinition(packed, implicitArchive);
        string archivePath = Path.Combine(_root, "images.gaf");
        var readPaths = new List<string>();
        using var packages = new AssetPackageCatalog();
        var resolver = new AuthoringResourceResolver(packages, readPaths.Add);

        using var pixels = resolver.DecodeImage(
            definition,
            _root,
            implicitArchive ? archivePath : null,
            alphaType: SKAlphaType.Unpremul);

        Assert.Equal(SKAlphaType.Unpremul, pixels.AlphaType);
        Assert.Equal(4, pixels.Width);
        Assert.Equal(1, pixels.Height);

        for (int x = 0; x < SourcePixels.Length; x++)
            Assert.Equal(SourcePixels[x], pixels.GetPixel(x, 0));

        Assert.Equal(
            packed ? archivePath : Path.Combine(_root, "source.png"),
            Assert.Single(readPaths));

        Assert.Equal(packed ? "missing-loose-image.png" : "source.png", definition.Image!.FilePath);
        Assert.Equal(packed ? "images/source.png" : null, definition.Image.AssetEntryName);
        Assert.Equal(packed && !implicitArchive ? "images.gaf" : null, definition.Image.AssetsFilePath);
    }

    /// <summary>Retains the existing premultiplied representation unless a caller requests an override.</summary>
    [Fact]
    public void DefaultDecodeRetainsPremultipliedPixels()
    {
        var definition = CreateDefinition(packed: false, implicitArchive: false);
        using var packages = new AssetPackageCatalog();
        var resolver = new AuthoringResourceResolver(packages);
        using var pixels = resolver.DecodeImage(definition, _root);

        Assert.Equal(SKAlphaType.Premul, pixels.AlphaType);
        Assert.NotEqual(SourcePixels[0], pixels.GetPixel(0, 0));
        Assert.Equal(SourcePixels[3], pixels.GetPixel(3, 0));
    }

    /// <summary>An alpha override must not bypass the shared preview pixel budget.</summary>
    [Fact]
    public void UnpremultipliedDecodeRespectsPreviewPixelBudget()
    {
        var definition = CreateDefinition(packed: false, implicitArchive: false);
        using var packages = new AssetPackageCatalog { EnforcePreviewLimits = true };

        for (int image = 0; image < 4; image++)
            packages.ReservePreviewImage(4000, 4000);

        var resolver = new AuthoringResourceResolver(packages);

        var error = Assert.Throws<InvalidDataException>(() => resolver.DecodeImage(
            definition,
            _root,
            containingArchive: null,
            alphaType: SKAlphaType.Unpremul));

        Assert.Contains("64 million pixel cache limit", error.Message);
    }

    private TilesheetDefinition CreateDefinition(bool packed, bool implicitArchive)
    {
        var definition = new TilesheetDefinition
        {
            Name = "source",
            Image = new() { FilePath = "source.png" },
            Mask = new() { Red = 19, Green = 83, Blue = 167 }
        };

        if (!packed)
        {
            File.WriteAllBytes(Path.Combine(_root, "source.png"), SourcePng);
            return definition;
        }

        using var archive = AssetsFile.LoadOrCreate(
            Path.Combine(_root, "images.gaf"),
            null,
            false,
            register: false);

        using var source = new MemoryStream(SourcePng, writable: false);
        archive.Add(AssetTypes.Image, "images/source.png", source);
        archive.Save();

        definition.Image = new()
        {
            FilePath = "missing-loose-image.png",
            AssetsFilePath = implicitArchive ? null : "images.gaf",
            AssetEntryName = "images/source.png"
        };

        return definition;
    }
}
