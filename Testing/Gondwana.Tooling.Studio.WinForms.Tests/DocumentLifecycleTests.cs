using System.Reflection;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.Tilesheets.WinForms;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed class DocumentLifecycleTests
{
    [Fact]
    public void ActivationAndAReentrantRequestNeverCreateAnotherOwner()
    {
        var opening = new DocumentOpening<string>(StringComparer.OrdinalIgnoreCase);
        object? owner = null;
        int activations = 0;
        object Open(string path) => opening.Open(path, _ => owner, Create, _ => activations++);

        object Create(string path)
        {
            Assert.Throws<InvalidOperationException>(() => Open(path.ToUpperInvariant()));
            owner = new();
            return owner;
        }

        Assert.Same(Open("scene"), Open("SCENE"));
        Assert.Equal(1, activations);
    }

    [Fact]
    public void OnlyAUniqueFormatSpecificMemberIsRestored()
    {
        string current = "default";
        bool Select(AssetTypes type, string? key, params string[] names) =>
            DefinitionMember.Select(type, key, names, x => x, x => current = x, () => current);

        Assert.False(Select(AssetTypes.AnimationDefinition, null, "idle"));
        Assert.False(Select(AssetTypes.AnimationDefinition, "deleted", "other"));
        Assert.False(Select(AssetTypes.AnimationDefinition, "idle", "idle", "IDLE"));
        Assert.False(Select(AssetTypes.TilesheetDefinition, "idle", "Idle"));
        Assert.Equal("default", current);
        Assert.True(Select(AssetTypes.TilesheetDefinition, "idle", "Idle", "idle"));
        Assert.Equal("idle", current);
        Assert.True(Select(AssetTypes.AnimationDefinition, "walk", "WALK", "idle"));
        Assert.Equal("WALK", current);
    }

    [Fact]
    public async Task BatchReservesAllTabsAndInvalidatesDiscardAfterAnyLaterDraft()
    {
        int draft = 1;
        var first = new DocumentClose(() => false, () => true, () => false,
            () => DialogResult.No, () => throw new InvalidOperationException(), draft: () => draft);
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool dirty = true;
        var second = new DocumentClose(() => false, () => dirty, () => true, () => DialogResult.Yes, () => gate.Task);
        bool approved = false;
        Task<bool> Close() => DocumentClose.ApproveAsync(() => [first, second], approve: () => approved = true);
        var review = Close();
        Assert.False(review.IsCompleted);
        Assert.False(await Close());
        Assert.False(first.Approve());
        Assert.False(second.Reload(() => true, () => true));
        draft++;
        dirty = false;
        gate.SetResult(true);
        Assert.False(await review);
        Assert.False(approved);
        Assert.True(await Close());
        Assert.True(approved);
        Assert.True(first.StillApproved);
        draft++;
        Assert.False(first.StillApproved);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DiscardApprovalExpiresWhenDirtyNotifiesOrStartsASave(bool startSave)
    {
        int revision = 0;
        Task<bool>? pending = null;
        bool armed = false;
        var tab = new DocumentClose(() => false, Dirty, () => true, () => DialogResult.No,
            () => throw new InvalidOperationException(), notifications: () => revision, pending: () => pending);
        Assert.True(tab.Approve());
        Assert.True(tab.StillApproved);

        armed = true;
        Assert.False(tab.StillApproved);
        Assert.False(armed);

        bool Dirty()
        {
            if (!armed)
                return true;

            armed = false;

            if (startSave)
                pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously).Task;
            else
                revision++;

            return true;
        }
    }

    [Fact]
    public async Task FinalCommitCannotAddATabOrEditAnAlreadyReviewedDocument()
    {
        bool late = false;
        var first = new DocumentClose(() => false, () => late, () => true, () => DialogResult.Cancel,
            () => throw new InvalidOperationException());
        int commits = 0;
        var second = new DocumentClose(() => false, () => false, () =>
        {
            if (++commits == 2)
                late = true;

            return true;
        }, () => DialogResult.Cancel, () => throw new InvalidOperationException());
        Assert.False(await DocumentClose.ApproveAsync(() => [first, second]));
        Assert.True(late);
        Assert.False(first.Approve());

        List<DocumentClose> tabs = [];
        var third = new DocumentClose(() => false, () => true, () => true, () =>
        {
            tabs.Add(first);
            return DialogResult.No;
        }, () => throw new InvalidOperationException());
        tabs.Add(third);
        Assert.False(await DocumentClose.ApproveAsync(tabs.ToArray));
    }

    [Fact]
    public void VetoAndExplicitDiscardRemainSeparateWhileAReplacementRechecksItsRevision()
    {
        var veto = new DocumentClose(() => false, () => false, () => false,
            () => throw new InvalidOperationException(), () => throw new InvalidOperationException(),
            allowInvalidDiscard: false);
        Assert.False(veto.Approve());
        var invalid = new DocumentClose(() => false, () => false, () => false, () => DialogResult.No,
            () => throw new InvalidOperationException());
        Assert.True(invalid.Approve());
        int changes = 0;
        var review = new DocumentClose(() => false, () => true, () => true,
            () => DialogResult.No, () => throw new InvalidOperationException(), notifications: () => changes);
        Assert.False(review.Reload(() => true, () =>
        {
            changes++;
            return review.CanReplace;
        }));
        Assert.True(review.Reload(() => true, () => review.CanReplace));
    }

    [Fact]
    public void AnUnwatchableFolderDoesNotErasePreviouslyAcceptedContent()
    {
        using var subscriptions = new DocumentSubscriptions();
        using var monitor = new DocumentSourceMonitor();
        var known = new AssetLocation(AssetTypes.Image, Path.GetFullPath("known.png"));
        var unknown = new AssetLocation(AssetTypes.Image, Path.GetFullPath("unknown.png"));
        var accepted = new DocumentSourceVersion(DocumentSourceStatus.Available, "A1", "A1");
        var inventory = new SourceInventory(true, new()
        {
            [known] = accepted,
            [unknown] = new(DocumentSourceStatus.Missing, null, null)
        });
        subscriptions.Install(inventory, null, null, "a", false, monitor, new QueueContext(),
            _ => false, (_, _) => null, _ => throw new InvalidOperationException());
        Assert.Empty(subscriptions.Active);
        var previous = subscriptions.CaptureDependencies();
        Assert.Equal(accepted, previous[known]);
        Assert.DoesNotContain(unknown, previous.Keys);
    }

    [Fact]
    public void CoalescingRejectsSupersededRefreshesAndRetiresCallbacksOnDispose()
    {
        var context = new QueueContext();
        using var subscriptions = new DocumentSubscriptions();
        using var monitor = new DocumentSourceMonitor();
        subscriptions.Install(new(true, []), null, null, "a", false, monitor, context,
            _ => true, (_, _) => null, _ => throw new InvalidOperationException());
        int reads = 0;
        void Changed(string signature) => subscriptions.Changed(context, () => signature, () => reads++);
        Changed("a");
        Assert.Empty(context.Pending);
        Changed("b");
        Changed("b");
        Assert.Single(context.Pending);
        context.Pending.Dequeue()();
        Assert.Equal(1, reads);
        subscriptions.ReloadPreviews(_ => null, _ => { }, () =>
        {
            Changed("c");
            return true;
        }, null, _ => throw new InvalidOperationException("Late preview must not advance the baseline."));
        Assert.True(subscriptions.PreviewStale);
        subscriptions.Dispose();
        context.Pending.Dequeue()();
        Assert.Equal(1, reads);
    }

    private sealed class QueueContext : SynchronizationContext
    {
        internal Queue<Action> Pending { get; } = new();
        public override void Post(SendOrPostCallback d, object? state) => Pending.Enqueue(() => d(state));
    }
}

