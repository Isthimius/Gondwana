using Gondwana.Tooling.Studio.Tilesheets.WinForms;
using Gondwana.Tooling.Studio.WinForms.Documents;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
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
