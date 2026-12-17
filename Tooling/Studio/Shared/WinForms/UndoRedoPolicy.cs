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

            var before = history.CaptureCheckpoint();

            if (!commit() || current is not null && !ReferenceEquals(history, current()) ||
                !(redo ? history.CanRedo : history.CanUndo))
                return false;

            // A field that normalizes to its original value must not undo a preceding independent edit.
            if (target == UndoTarget.Property && before == history.CaptureCheckpoint())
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
}
