using CorePlugin = Gondwana.Tooling.Studio.Core.Extensibility.IStudioPlugin;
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
        // Keep mapped DLLs in build output; Windows releases them when the test process exits.
        var directory = Path.Combine(AppContext.BaseDirectory, "plugin-fixtures", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        foreach (var assembly in new[] { GetType().Assembly, typeof(CorePlugin).Assembly, typeof(WinPlugin).Assembly })
            File.Copy(assembly.Location, Path.Combine(directory, Path.GetFileName(assembly.Location)));

        var dependencies = Path.ChangeExtension(GetType().Assembly.Location, ".deps.json");
        File.Copy(dependencies, Path.Combine(directory, Path.GetFileName(dependencies)));
        File.WriteAllText(Path.Combine(directory, "corrupt.dll"), "not a managed assembly");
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

/// <summary>
/// Represents contract fixture plugin.
/// </summary>
public sealed partial class ContractFixturePlugin : WinPlugin
{
    // Each host loads a distinct copy. Keep failure injection local to that copy.
    private readonly string? _failure = ReadFailure();

    private static string? ReadFailure()
    {
        var path = Path.ChangeExtension(typeof(ContractFixturePlugin).Assembly.Location, ".failure");
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    public Control? ReturnedPanel { get; set; }
    public ToolStripMenuItem? ReturnedItem { get; private set; }

    /// <summary>
    /// Gets the name.
    /// </summary>
    public string Name => "Contract fixture";

    /// <summary>
    /// Gets the project path.
    /// </summary>
    public string? ProjectPath { get; private set; }

    /// <summary>
    /// Updates the plugin for the newly opened project.
    /// </summary>
    /// <param name="projectPath">The project path value for this test case.</param>
    public void OnProjectOpened(string projectPath)
    {
        if (projectPath == "throw")
            throw new InvalidOperationException("Expected fixture failure");

        ProjectPath = projectPath;
    }

    /// <summary>
    /// Clears plugin state associated with the closed project.
    /// </summary>
    public void OnProjectClosed()
    {
        if (ProjectPath == "throw-on-close")
            throw new InvalidOperationException("Expected close failure");

        ProjectPath = null;
    }

    /// <summary>
    /// Creates the plugin's dockable user interface.
    /// </summary>
    /// <returns>The resulting control, or <see langword="null"/> when unavailable.</returns>
    public Control? CreatePanel()
    {
        if (ProjectPath == "throw-contribution")
            throw new InvalidOperationException("Expected panel failure");

        if (_failure is null)
            return ReturnedPanel;

        if (_failure == "global")
            ReturnedPanel = new Panel();
        else if (_failure == "top-level")
            ReturnedPanel = new Form();
        else
        {
            var panel = new Panel();
            panel.ParentChanged += (_, _) =>
            {
                if (panel.Parent is not null)
                    throw new InvalidOperationException("Cannot attach this panel");
            };

            ReturnedPanel = panel;
        }

        return ReturnedPanel;
    }

    /// <summary>
    /// Creates the menu item that opens the plugin panel.
    /// </summary>
    /// <returns>The resulting tool strip menu item, or <see langword="null"/> when unavailable.</returns>
    public ToolStripMenuItem? CreateMenuItem()
    {
        if (ProjectPath == "throw-contribution")
            throw new InvalidOperationException("Expected menu failure");

        if (_failure is null)
            return null;

        if (_failure == "global")
            return ReturnedItem = new ToolStripMenuItem("Fixture command");

        var item = new ToolStripMenuItem("Rejected");
        item.OwnerChanged += (_, _) =>
        {
            if (item.Owner is not null)
                throw new InvalidOperationException("Cannot attach this item");
        };

        ReturnedItem = item;
        return item;
    }
}

/// <summary>
/// Represents throwing constructor plugin.
/// </summary>
public sealed class ThrowingConstructorPlugin : CorePlugin
{
    /// <summary>
    /// Initializes a new instance of the <c>ThrowingConstructorPlugin</c> class.
    /// </summary>
    public ThrowingConstructorPlugin() => throw new InvalidOperationException("Expected constructor failure");

    /// <summary>
    /// Gets the name.
    /// </summary>
    public string Name => "Constructor fixture";

    /// <summary>
    /// Updates the plugin for the newly opened project.
    /// </summary>
    /// <param name="projectPath">The project path value for this test case.</param>
    public void OnProjectOpened(string projectPath) { }

    /// <summary>
    /// Clears plugin state associated with the closed project.
    /// </summary>
    public void OnProjectClosed() { }
}
