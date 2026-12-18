using Gondwana.Tooling.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Editing;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed class UndoRedoPolicyTests
{
    [Fact]
    public void KeyboardOwnsLocalTextWhileTheMenuTargetsTheDocument()
    {
        using var history = new EditHistory();
        history.Execute("Change", () => { }, () => { });
        UndoTarget Route(EditFocus focus, bool shortcut, bool draft = false) =>
            UndoRedoPolicy.Target(history, false, shortcut, focus, draft);

        Assert.Equal(UndoTarget.Native, Route(EditFocus.Text, true));
        Assert.Equal(UndoTarget.Native, Route(EditFocus.TextWithoutUndo, true));
        Assert.Equal(UndoTarget.Native, Route(EditFocus.PropertyText, true, draft: true));
        Assert.Equal(UndoTarget.History, Route(EditFocus.Text, false));
        Assert.Equal(UndoTarget.History, Route(EditFocus.Navigation, true));
        Assert.Equal(UndoTarget.History, Route(EditFocus.Navigation, false));
        Assert.Equal(UndoTarget.Draft, Route(EditFocus.Navigation, true, draft: true));
        Assert.Equal(UndoTarget.Draft, Route(EditFocus.TextWithoutUndo, true, draft: true));
        Assert.Equal(UndoTarget.Native, Route(EditFocus.Text, true, draft: true));
        Assert.Equal(UndoTarget.Unavailable, UndoRedoPolicy.Target(null, false, true, EditFocus.Navigation, true));
    }

    [Fact]
    public void RedoCannotApplyADraftOrReplaceTheRedoBranch()
    {
        using var history = new EditHistory();
        history.Execute("Saved change", () => { }, () => { });
        history.Undo();

        foreach (bool shortcut in new[] { false, true })
        {
            var target = UndoRedoPolicy.Target(history, true, shortcut, EditFocus.Navigation, true);
            Assert.Equal(UndoTarget.Unavailable, target);
            Assert.False(UndoRedoPolicy.Execute(history, true, target, () => throw new InvalidOperationException(),
                null, null));
        }

        Assert.Equal(UndoTarget.Native, UndoRedoPolicy.Target(history, true, true, EditFocus.PropertyText, false));
        Assert.Equal(UndoTarget.Unavailable, UndoRedoPolicy.Target(history, true, false, EditFocus.PropertyText, false));
        Assert.True(history.CanRedo);
        Assert.False(history.IsDirty);
    }

    [Fact]
    public void ExplicitUndoCanCommitTheFirstPropertyAndRejectANoOpOrInvalidInput()
    {
        using var history = new EditHistory();
        int value = 0;
        var target = UndoRedoPolicy.Target(history, false, false, EditFocus.PropertyText, false);
        Assert.Equal(UndoTarget.Property, target);
        Assert.True(UndoRedoPolicy.Execute(history, false, target,
            () => history.Set("First", () => value, next => value = next, 1), null, null));
        Assert.Equal(0, value);
        Assert.True(history.CanRedo);
        Assert.False(history.IsDirty);
        history.Redo();
        Assert.False(UndoRedoPolicy.Execute(history, false, target, () => false, null, null));
        Assert.False(UndoRedoPolicy.Execute(history, false, target, () => true, null, null));
        Assert.Equal(1, value);
        Assert.True(history.IsDirty);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PendingPropertyUndoPreservesAnInterveningRename(bool prior)
    {
        using var history = new EditHistory();
        string title = "audio";
        string key = "sound";

        if (prior)
            history.Set("Rename", () => title, value => title = value, "ready");

        history.Changed += Rename;

        void Rename(object? sender, EventArgs args)
        {
            history.Changed -= Rename;
            history.Set("Rename", () => title, value => title = value, "observer");
        }

        Assert.False(UndoRedoPolicy.Execute(history, false, UndoTarget.Property,
            () => history.Set("Key", () => key, value => key = value, "track"), null, null));
        Assert.Equal(("track", "observer"), (key, title));
        Assert.False(history.CanRedo);
        Assert.Equal("Rename", history.UndoDescription);
        history.Undo();
        Assert.Equal(prior ? "ready" : "audio", title);
        history.Undo();
        Assert.Equal("sound", key);
        history.Redo();
        history.Redo();
        Assert.Equal(("track", "observer"), (key, title));
    }

    [Fact]
    public void PendingUndoAfterReplayRequiresAFreshCommit()
    {
        using var history = new EditHistory();
        int value = 0;
        history.Set("First", () => value, next => value = next, 1);
        history.Undo();
        Assert.False(UndoRedoPolicy.UndoPending(history, () =>
        {
            history.Redo();
            return true;
        }));
        Assert.Equal(1, value);
        history.Undo();
        Assert.True(UndoRedoPolicy.UndoPending(history,
            () => history.Set("New", () => value, next => value = next, 2)));
        Assert.Equal(0, value);
        Assert.Equal("New", history.RedoDescription);
    }

    [Fact]
    public void CommitCannotSwitchDocumentsOrReenterTheSameCommand()
    {
        using var first = new EditHistory();
        using var second = new EditHistory();
        int value = 0;
        first.Set("First", () => value, v => value = v, 1);
        first.Set("Second", () => value, v => value = v, 2);
        EditHistory active = first;
        bool Undo(Func<bool> commit) =>
            UndoRedoPolicy.Execute(first, false, UndoTarget.History, commit, null, () => active);

        Assert.False(Undo(() =>
        {
            active = second;
            return true;
        }));
        Assert.Equal(2, value);
        active = first;
        int notifications = 0;
        first.Changed += (_, _) =>
        {
            notifications++;
            Assert.False(Undo(() => true));
        };

        Assert.True(Undo(() =>
        {
            Assert.False(Undo(() => true));
            return true;
        }));
        Assert.Equal(1, value);
        Assert.Equal(1, notifications);
        Assert.True(Undo(() => true));
        Assert.Equal(0, value);
        Assert.Equal(2, notifications);
    }

    [Fact]
    public void CancellingAGroupRestoresTheCheckpointAndTheExistingRedoBranchBeforeNotification()
    {
        using var history = new EditHistory();
        int value = 0;
        history.Set("Original", () => value, next => value = next, 1);
        history.Undo();
        var events = new List<(int Value, bool InTransaction, bool Redo, bool Dirty)>();
        history.Changed += (_, _) => events.Add((value, history.InTransaction, history.CanRedo, history.IsDirty));

        using (var group = history.BeginTransaction("Cancelled"))
        {
            history.Set("Parent", () => value, next => value = next, 2);
            using var child = history.BeginTransaction("Nested");
            history.Set("Nested", () => value, next => value = next, 3);
            child.Commit();
            Assert.True(history.IsDirty);
            Assert.Empty(events);
            Assert.Equal(UndoTarget.Unavailable, UndoRedoPolicy.Target(history, true, true, EditFocus.Navigation, false));
            group.Cancel();
        }

        Assert.Equal((0, false, true, false), Assert.Single(events));
        Assert.True(UndoRedoPolicy.Execute(history, true, UndoTarget.History, () => true, null, null));
        Assert.Equal((1, false, false, true), events[1]);
        Assert.True(UndoRedoPolicy.Execute(history, false, UndoTarget.History, () => true, null, null));
        Assert.Equal((0, false, true, false), events[2]);
        Assert.Equal(3, events.Count);
    }

    [Fact]
    public void NestedRollbackFailureClosesBothScopesBeforeNotificationAndAllowsLaterReplay()
    {
        using var history = new EditHistory();
        int value = 0;
        var events = new List<(int Value, bool Undo, bool Redo, bool Dirty)>();
        history.Changed += (_, _) =>
        {
            Assert.False(history.IsExecuting);
            Assert.False(history.InTransaction);
            events.Add((value, history.CanUndo, history.CanRedo, history.IsDirty));
        };
        using var outer = history.BeginTransaction("Outer");
        history.Set("First", () => value, next => value = next, 1);
        using var inner = history.BeginTransaction("Nested");
        history.Execute("Rejected", () => value = 2, () => throw new InvalidOperationException());
        Assert.Equal(UndoTarget.Unavailable, UndoRedoPolicy.Target(history, false, false, EditFocus.Navigation, true));
        Assert.Throws<InvalidOperationException>(inner.Cancel);
        outer.Cancel();
        Assert.Equal((2, false, false, true), Assert.Single(events));
        history.Set("Recovery edit", () => value, next => value = next, 3);
        history.MarkSaved();
        Assert.True(UndoRedoPolicy.Execute(history, false, UndoTarget.History, () => true, null, null));
        Assert.True(UndoRedoPolicy.Execute(history, true, UndoTarget.History, () => true, null, null));
        Assert.Equal([(2, false, false, true), (3, true, false, true), (3, true, false, false),
            (2, false, true, true), (3, true, false, false)], events);
    }
}
