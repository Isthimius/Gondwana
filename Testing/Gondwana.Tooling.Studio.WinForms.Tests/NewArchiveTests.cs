using Gondwana.Assets;
using Gondwana.Tooling.Studio.WinForms.Documents;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    private static void ClickNewArchive(MainForm studio, bool fromBrowser)
    {
        if (fromBrowser)
        {
            var browser = studio.Browser;
            var category = browser.Tree.Nodes[0].Nodes.Cast<TreeNode>()
                .Single(node => node.Name == "gaf" && node.Tag is null);

            Assert.True(browser.PrepareCategoryMenu(category));
            browser.CategoryMenu.Items[0].PerformClick();
            return;
        }

        Assert.NotNull(studio.MainMenuStrip);
        var file = studio.MainMenuStrip.Items.OfType<ToolStripMenuItem>().Single(item => item.Text == "&File");
        var create = file.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == "&New");
        var label = MainForm.NewFileFormats.Single(item => item.Format == "gaf").Label;
        create.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == label).PerformClick();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NewArchiveCancellationLeavesWorkspaceUntouched(bool fromBrowser) => RunSta(root =>
    {
        using var studio = Host(root);
        var errors = new List<Exception>();
        studio.ReportError = errors.Add;
        string? initialDirectory = null;

        studio.NewArchivePath = directory =>
        {
            initialDirectory = directory;
            return null;
        };

        studio.NewArchiveProtection = () => throw new InvalidOperationException("Unexpected protection prompt.");
        ClickNewArchive(studio, fromBrowser);
        Assert.Equal(root, initialDirectory);
        Assert.Empty(studio.Documents);
        var path = Path.Combine(root, "cancelled.gaf");
        studio.NewArchivePath = _ => path;
        studio.NewArchiveProtection = () => (true, null);
        ClickNewArchive(studio, fromBrowser);
        Assert.Empty(studio.Documents);
        Assert.False(File.Exists(path));
        Assert.Empty(errors);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NewArchiveOpensExistingFileWithoutRewritingIt(bool fromBrowser) => RunSta(root =>
    {
        var path = Path.Combine(root, "existing.gaf");

        using (var archive = AssetsFile.LoadOrCreate(path, null, false, register: false))
            archive.Save();

        var original = File.ReadAllBytes(path);
        using var studio = Host(root);
        studio.NewArchivePath = _ => path;
        studio.NewArchiveProtection = () => throw new InvalidOperationException("Unexpected protection prompt.");
        ClickNewArchive(studio, fromBrowser);
        var tab = Assert.Single(studio.Documents);
        Assert.Equal(path, tab.Document.Path());
        Assert.False(tab.Document.Dirty());
        Assert.Null(tab.Saves.Pending);
        Assert.Equal(original, File.ReadAllBytes(path));
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void NewArchiveCompletesFirstSaveOrReportsFailure(bool fromBrowser, bool fail) => RunSta(root =>
    {
        var path = Path.Combine(root, "new.gaf");
        using var studio = Host(root);
        var errors = new List<Exception>();
        studio.ReportError = errors.Add;
        studio.NewArchivePath = _ => path;
        studio.NewArchiveProtection = () => (false, null);
        var failure = new InvalidOperationException("Injected first save failure.");

        if (fail)
            studio.BeforeArchiveInstall = () => throw failure;

        ClickNewArchive(studio, fromBrowser);
        var tab = Assert.Single(studio.Documents);
        Assert.NotNull(tab.Saves.Pending);
        Assert.Equal(!fail, AwaitUi(tab.Saves.Pending));
        Application.DoEvents();
        Assert.Equal(fail, tab.Document.Dirty());

        if (fail)
        {
            Assert.Same(failure, Assert.Single(errors));
            Assert.False(File.Exists(path));
        }
        else
        {
            Assert.Empty(errors);
            Assert.Equal(path, tab.Document.Path());
            using var saved = StudioArchiveSnapshot.Open(path, null);
            Assert.Empty(saved.Archive.GetAllEntries());
        }
    });
}
