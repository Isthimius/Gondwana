using System.ComponentModel;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Gondwana.Tooling.Studio.WinForms.Documents;

namespace Gondwana.Tooling.Studio.WinForms;

public sealed partial class MainForm
{
    private readonly DocumentSourceMonitor _sourceMonitor = new();
    private bool _sourceBrowserRefreshQueued;

    private sealed record SourceRegistrationCapture(
        AssetLocation Owner,
        AssetLocation? Primary,
        (AssetLocation Location, byte[] Bytes)[] Roots,
        AssetLocation[] PreviewSources,
        bool ArchiveOwner,
        bool Complete,
        long Generation,
        long ChangeEpoch,
        DocumentSourceVersion? AcceptedSource,
        string? SourceSignature,
        string? PrimaryPassword,
        bool VerifyPrimary,
        Dictionary<AssetLocation, DocumentSourceVersion> Previous,
        IReadOnlyDictionary<AssetLocation, DocumentSourceVersion>? RefreshedPreviews,
        Dictionary<string, string?> Credentials);

    private sealed record PreparedSourceRegistrations(
        SourceInventory Inventory,
        HashSet<AssetLocation> Watchable,
        bool PrimaryReverted);

    internal int SourceRegistrationCount => _documents.Sum(d => d.Document.Sources.Count) + _dependencySources.Count;

    private void SourcesChanged(object? sender, EventArgs e)
    {
        if (sender is not StudioDocument model || _disposed)
            return;

        model.Subscriptions.Changed(_dependencyUi, model.SourceSignature, () =>
        {
            if (_disposed)
                return;

            var tab = _documents.FirstOrDefault(d => d.Document == model);

            if (tab is null || tab.IsDisposed)
                return;

            // A save owns its post-install refresh. If it fails or newer edits arrive,
            // retry discovery outside the archive reader gate after it finishes.
            if (tab.Saves.Pending is { IsCompleted: false } saving)
                _ = RefreshAfterSaveAsync(tab, saving);
            else if (model.Kind == "plugin")
                _ = RefreshPluginSourcesAsync(tab);
            else
                RefreshSourceRegistrations(tab);
        }, reuseStalePreview: model.Kind == "plugin");
    }

    private async Task RefreshPluginSourcesAsync(StudioDockDocument tab)
    {
        try
        {
            await RefreshSourceRegistrationsAsync(tab, CancellationToken.None);
        }
        catch (Exception error)
        {
            if (!_disposed && !tab.IsDisposed)
                ReportError(error);
        }
    }

