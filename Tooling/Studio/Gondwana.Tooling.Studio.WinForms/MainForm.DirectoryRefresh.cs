using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.WinForms.Documents;

namespace Gondwana.Tooling.Studio.WinForms;

public sealed partial class MainForm
{
    private CancellationTokenSource? _workingDirectoryRefreshCancellation;
    private Task<bool> _workingDirectoryRefresh = Task.FromResult(true);
    private WorkingDirectoryRefreshDialog? _refreshProgressDialog;

    internal Task<bool> WorkingDirectoryRefresh => _workingDirectoryRefresh;
    internal WorkingDirectoryRefreshDialog? RefreshProgressDialog => _refreshProgressDialog;

    /// <summary>Refreshes saved source observations and the browser with an owned progress window.</summary>
    /// <remarks>Start on the UI thread. Repeated requests share the running operation.</remarks>
    internal Task<bool> RefreshWorkingDirectoryAsync()
    {
        if (_workingDirectoryRefreshCancellation is not null)
            return _workingDirectoryRefresh;

        if (_disposed || _shutdownPending || !Enabled || _savingAll || _cliMutation ||
            _saves.Values.Any(task => !task.IsCompleted))
            return Task.FromResult(false);

        var cancellation = _workingDirectoryRefreshCancellation = new CancellationTokenSource();
        _workingDirectoryRefresh = RunWorkingDirectoryRefreshAsync(cancellation);
        return _workingDirectoryRefresh;
    }

    private async Task<bool> RunWorkingDirectoryRefreshAsync(CancellationTokenSource cancellation)
    {
        var token = cancellation.Token;
        WorkingDirectoryRefreshDialog? progress = null;
        IDisposable? deferredRefreshes = null;
        StudioDockDocument[] documents = [];
        string directory = string.Empty;
        bool wasEnabled = true;
        Exception? failure = null;

        try
        {
            // Explicit dispatch also supports callers whose STA has no ambient context.
            await OnDependencyUiAsync(
                () =>
                {
                    directory = Browser.WorkingDirectory;
                    documents = _documents.Where(document => !document.IsDisposed).ToArray();
                    deferredRefreshes = Browser.DeferRefreshes(discardPendingOnDispose: true);
                    progress = _refreshProgressDialog = new WorkingDirectoryRefreshDialog();
                    wasEnabled = Enabled;
                    progress.Show(this);
                    Enabled = false;
                    UpdateToolbarState();
                    progress.Update();
                },
                token).ConfigureAwait(false);

            for (int index = 0; index < documents.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                var document = documents[index];

                await OnDependencyUiAsync(
                    () => progress!.Report(new(
                        $"Checking document sources ({index + 1} of {documents.Length}): {document.Document.Caption}",
                        index,
                        documents.Length)),
                    token).ConfigureAwait(false);

                await RefreshSourceRegistrationsAsync(document, token).ConfigureAwait(false);
            }

            DocumentSourceMonitor.Registration[] registrations = [];

            await OnDependencyUiAsync(
                () => registrations = _dependencySources
                    .Concat(_documents.Where(document => !document.IsDisposed)
                        .SelectMany(document => document.Document.Sources.Values))
                    .ToArray(),
                token).ConfigureAwait(false);

            await Browser.RunArchiveReadAsync(
                () => Task.Run(
                    async () =>
                    {
                        for (int index = 0; index < registrations.Length; index++)
                        {
                            token.ThrowIfCancellationRequested();
                            var registration = registrations[index];
                            progress!.Report(new(
                                $"Verifying saved files ({index + 1} of {registrations.Length}): {registration.Location.Path}",
                                index,
                                registrations.Length));

                            try
                            {
                                // Verify is monitor-serialized; its callbacks only enqueue UI work.
                                registration.Verify();
                            }
                            catch (ObjectDisposedException)
                            {
                                // A queued source update may replace a captured registration.
                            }

                            // Let posted source changes release or update registrations before
                            // the next verification takes the monitor's shared lock.
                            await OnDependencyUiAsync(
                                () => progress.Report(new(
                                    $"Verifying saved files ({index + 1} of {registrations.Length})",
                                    index + 1,
                                    registrations.Length)),
                                token).ConfigureAwait(false);
                        }

                        return true;
                    },
                    token),
                token).ConfigureAwait(false);

            Task refresh = Task.CompletedTask;

            await OnDependencyUiAsync(
                () =>
                {
                    if (!string.Equals(directory, Browser.WorkingDirectory, StringComparison.OrdinalIgnoreCase))
                        throw new OperationCanceledException("The working directory changed during refresh.");

                    refresh = Browser.RefreshDirectoryAsync(progress!, token);
                },
                token).ConfigureAwait(false);

            await refresh.ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            failure = ex;
            return false;
        }
        finally
        {
            try
            {
                if (!_disposed)
                {
                    await OnDependencyUiAsync(
                        () =>
                        {
                            deferredRefreshes?.Dispose();

                            if (ReferenceEquals(_workingDirectoryRefreshCancellation, cancellation))
                                _workingDirectoryRefreshCancellation = null;

                            if (progress is { IsDisposed: false })
                            {
                                progress.Close();
                                progress.Dispose();
                            }

                            _refreshProgressDialog = null;

                            if (_disposed)
                                return;

                            Enabled = wasEnabled && !_shutdownPending;
                            UpdateToolbarState();

                            if (failure is not null)
                                ReportError(failure);
                        },
                        CancellationToken.None).ConfigureAwait(false);
                }
            }
            finally
            {
                cancellation.Dispose();
            }
        }
    }
}
