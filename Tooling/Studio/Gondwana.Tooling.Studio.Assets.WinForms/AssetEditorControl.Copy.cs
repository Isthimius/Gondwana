using System.Security.Cryptography;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using ICSharpCode.SharpZipLib.Zip;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

public sealed partial class AssetEditorControl
{
    // The validation action, drop target and clipboard all stage one normal archive edit.
    private bool ReviewCopy(AssetLocation source, string? expectedHash = null)
    {
        if (!CanSave || !Enabled || IsDisposed || Disposing ||
            string.Equals(source.Path, FilePath, StringComparison.OrdinalIgnoreCase))
            return false;

        try
        {
            var credentials = AssetOperationDialog.Credentials(this,
                new Dictionary<string, string?> { [FilePath] = _assetsFile.Password });
            using var archive = source.AssetEntryName is null ? null : OpenCopySource(source.Path, expectedHash, credentials);

            AssetImportPlan Prepare(bool dependencies, bool references) => archive is null
                ? AssetImportPlan.CreateCopy(_assetsFile, source, dependencies, references, credentials)
                : AssetImportPlan.CreateCopy(_assetsFile, archive,
                    [new() { AssetType = source.AssetType, AssetName = source.AssetEntryName! }],
                    dependencies, references, credentials);

            using var preview = new AssetCopyPreviewForm(source, FilePath, DeviceDpi, Prepare);

            if (ReviewImportPreview(preview) == DialogResult.OK && preview.Plan is { } plan)
            {
                if (ApplyImport(plan) > 0)
                {
                    ((IArchiveEntrySelection)this).SelectEntry(new()
                    {
                        AssetType = source.AssetType,
                        AssetName = source.AssetEntryName ?? Path.GetFileName(source.Path)
                    });
                }
            }

            return true;
        }
        catch (OperationCanceledException ex)
        {
            SetStatus(ex.Message, MessageSeverity.Warning);
        }
        catch (Exception ex)
        {
            ShowError("Could not copy the asset.", ex);
        }

        return false;
    }

    private static AssetsFile OpenCopySource(string path, string? expectedHash, Func<string, string?> credentials)
    {
        if (expectedHash is not null && !File.Exists(path))
            throw new OperationCanceledException("The source GAF is no longer available. Copy the asset again.");

        using var stream = File.OpenRead(path);

        // Hash the same locked stream that supplies the preview, even for cross-process transfers.
        if (expectedHash is not null)
        {
            if (!string.Equals(Convert.ToHexString(SHA256.HashData(stream)), expectedHash, StringComparison.OrdinalIgnoreCase))
                throw new OperationCanceledException("The source GAF changed. Reopen it and copy the asset again.");

            stream.Position = 0;
        }

        string? password = null;

        using (var zip = new ZipFile(stream, leaveOpen: true))
        {
            if (zip.Cast<ZipEntry>().Any(entry => entry.IsCrypted))
                password = credentials(path);
        }

        AssetsFile.Validate(path, password);
        stream.Position = 0;
        return AssetsFile.Load(stream, password, register: false, sourcePath: path);
    }
}
