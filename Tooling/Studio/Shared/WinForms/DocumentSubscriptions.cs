using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>One document's source baselines and watcher lifetime. State changes run on the owning UI thread.</summary>
internal sealed class DocumentSubscriptions : IDisposable
{
    private bool _disposed;
    private bool _queued;
    private bool _monitoring;
    private string? _registeredSignature;
    private string? _monitorProblem;
    internal long Generation { get; private set; }
    internal long ChangeEpoch { get; private set; }
    internal bool PreviewStale { get; set; }
    internal PrimarySourceConflict Conflict { get; } = new();
    internal string? Problem => Conflict.Problem ?? _monitorProblem;
    internal Dictionary<AssetLocation, DocumentSourceMonitor.Registration> Active { get; } =
        new(DocumentSourceDependencies.Comparer);

    internal Dictionary<AssetLocation, DocumentSourceVersion> Dependencies { get; private set; } =
        new(DocumentSourceDependencies.Comparer);

    // A missing parent cannot be watched. Keep its last good bytes through a failed reload,
    // but let discovery establish the first baseline when the directory first appears.
    internal Dictionary<AssetLocation, DocumentSourceVersion> CaptureDependencies() =>
        Dependencies.Where(pair => !_monitoring || Active.ContainsKey(pair.Key) ||
                                   pair.Value.Status == DocumentSourceStatus.Available)
            .ToDictionary(pair => pair.Key, pair => pair.Value, DocumentSourceDependencies.Comparer);

    // A selection with an unchanged source signature must not cancel an in-flight registration read.
    internal void Changed(SynchronizationContext ui, Func<string>? signature, Action refresh, bool reuseStalePreview = false)
    {
        bool Current() => SourceInventory.IsCurrent(_registeredSignature, signature, Conflict.IsStale, PreviewStale && !reuseStalePreview);

        if (_disposed || Current())
            return;

        ChangeEpoch++;

        if (_queued)
            return;

        _queued = true;
        ui.Post(_ =>
        {
            _queued = false;

            if (!_disposed && !Current())
                refresh();
        }, null);
    }

    internal void Install(SourceInventory inventory, AssetLocation? primary, DocumentSourceVersion? accepted,
        string? signature, bool primaryReverted, DocumentSourceMonitor? monitor, SynchronizationContext ui,
        Func<AssetLocation, bool> watchable, Func<AssetLocation, DocumentSourceRole, string?> password,
        Action<DocumentSourceChange> observed)
    {
        if (_disposed)
            return;

        Retire();
        long generation = Generation;
        _monitorProblem = null;
        _monitoring = monitor is not null;
        Dependencies = inventory.Versions;

        if (inventory.Complete && Dependencies.Count == 0)
            PreviewStale = false;

        // A fresh watcher starts at the accepted bytes and cannot report a recovery that already occurred.
        if (primaryReverted)
            Conflict.Clear();

        if (monitor is null)
            return;

        if (inventory.Register(primary, accepted, Active, Register))
            _registeredSignature = signature;

        void Register(AssetLocation location, DocumentSourceVersion version, DocumentSourceRole role)
        {
            if (!watchable(location))
                return;

            try
            {
                Active.Add(location, monitor.Register(location, version, role, Dispatch, password(location, role)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                _monitorProblem = "Automatic monitoring unavailable: " + ex.Message;
            }
        }

        // Called under the monitor gate. Only post and check ownership after dispatch.
        void Dispatch(DocumentSourceChange change) => ui.Post(_ =>
        {
            if (Generation == generation)
                observed(change);
        }, null);
    }

    internal void Observe(DocumentSourceChange change, DocumentSourceVersion? accepted, Action<byte[]>? adoptArchive = null,
        Action<string>? invalidate = null)
    {
        ChangeEpoch++;

        if (change.Role == DocumentSourceRole.Primary)
        {
            if (adoptArchive is not null && change.Kind == DocumentSourceChangeKind.ContainerChanged &&
                change.Current.ContentHash == accepted?.ContentHash && change.Current.PhysicalHash is { } hash)
            {
                // A different entry changed. Keep this entry's model and history.
                adoptArchive(Convert.FromHexString(hash));
                Active[change.Location].Accept(change.Current);
                Conflict.Clear();
            }
            else
                Conflict.Observe(change, accepted);
        }
        else if (SourceInventory.ChangesPreview(change))
            PreviewStale = true;

        // A verified unchanged entry can keep its pixels. The catalog independently
        // checks the physical stamp and exact entries before serving a later request.
        if (change.Kind != DocumentSourceChangeKind.ContainerChanged)
            invalidate?.Invoke(change.Location.Path);
    }

    internal void ReloadPreviews(Func<string, string?> password, Action<string> invalidate, Func<bool> reload,
        AssetPackageCatalog? packages, Action<IReadOnlyDictionary<AssetLocation, DocumentSourceVersion>> accept)
    {
        long generation = Generation;
        long epoch = ChangeEpoch;

        try
        {
            var versions = DependencyPreviewReload.TryReload(Dependencies, password, invalidate, reload, packages);

            if (generation != Generation)
                return;

            PreviewStale = versions is null || epoch != ChangeEpoch;

            if (versions is not null && !PreviewStale)
                accept(versions);
        }
        catch
        {
            if (generation == Generation)
                PreviewStale = true;

            throw;
        }
    }

    private void Retire()
    {
        Generation++;
        _registeredSignature = null;

        foreach (var source in Active.Values)
            source.Dispose();

        Active.Clear();
    }

    public void Dispose()
    {
        _disposed = true;
        Retire();
        Dependencies.Clear();
    }
}
