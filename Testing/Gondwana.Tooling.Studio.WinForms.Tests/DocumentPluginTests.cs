using Gondwana.Tooling.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms;
using Gondwana.Tooling.Studio.WinForms.Documents;
using Gondwana.Tooling.Studio.WinForms.Extensibility;
using WeifenLuo.WinFormsUI.Docking;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

// Loaded by the real plugin discovery path. The test-only format contains one editable text value.
public sealed partial class ContractFixturePlugin : IStudioDocumentPlugin
{
    public IEnumerable<StudioEditorRegistration> GetEditors()
    {
        yield return new("gani", "Must not replace a built-in", OpenVideo);
        yield return new("gvid", "Video / GVID", OpenVideo);
    }

    private static StudioDocument OpenVideo(string directory, string? path)
    {
        var workspace = new EditorDockWorkspace("test.gvid");
        var value = new TextBox { Dock = DockStyle.Fill, Text = path is null ? "" : File.ReadAllText(path) };
        var pane = workspace.AddPane("video", "Video", value);
        workspace.Place(pane, () => pane.Show(workspace.DockPanel, DockState.Document));
        workspace.InitializeLayout();
        var history = new EditHistory(initiallySaved: path is not null);
        string title = value.Text;

        var document = new StudioDocument
        {
            Editor = workspace,
            Path = () => path,
            History = history,
            Release = history.Dispose,
            Dirty = () => history.IsDirty,
            CommitEdits = () => true,
            Validate = () => [],
            Save = (destination, _) =>
            {
                File.WriteAllText(destination, title);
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
}

public sealed partial class CompositionTests
{
    [Fact]
    public void DocumentPluginUsesTheNormalTabSavePaneAndSessionLifecycle() => RunSta(directory =>
    {
        var pluginDirectory = Path.Combine(AppContext.BaseDirectory, "plugin-fixtures", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pluginDirectory);
        string assembly = typeof(ContractFixturePlugin).Assembly.Location;
        File.Copy(assembly, Path.Combine(pluginDirectory, Path.GetFileName(assembly)));
        var path = Path.Combine(directory, "sample.gvid");

        MainForm OpenStudio()
        {
            var host = new MainForm(loadPlugins: true, pluginDirectory: pluginDirectory)
            {
                Opacity = 0,
                ShowInTaskbar = false,
                AskSave = _ => DialogResult.No,
                ReportError = error => throw new InvalidOperationException("Unexpected plugin error", error)
            };
            host.SetWorkingDirectory(directory);
            host.Show();
            Assert.True(AwaitUi(host.StartupTask));
            return host;
        }

        Control original;
        EditHistory history;

        using (var studio = OpenStudio())
        {
            Assert.Equal("gvid", studio.Browser.ResolveFormat(path));
            var tab = studio.NewDocument("gvid");
            original = tab.Document.Editor;
            history = Assert.IsType<EditHistory>(tab.Document.History);
            var workspace = Assert.IsType<EditorDockWorkspace>(original);
            var pane = Assert.Single(workspace.DockPanel.Contents.OfType<DockContent>());
            var field = Assert.Single(pane.Controls.OfType<TextBox>());
            field.Text = "clip";
            Assert.True(tab.Document.Dirty());
            Assert.True(AwaitUi(studio.SaveDocument(tab, destination: path)));
            Assert.Same(tab, studio.OpenDocument(path));
            pane.Hide();
            Assert.True(tab.Document.ShowPane("Video"));
            Assert.True(tab.Document.IsPaneVisible("Video"));
            field.Text = "edited";
            Assert.EndsWith(" *", tab.Text);
            history.Undo();
            Assert.Equal("clip", field.Text);
            Assert.False(tab.Document.Dirty());
            history.Redo();
            Assert.Equal("edited", field.Text);
            Assert.True(tab.Document.Dirty());
            Assert.True(AwaitUi(studio.SaveAllDocuments()));
            Assert.Equal("edited", File.ReadAllText(path));
            Assert.False(tab.Document.Dirty());
            studio.Close();
        }

        Assert.True(original.IsDisposed);
        Assert.False(history.CanUndo);
        using var reopened = OpenStudio();
        var restored = Assert.Single(reopened.Documents);
        Assert.Same(restored, reopened.OpenDocument(path));
        Assert.NotSame(original, restored.Document.Editor);
        Assert.True(restored.Document.ShowPane("Video"));
        Assert.False(restored.Document.Dirty());
        restored.Close();
        Assert.True(restored.Document.Editor.IsDisposed);
        reopened.Close();
    });
}
