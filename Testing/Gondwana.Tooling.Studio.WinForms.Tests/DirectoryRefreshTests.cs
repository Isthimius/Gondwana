using System.Diagnostics;
using Gondwana.Assets;
using Gondwana.Tooling.Studio.WinForms.Panels;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Fact]
    public void ManualDirectoryRefreshReadsOffThreadYieldsDuringInstallAndConsumesDeferredRefreshes() => RunSta(directory =>
    {
        using var panel = new DirectoryPanel(_ => { });
        using var host = new Form { Size = new(600, 600), Opacity = 0, ShowInTaskbar = false };
        host.Controls.Add(panel);
        host.Show();
        panel.SetDirectory(directory);
        var previousRoot = panel.Tree.Nodes[0];

        for (int index = 0; index < 385; index++)
            File.WriteAllText(Path.Combine(directory, $"frame-{index:000}.gts"), "{}");

        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        int uiThread = Environment.CurrentManagedThreadId;
        int updates = 0;
        bool betweenBatches = false;
        bool crossThreadChecks = Control.CheckForIllegalCrossThreadCalls;
        Control.CheckForIllegalCrossThreadCalls = true;
        var deferral = panel.DeferRefreshes();
        panel.RefreshDirectory();

        var progress = new DirectoryProgressProbe(value =>
        {
            if (value.Message.StartsWith("Scanning folder ", StringComparison.Ordinal))
            {
                Assert.NotEqual(uiThread, Environment.CurrentManagedThreadId);
                started.Set();
                Assert.True(release.Wait(TimeSpan.FromSeconds(10)), "Directory scan was not released.");
            }

            if (value.Message != "Updating working directory…")
                return;

            Assert.Equal(uiThread, Environment.CurrentManagedThreadId);
            updates++;

            if (updates == 1)
                panel.RefreshDirectory();
            else
                Assert.True(betweenBatches, $"The host did not process its callback before batch {updates}.");

            betweenBatches = false;
            host.BeginInvoke(() => betweenBatches = true);
        });

        var refresh = panel.RefreshDirectoryAsync(progress, CancellationToken.None);

        try
        {
            try
            {
                Assert.True(started.Wait(TimeSpan.FromSeconds(10)));
                Assert.False(refresh.IsCompleted);
                Assert.Same(previousRoot, panel.Tree.Nodes[0]);
                bool responsive = false;
                host.BeginInvoke(() => responsive = true);
                Application.DoEvents();
                Assert.True(responsive);
            }
            finally
            {
                release.Set();
            }

            CompleteDirectoryRefresh(refresh);
            Assert.True(updates >= 4);
            Assert.Equal(385, panel.Tree.Nodes[0].Nodes[1].Nodes.Count);
            var refreshedRoot = panel.Tree.Nodes[0];
            deferral.Dispose();
            Assert.Same(refreshedRoot, panel.Tree.Nodes[0]);
        }
        finally
        {
            release.Set();
            deferral.Dispose();
            Control.CheckForIllegalCrossThreadCalls = crossThreadChecks;
        }
    });

    [Fact]
    public void ManualDirectoryRefreshAwaitsNestedPackedSelectionAndKeepsUnrelatedFoldersLazy() => RunSta(directory =>
    {
        string nested = Directory.CreateDirectory(Path.Combine(directory, "levels", "shore")).FullName;
        string unrelated = Directory.CreateDirectory(Path.Combine(directory, "other")).FullName;
        File.WriteAllText(Path.Combine(unrelated, "unrelated.gts"), "{}");
        string archivePath = Path.Combine(nested, "world.gaf");
        const string entry = "maps/beach.gscn";

        using (var archive = AssetsFile.LoadOrCreate(archivePath, "secret", true, register: false))
        {
            archive.Add(AssetTypes.SceneDefinition, entry, new MemoryStream([1]));
            archive.Add(AssetTypes.TilesheetDefinition, entry, new MemoryStream([2]));

            for (int index = 0; index < 300; index++)
                archive.Add(AssetTypes.TilesheetDefinition, $"tiles/frame-{index:000}.gts", new MemoryStream([3]));

            archive.Save();
        }

        using var panel = new DirectoryPanel(_ => { });
        using var host = new Form { Size = new(600, 600), Opacity = 0, ShowInTaskbar = false };
        host.Controls.Add(panel);
        host.Show();
        int uiThread = Environment.CurrentManagedThreadId;
        panel.KnownArchivePassword = path =>
        {
            Assert.Equal(uiThread, Environment.CurrentManagedThreadId);
            Assert.Equal(archivePath, path);
            return "secret";
        };
        panel.SetDirectory(directory);
        var location = new AssetLocation(AssetTypes.SceneDefinition, archivePath, entry);
        panel.SelectActiveDocument(location);
        WaitForArchives(panel);
        int archives = 0;
        panel.ArchiveOpened = _ =>
        {
            Assert.NotEqual(uiThread, Environment.CurrentManagedThreadId);
            Interlocked.Increment(ref archives);
        };
        var messages = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var progress = new DirectoryProgressProbe(value => messages.Enqueue(value.Message));
        CompleteDirectoryRefresh(panel.RefreshDirectoryAsync(progress, CancellationToken.None));

        var selected = Assert.IsType<PackedAssetNodeIdentity>(panel.Tree.SelectedNode?.Tag);
        Assert.Equal(new PackedAssetNodeIdentity(archivePath, AssetTypes.SceneDefinition, entry), selected);
        Assert.Equal(1, archives);
        Assert.Contains(messages, message => message == $"Scanning folder {nested}…");
        Assert.DoesNotContain(messages, message => message.Contains(unrelated, StringComparison.Ordinal));
        var other = panel.Tree.Nodes[0].Nodes.Cast<TreeNode>()
            .Single(node => node.Tag is DirectoryInfo info && info.FullName == unrelated);
        Assert.Null(Assert.Single(other.Nodes.Cast<TreeNode>()).Tag);
        var shore = panel.Tree.SelectedNode!.Parent!.Parent!.Parent!;
        Assert.Equal(301, Assert.Single(shore.Nodes[1].Nodes.Cast<TreeNode>()).Nodes.Count);
        Assert.True(panel.PendingArchiveLoads.IsCompleted);
    });

    [Theory]
    [InlineData("cancel")]
    [InlineData("install-cancel")]
    [InlineData("navigate")]
    [InlineData("refresh")]
    [InlineData("dispose")]
    public void ManualDirectoryRefreshRejectsCancelledAndSupersededPublication(string action) => RunSta(directory =>
    {
        File.WriteAllText(Path.Combine(directory, "original.gts"), "{}");
        using var panel = new DirectoryPanel(_ => { });
        using var host = new Form { Size = new(600, 600), Opacity = 0, ShowInTaskbar = false };
        host.Controls.Add(panel);
        host.Show();
        panel.SetDirectory(directory);
        var expectedRoot = panel.Tree.Nodes[0];

        for (int index = 0; index < 260; index++)
            File.WriteAllText(Path.Combine(directory, $"new-{index:000}.gts"), "{}");

        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var cancellation = new CancellationTokenSource();
        using var deferral = panel.DeferRefreshes(discardPendingOnDispose: true);
        panel.RefreshDirectory();
        var progress = new DirectoryProgressProbe(value =>
        {
            if (value.Message.StartsWith("Scanning folder ", StringComparison.Ordinal))
            {
                started.Set();
                Assert.True(release.Wait(TimeSpan.FromSeconds(10)), "Directory scan was not released.");
            }

            if (action == "install-cancel" && value.Message == "Updating working directory…")
                cancellation.Cancel();
        });
        var refresh = panel.RefreshDirectoryAsync(progress, cancellation.Token);

        try
        {
            Assert.True(started.Wait(TimeSpan.FromSeconds(10)));

            switch (action)
            {
                case "cancel":
                    cancellation.Cancel();
                    break;
                case "navigate":
                    panel.SetDirectory(Directory.CreateDirectory(Path.Combine(directory, "new-root")).FullName);
                    expectedRoot = panel.Tree.Nodes[0];
                    break;
                case "refresh":
                    CompleteDirectoryRefresh(panel.RefreshDirectoryAsync(new DirectoryProgressProbe(_ => { }), CancellationToken.None));
                    expectedRoot = panel.Tree.Nodes[0];
                    break;
                case "dispose":
                    panel.Dispose();
                    break;
            }
        }
        finally
        {
            release.Set();
        }

        Assert.ThrowsAny<OperationCanceledException>(() => CompleteDirectoryRefresh(refresh));
        deferral.Dispose();

        if (action != "dispose")
            Assert.Same(expectedRoot, panel.Tree.Nodes[0]);
    });

    private sealed class DirectoryProgressProbe(Action<WorkingDirectoryRefreshProgress> report)
        : IProgress<WorkingDirectoryRefreshProgress>
    {
        public void Report(WorkingDirectoryRefreshProgress value) => report(value);
    }

    private static void CompleteDirectoryRefresh(Task task)
    {
        var timeout = Stopwatch.StartNew();

        while (!task.IsCompleted && timeout.Elapsed < TimeSpan.FromSeconds(20))
        {
            Application.DoEvents();
            Thread.Sleep(1);
        }

        Assert.True(task.IsCompleted, "Working directory refresh timed out.");
        task.GetAwaiter().GetResult();
    }
}
