using System.ComponentModel;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Gondwana.Tooling.Studio.Tilesheets.WinForms;
using Gondwana.Tooling.Studio.WinForms.Documents;
using Gondwana.Tooling.Studio.WinForms.Panels;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.WinForms;

public sealed partial class MainForm : IResourceNavigator
{
    private readonly DependencyExplorerPanel _dependencies = new();
    private readonly SynchronizationContext _dependencyUi = new WindowsFormsSynchronizationContext();
    private DockContent? _dependencyTool;
    private CancellationTokenSource? _dependencyCancellation;
    private long _dependencyGeneration;
    private DefinitionReferenceDiscovery? _dependencyScan;
    private DefinitionReferenceDiscovery? _dependencyArchiveScan;
    private string? _dependencyArchivePath;
    private readonly List<DocumentSourceMonitor.Registration> _dependencySources = [];
    private ResourceAddress? _dependencyTarget;
    private bool _followDependencySelection;
    private bool _dependencyWholeDocument;
    internal DefinitionReferenceDiscovery? DependencyScan => DisplayDependencyScan();
    internal DependencyExplorerPanel DependencyPanel => _dependencies;
    internal Task DependencyRefresh { get; private set; } = Task.CompletedTask;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, Func<string, string?>, CancellationToken, Task<DefinitionReferenceDiscovery>>
        InspectDependencies
    { get; set; } =
        (scope, credentials, token) => Task.Run(() => DefinitionReferenceDiscovery.Inspect(scope, credentials, token));

    /// <summary>Uses the existing document registry and editor factory without reloading an open document.</summary>
    public ResourceNavigationResult Navigate(ResourceAddress address)
    {
        if (InvokeRequired)
            throw new InvalidOperationException("Studio navigation must run on its UI thread.");

        try
        {
            var format = StudioDocument.FormatFor(address.Location.AssetType);

            if (format is null && address.Location.AssetEntryName is null)
            {
                format = _editors.Resolve(address.Location.Path);
            }

            if (format is null || _editors.RegisteredType(format) != address.Location.AssetType)
                return new(false, false, $"No Studio definition editor supports {address.Location}.");

            if (address.Location.AssetEntryName is null && _editors.Resolve(address.Location.Path) != format)
                return new(false, false, $"Expected {format} document: {address.Location}.");

            var document = OpenDocument(address.Location);

            if (address.Member is not null && !document.Document.SelectMember(address.Member))
                return new(
                    true,
                    false,
                    $"Opened document; member '{address.Member}' is missing or ambiguous in the current editor: {address.Location}.");

            if (address.Region is { } region && (address.Member is null ||
                document.Document.Editor is not TilesheetEditorControl tilesheet || !tilesheet.TrySelectRegion(region)))
                return new(true, false, $"Opened {address.Location}; region '{region}' is missing or ambiguous in member '{address.Member}'.");

            document.Activate();
            document.Document.Editor.Focus();

            return address.FieldPath is null
                ? new(true, true, $"Opened {address}.")
                : new(true, false, $"Selected nearest supported member. Reference field: {address.FieldPath}");
        }
        catch (OperationCanceledException)
        {
            return new(false, false, "Navigation cancelled; archive authentication may be required.");
        }
        catch (Exception ex)
        {
            return new(false, false, $"Cannot navigate to {address}: {ex.Message}");
        }
    }

    private void OpenEditorSource(ResourceAddress address)
    {
        var result = Navigate(address);
        var severity = LogNavigation(result);
        _statusBar.Report(result.Message, severity);
    }

    private MessageSeverity LogNavigation(ResourceNavigationResult result)
    {
        var severity = !result.Opened ? MessageSeverity.Error :
            result.Exact ? MessageSeverity.Info : MessageSeverity.Warning;
        _output.Log($"{severity}: {result.Message}");
        return severity;
    }

    private void InitializeDependencies()
    {
        _dependencyTool = AddTool(
            "shell.dependencies",
            "Dependency Explorer",
            _dependencies,
            DockState.DockRight);

        _dependencies.RefreshRequested += () =>
        {
            InvalidateDependencies();
            RequestDependencyRefresh();
        };

        _dependencies.ScopeRequested += wholeDocument =>
        {
            if (_dependencyTarget is null || (!wholeDocument && _dependencyTarget.Member is null))
                return;

            _dependencyWholeDocument = wholeDocument;
            UpdateDependencyScopeControls();
            RequestDependencyRefresh(); // Requery the existing scan, never rescan just to switch scope.
        };

        _dependencies.NavigateRequested += address =>
        {
            var result = Navigate(address);
            var severity = LogNavigation(result);

            if (!result.Exact)
                _dependencies.SetStatus(result.Message, severity: severity);
        };

        Browser.Tree.ItemDrag += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || e.Item is not TreeNode node || _cliMutation)
                return;

