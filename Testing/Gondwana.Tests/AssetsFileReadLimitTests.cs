using System.Buffers.Binary;
using Gondwana.Assets;
using ICSharpCode.SharpZipLib.Zip;

namespace Gondwana.Tests;

public sealed class AssetsFileReadLimitTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("secret")]
    public void BoundedReadsAcceptExactBudgetsAndDoNotRegister(string? password)
    {
        using var input = Archive(password, 8, 12);
        using var archive = Load(input, password, new(12, 20, 2));
        Assert.Equal(2, archive.GetAllEntries().Count());
        using var entry = archive.Get(AssetTypes.Misc, "1");
        Assert.Equal(12, entry!.Length);
        Assert.DoesNotContain(archive, AssetManager.Instance.GetAll());
    }

    [Theory]
    [InlineData(11, 20, 2)]
    [InlineData(12, 19, 2)]
    [InlineData(12, 20, 1)]
    public void BoundedReadsRejectEntryTotalAndCountLimitsBeforeDecryption(int entry, int total, int count)
    {
        using var input = Archive("secret", 8, 12);
        // Even with no password, limits fail before opening the first encrypted payload.
        Assert.Throws<InvalidDataException>(() => Load(input, null, new(entry, total, count)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("secret")]
    public void BoundedReadsRejectUnderstatedUncompressedSizes(string? password)
    {
        using var input = Archive(password, 4096);
        var bytes = input.ToArray();
        int directory = bytes.AsSpan().IndexOf(new byte[] { 0x50, 0x4b, 0x01, 0x02 });
        Assert.True(directory >= 0);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(directory + 24, 4), 1);
        // Keep headers/descriptors consistent, so actual decompressed bytes must enforce the limit.
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(22, 4), 1);

        if (password is not null)
        {
            int descriptor = bytes.AsSpan().IndexOf(new byte[] { 0x50, 0x4b, 0x07, 0x08 });
            Assert.True(descriptor >= 0);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(descriptor + 12, 4), 1);
        }

        using var forged = new MemoryStream(bytes);
        Assert.Throws<InvalidDataException>(() => Load(forged, password, new(32, 32)));
    }

    private static AssetsFile Load(Stream input, string? password, AssetsFileReadLimits limits) => AssetsFile.Load(
        input,
        password,
        register: false,
        sourcePath: null,
        limits);

    private static MemoryStream Archive(string? password, params int[] sizes)
    {
        var buffer = new MemoryStream();

        using (var zip = new ZipOutputStream(buffer) { IsStreamOwner = false, Password = password, UseZip64 = UseZip64.Off })
        {
            for (int i = 0; i < sizes.Length; i++)
            {
                zip.PutNextEntry(new ZipEntry($"Misc_{i}"));
                zip.Write(new byte[sizes[i]]);
                zip.CloseEntry();
            }

            zip.Finish();
        }

        buffer.Position = 0;
        return buffer;
    }
}
