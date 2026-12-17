using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.WinForms.Documents;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.WinForms;

public sealed partial class MainForm
{
    private CancellationTokenSource? _workingDirectoryRefreshCancellation;
    private Task<bool> _workingDirectoryRefresh = Task.FromResult(true);
    private WorkingDirectoryRefreshDialog? _refreshProgressDialog;
    private readonly TaskCompletionSource<bool> _startupCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IDisposable? _startupRefreshDeferral;
    private bool _startupPending = true;
    private bool _loadingWorkspace;
    private bool _preserveStartupSessionOnClose;

    internal Task<bool> WorkingDirectoryRefresh => _workingDirectoryRefresh;
    internal WorkingDirectoryRefreshDialog? RefreshProgressDialog => _refreshProgressDialog;
    internal Task<bool> StartupTask => _startupCompletion.Task;

    private void StartWorkspaceLoading()
    {
        if (!_startupPending || _disposed)
            return;

        _startupPending = false;
        _loadingWorkspace = true;
        var cancellation = _workingDirectoryRefreshCancellation = new CancellationTokenSource();
        _workingDirectoryRefresh = RunWorkingDirectoryRefreshAsync(cancellation, restoreWorkspace: true);
        _ = CompleteWorkspaceStartupAsync(_workingDirectoryRefresh);
    }

    private async Task CompleteWorkspaceStartupAsync(Task<bool> startup)
    {
        try
        {
            _startupCompletion.TrySetResult(await startup.ConfigureAwait(false));
        }
        catch (Exception ex)
        {
            _startupCompletion.TrySetException(ex);
        }
    }

    /// <summary>Refreshes saved source observations and the browser with an owned progress window.</summary>
    /// <remarks>Start on the UI thread. Repeated requests share the running operation.</remarks>
    internal Task<bool> RefreshWorkingDirectoryAsync()
    {
        if (_workingDirectoryRefreshCancellation is not null)
            return _workingDirectoryRefresh;

        if (_disposed || _startupPending || _shutdownPending || !Enabled || _savingAll || _cliMutation ||
            _documents.Any(document => document.Saves.Busy))
            return Task.FromResult(false);

        var cancellation = _workingDirectoryRefreshCancellation = new CancellationTokenSource();
        _workingDirectoryRefresh = RunWorkingDirectoryRefreshAsync(cancellation);
        return _workingDirectoryRefresh;
    }

    private async Task<bool> RunWorkingDirectoryRefreshAsync(
        CancellationTokenSource cancellation,
        bool restoreWorkspace = false)
    {
        var token = cancellation.Token;
        WorkingDirectoryRefreshDialog? progress = null;
        DockContent? focusedContent = null;
        IDisposable? deferredRefreshes = null;
        StudioDockDocument[] documents = [];
        string directory = string.Empty;
        bool wasEnabled = true;
        bool completed = false;
        Exception? failure = null;

        try
        {
            // Explicit dispatch also supports callers whose STA has no ambient context.
            await OnDependencyUiAsync(
                () =>
                {
                    directory = Browser.WorkingDirectory;
                    documents = _documents.Where(document => !document.IsDisposed).ToArray();
                    deferredRefreshes = restoreWorkspace
                        ? _startupRefreshDeferral
                        : Browser.DeferRefreshes(discardPendingOnDispose: true);

                    if (restoreWorkspace)
                        _startupRefreshDeferral = null;

                    progress = _refreshProgressDialog = new WorkingDirectoryRefreshDialog(
                        restoreWorkspace ? "Loading workspace" : "Refreshing working directory");
                    focusedContent = Workspace.ActiveContent as DockContent ?? ActiveDocument;
                    wasEnabled = Enabled;
                    progress.Show(this);
                    Enabled = false;
                    UpdateToolbarState();
                    progress.Update();
                },
                token).ConfigureAwait(false);

            if (restoreWorkspace)
            {
                await OnDependencyUiAsync(
                    () =>
                    {
                        token.ThrowIfCancellationRequested();
                        progress!.ReportImmediately(new("Restoring workspace…"));
                        RestoreSession(progress, token);
                        focusedContent = ActiveDocument;
                        directory = Browser.WorkingDirectory;
                    },
                    // A modal password prompt can pump messages inside this action.
                    // Await its unwind before cancellation closes the progress owner.
                    CancellationToken.None).ConfigureAwait(false);
            }
            else
                await RefreshOpenDocumentSourcesAsync(documents, progress!, token).ConfigureAwait(false);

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
            completed = true;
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
                            if (restoreWorkspace)
                            {
                                _startupRefreshDeferral?.Dispose();
                                _startupRefreshDeferral = null;
                                _loadingWorkspace = false;
                            }

                            deferredRefreshes?.Dispose();

                            if (ReferenceEquals(_workingDirectoryRefreshCancellation, cancellation))
                                _workingDirectoryRefreshCancellation = null;

                            bool restoreActivation = progress is { IsDisposed: false } &&
                                                     ReferenceEquals(ActiveForm, progress);

                            // Closing an active owned window can only reactivate an enabled owner.
                            // Otherwise dock tabs can select content without obtaining native focus.
                            Enabled = wasEnabled && !_shutdownPending;

                            if (progress is { IsDisposed: false })
                            {
                                progress.Close();
                                progress.Dispose();
                            }

                            _refreshProgressDialog = null;

                            if (_disposed)
                                return;

                            if (restoreActivation && Enabled && Visible)
                            {
                                Activate();

                                if (focusedContent is { IsDisposed: false } && focusedContent.DockPanel == Workspace)
                                    focusedContent.Activate();
                                else
                                    ActiveDocument?.Activate();
                            }

                            UpdateToolbarState();

                            if (restoreWorkspace && completed && !token.IsCancellationRequested)
                            {
                                _output.Log("Gondwana Studio ready.");
                                DependencySelectionChanged();
                            }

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

    private async Task RefreshOpenDocumentSourcesAsync(
        StudioDockDocument[] documents,
        WorkingDirectoryRefreshDialog progress,
        CancellationToken token)
    {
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
    }
}
