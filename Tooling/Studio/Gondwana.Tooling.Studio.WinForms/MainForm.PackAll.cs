using System.ComponentModel;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms;

public sealed partial class MainForm
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<PackAllScopeDialog, string?> PackAllDestination { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<Form, DialogResult> ReviewPackAll { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, Exception, bool> ConfirmPackAllRecovery { get; set; }

    private string? ChoosePackAllDestination(PackAllScopeDialog options)
    {
        if (options.ShowDialog(this) != DialogResult.OK)
            return null;

        using var dialog = new SaveFileDialog
        {
            Title = "Pack All — choose a GAF for files in the working directory",
            InitialDirectory = options.WorkingDirectory,
            Filter = "Gondwana asset files (*.gaf)|*.gaf",
            DefaultExt = "gaf",
            CheckWriteAccess = false,
            OverwritePrompt = false // Only exact typed replacements can be authorized in the review.
        };

        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
    }

    private AssetTypes[] PackAllFormats() => _editors.Formats
        .Select(_editors.RegisteredType)
        .Where(PackDefinitionDocument.IsNative)
        .Order()
        .ToArray();

    internal async Task<bool> PackAllAsync()
    {
        if (PackageOperationBusy)
            return false;

        string scope = Browser.WorkingDirectory;
        AssetPackAllPlan? committed = null;
        string destination;

        try
        {
            bool includeSubdirectories;

            using (var options = new PackAllScopeDialog(scope, DeviceDpi))
            {
                var selected = PackAllDestination(options);

                if (string.IsNullOrWhiteSpace(selected))
                    return false;

                includeSubdirectories = options.IncludeSubdirectories.Checked;
                destination = Path.GetFullPath(selected);
            }

            await RunPackageOperationAsync("Pack All", async progress =>
            {
                committed = await ReviewAndMoveAsync(scope, destination, includeSubdirectories, progress)
                    .ConfigureAwait(false);
                return committed is not null;
            }).ConfigureAwait(false);

            if (committed is null)
                return false;

            await RunSaveUiAsync(() =>
            {
                OpenPackAllDestination(committed.Destination);
                var outputs = committed.Destinations.Count == 1
                    ? committed.Destination
                    : $"{committed.Destinations.Count} GAFs";
                var message = $"Pack All moved {committed.DefinitionCount} definitions and {committed.MediaCount} media files " +
                    $"to {outputs}. Skipped {committed.SkippedDefinitionCount} definitions.";
                _output.Log("Success: " + message);
                _statusBar.Report(message, MessageSeverity.Success);
            });
            return true;
        }
        catch (OperationCanceledException) when (committed is null)
        {
            return false;
        }
        catch (Exception ex) when (committed is not null)
        {
            await RunSaveUiAsync(() =>
            {
                string message = $"Pack All committed the move. Studio could not finish refreshing. {ex.Message}";
                _output.Log("Warning: " + message);
                _statusBar.Report(message, MessageSeverity.Warning);

                if (ConfirmPackAllRecovery(message, ex))
                {
                    try
                    {
                        OpenPackAllDestination(committed.Destination);
                    }
                    catch (Exception reopenError)
                    {
                        ReportError(reopenError);
                    }
                }
            });
            return true;
        }
        catch (Exception ex)
        {
            await RunSaveUiAsync(() => ReportError(ex));
            return false;
        }
    }

    private async Task<AssetPackAllPlan?> ReviewAndMoveAsync(
        string scope, string destination, bool includeSubdirectories, WorkingDirectoryRefreshDialog progress)
    {
        var credentials = new Dictionary<string, string?>(_archivePasswords, StringComparer.OrdinalIgnoreCase);
        var target = new AssetLocation(AssetTypes.Misc, destination);
        (bool Encrypt, string? Password)? newProtection = null;
        bool rebuilt = false;

        while (true)
        {
            AssetTypes[] formats = [];
            bool? encryptEmpty = null;
            await RunSaveUiAsync(() =>
            {
                progress.ReportImmediately(new("Checking loose definitions, media and references…"));
                formats = PackAllFormats();
                var editor = _paths.GetValueOrDefault(target)?.Document.Editor as AssetEditorControl;

                if (!string.IsNullOrEmpty(editor?.AssetsFile.Password))
                    encryptEmpty = editor.AssetsFile.UseEncryption;
            });

            var plan = await Browser.RunArchiveReadAsync(
                () => Task.Run(() => AssetPackAllPlan.Create(
                    scope, destination, formats, includeSubdirectories, Password, encryptEmpty)),
                CancellationToken.None).ConfigureAwait(false);

            if (plan.Relocation is not { } relocation)
            {
                await RunSaveUiAsync(() =>
                {
                    var message = $"No loose definitions to move. Skipped {plan.SkippedDefinitionCount} definitions.";

                    if (!includeSubdirectories)
                        message += " Select Include subdirectories to move nested files.";

                    _output.Log("Info: " + message);
                    _statusBar.Report(message, MessageSeverity.Info);
                });

                return null;
            }

            Task<bool>? mutation = null;
            var reviewedLines = relocation.Preview.Count;
            await RunSaveUiAsync(() =>
            {
                string? blocker = null;

                try
                {
                    CheckPackAllEditors(relocation, target);
                }
                catch (InvalidOperationException error)
                {
                    blocker = error.Message;
                }

                using var preview = new AssetPackAllPreviewForm(plan, DeviceDpi, rebuilt, blocker);

                if (ReviewPackAll(preview) != DialogResult.OK || blocker is not null)
                    return;

                progress.ReportImmediately(new("Verifying the reviewed files…"));
                mutation = Browser.RunWithoutArchiveReadsAsync(CommitReviewedAsync, CancellationToken.None);
            });

            if (mutation is null)
                return null;

            if (await mutation.ConfigureAwait(false))
            {
                await RunSaveUiAsync(() =>
                {
                    foreach (var warning in relocation.Preview.Skip(reviewedLines))
                        _output.Log("Warning: " + warning);

                    foreach (var path in plan.Destinations)
                        _archivePasswords[path] = credentials.GetValueOrDefault(path);
                });

                return plan;
            }

            rebuilt = true;

            async Task<bool> CommitReviewedAsync()
            {
                if (!await Task.Run(() => plan.IsCurrent()).ConfigureAwait(false))
                    return false;

                // The preview and the wait for outstanding readers can both pump messages.
                bool ready = await ReviewOnUi(() =>
                {
                    if (!formats.SequenceEqual(PackAllFormats()))
                        return false;

                    CheckPackAllEditors(relocation, target);
                    progress.ReportImmediately(new("Packing files and updating references…"));
                    return true;
                });

                if (!ready)
                    return false;

                await Task.Run(() => relocation.Commit()).ConfigureAwait(false);
                return true;
            }
        }

        // Discovery runs on a worker. Prompt only for the archive requesting a credential.
        string? Password(string path)
        {
            if (File.Exists(path))
                return GetPackagePassword(path, credentials);

            var protection = newProtection ?? Invoke(NewArchiveProtection);
            newProtection = protection;

            if (!protection.Encrypt)
            {
                credentials.Remove(path);
                return null;
            }

            if (string.IsNullOrWhiteSpace(protection.Password))
                throw new OperationCanceledException();

            credentials[path] = protection.Password;
            return protection.Password;
        }
    }

    private void CheckPackAllEditors(AssetRelocationPlan relocation, AssetLocation target)
    {
        if (!StringComparer.OrdinalIgnoreCase.Equals(Path.TrimEndingDirectorySeparator(Browser.WorkingDirectory), relocation.Scope))
            throw new InvalidOperationException("The working directory changed. Start Pack All again.");

        // An empty root may have no output. Only an actual destination can stay
        // open since that is the archive we reload after the transaction.
        var rootUsed = relocation.Mappings.Any(mapping =>
            StringComparer.OrdinalIgnoreCase.Equals(mapping.Destination.Path, target.Path));
        ValidateRelocation(relocation, rootUsed ? target.Path : null);

        if (_paths.GetValueOrDefault(target) is not { } tab)
            return;

        var model = tab.Document;

        if (model.Dirty() || !model.CanSave() || model.AcceptedSource is not { } accepted)
            throw new InvalidOperationException($"Save or close {model.Caption} before running Pack All.");

        DocumentSourceSave.Verify(target, accepted);
    }

    private void OpenPackAllDestination(string path)
    {
        if (_paths.GetValueOrDefault(new(AssetTypes.Misc, path)) is { } tab)
        {
            if (tab.Document.Dirty() || !ReloadDocument(tab))
                throw new InvalidOperationException("The existing editor could not reload the destination.");
        }
        else
            OpenDocument(path);
    }
}
