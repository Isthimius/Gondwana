using Gondwana.Assets;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Archive entries require both the asset type and entry name when restoring a reload.</summary>
internal interface IArchiveEntrySelection
{
    AssetsFileEntry? SelectedEntry { get; }
    void SelectEntry(AssetsFileEntry? entry);
}

/// <summary>Host registries supply the existing document. Only the outermost request may create a new owner.</summary>
internal sealed class DocumentOpening<TKey>(IEqualityComparer<TKey> comparer) where TKey : notnull
{
    private readonly HashSet<TKey> _opening = new(comparer);

    internal bool IsOpening(TKey identity) => _opening.Contains(identity);

    internal T Open<T>(TKey identity, Func<TKey, T?> find, Func<TKey, T> create, Action<T> activate,
        Action<T>? select = null) where T : class
    {
        if (!_opening.Add(identity))
            throw new InvalidOperationException("This document is already being opened.");

        try
        {
            var existing = find(identity);
            var document = existing ?? create(identity);

            if (existing is not null || select is not null)
                activate(document);

            select?.Invoke(document);
            return document;
        }
        finally
        {
            _opening.Remove(identity);
        }
    }
}

internal static class DefinitionMember
{
    // Files do not carry a stable member ID across rename. A missing, removed or ambiguous
    // key leaves the freshly loaded default (or the current navigation selection) untouched.
    internal static bool Select<T>(AssetTypes type, string? identity, IReadOnlyList<T> members,
        Func<T, string> key, Action<T> select, Func<T> current) where T : class
    {
        if (string.IsNullOrWhiteSpace(identity))
            return false;

        var matches = members.Where(x => DefinitionReferenceQuery.MembersEqual(type, key(x), identity)).Take(2).ToArray();

        if (matches.Length != 1)
            return false;

        select(matches[0]);

        // A focused property can veto navigation without throwing.
        return ReferenceEquals(current(), matches[0]);
    }
}
