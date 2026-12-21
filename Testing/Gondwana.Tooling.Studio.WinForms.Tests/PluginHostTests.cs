using Host = Gondwana.Tooling.Studio.WinForms.Extensibility.StudioPluginHost;
using WinPlugin = Gondwana.Tooling.Studio.WinForms.Extensibility.IStudioPlugin;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

/// <summary>
/// Contains regression tests for plugin host.
/// </summary>
public sealed class PluginHostTests
{
    /// <summary>
    /// Verifies discovery shares both contracts and isolates lifecycle failures.
    /// </summary>
    /// <param name="failOnClose">The fail on close value for this test case.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DiscoverySharesBothContractsAndIsolatesLifecycleFailures(bool failOnClose)
    {
        var directory = CompositionTests.CopyDocumentPlugin();
        var corrupt = Directory.CreateDirectory(Path.Combine(directory, "corrupt")).FullName;
        File.WriteAllText(Path.Combine(corrupt, "corrupt.dll"), "not a managed assembly");
        PluginPackageTests.Manifest(corrupt, "fixture.corrupt", "corrupt.dll");
        var messages = new List<string>();
        var host = new Host(messages.Add);
        host.DiscoverAndLoad(directory);
        var plugin = Assert.Single(host.Plugins);
        Assert.IsAssignableFrom<WinPlugin>(plugin);

        Assert.NotSame(
            System.Runtime.Loader.AssemblyLoadContext.Default,
            System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(plugin.GetType().Assembly));

        Assert.Equal("Contract fixture", plugin.Name);
        host.NotifyProjectOpened(directory);
        Assert.Equal(directory, plugin.GetType().GetProperty("ProjectPath")!.GetValue(plugin));
        host.NotifyProjectClosed();
        Assert.Null(plugin.GetType().GetProperty("ProjectPath")!.GetValue(plugin));
        host.NotifyProjectOpened("throw-contribution");
        Assert.Empty(host.GetPluginPanels());
        Assert.Empty(host.GetPluginMenuItems());
        Assert.Contains(messages, message => message.Contains("CreatePanel threw"));
        Assert.Contains(messages, message => message.Contains("CreateMenuItem threw"));
        host.NotifyProjectOpened(failOnClose ? "throw-on-close" : "throw");

        if (failOnClose)
            host.NotifyProjectClosed();

        Assert.Empty(host.Plugins);
        Assert.Contains(messages, message => message.Contains("Disabled 'Contract fixture'"));
        Assert.Contains(messages, message => message.Contains("Failed loading corrupt.dll"));

        Assert.Contains(
            messages,
            message => message.Contains("Failed to instantiate") &&
                       message.Contains(nameof(ThrowingConstructorPlugin)));
    }

    /// <summary>
    /// Verifies absent plugins are optional.
    /// </summary>
    [Fact]
    public void AbsentPluginsAreOptional()
    {
        var host = new Host(_ => { });
        host.DiscoverAndLoad(Path.Combine(AppContext.BaseDirectory, "plugin-fixtures", Guid.NewGuid().ToString("N")));
        host.NotifyProjectOpened("project");
        host.NotifyProjectClosed();
        Assert.Empty(host.Plugins);
    }
}
