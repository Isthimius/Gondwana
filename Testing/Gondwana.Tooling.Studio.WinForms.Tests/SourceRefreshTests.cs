using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Tilesheets.WinForms;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData("edit")]
    [InlineData("external")]
    [InlineData("cancel")]
    public void AsyncSourceRefreshRetainsRegistrationsUntilReadAndRejectsStaleCapture(string interruption) => RunSta(root =>
    {
        var first = Path.Combine(root, "first.png");
        var second = Path.Combine(root, "second.png");

        using (var bitmap = new Bitmap(8, 8))
        {
            bitmap.Save(first, System.Drawing.Imaging.ImageFormat.Png);
            bitmap.Save(second, System.Drawing.Imaging.ImageFormat.Png);
        }

        var path = Path.Combine(root, "sheet.gts");
        TilesheetDefinitionSerializer.Instance.SaveAll(
            path,
            [new() { Name = "sheet", Image = new() { FilePath = first } }]);

        using var studio = Host(root);
        var tab = studio.OpenDocument(path);
        var original = tab.Document.Sources.ToArray();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = studio.Browser.RunArchiveReadAsync(
            () =>
            {
                entered.SetResult();
                return release.Task;
            },
            CancellationToken.None);

        Assert.True(AwaitUi(CompleteDependencyTask(entered.Task)));
        using var cancellation = new CancellationTokenSource();

        try
        {
            var refresh = studio.RefreshSourceRegistrationsAsync(tab, cancellation.Token);
            Application.DoEvents();
            Assert.False(refresh.IsCompleted);

            foreach (var (location, registration) in original)
                Assert.Same(registration, tab.Document.Sources[location]);

            if (interruption == "cancel")
            {
                cancellation.Cancel();
                Assert.ThrowsAny<OperationCanceledException>(() => AwaitUi(CompleteDependencyTask(refresh)));

                foreach (var (location, registration) in original)
                    Assert.Same(registration, tab.Document.Sources[location]);
            }
            else
            {
                if (interruption == "edit")
                {
                    var editor = (TilesheetEditorControl)tab.Document.Editor;
                    editor.Document.Definition.Image.FilePath = second;
                    editor.Document.MarkChanged();
                    Application.DoEvents();
                    Assert.Contains(tab.Document.Sources.Keys, location => location.Path == second);
                    Assert.DoesNotContain(tab.Document.Sources.Keys, location => location.Path == first);
                }
                else
                {
                    var previousGeneration = tab.Document.SourceGeneration;
                    var acceptedSource = tab.Document.AcceptedSource;
                    WriteMonitored(path, "gts", "external");
                    VerifySources(studio);
                    Assert.True(tab.Document.ContentStale);
                    Assert.Equal(previousGeneration, tab.Document.SourceGeneration);
                    Assert.Equal(acceptedSource, tab.Document.AcceptedSource);
                }

                var current = tab.Document.Sources.ToArray();
                var generation = tab.Document.SourceGeneration;
                release.SetResult(0);
                Assert.True(AwaitUi(CompleteDependencyTask(refresh)));
                Assert.Equal(generation, tab.Document.SourceGeneration);

                foreach (var (location, registration) in current)
                    Assert.Same(registration, tab.Document.Sources[location]);
            }
        }
        finally
        {
            release.TrySetResult(0);
            AwaitUi(held);
        }
    });

    [Fact]
    public void AsyncSourceRefreshRetainsAcceptedTransitiveDependenciesWhenDiscoveryIsIncomplete() => RunSta(root =>
    {
        var image = Path.Combine(root, "image.png");

        using (var bitmap = new Bitmap(8, 8))
            bitmap.Save(image, System.Drawing.Imaging.ImageFormat.Png);

        var sheet = Path.Combine(root, "sheet.gts");
        TilesheetDefinitionSerializer.Instance.SaveAll(
            sheet,
            [new() { Name = "sheet", Image = new() { FilePath = image } }]);

        var path = Path.Combine(root, "animation.gani");
        AnimationDefinitionSerializer.Instance.SaveAll(
            path,
            [new() { Key = "animation", TilesheetSources = [AnimationTilesheetSourceDefinition.Loose("sheet", sheet)] }]);

        using var studio = Host(root);
        var tab = studio.OpenDocument(path);
        var accepted = tab.Document.Sources.ToDictionary(pair => pair.Key, pair => pair.Value.Accepted);
        Assert.Contains(accepted.Keys, source => source.Path == image);
        File.WriteAllText(sheet, "incomplete {");
        Assert.True(AwaitUi(CompleteDependencyTask(studio.RefreshSourceRegistrationsAsync(tab, CancellationToken.None))));

        foreach (var (location, version) in accepted)
            Assert.Equal(version, tab.Document.Sources[location].Accepted);

        Assert.False(tab.Document.Dirty());
        VerifySources(studio);
        Assert.True(tab.Document.PreviewStale);
        Assert.False(tab.Document.ContentStale);
    });

    [Fact]
    public void AsyncSourceRefreshRetriesDependenciesWhoseParentDirectoryWasMissing() => RunSta(root =>
    {
        var image = Path.Combine(root, "missing", "image.png");
        var path = Path.Combine(root, "sheet.gts");
        TilesheetDefinitionSerializer.Instance.SaveAll(
            path,
            [new() { Name = "sheet", Image = new() { FilePath = image } }]);

        using var studio = Host(root);
        var tab = studio.OpenDocument(path);
        Assert.DoesNotContain(tab.Document.Sources.Keys, source => source.Path == image);
        Directory.CreateDirectory(Path.GetDirectoryName(image)!);

        using (var bitmap = new Bitmap(8, 8))
            bitmap.Save(image, System.Drawing.Imaging.ImageFormat.Png);

        Assert.True(AwaitUi(CompleteDependencyTask(studio.RefreshSourceRegistrationsAsync(tab, CancellationToken.None))));
        var registered = Assert.Single(tab.Document.Sources, pair => pair.Key.Path == image);
        Assert.Equal(DocumentSourceRole.Dependency, registered.Value.Role);
        Assert.Equal(DocumentSourceStatus.Available, registered.Value.Accepted.Status);
        Assert.False(tab.Document.Dirty());
    });
}
