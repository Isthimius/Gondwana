using Gondwana.Drawing.Animation.GANI;
using Gondwana.Tooling.Studio.Animations.WinForms;
using Gondwana.Tooling.Studio.Tilesheets.WinForms;
using Gondwana.Tooling.Studio.WinForms.Documents;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Fact]
    public void ShutdownCannotDiscardAnUnreviewedChangeToAnExistingMachineDraft() => RunSta(root =>
    {
        string path = Path.Combine(root, "draft.gani");
        AnimationDefinitionSerializer.Instance.SaveDocument(path, new()
        {
            Definitions = [new() { Key = "actor.idle", ThrottleTime = 0.1, Frames = [new() { Tilesheet = "actor" }] }],
            StateMachines = [new()
            {
                Key = "actor.movement", DefaultState = "idle",
                States = [new() { Name = "idle", AnimationKey = "actor.idle" }]
            }]
        });
        using var studio = Host(root);
        var tab = studio.OpenDocument(path);
        var editor = Assert.IsType<AnimationEditorControl>(tab.Document.Editor);
        Assert.True(editor.ShowPane("State machines"));
        Application.DoEvents();
        var key = Assert.Single(Descendants(editor).OfType<TextBox>(), box => box.AccessibleName == "Machine key");
        key.Text = "";
        Assert.True(editor.HasPendingEdits);
        var later = studio.OpenDocument(NativeLocation(NativeArchive(root), "gts"));
        RenameFirst(later.Document, "saving");
        studio.AskSave = model => model == tab.Document ? DialogResult.No : DialogResult.Yes;
        studio.BeforeArchiveInstall = () => key.Text = "actor.late";

        Assert.False(AwaitUi(studio.ApproveShutdown()));
        Assert.False(tab.CloseApproved);
        Assert.True(editor.HasPendingEdits);
        Assert.Equal("actor.late", key.Text);
        Assert.False(later.Document.Dirty());
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PackedCheckpointRechecksEarlierTabsAfterLaterInstalls(bool shutdown) => RunSta(root =>
    {
        var path = NativeArchive(root);
        using var studio = Host(root);
        var first = studio.OpenDocument(NativeLocation(path, "gts"));
        var second = studio.OpenDocument(NativeLocation(path, "gsnd"));
        RenameFirst(second.Document, "saving");
        studio.AskSave = _ => DialogResult.Yes;
        studio.BeforeArchiveInstall = () => RenameFirst(first.Document, "late");

        Assert.False(AwaitUi(shutdown ? studio.ApproveShutdown() : studio.SaveAllDocuments()));
        Assert.False(first.CloseApproved);
        Assert.True(first.Document.Dirty());
        Assert.False(second.Document.Dirty());
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PackedCheckpointSurvivesQueuedEditAndRejectsClose(bool shutdown) => RunSta(root =>
    {
        var path = NativeArchive(root);
        using var studio = Host(root);
        WaitForArchives(studio.Browser);
        var location = NativeLocation(path, "gts");
        var tab = studio.OpenDocument(location);
        var model = tab.Document;
        var sheet = Assert.IsType<TilesheetEditorControl>(model.Editor).Document;
        sheet.RenameDefinition("serialized");
        var first = model.SerializePacked!();
        var gate = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = studio.Browser.RunArchiveReadAsync(() =>
        {
            started.SetResult();
            return gate.Task;
        }, CancellationToken.None);
        Assert.True(AwaitUi(CompleteDependencyTask(started.Task)));
        var save = studio.SaveDocument(tab);
        Assert.False(save.IsCompleted);
        Assert.Same(save, studio.SaveDocument(tab));
        Assert.False(tab.Enabled);
        var close = shutdown ? studio.ApproveShutdown() : studio.ConfirmClose(tab);
        studio.BeginInvoke(() =>
        {
            sheet.RenameDefinition("second");
            gate.SetResult(1);
        });

        Assert.True(AwaitUi(save));
        Assert.True(AwaitUi(CompleteDependencyTask(held)));
        Assert.False(AwaitUi(close));
        Assert.False(tab.CloseApproved);
        Assert.Equal("second", model.SelectedMember);
        Assert.True(model.Dirty());

        using (var actual = StudioArchiveSnapshot.Open(path, null))
            Assert.Equal(first, StudioArchiveSnapshot.Entry(actual.Archive, location));

        sheet.History.Undo();
        Assert.Equal("serialized", model.SelectedMember);
        Assert.False(model.Dirty());
        sheet.History.Redo();
        Assert.True(model.Dirty());
        Assert.True(AwaitUi(studio.SaveAllDocuments()));
        Assert.False(model.Dirty());
        using var saved = StudioArchiveSnapshot.Open(path, null);
        Assert.Equal(model.SerializePacked!(), StudioArchiveSnapshot.Entry(saved.Archive, location));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PackedCheckpointDistinguishesEditFromSelectionDuringInstall(bool edit) => RunSta(root =>
    {
        var path = NativeArchive(root);
        using var studio = Host(root);
        var location = NativeLocation(path, "gts");
        var tab = studio.OpenDocument(location);
        var sheet = Assert.IsType<TilesheetEditorControl>(tab.Document.Editor).Document;
        sheet.RenameDefinition("serialized");
        var first = tab.Document.SerializePacked!();
        Assert.True(tab.Document.Dirty());
        studio.BeforeArchiveInstall = () =>
        {
            if (edit)
                sheet.RenameDefinition("second-edit");
            else
                sheet.SelectDefinition(sheet.Definitions[1]);
        };

        Assert.Equal(!edit, AwaitUi(studio.SaveAllDocuments()));
        Assert.Equal(edit ? "second-edit" : "sibling", tab.Document.SelectedMember);
        Assert.Equal(edit, tab.Document.Dirty());
        using var saved = StudioArchiveSnapshot.Open(path, null);
        Assert.Equal(first, StudioArchiveSnapshot.Entry(saved.Archive, location));
    });
}
