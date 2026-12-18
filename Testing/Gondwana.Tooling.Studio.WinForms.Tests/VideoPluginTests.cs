using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Editing;
using Gondwana.Tooling.Studio.Core.Extensibility;
using Gondwana.Tooling.Studio.Plugin.Video;
using Gondwana.Video.GVID;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Fact]
    public void UndoFirstVideoDefinitionRestoresAnEmptyTree() => RunSta(_ =>
    {
        var model = new VideoDefinitionDocument();
        using var history = new EditHistory();
        using var browser = new ClipBrowser(model, history);
        browser.CreateControl();
        browser.AddDefinition();
        Assert.Single(model.Definitions);
        history.Undo();
        Assert.Empty(model.Definitions);
        Assert.Null(browser.Selection);
        Assert.False(history.IsDirty);
        history.Redo();
        Assert.Same(Assert.Single(model.Definitions), browser.Selection);
    });

    [Fact]
    public void StandaloneVideoDoesNotStealNativeUndoOrRedoAccelerators() => RunSta(_ =>
    {
        using var window = new VideoWindow(null);
        var edit = Assert.IsType<ToolStripMenuItem>(window.MainMenuStrip!.Items[1]);
        var undo = Assert.IsType<ToolStripMenuItem>(edit.DropDownItems[0]);
        var redo = Assert.IsType<ToolStripMenuItem>(edit.DropDownItems[1]);
        Assert.Equal(Keys.None, undo.ShortcutKeys);
        Assert.Equal(Keys.None, redo.ShortcutKeys);
        Assert.False(undo.Enabled);
        Assert.False(redo.Enabled);
    });

    [Fact]
    public void VideoEditorSavesAndProtectsTheAcceptedFile() => RunSta(directory =>
    {
        Assert.True(PluginPackageOperations.IsBundled("gondwana.video"));
        Assert.True(PluginPackageOperations.IsBundled(null, Path.Combine(directory, "Video")));
        var registration = Assert.Single(new VideoPlugin().GetEditors());
        Assert.Equal("gvid", registration.Extension);
        using var doc = registration.Open(directory, null);
        Assert.True(doc.Dirty());
        var path = Path.Combine(directory, "video.gvid");
        doc.Save(path, false);
        Assert.False(doc.Dirty());
        Assert.Equal("video", VideoDefinitionSerializer.Instance.Load(path).Key);
        File.WriteAllText(path, "changed elsewhere");
        Assert.Throws<DocumentSourceConflictException>(() => doc.Save(path, false));
        Assert.Equal("changed elsewhere", File.ReadAllText(path));
    });

    [Fact]
    public void VideoEditorTracksLocalSourcesAndPreservesTargetsOnSaveAs() => RunSta(directory =>
    {
        var path = Path.Combine(directory, "intro.gvid");
        var copy = Path.Combine(Directory.CreateDirectory(Path.Combine(directory, "copies")).FullName, "intro.gvid");
        var serializer = VideoDefinitionSerializer.Instance;
        var clip = new VideoResourceDefinition { Key = "title", FilePath = "intro.mp4" };
        serializer.SaveDocument(path, new()
        {
            Definitions = [new() { Key = "menu", Resources = [clip] }, new() { Key = "end" }]
        });
        using var doc = new VideoPlugin().GetEditors().Single().Open(directory, path);
        Assert.True(doc.ActivateMember!("end"));
        Assert.Equal("end", doc.CurrentMember!());
        var source = Assert.Single(doc.PreviewSources);
        Assert.Equal(Path.Combine(directory, "intro.mp4"), source.Path);
        doc.Save(copy, false);
        var saved = serializer.LoadDocument(copy);
        Assert.Equal(source.Path, saved.Definitions[0].Resources[0].ResolveLocation(saved.BaseDirectory!)!.Path);
    });
}
