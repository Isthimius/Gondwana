using System.Diagnostics.CodeAnalysis;
using Gondwana.Assets;

namespace Gondwana.Tooling.Studio.WinForms.Documents;

/// <summary>One owner per loose file or typed archive entry. A reload deliberately replaces that owner.</summary>
internal sealed class StudioDocumentIndex
{
    private readonly Dictionary<AssetLocation, StudioDockDocument> _owners = new(DocumentLocationComparer.Instance);
    private readonly Dictionary<AssetLocation, StudioDockDocument> _reservations = new(DocumentLocationComparer.Instance);

    internal bool TryGetValue(AssetLocation location, [NotNullWhen(true)] out StudioDockDocument? owner)
    {
        // The editor changes its location before raising Changed. A synchronous observer may
        // open either file before Save returns, even if a later notification throws.
        if (_owners.TryGetValue(location, out owner))
        {
            if (DocumentLocationComparer.Instance.Equals(owner.Document.Location, location))
                return true;

            _owners.Remove(location);
        }

        return _reservations.TryGetValue(location, out owner) &&
            DocumentLocationComparer.Instance.Equals(owner.Document.Location, location);
    }

    internal StudioDockDocument? GetValueOrDefault(AssetLocation location)
    {
        if (TryGetValue(location, out var owner))
            return owner;

        if (_reservations.ContainsKey(location))
            throw new OperationCanceledException("Wait for Save As to finish before opening this file.");

        return null;
    }

    internal bool ContainsPath(string path)
    {
        path = Path.GetFullPath(path);
        return _owners.Keys.Concat(_reservations.Keys).Any(key => StringComparer.OrdinalIgnoreCase.Equals(key.Path, path));
    }

    internal void Register(StudioDockDocument tab)
    {
        if (tab.Document.Location is { } location)
            _owners[location] = tab;
    }

    internal void Remove(StudioDockDocument tab)
    {
        foreach (var key in _owners.Where(pair => pair.Value == tab).Select(pair => pair.Key).ToArray())
            _owners.Remove(key);
    }

    internal void CheckDestination(StudioDockDocument tab, AssetLocation target)
    {
        if (tab.IsDisposed || tab.Disposing)
            throw new OperationCanceledException();

        if ((TryGetValue(target, out var owner) || _reservations.TryGetValue(target, out owner)) && owner != tab)
            throw new InvalidOperationException(
                "That destination is already open in another document. Close it before overwriting it.");
    }

    internal void Reserve(StudioDockDocument tab, AssetLocation target)
    {
        CheckDestination(tab, target);
        _reservations.Add(target, tab);
    }

    internal void Release(StudioDockDocument tab, AssetLocation target)
    {
        _reservations.Remove(target);

        // A save callback may have thrown after changing its live path.
        if (!tab.IsDisposed && !tab.Disposing && DocumentLocationComparer.Instance.Equals(tab.Document.Location, target))
        {
            Remove(tab);
            _owners.TryAdd(target, tab);
        }
    }

    internal void Adopt(StudioDockDocument tab, AssetLocation target)
    {
        CheckDestination(tab, target);

        if (!DocumentLocationComparer.Instance.Equals(tab.Document.Location, target))
            throw new InvalidOperationException($"The editor did not adopt the saved destination '{target}'. Check the saved file before retrying.");

        Remove(tab);
        _owners.Add(target, tab);
    }
}
