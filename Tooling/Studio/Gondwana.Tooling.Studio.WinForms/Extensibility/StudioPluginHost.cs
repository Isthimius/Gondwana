using CoreHost = Gondwana.Tooling.Studio.Core.Extensibility.StudioPluginHost;

namespace Gondwana.Tooling.Studio.WinForms.Extensibility;

/// <summary>
/// WinForms studio plugin host. Extends the framework-neutral <see cref="CoreHost"/>
/// by adding methods that retrieve WinForms UI contributions from loaded plugins.
/// </summary>
public sealed class StudioPluginHost : CoreHost
{
    /// <summary>Creates a host that shares both Core and WinForms plugin contracts with discovered assemblies.</summary>
    /// <param name="log">Callback receiving discovery, lifecycle, and UI-contribution diagnostics.</param>
    public StudioPluginHost(Action<string> log) : this(log, _ => true)
    {
    }

    /// <summary>Creates a WinForms host applying startup preferences before plugin construction.</summary>
    public StudioPluginHost(Action<string> log, Func<string, bool> isEnabled)
        : base(log, isEnabled, typeof(IStudioPlugin).Assembly)
    {
    }

    internal void RegisterEditors(Documents.StudioEditorRegistry registry)
    {
        foreach (var plugin in GetPluginsAs<IStudioDocumentPlugin>())
        {
            try
            {
                // A deferred contribution can throw after yielding its first item.
                // Materialize it before reserving any extensions for this plugin.
                foreach (var editor in plugin.GetEditors().ToArray())
                {
                    try
                    {
                        registry.Register(editor, () => GetPluginsAs<IStudioDocumentPlugin>().Any(p => ReferenceEquals(p, plugin)));
                    }
                    catch (ArgumentException error)
                    {
                        Log($"[Plugin] Editor registration rejected for '{plugin.GetType().Name}': {error.Message}");
                    }
                }
            }
            catch (Exception error)
            {
                Log($"[Plugin] GetEditors threw for '{plugin.GetType().Name}': {error.Message}");
            }
        }
    }

    /// <summary>Calls each enabled WinForms plugin to obtain its panel, logging and skipping failed or null contributions.</summary>
    /// <returns>The contributed controls paired with their plugin display names, for the caller to host and dispose.</returns>
    /// <remarks>Call on the UI thread. Contributions are requested on each call; a contribution failure does not disable the plugin.</remarks>
    public IEnumerable<(string pluginName, Control panel)> GetPluginPanels()
        => GetPersistentPluginPanels().Select(entry => (entry.Name, entry.Panel));

    internal IEnumerable<(IStudioPlugin Owner, string Id, string Name, Control Panel)> GetPersistentPluginPanels()
    {
        var result = new List<(IStudioPlugin Owner, string Id, string Name, Control Panel)>();

        foreach (var plugin in GetPluginsAs<IStudioPlugin>())
        {
            try
            {
                var name = plugin.Name;
                var panel = plugin.CreatePanel();

                if (panel is not { IsDisposed: false, Parent: null } || result.Any(entry => ReferenceEquals(entry.Panel, panel)))
                    continue;

                if (panel is Form { TopLevel: true } form)
                {
                    Log($"[Plugin] Rejected top-level form from '{plugin.GetType().FullName}'. A dock pane requires a child control.");

                    // Existing windows can belong to another owner. Only retire a fresh, unowned return.
                    if (form.Owner is null && !form.Visible)
                        form.Dispose();

                    continue;
                }

                result.Add(
                    (plugin, $"plugin.{plugin.GetType().Assembly.GetName().Name}.{plugin.GetType().FullName}.{name}",
                        name, panel));
            }
            catch (Exception ex)
            {
                Log($"[Plugin] CreatePanel threw for '{plugin.GetType().FullName}': {ex.Message}");
            }
        }

        return result;
    }

    /// <summary>Calls each enabled WinForms plugin to obtain its menu item, logging and skipping failed or null contributions.</summary>
    /// <returns>The contributed menu items for the caller to insert and dispose.</returns>
    /// <remarks>Call on the UI thread. Contributions are requested on each call; a contribution failure does not disable the plugin.</remarks>
    public IEnumerable<ToolStripMenuItem> GetPluginMenuItems() =>
        GetOwnedMenuItems().Select(entry => entry.Item);

    internal IEnumerable<(IStudioPlugin Owner, ToolStripMenuItem Item)> GetOwnedMenuItems()
    {
        var result = new List<(IStudioPlugin Owner, ToolStripMenuItem Item)>();

        foreach (var plugin in GetPluginsAs<IStudioPlugin>())
        {
            try
            {
                var item = plugin.CreateMenuItem();

                if (item is { IsDisposed: false, Owner: null } && !result.Any(existing => ReferenceEquals(existing.Item, item)))
                    result.Add((plugin, item));
            }
            catch (Exception ex)
            {
                Log($"[Plugin] CreateMenuItem threw for '{plugin.GetType().FullName}': {ex.Message}");
            }
        }

        return result;
    }
}
