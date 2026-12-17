using Gondwana.Assets;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>One editor's dependency baselines. Discovery alone must never acknowledge new artwork.</summary>
internal sealed record SourceInventory(bool Complete, Dictionary<AssetLocation, DocumentSourceVersion> Versions)
{
    internal static bool IsDiscoveryError(Exception ex) => ex is IOException or InvalidDataException
        or ArgumentException or InvalidOperationException or NullReferenceException or Newtonsoft.Json.JsonException;

    internal static bool IsCurrent(string? registered, Func<string>? signature, bool contentStale, bool previewStale) =>
        registered is not null && !contentStale && !previewStale && signature?.Invoke() == registered;

    internal static bool ChangesPreview(DocumentSourceChange change) =>
        change.Kind != DocumentSourceChangeKind.ContainerChanged && change.Current != change.Accepted;

    internal static SourceInventory Read(
        Func<AssetLocation> owner,
        Func<IEnumerable<(AssetLocation Location, byte[] Bytes)>> roots,
        bool archive,
        Func<string, string?> password,
        IReadOnlyDictionary<AssetLocation, DocumentSourceVersion> previous,
        IEnumerable<AssetLocation> previousDependencies,
        IReadOnlyDictionary<AssetLocation, DocumentSourceVersion>? refreshed = null,
        bool complete = true,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var comparer = DocumentSourceDependencies.Comparer;
        var discovered = new Dictionary<AssetLocation, DocumentSourceVersion>(comparer);
        var observed = new HashSet<AssetLocation>(comparer);

        try
        {
            if (complete)
            {
                foreach (var _ in DocumentSourceDependencies.Discover(
                             owner(), roots(), archive, password, discovered, observed))
                    token.ThrowIfCancellationRequested();
            }
        }
        catch (Exception ex) when (IsDiscoveryError(ex))
        {
            complete = false;
        }

        // Retain both transitive subscriptions from the last good document and any newly discovered prefix.
        if (!complete)
            observed.UnionWith(previousDependencies);

        var versions = new Dictionary<AssetLocation, DocumentSourceVersion>(comparer);

        foreach (var source in observed)
        {
            token.ThrowIfCancellationRequested();
            versions[source] = refreshed?.GetValueOrDefault(source)
                ?? previous.GetValueOrDefault(source)
                ?? discovered.GetValueOrDefault(source)
                ?? DocumentSourceVersion.Read(source, password(source.Path));
        }

        return new(complete, versions);
    }

    // The host owns watcher creation, thread dispatch and credentials. An incomplete set must be retried.
    internal bool Register(AssetLocation? primary, DocumentSourceVersion? accepted,
        IReadOnlyDictionary<AssetLocation, DocumentSourceMonitor.Registration> active,
        Action<AssetLocation, DocumentSourceVersion, DocumentSourceRole> register)
    {
        if (primary is not null && accepted is not null)
            register(primary, accepted, DocumentSourceRole.Primary);

        foreach (var (location, version) in Versions)
            if (!active.ContainsKey(location))
                register(location, version, DocumentSourceRole.Dependency);

        return Complete && Versions.Keys.All(active.ContainsKey) && (primary is null || active.ContainsKey(primary));
    }
}
