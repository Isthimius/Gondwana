using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>One prompt per conflicting version until a successful save or verified recovery.</summary>
internal sealed class PrimarySourceConflict
{
    private DocumentSourceChange? _prompted;

    internal string? Problem { get; private set; }
    internal bool IsStale => Problem is not null;

    internal void Clear()
    {
        Problem = null;
        _prompted = null;
    }

    internal void Observe(DocumentSourceChange change, DocumentSourceVersion? accepted)
    {
        if (change.Current == accepted)
        {
            Clear();
            return;
        }

        if (_prompted?.Current != change.Current)
            _prompted = null;

        Problem = change.Kind switch
        {
            DocumentSourceChangeKind.Renamed =>
                $"Source renamed to {change.RenamedTo}. The document still targets its original location.",
            DocumentSourceChangeKind.Deleted =>
                "Source or typed entry is missing. Keep edits, retry Reload, or Save As.",
            DocumentSourceChangeKind.Inaccessible =>
                "Source is temporarily inaccessible. Edits are retained.",
            _ => "Saved content changed outside this editor. Reload or Save As. Keeping edits does not allow overwriting."
        };
    }

    internal void InvalidateEntry()
    {
        _prompted = null;
        Problem = "The saved archive entry changed or is missing. Reload or Save As.";
    }

    internal bool RequestPrompt(DocumentSourceChange change)
    {
        if (!IsStale || _prompted?.Current == change.Current)
            return false;

        _prompted = change;
        return true;
    }

    // A posted dialog must belong to this occurrence, even when a later conflict has identical bytes.
    internal bool IsCurrentPrompt(DocumentSourceChange change) => ReferenceEquals(_prompted, change);
}
