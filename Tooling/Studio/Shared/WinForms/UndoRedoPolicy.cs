using Gondwana.Tooling.Editing;

namespace Gondwana.Tooling.Studio.Shared.WinForms.Editing;

internal enum EditFocus { Navigation, Text, TextWithoutUndo, PropertyText }

internal enum UndoTarget { Native, Unavailable, Draft, Property, History }

/// <summary>One decision for keyboard dispatch, explicit Edit commands and their enabled state.</summary>
internal static class UndoRedoPolicy
{
    // Validation dialogs may pump another shortcut. A nested replay during commit or a
    // history notification must not consume a second command on the same UI thread.
    [ThreadStatic] private static bool _dispatching;

    internal static UndoTarget Target(EditHistory? history, bool redo, bool shortcut, EditFocus focus, bool draft)
    {
        if (shortcut && focus != EditFocus.Navigation &&
            !(focus == EditFocus.TextWithoutUndo && draft && !redo))
            return UndoTarget.Native;

        if (history?.CanStartCommand != true)
            return UndoTarget.Unavailable;

        // An unapplied edit owns Undo. Committing it for Redo would destroy the branch being requested.
        if (draft)
            return redo ? UndoTarget.Unavailable : UndoTarget.Draft;

        if (focus == EditFocus.PropertyText)
            return redo ? UndoTarget.Unavailable : UndoTarget.Property;

        return (redo ? history.CanRedo : history.CanUndo) ? UndoTarget.History : UndoTarget.Unavailable;
    }

    internal static bool Execute(EditHistory history, bool redo, UndoTarget target, Func<bool> commit,
        IPendingEditUndo? editor, Func<EditHistory?>? current)
    {
        if (_dispatching || !history.CanStartCommand || target is UndoTarget.Native or UndoTarget.Unavailable)
            return false;

        _dispatching = true;

        try
        {
            if (target == UndoTarget.Draft)
            {
                editor!.UndoPendingEdits();
                return true;
            }

            bool CommitCurrent() => commit() && (current is null || ReferenceEquals(history, current()));

            if (target == UndoTarget.Property)
                return UndoPending(history, CommitCurrent);

            var revision = history.Revision;

            if (!CommitCurrent() || history.Revision != revision || !(redo ? history.CanRedo : history.CanUndo))
                return false;

            if (redo)
                history.Redo();
            else
                history.Undo();

            return true;
        }
        finally
        {
            _dispatching = false;
        }
    }

    // Only the single new command created by this commit may be reversed.
    // A model observer can run another command before the UI callback returns.
    internal static bool UndoPending(EditHistory history, Func<bool> commit)
    {
        var expected = history.NextCheckpoint;
        var revision = history.Revision;

        if (!history.CanStartCommand || !commit() || !history.CanUndo)
            return false;

        if (history.Revision != revision + 1 || history.CaptureCheckpoint() != expected)
        {
            if (history.Revision != revision)
                System.Diagnostics.Trace.TraceWarning("Skipped pending Undo because history changed during commit.");

            return false;
        }

        history.Undo();
        return true;
    }
}