            if (DirectoryDragAddress(node) is { } address)
                StartResourceDrag(Browser.Tree, address);
        };

        _dependencies.ResourceDragRequested += StartResourceDrag;
        _dependencies.CanAcceptResourceDrop = () => !_disposed && !_cliMutation;

        Browser.ReferencesRequested +=
            (location, dependents) => ShowDependencies(new(location), follow: false, dependents);

        _dependencies.InspectRequested += (address, dependents) => ShowDependencies(address, follow: false, dependents);
    }

    internal void ShowDependencies(ResourceAddress? address = null, bool follow = true, bool? dependents = null)
    {
        _followDependencySelection = follow;
        _dependencyTarget = address ?? ActiveAddress();
        _dependencyWholeDocument = _dependencyTarget?.Member is null;
        UpdateDependencyScopeControls();
        _dependencies.RequestedSection = dependents;
        _dependencyTool?.Show(Workspace);
        RequestDependencyRefresh();
    }

    private void RequestDependencyRefresh()
    {
        // A new target can reuse an in-flight scan. Its eventual publication
        // queries the latest target; keep the task representing that actual scan.
        if (_dependencyTarget is null)
            PresentNoDependencyTarget();

        if (_dependencyCancellation is null)
            DependencyRefresh = RefreshDependenciesAsync();
    }

    private ResourceAddress? ActiveAddress() => ActiveDocument?.Document is { Location: { } location } document
        ? new(location, document.SelectedMember)
        : null;

    private void UpdateDependencyScopeControls() =>
        _dependencies.SetScope(
            _dependencyWholeDocument || _dependencyTarget?.Member is null,
            _dependencyTarget?.Member is not null,
            _dependencyTarget is not null);

    private void DependencySelectionChanged(object? sender = null, EventArgs? e = null)
    {
        if (!_followDependencySelection || _disposed)
            return;

        _dependencyTarget = ActiveAddress();
        UpdateDependencyScopeControls();

        if (_startupPending || _loadingWorkspace)
            return;

        RequestDependencyRefresh();
    }

    private void InvalidateDependencies()
    {
        _dependencyGeneration++;

        foreach (var source in _dependencySources)
            source.Dispose();

        _dependencySources.Clear();
        _dependencyCancellation?.Cancel();
        _dependencyCancellation?.Dispose();
        _dependencyCancellation = null;
        _dependencyScan = null;
        _dependencyArchiveScan = null;
        _dependencyArchivePath = null;

        if (!_disposed)
            _dependencies.SetStatus("Saved content changed. Refresh / Rescan to update dependencies.", severity: MessageSeverity.Warning);
    }

    private string? ExplicitDependencyArchive() =>
        _dependencyTarget is { } target && _dependencyScan?.RequiresExplicitArchiveInspection(target.Location) == true
            ? target.Location.Path
            : null;

    private string? PendingDependencyArchive()
    {
        var path = ExplicitDependencyArchive();
        return path is not null && !StringComparer.OrdinalIgnoreCase.Equals(path, _dependencyArchivePath)
            ? path
            : null;
    }

    private DefinitionReferenceDiscovery? DisplayDependencyScan() =>
        ExplicitDependencyArchive() is { } path && StringComparer.OrdinalIgnoreCase.Equals(path, _dependencyArchivePath)
            ? _dependencyArchiveScan
            : _dependencyScan;

    private void PresentNoDependencyTarget()
    {
        UpdateDependencyScopeControls();
        _dependencies.ClearResults();
        _dependencies.SetStatus("Select a saved document, drop a file or resource here, or use Find References in the working directory.");
    }

    internal async Task RefreshDependenciesAsync()
    {
        if (_disposed)
            return;

        if (_dependencyTarget is null)
        {
            PresentNoDependencyTarget();
            return;
        }

        if (_dependencyCancellation is not null)
            return;

        var nextArchive = PendingDependencyArchive();

        if (_dependencyScan is not null && nextArchive is null)
        {
            PresentDependencies();
            return;
        }

        var cancellation = _dependencyCancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        var generation = _dependencyGeneration;
        var scope = Browser.WorkingDirectory;
        // Never prompt or access the UI-owned credential cache from the scanner thread.
        var credentials = new Dictionary<string, string?>(_archivePasswords, StringComparer.OrdinalIgnoreCase);
        _dependencies.SetStatus($"Scanning saved content in {scope}…", severity: MessageSeverity.Info);

        try
        {
            bool finished = false;

            while (!finished)
            {
                var archive = nextArchive;
                var scan = await Browser.RunArchiveReadAsync(
                    () => archive is null
                        ? InspectDependencies(scope, path => credentials.GetValueOrDefault(path), token)
                        : Task.Run(() => DefinitionReferenceDiscovery.InspectIncludingArchive(
                            scope, archive, path => credentials.GetValueOrDefault(path), token), token),
                    token).ConfigureAwait(false);

                await Task.Run(
                    () =>
                    {
                        foreach (var (path, version) in scan.SourceVersions)
                        {
                            token.ThrowIfCancellationRequested();
                            DocumentSourceSave.Verify(new(Gondwana.Assets.AssetTypes.Misc, path), version);
                        }
                    },
                    token).ConfigureAwait(false);

                await OnDependencyUiAsync(
                    () =>
                    {
                        if (_disposed || generation != _dependencyGeneration || token.IsCancellationRequested)
                        {
                            finished = true;
                            return;
                        }

                        if (archive is null)
                        {
                            _dependencyScan = scan;
                        }
                        else
                        {
                            _dependencyArchiveScan = scan;
                            _dependencyArchivePath = archive;
                        }

                        // Retain the ordinary scope scan separately: an explicit
                        // archive error must not affect unrelated later queries.
                        foreach (var source in _dependencySources)
                            source.Dispose();

                        _dependencySources.Clear();
                        RegisterDependencyScanSources(_dependencyScan!, generation);

                        if (_dependencyArchiveScan is not null)
                            RegisterDependencyScanSources(_dependencyArchiveScan, generation, _dependencyScan);

                        // The latest target may have arrived while either scan
                        // was running. Keep the original task until it is ready.
                        nextArchive = PendingDependencyArchive();

                        if (nextArchive is not null)
                            return;

                        _dependencyCancellation = null;
                        PresentDependencies();
                        finished = true;
                    },
                    token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            try
            {
                await OnDependencyUiAsync(
                    () =>
                    {
                        if (!_disposed && generation == _dependencyGeneration)
                        {
                            _dependencyCancellation = null;

                            if (_dependencyTarget is null)
                                PresentNoDependencyTarget();
                            else
                                _dependencies.SetStatus($"Scan failed: {ex.Message}", severity: MessageSeverity.Error);
                        }
                    },
                    token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
        }
        finally
        {
            credentials.Clear();
            cancellation.Dispose();
        }
    }

    private void PresentDependencies()
    {
        if (_disposed)
            return;

        if (_dependencyTarget is null)
        {
            PresentNoDependencyTarget();
            return;
        }

        if (DisplayDependencyScan() is { } scan)
            _dependencies.ShowResults(
                _dependencyWholeDocument ? new ResourceAddress(_dependencyTarget.Location) : _dependencyTarget,
                scan,
                _documents.Any(d => d.Document.Dirty()));
    }

    private void RegisterDependencyScanSources(
        DefinitionReferenceDiscovery scan,
        long generation,
        DefinitionReferenceDiscovery? alreadyRegistered = null)
    {
        // The existing scan owns the inventory and captured bytes. Watch only those files;
        // additions outside this inventory still require explicit Refresh / Rescan.
        foreach (var (path, version) in scan.SourceVersions)
        {
            if (alreadyRegistered?.SourceVersions.ContainsKey(path) == true ||
                !Directory.Exists(Path.GetDirectoryName(path)))
                continue;

            _dependencySources.Add(
                _sourceMonitor.Register(
                    new(Gondwana.Assets.AssetTypes.Misc, path),
                    version,
                    DocumentSourceRole.Dependency,
                    change => _dependencyUi.Post(
                        _ =>
                        {
                            if (_disposed || generation != _dependencyGeneration)
                                return;

                            InvalidateDependencies();
                            _packages.ObserveWrite(change.Location.Path);
                            QueueSourceBrowserRefresh();
                        },
                        null)));
        }
    }

    private async Task OnDependencyUiAsync(Action action, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = token.Register(() => completion.TrySetCanceled(token));

        _dependencyUi.Post(
            _ =>
            {
                if (token.IsCancellationRequested)
                    return;

                try
                {
                    action();
                    completion.TrySetResult();
                }
                catch (Exception ex)
                {
                    completion.TrySetException(ex);
                }
            },
            null);

        await completion.Task.ConfigureAwait(false);
    }
}
