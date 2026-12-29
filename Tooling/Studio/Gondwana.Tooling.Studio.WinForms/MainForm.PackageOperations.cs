using Gondwana.Assets;

namespace Gondwana.Tooling.Studio.WinForms;

public sealed partial class MainForm
{
    private WorkingDirectoryRefreshDialog? _packageProgress;

    private bool PackageOperationBusy => _disposed || !Enabled || _shutdownPending || _savingAll || _cliMutation ||
        _packageProgress is not null || _workingDirectoryRefreshCancellation is not null ||
        _documents.Any(tab => tab.Saves.Busy);

    // Pack and unpack both review saved content on a worker. Protect floating editors
    // as well as the shell, and refresh the browser once after a successful commit.
    private async Task RunPackageOperationAsync(
        string title,
        Func<WorkingDirectoryRefreshDialog, Task<bool>> run)
    {
        var progress = new WorkingDirectoryRefreshDialog(title);
        var deferred = Browser.DeferRefreshes(discardPendingOnDispose: true);
        var documents = _documents.Where(tab => !tab.IsDisposed)
            .Select(tab => (Tab: tab, tab.Enabled)).ToArray();
        _packageProgress = progress;

        try
        {
            progress.Show(this);

            foreach (var entry in documents)
                entry.Tab.Enabled = false;

            Enabled = false;

            if (!await run(progress).ConfigureAwait(false))
                return;

            Task refresh = Task.CompletedTask;
            await RunSaveUiAsync(() =>
            {
                InvalidateDependencies();
                _packages.Clear();
                progress.ReportImmediately(new("Refreshing the working directory…"));
                refresh = Browser.RefreshDirectoryAsync(progress, CancellationToken.None);
            });
            await refresh.ConfigureAwait(false);
        }
        finally
        {
            await RunSaveUiAsync(() =>
            {
                Enabled = true;

                foreach (var entry in documents)
                    if (!entry.Tab.IsDisposed)
                        entry.Tab.Enabled = entry.Enabled;

                _packageProgress = null;
                deferred.Dispose();
                progress.Close();
                progress.Dispose();
            });
        }
    }

    // Called on the discovery worker. Only prompt on the UI thread for a missing or stale credential.
    private string GetPackagePassword(string path, Dictionary<string, string?> credentials)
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
                credentials.Remove(path);
                Invoke(() => _archivePasswords.Remove(path));
            }
        }

        var password = Invoke(() => AssetPassword(path));

        if (string.IsNullOrWhiteSpace(password))
            throw new OperationCanceledException();

        credentials[path] = password;
        return password;
    }
}
