using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace Gondwana.Tooling.Assets;

/// <summary>Cheap change detection at authoring cache boundaries. Never a save or conflict baseline.</summary>
internal readonly record struct AuthoringFileStamp(long Length, long Written, long Created, long Changed, string? Digest)
{
    // Bound the extra work on the cache lookup path to a single small buffer.
    private const int SmallFileLimit = 4096;

    internal static AuthoringFileStamp? Read(string path)
    {
        try
        {
            // The cross-platform catalog is also used outside Studio. Keep its
            // existing metadata hints there, with explicit invalidation on reload.
            if (!OperatingSystem.IsWindows())
            {
                var file = new FileInfo(path);
                return new(file.Length, file.LastWriteTimeUtc.Ticks, file.CreationTimeUtc.Ticks, 0, null);
            }

            // Restoring LastWriteTime does not restore the filesystem's change
            // time. Query both from the same open file, excluding in-place writes.
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            long length = RandomAccess.GetLength(handle);

            if (GetFileInformationByHandleEx(handle, 0, out var info, Marshal.SizeOf<BasicInfo>()) && info.Changed != 0)
            {
                // Two rapid writes can share even the change time. Keep the digest alongside
                // the timestamps so restoring LastWriteTime cannot hide a small replacement.
                if (length > SmallFileLimit)
                    return new(length, info.Written, info.Created, info.Changed, null);

                using var small = new FileStream(handle, FileAccess.Read);
                return new(length, info.Written, info.Created, info.Changed, Convert.ToHexString(SHA256.HashData(small)));
            }

            // Some filesystems do not supply a change time. Avoid a false hit.
            using var stream = new FileStream(handle, FileAccess.Read);
            return new(length, 0, 0, 0, Convert.ToHexString(SHA256.HashData(stream)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct BasicInfo
    {
        [FieldOffset(0)] public long Created;
        [FieldOffset(16)] public long Written;
        [FieldOffset(24)] public long Changed;
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, out BasicInfo info, int size);
}
