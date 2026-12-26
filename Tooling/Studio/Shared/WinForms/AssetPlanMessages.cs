namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Recognizes the plan labels emitted by the asset tools in dialogs and CLI previews.</summary>
internal static class AssetPlanMessages
{
    internal static MessageSeverity SeverityFor(ReadOnlySpan<char> line)
    {
        // Match only leading plan labels. Entry names, paths and selectors are user content.
        if (line.StartsWith("WILL BREAK:", StringComparison.Ordinal) ||
            line.StartsWith("Blocked:", StringComparison.Ordinal))
            return MessageSeverity.Error;

        if (line.StartsWith("Delete:", StringComparison.Ordinal) ||
            line.StartsWith("Replace:", StringComparison.Ordinal) ||
            line.StartsWith("Changes remain unsaved until Save.", StringComparison.Ordinal) ||
            line.StartsWith("Move commits to disk.", StringComparison.Ordinal) ||
            line.StartsWith("Pack All will move these files.", StringComparison.Ordinal) ||
            line.StartsWith("Inputs changed. Review this updated plan", StringComparison.Ordinal) ||
            line.StartsWith("Delete entire archive:", StringComparison.Ordinal) ||
            line.StartsWith("Deletion commits to disk.", StringComparison.Ordinal) ||
            line.StartsWith("Retire whole archive:", StringComparison.Ordinal) ||
            line.StartsWith("Affected file:", StringComparison.Ordinal) ||
            line.StartsWith("External:", StringComparison.Ordinal) ||
            line.StartsWith("External URI (unchanged):", StringComparison.Ordinal))
            return MessageSeverity.Warning;

        if (line.StartsWith("Conflicts: none.", StringComparison.Ordinal) ||
            line.SequenceEqual("No surviving inbound references found within the inspected scope."))
            return MessageSeverity.Success;

        if (line.StartsWith("Search scope:", StringComparison.Ordinal) ||
            line.StartsWith("Inspected:", StringComparison.Ordinal) ||
            line.StartsWith("Internal (owner also deleted):", StringComparison.Ordinal) ||
            line.StartsWith("Scope:", StringComparison.Ordinal) ||
            line.StartsWith("Add:", StringComparison.Ordinal) ||
            line.StartsWith("Reuse:", StringComparison.Ordinal) ||
            line.StartsWith("Reuse identical bytes:", StringComparison.Ordinal) ||
            line.StartsWith("Rebase document ", StringComparison.Ordinal) ||
            (line.StartsWith("Document ", StringComparison.Ordinal) &&
             line.EndsWith("; rebase dependencies for destination", StringComparison.Ordinal)))
            return MessageSeverity.Info;

        if ((line.StartsWith("Move ", StringComparison.Ordinal) ||
             line.StartsWith("Inbound ", StringComparison.Ordinal) ||
             line.StartsWith("Outbound ", StringComparison.Ordinal) ||
             line.StartsWith("Rewrite ", StringComparison.Ordinal)) &&
            line.Contains(" → ", StringComparison.Ordinal))
            return MessageSeverity.Info;

        return MessageSeverity.Normal;
    }
}
