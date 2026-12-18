using Gondwana.Tooling.Editing;

namespace Gondwana.Tooling.Studio.Shared.WinForms;

/// <summary>Owns discard and close admission for one live tab, including replacements on reload.</summary>
internal sealed class DocumentClose(
    Func<bool> unavailable,
    Func<bool> dirty,
    Func<bool> commit,
    Func<DialogResult> prompt,
    Func<Task<bool>> save,
    EditHistory? history = null,
    Func<long>? draft = null,
    Func<long>? notifications = null,
    Func<Task<bool>?>? pending = null,
    bool allowInvalidDiscard = true)
{
    private readonly record struct EditRevision(long? History, long Draft, long Notifications);
    private readonly record struct Revision(EditRevision Edits, bool Dirty);
    private EditRevision Edits => new(history?.Revision, draft?.Invoke() ?? 0, notifications?.Invoke() ?? 0);
    private Revision Current => new(Edits, dirty());
    private bool Blocked => unavailable() || history is { InTransaction: true } or { IsExecuting: true };
    private Task<bool>? Saving => pending?.Invoke() is { IsCompleted: false } task ? task : null;
    private bool _reviewing;
    private Revision? _reloading;
    private Revision? _approved;

    internal bool StillApproved => Matches(_approved);

    // Current reads the revision before Dirty, which can run plugin code.
    private bool Matches(Revision? expected) =>
        expected is { } reviewed && !Blocked && Saving is null && reviewed == Current && Unchanged(reviewed);

    private bool Unchanged(Revision reviewed) =>
        !Blocked && Saving is null && reviewed.Edits == Edits;

    internal bool Approve() => ApproveAsync(() => [this]).GetAwaiter().GetResult();

    internal bool IsCleanAfterCommit() =>
        !Blocked && Saving is null && !dirty() && commit() && !Blocked && Saving is null && !dirty();

    // Save All shares the final close check without prompting or granting discard permission.
    internal static bool IsBatchClean(DocumentClose[] tabs, Func<DocumentClose[]> current,
        Action? restoreCommands = null) =>
        ReviewBatch(tabs, current, null, restoreCommands);

    // Resuming shutdown must validate the original approvals without committing or prompting again.
    internal static bool IsBatchStillApproved(Func<DocumentClose[]> current)
    {
        var tabs = current();
        var reviewed = new Revision[tabs.Length];

        for (int i = 0; i < tabs.Length; i++)
        {
            if (tabs[i]._approved is not { } approved)
                return false;

            reviewed[i] = approved;
        }

        return RecheckBatch(tabs, current, reviewed);
    }

    private static bool ReviewBatch(DocumentClose[] tabs, Func<DocumentClose[]> current, Revision?[]? discarded,
        Action? restoreCommands = null)
    {
        var reviewed = new Revision[tabs.Length];

        for (int i = 0; i < tabs.Length; i++)
        {
            var tab = tabs[i];
            var discard = discarded?[i];

            if (!discard.HasValue && !tab.IsCleanAfterCommit())
                return false;

            reviewed[i] = discard ?? tab.Current;

            if (!discard.HasValue && reviewed[i].Dirty)
                return false;
        }

        // A later commit may have changed an earlier editor or opened a new tab.
        if (!current().SequenceEqual(tabs) || !RecheckBatch(tabs, current, reviewed, restoreCommands))
            return false;

        if (discarded is not null)
        {
            for (int i = 0; i < tabs.Length; i++)
                tabs[i]._approved = reviewed[i];
        }

        return true;
    }

    private static bool RecheckBatch(DocumentClose[] tabs, Func<DocumentClose[]> current, Revision[] reviewed,
        Action? restoreCommands = null)
    {
        for (int i = 0; i < tabs.Length; i++)
        {
            var tab = tabs[i];

            if (tab.Blocked || tab.Saving is not null || reviewed[i] != tab.Current)
                return false;
        }

        // Both Dirty and re-enabling a command can call plugin code. Finish using only host-owned state.
        restoreCommands?.Invoke();

        if (!current().SequenceEqual(tabs))
            return false;

        for (int i = 0; i < tabs.Length; i++)
        {
            if (!tabs[i].Unchanged(reviewed[i]))
                return false;
        }

        return true;
    }

    // A password prompt or constructing the new editor can pump messages too.
    internal bool CanReplace => Matches(_reloading);

    internal bool Reload(Func<bool> discard, Func<bool> replace)
    {
        if (_reviewing || Blocked || Saving is not null)
            return false;

        _reviewing = true;

        try
        {
            if (!commit() || Blocked)
                return false;

            _reloading = Current;
            return (!dirty() || discard()) && CanReplace && replace();
        }
        finally
        {
            _reloading = null;
            _reviewing = false;
        }
    }

    private bool Begin(out Revision? discard, out Task<bool>? saving)
    {
        discard = null;
        saving = Saving;

        if (Blocked)
            return false;

        if (saving is not null)
            return true;

        // Studio and standalone GANI allow explicitly discarding an invalid draft.
        // The other standalone editors retain their focused property validation veto.
        if (allowInvalidDiscard)
        {
            if (IsCleanAfterCommit())
                return true;
        }
        else
        {
            if (!commit() || Blocked)
                return false;

            if (!dirty())
                return true;
        }

        if (Blocked || Saving is not null)
            return false;

        var reviewed = Current;

        switch (prompt())
        {
            case DialogResult.No:
                discard = reviewed;
                return Matches(reviewed);
            case DialogResult.Yes when !Blocked:
                saving = Saving ?? save();
                return true;
            default:
                return false;
        }
    }

    /// <summary>Reserve the entire batch before the first prompt. Publish only after the final UI recheck.</summary>
    internal static async Task<bool> ApproveAsync(Func<DocumentClose[]> current,
        Func<Func<bool>, Task<bool>>? dispatch = null, Action? approve = null)
    {
        var tabs = current();

        if (tabs.Any(tab => tab._reviewing))
            return false;

        foreach (var tab in tabs)
        {
            tab._reviewing = true;
            tab._approved = null;
        }

        var discarded = new Revision?[tabs.Length];
        Task<bool> OnUi(Func<bool> action) => dispatch is null ? Task.FromResult(action()) : dispatch(action);

        try
        {
            for (int i = 0; i < tabs.Length; i++)
            {
                int index = i;
                var tab = tabs[index];
                Task<bool>? saving = null;

                if (!await OnUi(() => tab.Begin(out discarded[index], out saving)))
                    return false;

                if (saving is not null && (!await saving || !await OnUi(tab.IsCleanAfterCommit)))
                    return false;
            }

            return await OnUi(() =>
            {
                if (!ReviewBatch(tabs, current, discarded))
                    return false;

                approve?.Invoke();
                return true;
            });
        }
        finally
        {
            await OnUi(() =>
            {
                foreach (var tab in tabs)
                    tab._reviewing = false;

                return true;
            });
        }
    }
}
