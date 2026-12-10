using System.ComponentModel;
using System.Runtime.CompilerServices;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Gondwana.Tooling.Studio.WinForms.Documents;

namespace Gondwana.Tooling.Studio.WinForms;

public sealed partial class MainForm
{
    private readonly DocumentSourceMonitor _sourceMonitor = new();
    private bool _sourceBrowserRefreshQueued;
    private readonly ConditionalWeakTable<StudioDocument, SourceRefreshEpoch> _sourceRefreshEpochs = new();

    private sealed class SourceRefreshEpoch
    {
        internal long Value;
    }

    private sealed record SourceRegistrationCapture(
        AssetLocation Owner,
        AssetLocation? Primary,
        (AssetLocation Location, byte[] Bytes)[] Roots,
        bool ArchiveOwner,
        bool Complete,
        long Generation,
        long ChangeEpoch,
        DocumentSourceVersion? AcceptedSource,
        string? SourceSignature,
        string? PrimaryPassword,
        bool VerifyPrimary,
        Dictionary<AssetLocation, DocumentSourceVersion> Previous,
        AssetLocation[] PreviousDependencies,
        IReadOnlyDictionary<AssetLocation, DocumentSourceVersion>? RefreshedPreviews,
        Dictionary<string, string?> Credentials);

    private sealed record PreparedSourceRegistrations(
        bool Complete,
        AssetLocation[] Dependencies,
        Dictionary<AssetLocation, DocumentSourceVersion> Versions,
        HashSet<AssetLocation> Watchable,
        bool PrimaryReverted);

    internal int SourceRegistrationCount => _documents.Sum(d => d.Document.Sources.Count) + _dependencySources.Count;

    private void SourcesChanged(object? sender, EventArgs e)
    {
        if (sender is not StudioDocument model || _disposed)
            return;

        _sourceRefreshEpochs.GetValue(model, static _ => new()).Value++;

        if (model.SourcesQueued)
            return;

        model.SourcesQueued = true;

        _dependencyUi.Post(
            _ =>
            {
                model.SourcesQueued = false;

                if (_disposed)
                    return;

                var tab = _documents.FirstOrDefault(d => d.Document == model);

                if (tab is not null && !tab.IsDisposed)
                {
                    var signature = SceneSourceSignature(model);

                    if (signature is not null && signature == model.RegisteredSourceSignature &&
                        !model.ContentStale && !model.PreviewStale)
                        return;

                    RefreshSourceRegistrations(tab);
                }
            },
            null);
    }

    private static string? SceneSourceSignature(StudioDocument model) =>
        model.Editor is Gondwana.Tooling.Studio.Scenes.WinForms.SceneEditorControl scene
            ? scene.Document.SourceReferenceSignature()
            : null;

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

