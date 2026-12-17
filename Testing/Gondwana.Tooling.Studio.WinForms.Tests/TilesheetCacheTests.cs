using System.Drawing.Imaging;
using System.IO.Compression;
using Gondwana.Assets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Animations.Editing;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed class TilesheetCacheTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("gondwana-cache-");

    [Fact]
    public void SameStampPackedChangeRechecksOnlyTheExactConsumedEntries()
    {
        string archive = Path.Combine(_folder.FullName, "art.gaf");
        string sheet = Path.Combine(_folder.FullName, "world.gts");
        var definition = Sheet();
        definition.Image = new() { AssetEntryName = "art/atlas.bmp" };
        WriteArchive(Color.Red, 1);
        var modified = File.GetLastWriteTimeUtc(archive);
        long size = new FileInfo(archive).Length;
        int decodes = 0;
        using var catalog = new AssetPackageCatalog { ImageDecoded = (_, _) => decodes++ };
        using var original = Load();
        Assert.Equal(Color.Red.ToArgb(), original.Image!.GetPixel(0, 0).ToArgb());
        var address = new ResourceAddress(original.Resource, original.Definition.Name);

        // Another type with the exact same entry name changes. Open it first
        // to exercise package replacement before either preview checks its inputs.
        Replace(Color.Red, 2);

        using (var other = catalog.OpenAsset(archive, AssetTypes.Misc, "art/atlas.bmp"))
            Assert.Equal(2, other.ReadByte());

        using var shared = original.Acquire(address, catalog);
        Assert.NotNull(shared);
        Assert.Same(original.Image, shared.Image);
        Assert.Equal(1, decodes);
        Replace(Color.Red, 3);
        catalog.ObserveWrite(archive);
        Assert.True(original.IsCurrent(catalog));
        Assert.Equal(1, decodes);
        Replace(Color.Blue, 2);
        catalog.ObserveWrite(archive);
        Assert.Null(original.Acquire(address, catalog));
        using var updated = Load();
        Assert.Equal(Color.Blue.ToArgb(), updated.Image!.GetPixel(0, 0).ToArgb());
        Assert.Equal(2, decodes);
        original.Dispose();
        Assert.Equal(Color.Red.ToArgb(), shared.Image!.GetPixel(0, 0).ToArgb());

        // The image is unchanged, but its typed definition is an input too.
        definition.Regions[0].Name = "other";
        Replace(Color.Blue, 2);
        Assert.False(updated.IsCurrent(catalog));
        using var renamed = Load();
        Assert.Equal("other", Assert.Single(renamed.Definition.Regions).Name);
        Assert.True(renamed.IsCurrent(catalog));
        catalog.Invalidate(archive);
        Assert.False(renamed.IsCurrent(catalog));

        // A borrowed, possibly unsaved package has no trustworthy disk hash.
        // It can still be shared until the host invalidates it or its file changes.
        catalog.OpenAssetOverride = (_, _, _) => null;
        using var borrowed = Load();
        Assert.True(borrowed.IsCurrent(catalog));
        catalog.ObserveWrite(archive);
        Assert.False(borrowed.IsCurrent(catalog));
        using var next = Load();
        Assert.True(next.IsCurrent(catalog));
        Replace(Color.Blue, 3);
        Assert.False(next.IsCurrent(catalog));

        TilesheetSource Load() => TilesheetSource.LoadPacked(archive, "world.gts", definition.Name, catalog);

        void Replace(Color color, byte other)
        {
            WriteArchive(color, other);
            File.SetLastWriteTimeUtc(archive, modified);
            Assert.Equal(size, new FileInfo(archive).Length);
            Assert.Equal(modified, File.GetLastWriteTimeUtc(archive));
        }

        void WriteArchive(Color color, byte other)
        {
            TilesheetDefinitionSerializer.Instance.Save(sheet, definition);
            using var file = File.Create(archive);
            using var zip = new ZipArchive(file, ZipArchiveMode.Create);
            Add(AssetTypes.TilesheetDefinition, "world.gts", File.ReadAllBytes(sheet));
            Add(AssetTypes.Image, "art/atlas.bmp", Pixels(color));
            Add(AssetTypes.Misc, "art/atlas.bmp", [other]);

            void Add(AssetTypes type, string name, byte[] bytes)
            {
                var entry = new AssetsFileEntry { AssetType = type, AssetName = name };
                using var stream = zip.CreateEntry(entry.ToString(), CompressionLevel.NoCompression).Open();
                stream.Write(bytes);
            }
        }
    }

    [Fact]
    public void CredentialDialogCannotReinstallAPackageAfterTheHostClearedIt()
    {
        string archive = ProtectedArchive();
        using var catalog = new AssetPackageCatalog();
        catalog.PasswordProvider = _ =>
        {
            catalog.Clear();
            return "secret";
        };
        Assert.Throws<InvalidDataException>(() => catalog.GetImages(archive));
        Assert.Null(catalog.CachedPassword(archive));
        catalog.PasswordProvider = _ => "secret";
        Assert.Single(catalog.GetImages(archive));
        Assert.Equal("secret", catalog.CachedPassword(archive));
    }

    [Fact]
    public void SuccessfulAuthenticationRetiresANestedFailedAttempt()
    {
        string archive = ProtectedArchive();
        using var catalog = new AssetPackageCatalog();
        int prompts = 0;
        catalog.PasswordProvider = _ =>
        {
            if (++prompts > 1)
                return null;

            Assert.Throws<InvalidDataException>(() => catalog.GetImages(archive));
            return "secret";
        };

        Assert.Single(catalog.GetImages(archive));
        Assert.Single(catalog.GetImages(archive));
        Assert.Equal(2, prompts);
        Assert.Equal("secret", catalog.CachedPassword(archive));
    }

    private string ProtectedArchive()
    {
        string archive = Path.Combine(_folder.FullName, "protected.gaf");
        using var package = AssetsFile.LoadOrCreate(archive, "secret", encrypt: true, register: false);
        using var image = new MemoryStream(Pixels(Color.Green));
        package.Add(AssetTypes.Image, "atlas.bmp", image);
        package.Save();
        return archive;
    }

    [Fact]
    public void LooseSameStampReplacementAndInvalidationDuringDecodeRetireTheRightPixels()
    {
        string image = Path.Combine(_folder.FullName, "atlas.bmp");
        string sheet = Path.Combine(_folder.FullName, "world.gts");
        TilesheetDefinitionSerializer.Instance.Save(sheet, Sheet());
        File.WriteAllBytes(image, Pixels(Color.Red));
        var modified = File.GetLastWriteTimeUtc(image);
        long size = new FileInfo(image).Length;
        using var catalog = new AssetPackageCatalog();
        using var original = Load();
        Assert.True(original.IsCurrent(catalog));
        File.WriteAllBytes(image, Pixels(Color.Blue));
        File.SetLastWriteTimeUtc(image, modified);
        Assert.Equal(size, new FileInfo(image).Length);
        Assert.False(original.IsCurrent(catalog));
        catalog.ImageDecoded = (_, _) => catalog.Invalidate(image);
        using var invalidated = Load();
        Assert.False(invalidated.IsCurrent(catalog));
        catalog.ImageDecoded = null;
        using var current = Load();
        Assert.True(current.IsCurrent(catalog));
        Assert.Equal(Color.Blue.ToArgb(), current.Image!.GetPixel(0, 0).ToArgb());

        using (File.Open(image, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.False(current.IsCurrent(catalog));

        catalog.Clear();
        Assert.False(current.IsCurrent(catalog));

        TilesheetSource Load() => TilesheetSource.LoadMember(sheet, "world", catalog);
    }

    private static TilesheetDefinition Sheet() => new()
    {
        Name = "world",
        Image = new() { FilePath = "atlas.bmp" },
        Regions = [new() { Name = "grass", Area = new(0, 0, 16, 16), TileSize = new(16, 16) }]
    };

    private static byte[] Pixels(Color color)
    {
        using var bitmap = new Bitmap(16, 16);

        using (var graphics = Graphics.FromImage(bitmap))
            graphics.Clear(color);

        using var bytes = new MemoryStream();
        bitmap.Save(bytes, ImageFormat.Bmp);
        return bytes.ToArray();
    }

    public void Dispose() => _folder.Delete(recursive: true);
}
