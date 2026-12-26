using System.Text;
using Gondwana.Assets;

namespace Gondwana.Tooling.Assets;

/// <summary>Edits only the reserved entry of an open archive. The caller controls persistence.</summary>
public static class AssetPackManifestEditor
{
    /// <summary>Creates or updates metadata after checking the existing entry and all new references.</summary>
    /// <param name="archive">The caller's in-memory archive.</param>
    /// <param name="manifest">The proposed metadata.</param>
    /// <exception cref="InvalidDataException">The existing or proposed metadata cannot be safely edited.</exception>
    public static void Write(AssetsFile archive, AssetPackManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        AssetPackManifest.Read(archive);
        var json = manifest.ToJson();
        manifest.ValidateEntries(archive);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json), writable: false);
        archive.Add(AssetTypes.Misc, AssetPackManifest.EntryName, stream);
    }

    /// <summary>Removes valid metadata while leaving the contents of the archive in place.</summary>
    /// <param name="archive">The caller's in-memory archive.</param>
    /// <returns>True when a manifest was present.</returns>
    /// <exception cref="InvalidDataException">The existing entry is invalid or unsupported.</exception>
    public static bool Remove(AssetsFile archive)
    {
        if (AssetPackManifest.Read(archive) is null)
            return false;

        archive.Remove(AssetTypes.Misc, AssetPackManifest.EntryName);
        return true;
    }
}