public sealed partial class CompositionTests
{
    [Fact]
    public void WholeArchiveReloadRestoresTheTypedEntry() => RunSta(root =>
    {
        var path = NativeArchive(root);
        using var studio = Host(root);
        var tab = studio.OpenDocument(path);
        var selection = Assert.IsAssignableFrom<IArchiveEntrySelection>(tab.Document.Editor);
        selection.SelectEntry(new() { AssetType = AssetTypes.SpriteDefinition, AssetName = "nested/same.gspr" });
        Assert.Equal("nested/same.gspr", selection.SelectedEntry?.AssetName);
        Assert.True(studio.ReloadDocument(tab));
        var replacement = Assert.IsAssignableFrom<IArchiveEntrySelection>(Assert.Single(studio.Documents).Document.Editor);
        Assert.Equal("nested/same.gspr", replacement.SelectedEntry?.AssetName);
        Assert.Equal(AssetTypes.SpriteDefinition, replacement.SelectedEntry?.AssetType);
    });

    [Fact]
    public void StudioDiscardDoesNotCoverAnEditMadeDuringThePrompt() => RunSta(root =>
    {
        using var studio = Host(root);
        var tab = studio.NewDocument("gts");
        studio.AskSave = model =>
        {
            RenameFirst(model, "newer");
            return DialogResult.No;
        };

        Assert.False(AwaitUi(studio.ApproveShutdown()));
        Assert.False(tab.CloseApproved);
        Assert.Equal("newer", tab.Document.SelectedMember);
    });

