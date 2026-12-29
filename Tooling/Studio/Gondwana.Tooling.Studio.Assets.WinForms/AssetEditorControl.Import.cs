using System.ComponentModel;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.Assets.WinForms;

public sealed partial class AssetEditorControl
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<AssetTypePickerForm, DialogResult> ReviewImportSources { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<Form, DialogResult> ReviewImportPreview { get; set; }

    /// <summary>Reviews adding or moving a loose file selected in the host's Working Directory.</summary>
    /// <param name="path">The full path of the loose file.</param>
    public void ReviewImport(string path) => ReviewFiles([path]);

    // Directory commands, drops and both toolbar commands share the same two confirmations.
    private void ReviewFiles(string[] paths, AssetsFileEntry? target = null)
    {
        try
        {
            RequireUsableArchive();

            if (paths.Any(path => string.Equals(Path.GetFullPath(path), FilePath, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("The destination archive cannot be its own source.");

            using var picker = new AssetTypePickerForm(paths, _assetsFile.GetAllEntries(), target);

            if (ReviewImportSources(picker) == DialogResult.OK)
                ReviewTransfer(picker, target);
        }
        catch (OperationCanceledException)
        {
            SetStatus("Transfer cancelled.", MessageSeverity.Info);
        }
        catch (Exception ex)
        {
            ShowError("Could not complete the asset transfer.", ex);
        }
    }

    internal void ReviewTransfer(AssetTypePickerForm picker, AssetsFileEntry? target = null)
    {
        var sources = picker.Sources;

        if (picker.MoveSources)
        {
            ReviewMove(sources);
            return;
        }

        if (target is not null)
        {
            // Replace has always supported opaque payloads, including unrecognized definitions.
            var source = sources.Single();
            var bytes = File.ReadAllBytes(source.FilePath);
            using var replacement = AssetOperationDialog.CreateReview(
                "Replace entry and keep the loose file",
                [
                    $"Replace: {target.AssetType} / {target.AssetName} with {source.FilePath}",
                    "Changes remain unsaved until Save. This copies the exact bytes without updating references."
                ],
                "Add and replace",
                DeviceDpi);

            if (ReviewImportPreview(replacement) == DialogResult.OK)
                ReplaceAsset(target.AssetType, target.AssetName, bytes);

            return;
        }

        var plan = AssetImportPlan.CreateWithReplacements(_assetsFile, sources, picker.ImportDependencies);
        using var preview = new AssetImportPreviewForm(plan, DeviceDpi);

        if (ReviewImportPreview(preview) == DialogResult.OK)
            ApplyImport(plan);
    }

    private void ReviewMove(IReadOnlyList<AssetImportSource> sources)
    {
        if (IsDirty || !File.Exists(FilePath))
            throw new InvalidOperationException("Save this archive before moving files into it.");

        var plan = AssetRelocationPlan.CreateArchiveMove(
            RelocationScope?.Invoke() ?? Path.GetDirectoryName(FilePath)!,
            FilePath,
            sources,
            AssetOperationDialog.Credentials(this, new Dictionary<string, string?> { [FilePath] = _assetsFile.Password }),
            encryptEmptyArchive: _assetsFile.UseEncryption);

        string? blocker = null;

        try
        {
            ValidateRelocationPlan(plan);
        }
        catch (InvalidOperationException ex)
        {
            blocker = ex.Message;
        }

        var action = plan.ReplacementCount == 0 ? "Move" : "Move and replace";
        var summary = $"Move commits to disk. Loose files to remove: {sources.Count}. " +
            $"Entries to replace: {plan.ReplacementCount}. This clears local undo history.";

        using var preview = AssetOperationDialog.CreateReview(
            $"{action} — changes will be saved to disk",
            plan.Preview.Prepend(summary),
            action,
            DeviceDpi,
            blocker);

        if (ReviewImportPreview(preview) == DialogResult.OK && blocker is null)
            ApplyRelocation(plan);
    }
}
