using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Editing;
using Gondwana.Tooling.Studio.Core.Extensibility;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.WinForms.Documents;
using Gondwana.Tooling.Studio.WinForms.Extensibility;
using WeifenLuo.WinFormsUI.Docking;

using CorePlugin = Gondwana.Tooling.Studio.Core.Extensibility.IStudioPlugin;
using WinPlugin = Gondwana.Tooling.Studio.WinForms.Extensibility.IStudioPlugin;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

// Loaded by the real plugin discovery path. The test-only format contains one editable text value.
public sealed class ContractFixturePlugin : WinPlugin, IStudioDocumentPlugin, IStudioPluginHostServicesAware, IDisposable
{
    private IStudioPluginHostServices? _services;
    public Func<string, string?, StudioDocument> VideoFactory { get; set; } = OpenVideo;
    public Action<IStudioPluginHostServices>? OnRelease { get; set; }

    public void AttachHostServices(IStudioPluginHostServices services) => _services = services;

    public void Dispose()
    {
        if (_services is not null)
            OnRelease?.Invoke(_services);

        _services = null;
    }

    public IEnumerable<StudioEditorRegistration> GetEditors()
    {
        if (_services is null)
            throw new InvalidOperationException("Editor requires host services.");

        yield return new("gani", "Must not replace a built-in", OpenVideo);
        yield return new("gvid", "Video / GVID", (directory, path) => VideoFactory(directory, path))
        {
            DirectoryCategory = new("Videos (.gvid)", "Video", AssetTypes.VideoDefinition)
        };
        yield return new("story", "Story", OpenVideo)
        {
            DirectoryCategory = new("Stories (.story)", "Story")
        };
    }

    private static StudioDocument OpenVideo(string directory, string? path) => CreateVideo(path);

    public static StudioDocument CreateVideo(string? path, Action<string>? beforeInstall = null)
    {
        var location = path is null ? null : new AssetLocation(AssetTypes.VideoDefinition, path);
        var accepted = location is null ? null : DocumentSourceVersion.Read(location);
        string title = path is null ? "" : File.ReadAllText(path);

        if (location is not null)
            DocumentSourceSave.Verify(location, accepted!);

        var workspace = new EditorDockWorkspace("test.gvid");
        var value = new TextBox { Dock = DockStyle.Fill, Text = title };
        var pane = workspace.AddPane("video", "Video", value);
        workspace.Place(pane, () => pane.Show(workspace.DockPanel, DockState.Document));
        workspace.InitializeLayout();
        var history = new EditHistory(initiallySaved: path is not null);

        var document = new StudioDocument
        {
            Editor = workspace,
            Path = () => path,
            SourceVersion = () => accepted,
            History = history,
            Release = history.Dispose,
            Dirty = () => history.IsDirty,
            CommitEdits = () => true,
            Validate = () => [],
            Save = (destination, _) =>
            {
                var target = new AssetLocation(AssetTypes.VideoDefinition, destination);
                var expected = string.Equals(destination, path, StringComparison.OrdinalIgnoreCase)
                    ? accepted!
                    : DocumentSourceVersion.Read(target);

                accepted = DocumentSourceSave.Save(target, expected, check =>
                {
                    string staged = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";

                    try
                    {
                        File.WriteAllText(staged, title);
                        beforeInstall?.Invoke(destination);
                        check(staged);

                        if (expected.Status == DocumentSourceStatus.Available)
                            File.Replace(staged, destination, null);
                        else
                            File.Move(staged, destination);
                    }
                    finally
                    {
                        File.Delete(staged);
                    }
                });

                path = destination;
                history.MarkSaved();
            },
            PaneNames = workspace.PaneTitles,
            ShowPane = workspace.ShowPane,
            IsPaneVisible = workspace.IsPaneVisible,
            ShowAllPanes = workspace.ShowAllPanes,
            ResetLayout = workspace.ResetLayout
        };

        value.TextChanged += (_, _) => history.Set("Edit title", () => title, text => title = text, value.Text);
        history.Changed += (_, _) =>
        {
            if (value.Text != title)
                value.Text = title;

            document.NotifyChanged();
        };

        return document;
    }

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
