using System.Security.Cryptography;
using Gondwana.Assets;

namespace Gondwana.Tooling.Assets;

/// <summary>Version-checked, encrypted sibling staging shared by Studio and standalone archive saves.</summary>
internal static class AssetArchivePersistence
{
    internal static void CheckVersion(string path, byte[]? expected)
    {
        if (expected is null
                ? File.Exists(path)
                : !File.Exists(path) ||
                  !SHA256.HashData(File.ReadAllBytes(path)).AsSpan().SequenceEqual(expected))
        {
            throw new IOException(
                $"Archive changed outside this document: {path}. Reload the document to use the current archive, or Save As to retain your edits separately.");
        }
    }

    /// <summary>Serialize only to a sibling staging file; install by atomic replacement after validation and a version recheck.</summary>
    internal static byte[] Commit(
        AssetsFile contents,
        string destination,
        byte[]? expected,
        Action? beforeInstall = null) =>
        Commit(destination, expected, contents.Password, contents.UseEncryption, beforeInstall, staged =>
        {
            foreach (var entry in contents.GetAllEntries())
            {
                using var stream = contents.Get(entry.AssetType, entry.AssetName)!;
                staged.Add(entry.AssetType, entry.AssetName, stream);
            }
        });

    /// <summary>Stage a detached capture without touching the live editor on an I/O worker.</summary>
    internal static byte[] Commit(
        IReadOnlyDictionary<AssetsFileEntry, byte[]> contents,
        string destination,
        byte[]? expected,
        string? password,
        bool encrypt,
        Action? beforeInstall) =>
        Commit(destination, expected, password, encrypt, beforeInstall, staged =>
        {
            foreach (var (entry, bytes) in contents)
            {
                using var stream = new MemoryStream(bytes, writable: false);
                staged.Add(entry.AssetType, entry.AssetName, stream);
            }
        });

    private static byte[] Commit(
        string destination,
        byte[]? expected,
        string? password,
        bool encrypt,
        Action? beforeInstall,
        Action<AssetsFile> populate)
    {
        CheckVersion(destination, expected);

        // Deny in-place writers while staging, but permit our atomic replacement on Windows.
        using var guard = expected is null
            ? null
            : new FileStream(
                destination,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read | FileShare.Delete);

        var temporary = Path.Combine(
            Path.GetDirectoryName(destination)!,
            ".gondwana-save-" + Guid.NewGuid().ToString("N") + ".gaf");

        try
        {
            using (var staged = AssetsFile.LoadOrCreate(
                       temporary,
                       password,
                       encrypt,
                       register: false))
            {
                populate(staged);
                staged.Save();
            }

            AssetsFile.Validate(temporary, password);

            using (var staged = new FileStream(
                       temporary,
                       FileMode.Open,
                       FileAccess.ReadWrite,
                       FileShare.None))
                staged.Flush(flushToDisk: true);

            var hash = SHA256.HashData(File.ReadAllBytes(temporary));

            beforeInstall?.Invoke();
            CheckVersion(destination, expected);

            if (expected is null)
                File.Move(temporary, destination);
            else
                File.Replace(temporary, destination, destinationBackupFileName: null);

            return hash;
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }
}
