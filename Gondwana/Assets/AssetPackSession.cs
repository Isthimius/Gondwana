using Gondwana.Drawing.Sprites;

namespace Gondwana.Assets;

/// <summary>Loads packs in a single engine session and can unregister unused template-only packs.</summary>
/// <remarks>
/// Use one session on the engine thread, starting before the first <see cref="EngineSerializers.LoadAll"/>.
/// A load outside the session, including a direct game load, disables further session operations.
/// Archives remain caller-owned. No native resources are disposed. Game code must discard cached
/// templates and queued work that would use their keys before requesting removal.
/// </remarks>
public sealed class AssetPackSession
{
    private sealed record Registration(AssetPackManifest Manifest, HashSet<SpriteTemplate>? Templates);

    private readonly Dictionary<string, Registration> _registrations = new(StringComparer.Ordinal);
    private readonly EngineSerializers _serializers;
    private readonly int _startupThreadId = Environment.CurrentManagedThreadId;
    private long _successfulLoads;
    private bool _loading;

    internal AssetPackSession(EngineSerializers serializers)
    {
        _serializers = serializers;
    }

    /// <summary>Checks declared prerequisites and loads one manifest-bearing archive using the existing loader.</summary>
    /// <param name="archive">An open pack. Keep it open while its resources are in use.</param>
    /// <param name="trackProvenance">Retain source information for authoring round trips.</param>
    /// <returns>Runtime content owned by the existing managers.</returns>
    /// <exception cref="InvalidDataException">The manifest, dependencies or archive contents are invalid.</exception>
    /// <exception cref="InvalidOperationException">The session cannot establish exclusive loading.</exception>
    public LoadedContent LoadPack(AssetsFile archive, bool trackProvenance = true)
    {
        ArgumentNullException.ThrowIfNull(archive);

        if (UnavailableReason() is { } reason)
            throw new InvalidOperationException(reason);

        _loading = true;

        try
        {
            var manifest = AssetPackManifest.Read(archive)
                ?? throw new InvalidDataException($"A pack requires Misc/{AssetPackManifest.EntryName}.");

            AssetPackLoadOrder.Resolve(_registrations.Values.Select(item => item.Manifest).Append(manifest));
            var templateOnly = archive.GetAllEntries().All(entry => IsTemplateOrMetadata(entry, manifest));
            var content = _serializers.LoadAll(archive, trackProvenance);

            // Keep the parsed manifest private and copy identities before exposing LoadedContent.
            // Its read-only views can be backed by mutable collections.
            var templates = templateOnly && content.SpriteTemplates.Count != 0
                ? new HashSet<SpriteTemplate>(content.SpriteTemplates, ReferenceEqualityComparer.Instance)
                : null;

            _registrations.Add(manifest.Id, new Registration(manifest, templates));
            _successfulLoads++;
            return content;
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>Unregisters every template from an unused, template-only pack in this session.</summary>
    /// <param name="packId">The exact pack ID.</param>
    /// <param name="reason">The blocker on failure, otherwise null.</param>
    /// <returns>True if all registrations were removed. Failure leaves every registration intact.</returns>
    /// <remarks>
    /// Release dependent packs first. A live sprite, including a pending disposal, blocks removal.
    /// Resolve templates again after reloading. Old references cannot create new sprites.
    /// </remarks>
    public bool TryUnloadTemplates(string packId, out string? reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packId);
        reason = UnavailableReason();

        if (reason is not null)
            return false;

        if (!_registrations.TryGetValue(packId, out var registration))
        {
            reason = $"Pack '{packId}' is not owned by this session.";
            return false;
        }

        if (registration.Templates is null)
        {
            reason = $"Pack '{packId}' must stay loaded until teardown. Release requires a pack containing only sprite templates and pack metadata.";
            return false;
        }

        foreach (var other in _registrations.Values)
        {
            if (other.Manifest.Dependencies.Any(dependency => dependency.Id == packId))
            {
                reason = $"Pack '{other.Manifest.Id}' still depends on '{packId}'.";
                return false;
            }
        }

        if (!SpriteManager.Instance.TryRemoveUnusedTemplates(registration.Templates, out reason))
            return false;

        _registrations.Remove(packId);
        return true;
    }

    private string? UnavailableReason()
    {
        var engine = Engine.Instance;

        if (engine.IsDisposing || engine.IsDisposed)
            return "Engine shutdown has started.";

        if (engine.IsRunning ? !engine.EngineDispatcher.IsOnEngineThread : Environment.CurrentManagedThreadId != _startupThreadId)
            return "Use the engine thread or the session's startup thread before the engine starts.";

        if (_loading)
            return "A pack load is already in progress.";

        // Start from zero. A baseline taken at session creation would miss earlier detached GAFs.
        if (_serializers.LoadAttempts != _successfulLoads)
            return "An archive load failed or ran outside this session. Keep remaining packs until engine teardown.";

        return null;
    }

    private static bool IsTemplateOrMetadata(AssetsFileEntry entry, AssetPackManifest manifest) =>
        entry.AssetType switch
        {
            AssetTypes.SpriteDefinition => true,
            AssetTypes.Misc => AssetPackManifest.IsManifest(entry) ||
                string.Equals(entry.AssetName, manifest.LicenseEntry, StringComparison.OrdinalIgnoreCase),
            AssetTypes.Image => string.Equals(entry.AssetName, manifest.ThumbnailEntry, StringComparison.OrdinalIgnoreCase),
            _ => false
        };
}
