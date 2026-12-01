using System.IO.Compression;
using Gondwana.Tooling.Studio.Core.Commands;
using Gondwana.Tooling.Studio.WinForms.Panels;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed class ConsoleValueCompletionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "Gondwana-completion-" + Guid.NewGuid().ToString("N"));

    public ConsoleValueCompletionTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void OffersDirectoriesAndMatchingFilesWithQuotedNames()
    {
        Directory.CreateDirectory(Path.Combine(_root, "My Scenes"));
        File.WriteAllText(Path.Combine(_root, "My Scene.gscn"), "");
        File.WriteAllText(Path.Combine(_root, "My Texture.png"), "");
        var context = new ConsoleValueContext("scene info", "file", "file", "My",
            [".gscn", ".gaf"], new Dictionary<string, string>(), null, null, null);
        var suggestions = ConsoleValueCompletion.Complete(context, _root, CancellationToken.None).ToArray();

        Assert.Equal(2, suggestions.Length);
        var folder = Assert.Single(suggestions, suggestion => !suggestion.AppendSpace);
        Assert.Equal(ConsoleCompletion.Quote("My Scenes" + Path.DirectorySeparatorChar), folder.Insertion);
        Assert.Contains(suggestions, suggestion => suggestion.Insertion == "\"My Scene.gscn\"");
    }

    [Fact]
    public void FiltersArchiveEntryNamesByCatalogAssetTypeWithoutReadingPayload()
    {
        var path = Path.Combine(_root, "game.gaf");

        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            zip.CreateEntry("SceneDefinition_world one");
            zip.CreateEntry("SpriteDefinition_world one");
            zip.CreateEntry("SceneDefinition_other");
        }

        var context = new ConsoleValueContext("scene info", "--entry", "packed-entry", "world",
            [], new Dictionary<string, string> { ["file"] = "game.gaf" }, "file", "SceneDefinition", null);
        var suggestion = Assert.Single(ConsoleValueCompletion.Complete(context, _root, CancellationToken.None));
        Assert.Equal("SceneDefinition", suggestion.Description);
        Assert.Equal("\"world one\"", suggestion.Insertion);
    }
}
