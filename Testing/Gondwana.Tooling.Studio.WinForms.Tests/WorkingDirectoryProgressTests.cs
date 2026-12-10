using System.Diagnostics;
using Gondwana.Tooling.Studio.Tilesheets.WinForms;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ToolbarRefreshShowsResponsiveProgressUntilArchivePublication(bool withoutContext) => RunSta(root =>
    {
        string archive = Path.Combine(root, "resources.gaf");
        string source = Path.Combine(root, "source.gts");
        WriteBrowserArchive(archive, "nested/entry.gts");
        WriteMonitored(source, "gts", "original");
        using var studio = Host(root);
        var tab = studio.OpenDocument(source);
        var editor = Assert.IsType<TilesheetEditorControl>(tab.Document.Editor);
        var definition = editor.Document.Definition;
        editor.Document.Edit(definition, "Change definition", () => definition.Name = "edited");
        Application.DoEvents();
        WaitForArchives(studio.Browser);
        var accepted = tab.Document.AcceptedSource;
        var savedBytes = File.ReadAllBytes(source);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        int reads = 0;
        int uiThread = Environment.CurrentManagedThreadId;
        studio.Browser.ArchiveOpened = _ =>
        {
            Assert.NotEqual(uiThread, Environment.CurrentManagedThreadId);
            Interlocked.Increment(ref reads);
            entered.Set();
            Assert.True(release.Wait(TimeSpan.FromSeconds(15)), "Refresh read was not released.");
        };

        Task<bool> refresh;
        var context = SynchronizationContext.Current;

        try
        {
            if (withoutContext)
                SynchronizationContext.SetSynchronizationContext(null);

            studio.StudioToolbar.Items["Refresh"]!.PerformClick();
            refresh = studio.WorkingDirectoryRefresh;
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }

        WorkingDirectoryRefreshDialog? dialog = null;

        try
        {
            PumpRefreshUntil(() => entered.IsSet);
            dialog = Assert.IsType<WorkingDirectoryRefreshDialog>(studio.RefreshProgressDialog);
            Assert.True(dialog.Visible);
            Assert.Same(studio, dialog.Owner);
            Assert.False(studio.Enabled);
            Assert.False(refresh.IsCompleted);
            Assert.Same(refresh, studio.RefreshWorkingDirectoryAsync());
            Assert.False(AwaitUi(studio.SaveDocument(tab)));
            Assert.False(AwaitUi(studio.SaveAllDocuments()));

            bool heartbeat = false;
            studio.BeginInvoke((Action)(() => heartbeat = true));
            PumpRefreshUntil(() => heartbeat);
            Assert.Equal(ProgressBarStyle.Marquee, dialog.ProgressStyle);
            Assert.Contains("archive", dialog.StatusText, StringComparison.OrdinalIgnoreCase);

            // Source notifications request a refresh while the manual operation owns it.
            studio.Browser.RefreshDirectory();
            Assert.Equal(1, reads);
        }
        finally
        {
            release.Set();
            AwaitUi(refresh);
        }

        Assert.True(AwaitUi(refresh));
        Application.DoEvents();
        Assert.True(dialog!.IsDisposed);
        Assert.Null(studio.RefreshProgressDialog);
        Assert.True(studio.Enabled);
        Assert.True(studio.StudioToolbar.Items["Refresh"]!.Enabled);
        Assert.Equal(1, reads);
        Assert.Equal(source, studio.Browser.Tree.SelectedNode?.Tag);
        Assert.Contains(studio.Browser.Tree.Nodes[0].Nodes[1].Nodes.Cast<TreeNode>(),
            node => node.Text == "resources.gaf" && node.Nodes[0].Text == "nested/entry.gts");
        Assert.True(editor.Document.IsDirty);
        Assert.True(editor.Document.History.CanUndo);
        Assert.Equal("edited", definition.Name);
        Assert.Equal(accepted, tab.Document.AcceptedSource);
        Assert.Equal(savedBytes, File.ReadAllBytes(source));
    });

    [Fact]
    public void FailedManualRefreshClosesProgressRestoresCommandsAndCanRetry() => RunSta(root =>
    {
        WriteBrowserArchive(Path.Combine(root, "resources.gaf"), "entry.gts");
        using var studio = Host(root);
        WaitForArchives(studio.Browser);
        var previous = studio.Browser.Tree.Nodes[0];
        Exception? failure = null;
        studio.ReportError = exception => failure = exception;
        studio.Browser.KnownArchivePassword = _ => throw new InvalidOperationException("Credential lookup failed.");
        studio.StudioToolbar.Items["Refresh"]!.PerformClick();
        Assert.False(AwaitUi(studio.WorkingDirectoryRefresh));
        Assert.Equal("Credential lookup failed.", Assert.IsType<InvalidOperationException>(failure).Message);
        Assert.True(studio.Enabled);
        Assert.True(studio.StudioToolbar.Items["Refresh"]!.Enabled);
        Assert.Null(studio.RefreshProgressDialog);
        Assert.Same(previous, studio.Browser.Tree.Nodes[0]);
        studio.Browser.KnownArchivePassword = _ => null;
        Assert.True(AwaitUi(studio.RefreshWorkingDirectoryAsync()));
        Assert.True(studio.Enabled);
        Assert.Null(studio.RefreshProgressDialog);
    });

    private static void PumpRefreshUntil(Func<bool> ready)
    {
        var timeout = Stopwatch.StartNew();

        while (!ready() && timeout.Elapsed < TimeSpan.FromSeconds(10))
        {
            Application.DoEvents();
            Thread.Sleep(1);
        }

        Assert.True(ready(), "Refresh condition timed out.");
    }
}