            signature = SceneSourceSignature(model);
        }
        catch (Exception ex) when (IsSourceDiscoveryError(ex))
        {
            complete = false;
        }

        return new(
            owner,
            primary,
            roots,
            model.Kind == "asset",
            complete,
            model.SourceGeneration,
            _sourceRefreshEpochs.GetValue(model, static _ => new()).Value,
            model.AcceptedSource,
            signature,
            model.ArchivePassword,
            model.ContentStale,
            model.Sources.ToDictionary(p => p.Key, p => p.Value.Accepted, DocumentLocationComparer.Instance),
            model.Sources.Where(p => p.Value.Role == DocumentSourceRole.Dependency).Select(p => p.Key).ToArray(),
            refreshedPreviews?.ToDictionary(p => p.Key, p => p.Value, DocumentLocationComparer.Instance),
            new Dictionary<string, string?>(_archivePasswords, StringComparer.OrdinalIgnoreCase));
    }

    // Reuse the existing format/reference walker, including every logical member. This is a
    // subscription inventory, not a second graph or workspace scan. Remote URIs are omitted by References.
    private static PreparedSourceRegistrations ReadSourceRegistrations(
        SourceRegistrationCapture captured,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        bool complete = captured.Complete;
        var discovered = new Dictionary<AssetLocation, DocumentSourceVersion>(DocumentLocationComparer.Instance);
        var observed = new HashSet<AssetLocation>(DocumentLocationComparer.Instance);

        try
        {
            if (complete)
            {
                foreach (var dependency in DocumentSourceDependencies.Discover(
                             captured.Owner,
                             captured.Roots,
                             captured.ArchiveOwner,
                             path => captured.Credentials.GetValueOrDefault(path),
                             discovered,
                             observed))
                {
                    token.ThrowIfCancellationRequested();
                }
            }
        }
        catch (Exception ex) when (IsSourceDiscoveryError(ex))
        {
            complete = false;
        }

        if (!complete)
        {
            // Keep prior transitive subscriptions and references yielded before a malformed
            // member or unavailable archive interrupted discovery, including on first open.
            observed.UnionWith(captured.PreviousDependencies);
        }

        var dependencies = observed.ToArray();
        var versions = new Dictionary<AssetLocation, DocumentSourceVersion>(DocumentLocationComparer.Instance);
        var watchable = new HashSet<AssetLocation>(DocumentLocationComparer.Instance);

        foreach (var dependency in dependencies)
        {
            token.ThrowIfCancellationRequested();
            versions[dependency] = captured.RefreshedPreviews?.GetValueOrDefault(dependency)
                ?? captured.Previous.GetValueOrDefault(dependency)
                ?? discovered.GetValueOrDefault(dependency)
                ?? DocumentSourceVersion.Read(dependency, captured.Credentials.GetValueOrDefault(dependency.Path));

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
        return new(complete, dependencies, versions, watchable, primaryReverted);
    }

    private static bool IsSourceDiscoveryError(Exception ex) => ex is IOException or InvalidDataException
        or ArgumentException or InvalidOperationException or NullReferenceException or Newtonsoft.Json.JsonException;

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
                        _sourceRefreshEpochs.GetValue(model, static _ => new()).Value != snapshot.ChangeEpoch ||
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
        model.RegisteredSourceSignature = null;
        var generation = ++model.SourceGeneration;

        foreach (var registration in model.Sources.Values)
            registration.Dispose();

        model.Sources.Clear();
        var primary = captured.Primary;

        if (primary is not null && captured.AcceptedSource is { } accepted)
            Register(primary, accepted, DocumentSourceRole.Primary);

        model.DependencyArchives.Clear();

        foreach (var dependency in prepared.Dependencies)
        {
            if (model.Sources.ContainsKey(dependency))
                continue;

            if (dependency.AssetEntryName is not null)
                model.DependencyArchives.Add(dependency.Path);

            Register(dependency, prepared.Versions[dependency], DocumentSourceRole.Dependency);
        }

        if (prepared.Complete && prepared.Dependencies.All(model.Sources.ContainsKey) &&
            (primary is null || model.Sources.ContainsKey(primary)))
            model.RegisteredSourceSignature = captured.SourceSignature;

        // A recreated registration starts at the accepted bytes, so it will not emit
        // a recovery event. Clear only a primary verified against that same baseline.
        if (model.ContentStale && prepared.PrimaryReverted)
        {
            model.ContentStale = false;
            model.SourceProblem = null;
            model.PromptedConflict = null;
            tab.UpdateCaption();
        }

        void Register(AssetLocation location, DocumentSourceVersion version, DocumentSourceRole role)
        {
            // Missing parent directories cannot be watched. A later edit/Refresh retries them.
            if (!prepared.Watchable.Contains(location))
                return;

            var password = role == DocumentSourceRole.Primary
                ? captured.PrimaryPassword
                : captured.Credentials.GetValueOrDefault(location.Path);

            model.Sources.Add(
                location,
                _sourceMonitor.Register(
                    location,
                    version,
                    role,
                    change =>
                    {
                        // Under the shared monitor lock: only enqueue. Never Invoke, inspect controls, or reload here.
                        _dependencyUi.Post(
                            _ =>
                            {
                                if (_disposed || tab.IsDisposed || !_documents.Contains(tab) ||
                                    model.SourceGeneration != generation)
                                    return;

                                ApplySourceChange(tab, change);
                            },
                            null);
                    },
                    password));
        }
    }

    private void ApplySourceChange(StudioDockDocument tab, DocumentSourceChange change)
    {
        var model = tab.Document;
        _sourceRefreshEpochs.GetValue(model, static _ => new()).Value++;

        if (change.Role == DocumentSourceRole.Primary)
        {
            var accepted = model.AcceptedSource;

            if (change.Current == accepted)
            {
                model.ContentStale = false;
                model.SourceProblem = null;
            }
            else if (change.Kind == DocumentSourceChangeKind.ContainerChanged && model.PackedLocation() is not null &&
                     change.Current.ContentHash == accepted?.ContentHash)
            {
                // Another entry changed. Retain this entry's model and history, but use the verified
                // physical baseline when coordinating its next archive save.
                model.ArchiveHash = Convert.FromHexString(change.Current.PhysicalHash!);
                model.Sources[change.Location].Accept(change.Current);
                model.ContentStale = false;
                model.SourceProblem = null;
            }
            else
            {
                model.ContentStale = true;

                model.SourceProblem = change.Kind switch
                {
                    DocumentSourceChangeKind.Renamed =>
                        $"Source renamed to {change.RenamedTo}. The document still targets its original location.",
                    DocumentSourceChangeKind.Deleted =>
                        "Source or typed entry is missing. Keep edits, retry Reload, or Save As.",
                    DocumentSourceChangeKind.Inaccessible =>
                        "Source is temporarily inaccessible. Retrying verification; edits are retained.",
                    _ =>
                        "Saved content changed outside this editor. Reload or Save As; Keep My Edits does not authorize overwrite."
                };
            }
        }
        else if (change.Kind != DocumentSourceChangeKind.ContainerChanged && change.Current != change.Accepted)
            model.PreviewStale = true;

        _packages.Invalidate(change.Location.Path);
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

    private bool HandleSourceSaveFailure(StudioDockDocument tab)
    {
        var model = tab.Document;

        if (model.Location is not { } location || model.AcceptedSource is not { } accepted)
            return false;

        var current = DocumentSourceVersion.Read(location, model.ArchivePassword);

        if (current == accepted)
            return false;

        ApplySourceChange(
            tab,
            new(
                location,
                DocumentSourceRole.Primary,
                current.Status == DocumentSourceStatus.Inaccessible ? DocumentSourceChangeKind.Inaccessible :
                current.Status == DocumentSourceStatus.Missing ? DocumentSourceChangeKind.Deleted :
                DocumentSourceChangeKind.ContentChanged,
                accepted,
                current));

        if (model.PromptedConflict != current)
        {
            model.PromptedConflict = current;

            // The current save must finish before Reload/Save As can run through the normal command gates.
            _dependencyUi.Post(
                async _ =>
                {
                    if (!_disposed && !tab.IsDisposed && _documents.Contains(tab) && model.ContentStale)
                        await ResolveSourceConflict(tab);
                },
                null);
        }

        return true;
    }
}