    private async Task RefreshAfterSaveAsync(StudioDockDocument tab, Task<bool> saving)
    {
        try
        {
            await saving.ConfigureAwait(false);
            await OnDependencyUiAsync(() =>
            {
                if (!_disposed && !tab.IsDisposed)
                    SourcesChanged(tab.Document, EventArgs.Empty);
            }, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            _dependencyUi.Post(_ =>
            {
                if (!_disposed)
                    ReportError(error);
            }, null);
        }
    }

    private SourceRegistrationCapture CaptureSourceRegistrations(
        StudioDocument model,
        IReadOnlyDictionary<AssetLocation, DocumentSourceVersion>? refreshedPreviews)
    {
        var primary = model.Location;
        var owner = primary ?? new AssetLocation(
            StudioDocument.TypeFor(model.Extension),
            Path.Combine(model.ReferenceDirectory, "Untitled." + model.Extension));

        (AssetLocation Location, byte[] Bytes)[] roots = [];
        bool complete = true;
        string? signature = null;

        try
        {
            // Serialize and copy live editors only on their owning UI thread. Workers
            // receive detached bytes, never a model delegate, editor or adopted archive.
            roots = model.SerializePacked is not null
                ? [(owner, model.SerializePacked())]
                : model.Editor is Gondwana.Tooling.Studio.Assets.WinForms.AssetEditorControl assets
                    ? DocumentSourceDependencies.ArchiveRoots(assets.AssetsFile).ToArray()
                    : [];

            signature = model.SourceSignature?.Invoke();
        }
        catch (Exception ex) when (SourceInventory.IsDiscoveryError(ex))
        {
            complete = false;
        }

        var previous = model.Subscriptions.CaptureDependencies();

        foreach (var (location, version) in model.LoadedPreviews)
            previous[location] = version;

        return new(
            owner,
            primary,
            roots,
            model.PreviewSources,
            model.Kind == "asset",
            complete,
            model.SourceGeneration,
            model.Subscriptions.ChangeEpoch,
            model.AcceptedSource,
            signature,
            model.ArchivePassword,
            model.ContentStale,
            previous,
            refreshedPreviews?.ToDictionary(p => p.Key, p => p.Value, DocumentLocationComparer.Instance),
            new Dictionary<string, string?>(_archivePasswords, StringComparer.OrdinalIgnoreCase));
    }

    // Reuse the existing format/reference walker, including every logical member. This is a
    // subscription inventory, not a second graph or workspace scan. Remote URIs are omitted by References.
    private static PreparedSourceRegistrations ReadSourceRegistrations(
        SourceRegistrationCapture captured,
        CancellationToken token)
    {
        var inventory = SourceInventory.Read(() => captured.Owner, () => captured.Roots, captured.ArchiveOwner,
            path => captured.Credentials.GetValueOrDefault(path), captured.Previous,
            captured.RefreshedPreviews, captured.Complete, token, captured.PreviewSources);
        var watchable = new HashSet<AssetLocation>(DocumentLocationComparer.Instance);

        foreach (var dependency in inventory.Versions.Keys)
        {
            token.ThrowIfCancellationRequested();

            if (Directory.Exists(Path.GetDirectoryName(dependency.Path)))
                watchable.Add(dependency);
        }

        bool primaryReverted = false;

        if (captured.Primary is { } primary)
        {
            token.ThrowIfCancellationRequested();

            if (Directory.Exists(Path.GetDirectoryName(primary.Path)))
                watchable.Add(primary);

            if (captured.VerifyPrimary && captured.AcceptedSource is { } accepted)
                primaryReverted = DocumentSourceVersion.Read(primary, captured.PrimaryPassword) == accepted;
        }

        token.ThrowIfCancellationRequested();
        return new(inventory, watchable, primaryReverted);
    }

    private void RefreshSourceRegistrations(
        StudioDockDocument tab,
        IReadOnlyDictionary<AssetLocation, DocumentSourceVersion>? refreshedPreviews = null)
    {
        if (_disposed || tab.IsDisposed)
            return;

        var captured = CaptureSourceRegistrations(tab.Document, refreshedPreviews);

        try
        {
            ApplySourceRegistrations(tab, captured, ReadSourceRegistrations(captured, CancellationToken.None));
        }
        finally
        {
            captured.Credentials.Clear();
        }
    }

    /// <summary>Rebuilds source subscriptions without reading or hashing dependencies on the UI thread.</summary>
    internal async Task RefreshSourceRegistrationsAsync(StudioDockDocument tab, CancellationToken token)
    {
        SourceRegistrationCapture? captured = null;

        try
        {
            await OnDependencyUiAsync(
                () =>
                {
                    if (!_disposed && !tab.IsDisposed && _documents.Contains(tab))
                        captured = CaptureSourceRegistrations(tab.Document, null);
                },
                token).ConfigureAwait(false);

            if (captured is null)
                return;

            var snapshot = captured;
            var prepared = await Browser.RunArchiveReadAsync(
                () => Task.Run(() => ReadSourceRegistrations(snapshot, token), token),
                token).ConfigureAwait(false);

            await OnDependencyUiAsync(
                () =>
                {
                    if (_disposed || tab.IsDisposed || !_documents.Contains(tab))
                        return;

                    var model = tab.Document;

                    if (model.SourceGeneration != snapshot.Generation ||
                        model.Subscriptions.ChangeEpoch != snapshot.ChangeEpoch ||
                        !DocumentLocationComparer.Instance.Equals(model.Location, snapshot.Primary) ||
                        model.AcceptedSource != snapshot.AcceptedSource)
                        return;

                    ApplySourceRegistrations(tab, snapshot, prepared);
                },
                token).ConfigureAwait(false);
        }
        finally
        {
            captured?.Credentials.Clear();
        }
    }

    private void ApplySourceRegistrations(
        StudioDockDocument tab,
        SourceRegistrationCapture captured,
        PreparedSourceRegistrations prepared)
    {
        var model = tab.Document;
        model.LoadedPreviews.Clear();
        model.DependencyArchives.Clear();

        foreach (var location in prepared.Inventory.Versions.Keys)
        {
            if (location.AssetEntryName is not null)
                model.DependencyArchives.Add(location.Path);
        }

        model.Subscriptions.Install(prepared.Inventory, captured.Primary, captured.AcceptedSource,
            captured.SourceSignature, prepared.PrimaryReverted, _sourceMonitor, _dependencyUi, prepared.Watchable.Contains,
            (location, role) => role == DocumentSourceRole.Primary
                ? captured.PrimaryPassword
                : captured.Credentials.GetValueOrDefault(location.Path),
            change =>
            {
                if (!_disposed && !tab.IsDisposed && _documents.Contains(tab))
                    ApplySourceChange(tab, change);
            });

        tab.UpdateCaption();
    }

    private void ApplySourceChange(StudioDockDocument tab, DocumentSourceChange change)
    {
        var model = tab.Document;
        model.Subscriptions.Observe(change, model.AcceptedSource,
            model.PackedLocation() is null ? null : hash => model.ArchiveHash = hash, _packages.Invalidate);

        InvalidateDependencies(); // Cancels and generation-invalidates outstanding scans; never starts one.
        tab.UpdateCaption();
        QueueSourceBrowserRefresh();
    }

    private void QueueSourceBrowserRefresh()
    {
        if (_sourceBrowserRefreshQueued)
            return;

        _sourceBrowserRefreshQueued = true;

        _dependencyUi.Post(
            _ =>
            {
                _sourceBrowserRefreshQueued = false;

                if (!_disposed)
                {
                    Browser.RefreshDirectory();

                    // The manual refresh restores selection after its batched publication.
                    // Avoid synchronously materializing an unfinished ancestor here.
                    if (_workingDirectoryRefreshCancellation is null)
                        SyncActiveDocumentSelection();
                }
            },
            null);
    }

    /// <summary>Uses real verification but deterministic UI dispatch in integration tests and explicit refresh.</summary>
    internal void VerifyDocumentSources()
    {
        foreach (var registration in _dependencySources.ToArray())
            registration.Verify();

        foreach (var tab in _documents.ToArray())
            foreach (var registration in tab.Document.Sources.Values.ToArray())
                registration.Verify();
    }

    internal enum SourceConflictChoice { KeepEdits, Reload, SaveAs }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<StudioDocument, SourceConflictChoice> AskSourceConflict { get; set; } = model =>
        ThemedMessageBox.Show(
                $"{model.Caption} changed on disk. Your edits have been retained.\n\n" +
                "Yes: Reload from Disk (confirm discard next)\nNo: Save As a different file\nCancel: Keep My Edits (save remains protected)",
                "External content conflict",
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Warning) switch
            {
                DialogResult.Yes => SourceConflictChoice.Reload,
                DialogResult.No => SourceConflictChoice.SaveAs,
                _ => SourceConflictChoice.KeepEdits
            };

    internal async Task<bool> ResolveSourceConflict(StudioDockDocument tab)
    {
        if (tab.IsDisposed || !tab.Document.ContentStale)
            return false;

        return AskSourceConflict(tab.Document) switch
        {
            SourceConflictChoice.Reload => ReloadDocument(tab),
            SourceConflictChoice.SaveAs => await SaveDocument(tab, saveAs: true),
            _ => false
        };
    }

    private async Task HandleSourceSaveFailureAsync(StudioDockDocument tab, IOException error)
    {
        AssetLocation? location = null;
        DocumentSourceVersion? accepted = null;
        string? password = null;
        await RunSaveUiAsync(() =>
        {
            if (!tab.IsDisposed)
            {
                location = tab.Document.Location;
                accepted = tab.Document.AcceptedSource;
                password = tab.Document.ArchivePassword;
            }
        });

        DocumentSourceChange? ReadConflict() => DefinitionSave.Conflict(error, location, accepted, password);
        var change = location?.AssetEntryName is not null || location is not null && AssetArchiveFormat.IsArchive(location.Path)
            ? await Browser.RunArchiveReadAsync(() => Task.Run(ReadConflict), CancellationToken.None)
            : ReadConflict();

        await RunSaveUiAsync(() =>
        {
            if (_disposed || tab.IsDisposed)
                return;

            var model = tab.Document;

            if (change is null || !DocumentLocationComparer.Instance.Equals(model.Location, location) ||
                accepted != model.AcceptedSource)
            {
                ReportError(error);
                return;
            }

            ApplySourceChange(tab, change);

            if (!model.Conflict.RequestPrompt(change))
                return;

            // Reload/Save As must run after the current save has released its command gate.
            var saving = tab.Saves.Pending;
            _dependencyUi.Post(async _ =>
            {
                if (saving is not null)
                    await saving;

                if (!_disposed && !tab.IsDisposed && _documents.Contains(tab) && model.Conflict.IsCurrentPrompt(change))
                    await ResolveSourceConflict(tab);
            }, null);
        });
    }
}
