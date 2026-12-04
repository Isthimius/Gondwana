using Gondwana.Drawing.Tilesheets.GTS;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Fact]
    public void ConsoleMutationCancelledReviewRetainsDirtyDocument() => RunSta(root =>
    {
        string path = Path.Combine(root, "sheet.gts");
        WriteMonitored(path, "gts", "original");
        using var studio = Host(root);
        var tab = studio.OpenDocument(path);
        tab.Document.History!.MarkUntracked();
        studio.ConfirmConsoleMutation = warning =>
        {
            Assert.Contains("Save All", warning);
            Assert.Contains("outside Studio Undo/Redo", warning);
            return false;
        };

        using var lease = AwaitUi(studio.PrepareConsoleMutation("assets pack Assets output.gaf", root, CancellationToken.None));
        Assert.Null(lease);
        Assert.True(tab.Document.Dirty());
        Assert.True(tab.Enabled);
        Assert.Equal("original", TilesheetDefinitionSerializer.Instance.LoadAll(path)[0].Name);
    });

    [Fact]
    public void ConsoleMutationCancelledSaveAsNeverAcquiresLease() => RunSta(root =>
    {
        using var studio = Host(root);
        var tab = studio.NewDocument("gts");
        studio.ConfirmConsoleMutation = _ => true;
        studio.SavePath = _ => null;
        using var lease = AwaitUi(studio.PrepareConsoleMutation("assets pack Assets output.gaf", root, CancellationToken.None));
        Assert.Null(lease);
        Assert.True(tab.Document.Dirty());
        Assert.True(tab.Enabled);
    });

    [Fact]
    public void ConsoleMutationLeaseBlocksSavesAndPreservesAcceptedSource() => RunSta(root =>
    {
        string path = Path.Combine(root, "sheet.gts");
        WriteMonitored(path, "gts", "before");
        using var studio = Host(root);
        var tab = studio.OpenDocument(path);
        var accepted = tab.Document.AcceptedSource;
        var history = tab.Document.History;
        studio.ConfirmConsoleMutation = _ => true;

        using (var lease = AwaitUi(studio.PrepareConsoleMutation("assets pack Assets output.gaf", root, CancellationToken.None)))
        {
            Assert.NotNull(lease);
            Assert.False(tab.Enabled);
            Assert.False(AwaitUi(studio.SaveDocument(tab)));
            Assert.False(studio.ReloadDocument(tab));
            WriteMonitored(path, "gts", "after");
        }

        VerifySources(studio);
        Assert.True(tab.Enabled);
        Assert.True(tab.Document.ContentStale);
        Assert.Equal(accepted, tab.Document.AcceptedSource);
        Assert.Same(history, tab.Document.History);
        Assert.Equal("before", tab.Document.SelectedMember);
        Assert.Equal("after", TilesheetDefinitionSerializer.Instance.LoadAll(path)[0].Name);
    });
}
