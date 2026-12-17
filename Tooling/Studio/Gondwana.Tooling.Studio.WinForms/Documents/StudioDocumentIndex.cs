using System.Diagnostics.CodeAnalysis;
using Gondwana.Assets;

namespace Gondwana.Tooling.Studio.WinForms.Documents;

/// <summary>One owner per loose file or typed archive entry. A reload deliberately replaces that owner.</summary>
internal sealed class StudioDocumentIndex
{
    private readonly Dictionary<AssetLocation, StudioDockDocument> _owners = new(DocumentLocationComparer.Instance);

    internal bool TryGetValue(AssetLocation location, [NotNullWhen(true)] out StudioDockDocument? owner) =>
        _owners.TryGetValue(location, out owner);

    internal StudioDockDocument? GetValueOrDefault(AssetLocation location) => _owners.GetValueOrDefault(location);

    internal bool ContainsPath(string path)
    {
        path = Path.GetFullPath(path);
        return _owners.Keys.Any(key => StringComparer.OrdinalIgnoreCase.Equals(key.Path, path));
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

        if (_owners.TryGetValue(target, out var owner) && owner != tab)
            throw new InvalidOperationException(
                "That destination is already open in another document. Close it before overwriting it.");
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
