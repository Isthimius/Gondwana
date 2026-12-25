using Gondwana.Tooling.Studio.Core.Extensibility;
using Gondwana.Tooling.Studio.Shared.WinForms.Theming;
using Gondwana.Tooling.Studio.WinForms.Panels;
using Host = Gondwana.Tooling.Studio.Core.Extensibility.StudioPluginHost;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class PluginPackageTests
{
    [Fact]
    public void InstallSourceMenuCanCloseAndReopenWithoutBeingDisposed() => OnSta(() =>
    {
        using var operations = Operations();
        operations.StartSession();
        var host = new Host(_ => { });
        var preferences = new PluginPreferences(Path.Combine(_root, "preferences.json"), _ => { });
        using var panel = new PluginManagerPanel(host, preferences, operations);
        using var form = new Form();
        form.Controls.Add(panel);
        panel.Dock = DockStyle.Fill;
        form.Show();
        Application.DoEvents();

        var menu = panel.SourceMenu;
        Assert.Equal(2, menu.Items.Count);
        panel.InstallButton.PerformClick();
        Application.DoEvents();
        Assert.True(menu.Visible);
        menu.Close();
        Application.DoEvents();
        Assert.False(menu.IsDisposed);

        panel.InstallButton.PerformClick();
        Application.DoEvents();
        Assert.True(menu.Visible);
        menu.Close();
        Assert.False(menu.IsDisposed);

        panel.Dispose();
        Assert.True(menu.IsDisposed);
    });

    [Fact]
    public void ManagerReviewsPackagesAndCancellationPreservesActivationRestartNotice() => OnSta(() =>
    {
        var source = SourcePackage();
        using var operations = Operations();
        operations.StartSession();
        var preferences = new PluginPreferences(Path.Combine(_root, "preferences.json"), _ => { });
        var host = new Host(_ => { });
        host.DiscoverAndLoad(InstallRoot);
        using var panel = new PluginManagerPanel(host, preferences, operations);
        using var form = new Form();
        form.Controls.Add(panel);
        panel.Dock = DockStyle.Fill;
        form.Show();
        Assert.True(panel.InstallButton.Enabled);
        Assert.False(panel.UpdateButton.Enabled);
        Assert.False(panel.RemoveButton.Enabled);
        var reviewed = 0;

        panel.ConfirmPackage = preview =>
        {
            reviewed++;
            Assert.Contains("not a security sandbox", PluginManagerPanel.PreviewText(preview));
            Assert.Contains("sample.package", PluginManagerPanel.PreviewText(preview));
            return reviewed > 1;
        };

        WaitForPackageTask(panel.RunPackageChange(source, null));
        Assert.Empty(operations.Operations);
        WaitForPackageTask(panel.RunPackageChange(source, null));
        Assert.Single(operations.Operations);
        Assert.Single(panel.PendingGrid.Rows.Cast<DataGridViewRow>());
        Assert.Contains("Restart required", panel.StatusLabel.Text);
        Assert.Equal(MessageColors.For(MessageSeverity.Warning), panel.StatusLabel.ForeColor);
        Assert.Equal(panel.StatusLabel.ForeColor, panel.PendingGrid.Rows[0].Cells[2].Style.ForeColor);
        Assert.Empty(host.Plugins);
        Assert.True(panel.CancelButton.Enabled);
        preferences.TrySetEnabled("temporarily.missing", false, out _);
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);

        try
        {
            panel.CancelButton.PerformClick();
            WaitForPackageCondition(() => panel.PendingGrid.Rows.Count == 0);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }

        Assert.Contains("Restart required", panel.StatusLabel.Text);
        preferences.TrySetEnabled("temporarily.missing", true, out _);
        panel.RefreshSnapshot();
        Assert.DoesNotContain("Restart required", panel.StatusLabel.Text);
    });

    [Fact]
    public void ManagerProtectsBundledRowsAndAllowsManagedActions() => OnSta(() =>
    {
        InstallFixture();

        PluginPackageInspection.CopyDirectory(
            SourcePackage("bundled", "gondwana.project-diagnostics"),
            Path.Combine(InstallRoot, "ProjectDiagnostics"));

        using var operations = Operations();
        operations.StartSession();
        var host = new Host(_ => { });
        host.DiscoverAndLoad(InstallRoot);

        using var panel = new PluginManagerPanel(
            host,
            new PluginPreferences(Path.Combine(_root, "preferences.json"), _ => { }),
            operations);

        using var form = new Form();
        form.Controls.Add(panel);
        form.Show();
        Select(panel, "sample.package");
        Assert.True(panel.UpdateButton.Enabled);
        Assert.True(panel.RemoveButton.Enabled);
        Select(panel, "gondwana.project-diagnostics");
        Assert.False(panel.UpdateButton.Enabled);
        Assert.False(panel.RemoveButton.Enabled);
        Assert.True(panel.EnabledChoice.Enabled);
    });

    [Fact]
    public void MainFormProcessesPackagesBeforePluginActivation() => OnSta(() =>
    {
        using var operations = Operations();
        operations.Queue(operations.Preview(SourcePackage()), true);
        using var studio = new MainForm(loadPlugins: true, packageOperations: operations) { ShowInTaskbar = false };
        studio.Show();
        WaitForPackageTask(studio.StartupTask);
        Assert.True(studio.StartupTask.GetAwaiter().GetResult());
        Application.DoEvents();
        Assert.Empty(operations.Operations);
        Assert.Single(studio.PluginHost.Plugins);
        Assert.Equal("sample.package", Assert.Single(studio.PluginHost.Discovery).Id);
        Assert.True(studio.PluginManager.InstallButton.Enabled);
    });

    [Fact]
    public void AppliedPackageWithRetainedCleanupIsAWarning()
    {
        var applied = new PluginPackageOperation { State = PluginPackageOperationState.Committed };
        var retained = applied with { Diagnostic = "Backup retained for inspection." };
        Assert.Equal(MessageSeverity.Success, PluginManagerPanel.OperationSeverity(applied));
        Assert.Equal(MessageSeverity.Warning, PluginManagerPanel.OperationSeverity(retained));
    }

    [Fact]
    public void ManagerDisplaysFailedOperationDiagnostics() => OnSta(() =>
    {
        var target = InstallFixture();

        using (var queue = Operations())
            queue.Queue(queue.PreviewRemoval("sample.package"), true);

        File.WriteAllText(Path.Combine(target, "external.txt"), "changed");
        using var operations = Operations();
        operations.StartSession();
        var host = new Host(_ => { });
        host.DiscoverAndLoad(InstallRoot);

        using var panel = new PluginManagerPanel(
            host,
            new PluginPreferences(Path.Combine(_root, "preferences.json"), _ => { }),
            operations);

        using var form = new Form();
        form.Controls.Add(panel);
        form.Show();
        Assert.Equal(PluginPackageOperationState.Failed, panel.PendingGrid.Rows[0].Cells[2].Value);
        Assert.Contains("changed or disappeared", panel.PendingGrid.Rows[0].Cells[3].Value?.ToString());
        Assert.Contains("operation failed", panel.StatusLabel.Text);
        Assert.Equal(MessageColors.For(MessageSeverity.Error), panel.StatusLabel.ForeColor);
        Assert.Equal(panel.StatusLabel.ForeColor, panel.PendingGrid.Rows[0].Cells[3].Style.ForeColor);
        Assert.True(panel.CancelButton.Enabled);
    });

    [Fact]
    public void BundledDeploymentStillPassesStaticPackageValidation()
    {
        var inspection = new PluginPackageInspection(
            [typeof(IStudioPlugin).Assembly, typeof(Extensibility.IStudioPlugin).Assembly]);

        var root = Path.Combine(AppContext.BaseDirectory, "plugins");
        Assert.Equal("gondwana.project-diagnostics", inspection.Validate(Path.Combine(root, "ProjectDiagnostics")).Id);
        Assert.Equal("gondwana.external-import", inspection.Validate(Path.Combine(root, "ExternalImport")).Id);
    }

    private static void WaitForPackageTask(Task task)
    {
        WaitForPackageCondition(() => task.IsCompleted);
        task.GetAwaiter().GetResult();
    }

    private static void WaitForPackageCondition(Func<bool> completed)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);

        while (!completed() && DateTime.UtcNow < deadline)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }

        Assert.True(completed(), "Package operation did not complete.");
    }
}
