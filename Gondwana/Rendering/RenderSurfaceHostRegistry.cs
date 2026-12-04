using System.Collections.ObjectModel;

namespace Gondwana.Rendering;

/// <summary>
/// Provides a central registry for tracking all active <see cref="RenderSurfaceHostBase"/> instances
/// in the application.
/// </summary>
/// <remarks>
/// This registry maintains a collection of all render surface hosts that have been created and not yet disposed.
/// Render surface hosts automatically register themselves upon construction and unregister upon disposal.
/// Use the <see cref="All"/> property to enumerate all active render surface hosts, which is useful for
/// debugging, diagnostics, or global rendering operations.
/// </remarks>
public static class RenderSurfaceHostRegistry
{
    private static readonly List<RenderSurfaceHostBase> _all = new();
    private static readonly object _lock = new();
    private static ReadOnlyCollection<RenderSurfaceHostBase> _snapshot = Array.AsReadOnly(Array.Empty<RenderSurfaceHostBase>());

    /// <summary>
    /// Gets a read-only collection of all currently registered <see cref="RenderSurfaceHostBase"/> instances.
    /// </summary>
    /// <value>
    /// An <see cref="IReadOnlyList{T}"/> of <see cref="RenderSurfaceHostBase"/> instances representing
    /// all active render surface hosts in the application.
    /// </value>
    /// <remarks>
    /// This cached read-only snapshot preserves registration order. Membership is stable for a
    /// captured snapshot; access the property again to observe subsequent registration or removal.
    /// <para>
    /// <strong>Thread safety:</strong> Enumeration is safe across membership changes. The host
    /// objects retain their existing thread and disposal contracts; a snapshot does not own them.
    /// Publication allocates only when membership changes, not when this property is accessed.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<RenderSurfaceHostBase> All => Volatile.Read(ref _snapshot);

    /// <summary>
    /// Returns a thread-safe point-in-time snapshot of all currently registered
    /// <see cref="RenderSurfaceHostBase"/> instances.
    /// </summary>
    /// <returns>A snapshot of the currently registered render-surface hosts.</returns>
    internal static RenderSurfaceHostBase[] Snapshot()
    {
        lock (_lock)
            return _all.ToArray();
    }

    internal static void Register(RenderSurfaceHostBase host)
    {
        lock (_lock)
        {
            _all.Add(host);
            Volatile.Write(ref _snapshot, Array.AsReadOnly(_all.ToArray()));
        }
    }

    internal static void Unregister(RenderSurfaceHostBase host)
    {
        lock (_lock)
        {
            if (_all.Remove(host))
                Volatile.Write(ref _snapshot, Array.AsReadOnly(_all.ToArray()));
        }
    }
}
