using System.ComponentModel;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;

namespace Gondwana.Tooling.Studio.WinForms;

public sealed partial class MainForm
{
    private WorkingDirectoryRefreshDialog? _packAllProgress;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, string?> PackAllDestination { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<Form, DialogResult> ReviewPackAll { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, Exception, bool> ConfirmPackAllRecovery { get; set; }

    private string? ChoosePackAllDestination(string directory)
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Pack All — choose a new or existing GAF",
            InitialDirectory = directory,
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
        if (_disposed || !Enabled || _shutdownPending || _savingAll || _cliMutation ||
            _packAllProgress is not null || _workingDirectoryRefreshCancellation is not null)
            return false;

        string scope = Browser.WorkingDirectory;
        AssetPackAllPlan? committed = null;
        string? destination = null;

        try
        {
            var selected = PackAllDestination(scope);

            if (string.IsNullOrWhiteSpace(selected))
                return false;

            destination = Path.GetFullPath(selected);
            using var progress = new WorkingDirectoryRefreshDialog("Pack All");
            using var deferred = Browser.DeferRefreshes(discardPendingOnDispose: true);
            var documents = _documents.Where(tab => !tab.IsDisposed)
                .Select(tab => (Tab: tab, tab.Enabled)).ToArray();
            _packAllProgress = progress;

            try
            {
                progress.Show(this);

                // Floating windows have their own owner. Lock them before any asynchronous work.
                foreach (var entry in documents)
                    entry.Tab.Enabled = false;

                Enabled = false;
                committed = await ReviewAndMoveAsync(scope, destination, progress);

                if (committed is null)
                    return false;

                InvalidateDependencies();
                _packages.Clear();
                progress.ReportImmediately(new("Refreshing the working directory…"));
                await Browser.RefreshDirectoryAsync(progress, CancellationToken.None);
            }
            finally
            {
                Enabled = true;

                foreach (var entry in documents)
                    if (!entry.Tab.IsDisposed)
                        entry.Tab.Enabled = entry.Enabled;

                _packAllProgress = null;
                progress.Close();
            }

            OpenPackAllDestination(destination);
            var message = $"Pack All moved {committed.DefinitionCount} definitions and {committed.MediaCount} media files " +
                $"to {destination}. Skipped {committed.SkippedDefinitionCount} definitions.";
            _output.Log("Success: " + message);
            _statusBar.Report(message, MessageSeverity.Success);
            return true;
        }
        catch (OperationCanceledException) when (committed is null)
        {
            return false;
        }
        catch (Exception ex) when (committed is not null)
        {
            string message = $"Pack All committed the move to {destination}. Studio could not finish refreshing. {ex.Message}";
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

            return true;
        }
        catch (Exception ex)
        {
            ReportError(ex);
            return false;
        }
    }

    private async Task<AssetPackAllPlan?> ReviewAndMoveAsync(
        string scope, string destination, WorkingDirectoryRefreshDialog progress)
    {
        var credentials = new Dictionary<string, string?>(_archivePasswords, StringComparer.OrdinalIgnoreCase);
        var target = new AssetLocation(AssetTypes.Misc, destination);
        bool rebuilt = false;

        while (true)
        {
            progress.ReportImmediately(new("Checking loose definitions, media and references…"));
            var formats = PackAllFormats();
            var editor = _paths.GetValueOrDefault(target)?.Document.Editor as AssetEditorControl;
            bool? encryptEmpty = string.IsNullOrEmpty(editor?.AssetsFile.Password) ? null : editor.AssetsFile.UseEncryption;
            var plan = await Browser.RunArchiveReadAsync(
                () => Task.Run(() => AssetPackAllPlan.Create(scope, destination, formats, Password, encryptEmpty)),
                CancellationToken.None);

            if (plan.Relocation is not { } relocation)
            {
                var message = $"No loose definitions to move. Skipped {plan.SkippedDefinitionCount} definitions.";
                _output.Log("Info: " + message);
                _statusBar.Report(message, MessageSeverity.Info);
                return null;
            }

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
                return null;

            progress.ReportImmediately(new("Verifying the reviewed files…"));
            var reviewedLines = relocation.Preview.Count;
            bool installed = await Browser.RunWithoutArchiveReadsAsync(async () =>
            {
                if (!await Task.Run(() => plan.IsCurrent()) || !formats.SequenceEqual(PackAllFormats()))
                    return false;

                // The preview and the wait for outstanding readers can both pump messages.
                CheckPackAllEditors(relocation, target);
                progress.ReportImmediately(new("Moving files to the GAF and updating references…"));
                await Task.Run(() => relocation.Commit());
                return true;
            }, CancellationToken.None);

            if (installed)
            {
                foreach (var warning in relocation.Preview.Skip(reviewedLines))
                    _output.Log("Warning: " + warning);

                _archivePasswords[destination] = credentials.GetValueOrDefault(destination);
                return plan;
            }

            rebuilt = true;
        }

        // Discovery runs on a worker. Prompt only for the archive requesting a credential.
        string? Password(string path)
        {
            string? password;

            if (!File.Exists(path) && StringComparer.OrdinalIgnoreCase.Equals(destination, path))
            {
                var protection = Invoke(NewArchiveProtection);

                if (!protection.Encrypt)
                {
                    credentials.Remove(path);
                    return null;
                }

                password = protection.Password;
            }
            else
            {
                if (credentials.TryGetValue(path, out var known) && !string.IsNullOrEmpty(known))
                {
                    try
                    {
                        AssetsFile.Validate(path, known);
                        return known;
                    }
                    catch (Exception)
                    {
                        // Another process may have replaced a previously opened archive.
                        credentials.Remove(path);
                        Invoke(() => _archivePasswords.Remove(path));
                    }
                }

                password = Invoke(() => AssetPassword(path));
            }

            if (string.IsNullOrWhiteSpace(password))
                throw new OperationCanceledException();

            credentials[path] = password;
            return password;
        }
    }

    private void CheckPackAllEditors(AssetRelocationPlan relocation, AssetLocation target)
    {
        if (!StringComparer.OrdinalIgnoreCase.Equals(Path.TrimEndingDirectorySeparator(Browser.WorkingDirectory), relocation.Scope))
            throw new InvalidOperationException("The working directory changed. Start Pack All again.");

        ValidateRelocation(relocation, target.Path);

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
