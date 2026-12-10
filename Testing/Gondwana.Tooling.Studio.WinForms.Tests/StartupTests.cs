using Gondwana.Tooling.Studio.Shared.WinForms.Session;
using Gondwana.Tooling.Studio.WinForms.Documents;
using Gondwana.Tooling.Studio.WinForms.Panels;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    /// <summary>Choosing the startup directory must not enumerate it before Studio is shown.</summary>
    [Fact]
    public void StartupSelectsDirectoryMetadataWithoutStartingBrowserScans() => RunSta(root =>
    {
        NativeArchive(root);
        var store = new WorkspaceSessionStore(_ => Assert.Fail());
        Assert.True(store.Write(new() { WorkingDirectory = root }));
        using var studio = new MainForm(loadPlugins: false) { Opacity = 0, ShowInTaskbar = false };
        int reads = 0;
        studio.Browser.ArchiveOpened = _ => Interlocked.Increment(ref reads);
        studio.Browser.KnownArchivePassword = _ => throw new InvalidOperationException("A pre-show scan requested credentials.");

        Assert.Equal(root, studio.Browser.WorkingDirectory);
        Assert.Empty(studio.Browser.Tree.Nodes.Cast<TreeNode>());
        Assert.True(studio.Browser.PendingArchiveLoads.IsCompletedSuccessfully);
        studio.SetWorkingDirectory(root);
        Application.DoEvents();
        Assert.Empty(studio.Browser.Tree.Nodes.Cast<TreeNode>());
        Assert.Equal(0, Volatile.Read(ref reads));
        Assert.True(studio.Browser.PendingArchiveLoads.IsCompletedSuccessfully);
    });

    /// <summary>Startup restores authenticated documents before one responsive scan publishes their exact packed selection.</summary>
    /// <param name="withoutContext">Whether Show starts without an ambient synchronization context.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StartupRestoresEncryptedDocumentsBeforeSingleResponsiveBrowserScan(bool withoutContext) => RunSta(root =>
    {
        string nested = Directory.CreateDirectory(Path.Combine(root, "nested")).FullName;
        string archive = NativeArchive(nested, password: "secret");
        var location = NativeLocation(archive, "gts");
        var packed = new WorkspaceSessionDocument(archive, "gts", (int)location.AssetType, location.AssetEntryName);
        var store = new WorkspaceSessionStore(_ => Assert.Fail());

        Assert.True(store.Write(new()
        {
            WorkingDirectory = root,
            Documents = [WorkspaceSessionDocument.FromPath(archive)!, packed],
            ActivePackedDocument = packed
        }));

        var sessionBytes = File.ReadAllBytes(store.FilePath);
        var archiveBytes = File.ReadAllBytes(archive);
        using var studio = new MainForm(loadPlugins: false) { Opacity = 0, ShowInTaskbar = false };
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        int uiThread = Environment.CurrentManagedThreadId;
        int prompts = 0;
        int credentialReads = 0;
        int reads = 0;
        Exception? failure = null;
        studio.ReportError = exception => failure = exception;

        studio.AssetPassword = path =>
        {
            Assert.Equal(uiThread, Environment.CurrentManagedThreadId);
            Assert.Equal(archive, path);
            Assert.Equal(0, Volatile.Read(ref reads));
            prompts++;
            return "secret";
        };

        var knownPassword = studio.Browser.KnownArchivePassword;

        studio.Browser.KnownArchivePassword = path =>
        {
            Assert.Equal(uiThread, Environment.CurrentManagedThreadId);
            Assert.Equal(archive, path);
            Assert.Equal(2, studio.Documents.Count);
            Assert.Equal(1, prompts);
            credentialReads++;
            string? password = knownPassword(path);
            Assert.Equal("secret", password);
            return password;
        };

        studio.Browser.ArchiveOpened = path =>
        {
            Assert.NotEqual(uiThread, Environment.CurrentManagedThreadId);
            Assert.Equal(archive, path);
            Interlocked.Increment(ref reads);
            entered.Set();
            Assert.True(release.Wait(TimeSpan.FromSeconds(15)), "Startup archive read was not released.");
        };

        Task<bool>? startup = null;

        try
        {
            var context = SynchronizationContext.Current;

            try
            {
                if (withoutContext)
                    SynchronizationContext.SetSynchronizationContext(null);

                studio.Show();
                startup = studio.StartupTask;
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(context);
            }

            PumpRefreshUntil(() => entered.IsSet);
            var dialog = Assert.IsType<WorkingDirectoryRefreshDialog>(studio.RefreshProgressDialog);
            bool ownerEnabledWhenClosed = false;
            dialog.FormClosed += (_, _) => ownerEnabledWhenClosed = studio.Enabled;
            Assert.True(studio.Visible);
            Assert.True(dialog.Visible);
            Assert.Equal("Loading workspace", dialog.Text);
            Assert.Same(studio, dialog.Owner);
            Assert.False(studio.Enabled);
            Assert.False(startup.IsCompleted);
            Assert.Equal(2, studio.Documents.Count);
            Assert.True(DocumentLocationComparer.Instance.Equals(location, studio.ActiveDocument!.Document.Location));

            bool heartbeat = false;
            studio.BeginInvoke((Action)(() => heartbeat = true));
            PumpRefreshUntil(() => heartbeat);
            Assert.False(startup.IsCompleted);
            Assert.Contains("archive", dialog.StatusText, StringComparison.OrdinalIgnoreCase);
            release.Set();
            Assert.True(AwaitUi(startup));
            Application.DoEvents();

            Assert.Null(failure);
            Assert.Equal(1, prompts);
            Assert.Equal(1, credentialReads);
            Assert.Equal(1, Volatile.Read(ref reads));
            Assert.True(dialog.IsDisposed);
            Assert.True(ownerEnabledWhenClosed);
            Assert.Null(studio.RefreshProgressDialog);
            Assert.True(studio.Enabled);
            Assert.All(studio.Documents, document => Assert.False(document.Document.Dirty()));
            var selected = Assert.IsType<PackedAssetNodeIdentity>(studio.Browser.Tree.SelectedNode?.Tag);
            Assert.Equal(new PackedAssetNodeIdentity(archive, location.AssetType, location.AssetEntryName!), selected);

            // Simulate the top-level activation preceding native clicks on this invisible fixture.
            studio.Activate();
            Application.DoEvents();
            Assert.Same(studio, Form.ActiveForm);
            var packedDocument = studio.ActiveDocument;
            var archiveDocument = Assert.Single(studio.Documents, document => document.Document.Kind == "asset");
            archiveDocument.Activate();
            Application.DoEvents();
            Assert.Same(archiveDocument, studio.ActiveDocument);
            packedDocument!.Activate();
            Application.DoEvents();
            Assert.Same(packedDocument, studio.ActiveDocument);
            Assert.Equal(sessionBytes, File.ReadAllBytes(store.FilePath));
            Assert.Equal(archiveBytes, File.ReadAllBytes(archive));
        }
        finally
        {
            release.Set();
            studio.Browser.ArchiveOpened = null;

            if (startup is not null)
                AwaitUi(startup);

            WaitForArchives(studio.Browser);
        }
    });

    /// <summary>Normal close before or during restoration preserves the prior session without opening later documents.</summary>
    /// <param name="duringPassword">Whether close occurs inside a password prompt instead of immediately after Show.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StartupCloseBeforeOrDuringRestorePreservesSavedSession(bool duringPassword) => RunSta(root =>
    {
        string archive = NativeArchive(root, password: "secret");
        string loose = Path.Combine(root, "later.gts");
        File.WriteAllText(loose, NativeJson("gts"));
        var store = new WorkspaceSessionStore(_ => Assert.Fail());

        Assert.True(store.Write(new()
        {
            WorkingDirectory = root,
            Documents = [WorkspaceSessionDocument.FromPath(archive)!, WorkspaceSessionDocument.FromPath(loose)!],
            ActiveDocument = loose
        }));

        var sessionBytes = File.ReadAllBytes(store.FilePath);
        using var studio = new MainForm(loadPlugins: false) { Opacity = 0, ShowInTaskbar = false };
        var openedDocuments = new List<string?>();
        WorkingDirectoryRefreshDialog? dialog = null;
        Exception? failure = null;
        string? promptedPath = null;
        int prompts = 0;
        bool closed = false;
        bool finishedBeforePromptReturned = false;
        studio.ReportError = exception => failure = exception;
        studio.FormClosed += (_, _) => closed = true;

        studio.Workspace.ContentAdded += (_, e) =>
        {
            if (e.Content is StudioDockDocument document)
                openedDocuments.Add(document.Document.Path());
        };

        studio.AssetPassword = path =>
        {
            promptedPath = path;
            prompts++;
            dialog = studio.RefreshProgressDialog;
            studio.Close();
            Application.DoEvents();
            finishedBeforePromptReturned = studio.IsDisposed || dialog?.IsDisposed != false || studio.StartupTask.IsCompleted;
            return null;
        };

        studio.Show();

        if (!duringPassword)
            studio.Close();

        Assert.False(AwaitUi(studio.StartupTask));
        PumpRefreshUntil(() => studio.IsDisposed);
        Assert.True(closed);
        Assert.Equal(duringPassword ? 1 : 0, prompts);
        Assert.Null(failure);
        Assert.Empty(openedDocuments);
        Assert.Equal(sessionBytes, File.ReadAllBytes(store.FilePath));

        if (duringPassword)
        {
            Assert.Equal(archive, promptedPath);
            Assert.False(finishedBeforePromptReturned, "Shutdown completed before the restore prompt returned.");
            Assert.True(Assert.IsType<WorkingDirectoryRefreshDialog>(dialog).IsDisposed);
        }
    });

    /// <summary>Disposal cancels unfinished startup without persisting a partial session or leaving an archive reader behind.</summary>
    [Fact]
    public void StartupDisposalCancelsLatePublicationAndPreservesSavedSession() => RunSta(root =>
    {
        string archive = NativeArchive(root);
        string loose = Path.Combine(root, "saved.gts");
        File.WriteAllText(loose, NativeJson("gts"));
        var store = new WorkspaceSessionStore(_ => Assert.Fail());

        Assert.True(store.Write(new()
        {
            WorkingDirectory = root,
            Documents = [WorkspaceSessionDocument.FromPath(loose)!],
            ActiveDocument = loose
        }));

        var sessionBytes = File.ReadAllBytes(store.FilePath);
        using var studio = new MainForm(loadPlugins: false) { Opacity = 0, ShowInTaskbar = false };
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        studio.ReportError = _ => Assert.Fail("Cancelled startup must not report an error.");

        studio.Browser.ArchiveOpened = _ =>
        {
            entered.Set();
            Assert.True(release.Wait(TimeSpan.FromSeconds(15)), "Cancelled startup reader was not released.");
        };

        studio.Show();
        var startup = studio.StartupTask;

        try
        {
            PumpRefreshUntil(() => entered.IsSet);
            var dialog = Assert.IsType<WorkingDirectoryRefreshDialog>(studio.RefreshProgressDialog);
            Assert.Single(studio.Documents);
            Assert.False(startup.IsCompleted);
            studio.Dispose();
            Assert.True(studio.IsDisposed);
            Assert.True(dialog.IsDisposed);
            Assert.Equal(sessionBytes, File.ReadAllBytes(store.FilePath));
        }
        finally
        {
            release.Set();
            studio.Browser.ArchiveOpened = null;
            Assert.False(AwaitUi(startup));
            WaitForArchives(studio.Browser);
        }

        Application.DoEvents();
        Assert.Equal(sessionBytes, File.ReadAllBytes(store.FilePath));

        using var exclusive = File.Open(archive, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.True(exclusive.CanWrite);
    });
}