    [Fact]
    public void StandaloneDiscardDoesNotCoverAnEditMadeDuringThePrompt() => RunSta(root =>
    {
        var path = NativeArchive(root);
        using var host = StandaloneHost(path, "gaf");
        var editor = Assert.IsType<AssetEditorControl>(StandaloneEditor(host, "gaf"));
        var tab = StandaloneTab(editor);
        editor.MarkChanged();
        var prompt = tab.GetType().GetProperty("AskSave", BindingFlags.Instance | BindingFlags.NonPublic)!;
        prompt.SetValue(tab, (Func<DialogResult>)(() =>
        {
            editor.MarkChanged();
            return DialogResult.No;
        }));

        host.Close();
        Assert.False(host.IsDisposed);
        Assert.False(tab.IsDisposed);
        prompt.SetValue(tab, (Func<DialogResult>)(() => DialogResult.No));
        host.Close();
        Assert.True(host.IsDisposed);
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ReloadHonorsTheLastCloseVetoOrEdit(bool standalone, bool edit) => RunSta(root =>
    {
        string path = Path.Combine(root, "reload.gts");
        WriteMonitored(path, "gts", "original");
        using var host = standalone ? StandaloneHost(path, "gts") : Host(root);
        var studio = host as MainForm;
        var original = studio?.OpenDocument(path);
        var editor = Assert.IsType<TilesheetEditorControl>(original?.Document.Editor ?? StandaloneEditor(host, "gts"));
        var tab = StandaloneTab(editor);
        tab.FormClosing += (_, e) =>
        {
            if (edit)
                editor.Document.RenameDefinition("late");
            else
                e.Cancel = true;
        };

        if (studio is null)
        {
            StandaloneMonitor(host).ReportError = error => throw new InvalidOperationException("Unexpected reload error", error);
            StandaloneSources(tab).Reload();
            Assert.False(Assert.IsAssignableFrom<IStandaloneDocument>(tab).CloseApproved);
            Assert.Same(editor, StandaloneEditor(host, "gts"));
        }
        else
        {
            Assert.False(studio.ReloadDocument(original!));
            Assert.False(original!.CloseApproved);
            Assert.Same(original, Assert.Single(studio.Documents));
            Assert.Same(original, studio.OpenDocument(path));
        }

        Assert.False(tab.IsDisposed);
        Assert.Equal(edit ? "late" : "original", editor.Document.Definition.Name);
        Assert.Equal(edit, editor.Document.IsDirty);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReloadCannotReplaceEditsMadeDuringDiscard(bool standalone) => RunSta(root =>
    {
        string path = Path.Combine(root, "reload.gts");
        WriteMonitored(path, "gts", "original");
        using var host = standalone ? StandaloneHost(path, "gts") : Host(root);
        var studio = host as MainForm;
        var original = studio?.OpenDocument(path);
        var editor = Assert.IsType<TilesheetEditorControl>(original?.Document.Editor ?? StandaloneEditor(host, "gts"));
        var tab = StandaloneTab(editor);
        editor.Document.RenameDefinition("local");

        bool Discard()
        {
            editor.Document.RenameDefinition("later");
            return true;
        }

        if (studio is null)
        {
            StandaloneMonitor(host).ConfirmDiscard = Discard;
            StandaloneSources(tab).Reload();
        }
        else
        {
            studio.ConfirmReload = _ => Discard();
            Assert.False(studio.ReloadDocument(original!));
        }

        Assert.False(tab.IsDisposed);
        Assert.Equal("later", editor.Document.Definition.Name);
    });
}
