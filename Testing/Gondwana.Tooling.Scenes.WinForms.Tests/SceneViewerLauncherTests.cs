using Gondwana.Assets;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Scenes.Editing;

namespace Gondwana.Tooling.Studio.Scenes.WinForms.Tests;

/// <summary>
/// Contains regression tests for scene viewer launcher.
/// </summary>
public sealed class SceneViewerLauncherTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "ViewerLaunchTests",
        Guid.NewGuid().ToString("N"));

    /// <summary>Passes physical document and logical member as separate argument tokens.</summary>
    [Fact]
    public void LaunchArgumentsIncludeSceneIdentity()
    {
        var path = Path.Combine(_directory, "shared scenes.gscn");
        var start = SceneViewerLauncher.CreateStartInfo("viewer.exe", path, "dungeon one");
        Assert.Equal(new[] { "--scene", path, "--scene-id", "dungeon one" }, start.ArgumentList);
    }

    /// <summary>Temporary launches retain the selected logical member and original discovery root.</summary>
    [Fact]
    public void TemporaryLaunchArgumentsPreserveContentRoot()
    {
        var path = Path.Combine(_directory, "snapshot.gscn");

        var start = SceneViewerLauncher.CreateStartInfo(
            "viewer.exe",
            path,
            "island",
            _directory,
            temporaryScene: true);

        Assert.Equal(
            new[] { "--scene", path, "--scene-id", "island", "--content-root", _directory, "--temporary-scene" },
            start.ArgumentList);
    }

    /// <summary>Snapshotting a packed scene keeps multi-member identities and rebase references without changing document state.</summary>
    [Fact]
    public void PackedSceneSnapshotDoesNotAdoptOrSaveOriginal()
    {
        var scenePath = Path.Combine(_directory, "world.gscn");

        SceneDefinitionSerializer.Instance.SaveAll(
            scenePath,
            [
                new SceneDefinition { ID = "other" },
                new SceneDefinition
                {
                    ID = "island",
                    TilesheetSources =
                        [SceneTilesheetSourceDefinition.Packed("terrain", "assets.gaf", "sheets/terrain.gts")]
                }
            ]);

        var archivePath = Path.Combine(_directory, "world.gaf");

        using var archive = AssetsFile.LoadOrCreate(
            archivePath,
            null,
            false,
            register: false);

        archive.Add(AssetTypes.SceneDefinition, scenePath, "scenes/world.gscn");
        archive.Save();
        var originalBytes = File.ReadAllBytes(archivePath);
        var document = SceneDocument.Open(archive, "scenes/world.gscn");
        document.SelectDefinition(document.Definitions[1]);
        document.RenameDefinition("island-edited");
        var snapshot = SceneViewerLauncher.CreateTemporaryScene(document);
        var secondSnapshot = SceneViewerLauncher.CreateTemporaryScene(document);

        try
        {
            Assert.NotEqual(snapshot, secondSnapshot);
            Assert.True(File.Exists(secondSnapshot));
            Assert.EndsWith(".gscn", snapshot);
            Assert.Contains(Path.Combine("Gondwana", "SceneViewer"), snapshot);
            var saved = SceneDefinitionSerializer.Instance.LoadAll(snapshot);
            Assert.Equal(new[] { "other", "island-edited" }, saved.Select(scene => scene.ID));
            var reference = Assert.Single(saved[1].TilesheetSources);

            Assert.Equal(
                Path.Combine(_directory, "assets.gaf"),
                Path.GetFullPath(reference.AssetsFilePath!, Path.GetDirectoryName(snapshot)!));

            Assert.True(document.IsDirty);
            Assert.Null(document.FilePath);
            Assert.Equal(archivePath, document.PackedLocation!.Path);
            Assert.Equal(originalBytes, File.ReadAllBytes(archivePath));
        }
        finally
        {
            File.Delete(snapshot);
            File.Delete(secondSnapshot);
        }
    }

    /// <summary>
    /// Initializes a new instance of the <c>SceneViewerLauncherTests</c> class.
    /// </summary>
    public SceneViewerLauncherTests() => Directory.CreateDirectory(_directory);

    /// <summary>
    /// Verifies clean saved document launches without save prompt.
    /// </summary>
    [Fact]
    public void CleanSavedDocumentLaunchesWithoutSavePrompt()
    {
        var document = SceneDocument.Create(_directory);
        document.Save(Path.Combine(_directory, "saved scene.gscn"));
        string? launched = null;

        Assert.True(
            SceneViewerLauncher.ViewSavedScene(
                document,
                () => throw new InvalidOperationException(),
                () => throw new InvalidOperationException(),
                path => launched = path));

        Assert.Equal(document.FilePath, launched);
    }

    /// <summary>
    /// Verifies dirty document launches only after successful save.
    /// </summary>
    /// <param name="confirm">The confirm value for this test case.</param>
    /// <param name="save">The save value for this test case.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void DirtyDocumentLaunchesOnlyAfterSuccessfulSave(bool confirm, bool save)
    {
        var document = SceneDocument.Create(_directory);
        document.Save(Path.Combine(_directory, "saved.gscn"));
        document.MarkChanged();
        bool launched = false;

        bool result = SceneViewerLauncher.ViewSavedScene(
            document,
            () => confirm,
            () =>
            {
                if (save)
                    document.Save(document.FilePath!);

                return save;
            },
            _ => launched = true);

        Assert.Equal(confirm && save, result);
        Assert.Equal(confirm && save, launched);
    }

    /// <summary>
    /// Verifies new document requires actual saved path.
    /// </summary>
    [Fact]
    public void NewDocumentRequiresActualSavedPath()
    {
        var document = SceneDocument.Create(_directory);

        Assert.False(
            SceneViewerLauncher.ViewSavedScene(
                document,
                () => true,
                () => true,
                _ => throw new InvalidOperationException()));

        Assert.True(
            SceneViewerLauncher.ViewSavedScene(
                document,
                () => true,
                () =>
                {
                    document.Save(Path.Combine(_directory, "new.gscn"));
                    return true;
                },
                _ => { }));
    }

    /// <summary>
    /// Verifies arguments preserve spaces without shell quoting.
    /// </summary>
    [Fact]
    public void ArgumentsPreserveSpacesWithoutShellQuoting()
    {
        string scene = Path.Combine(_directory, "a scene & name.gscn");
        var start = SceneViewerLauncher.CreateStartInfo("viewer.exe", scene);
        Assert.False(start.UseShellExecute);
        Assert.Equal(new[] { "--scene", scene }, start.ArgumentList);
        Assert.Equal(string.Empty, start.Arguments);
    }

    /// <summary>
    /// Verifies resolves matching repository build and published subfolder.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolvesMatchingRepositoryBuildAndPublishedSubfolder(bool relocated)
    {
        string toolingDirectory = Path.Combine(_directory, "Tooling");

        if (relocated)
            toolingDirectory = Path.Combine(toolingDirectory, "Studio");

        string editor = Path.Combine(
            toolingDirectory,
            "Gondwana.Tooling.Studio.Scenes.WinForms",
            "bin",
            "Release",
            "net10.0-windows");

        Directory.CreateDirectory(editor);

        string viewer = Path.Combine(
            toolingDirectory,
            SceneViewerLauncher.Component,
            "bin",
            "Release",
            "net10.0-windows",
            SceneViewerLauncher.Component + ".exe");

        CreateViewer(viewer);
        Assert.Equal(viewer, SceneViewerLauncher.Locate(editor));
        string published = Path.Combine(editor, "SceneViewer", SceneViewerLauncher.Component + ".exe");
        CreateViewer(published);
        Assert.Equal(published, SceneViewerLauncher.Locate(editor));
    }

    /// <summary>Published Studio and the Scene editor discover the shared sibling viewer.</summary>
    [Fact]
    public void ResolvesSharedViewerBesidePublishedStudioAndScenes()
    {
        string tooling = Path.Combine(_directory, "release", "Tooling");
        string viewer = Path.Combine(tooling, SceneViewerLauncher.Component, SceneViewerLauncher.Component + ".exe");
        CreateViewer(viewer);

        foreach (string host in new[] { "Gondwana.Tooling.Studio.WinForms", "Gondwana.Tooling.Studio.Scenes.WinForms" })
        {
            string hostDirectory = Path.Combine(tooling, host);
            Directory.CreateDirectory(hostDirectory);
            string incomplete = Path.Combine(hostDirectory, SceneViewerLauncher.Component + ".exe");
            CreateViewer(incomplete);
            File.Delete(Path.ChangeExtension(incomplete, ".dll"));
            Assert.Equal(viewer, SceneViewerLauncher.Locate(hostDirectory));
        }
    }

    /// <summary>Copied apphosts must not hide the complete viewer or select a different build configuration.</summary>
    [Theory]
    [InlineData("Gondwana.Tooling.Studio.WinForms", "")]
    [InlineData("Gondwana.Tooling.Studio.WinForms", "win-x64")]
    [InlineData("Gondwana.Tooling.Studio.Scenes.WinForms", "")]
    [InlineData("Gondwana.Tooling.Studio.Scenes.WinForms", "win-x64")]
    public void IncompleteApphostDoesNotShadowMatchingRepositoryViewer(string host, string runtime)
    {
        string tooling = Path.Combine(_directory, "Tooling", "Studio");
        string suffix = Path.Combine(
            "bin",
            "Debug",
            "net10.0-windows",
            runtime);
        string editor = Path.Combine(tooling, host, suffix);
        string incomplete = Path.Combine(editor, SceneViewerLauncher.Component + ".exe");
        CreateViewer(incomplete);
        File.Delete(Path.ChangeExtension(incomplete, ".dll"));
        string viewer = Path.Combine(
            tooling,
            SceneViewerLauncher.Component,
            suffix,
            SceneViewerLauncher.Component + ".exe");
        CreateViewer(viewer);
        Assert.Equal(viewer, SceneViewerLauncher.Locate(editor));
        File.Delete(Path.ChangeExtension(viewer, ".dll"));
        CreateViewer(Path.Combine(
            tooling,
            SceneViewerLauncher.Component,
            "bin",
            "Release",
            "net10.0-windows",
            runtime,
            SceneViewerLauncher.Component + ".exe"));
        Assert.Throws<FileNotFoundException>(() => SceneViewerLauncher.Locate(editor));
    }

    /// <summary>Every executable host artifact is needed before a candidate can be launched.</summary>
    [Theory]
    [InlineData(".exe")]
    [InlineData(".dll")]
    [InlineData(".deps.json")]
    [InlineData(".runtimeconfig.json")]
    public void IncompleteInstallationReportsAnActionableError(string missing)
    {
        string viewer = Path.Combine(_directory, SceneViewerLauncher.Component + ".exe");
        CreateViewer(viewer);
        File.Delete(Path.ChangeExtension(viewer, missing));
        var error = Assert.Throws<FileNotFoundException>(() => SceneViewerLauncher.Locate(_directory));
        Assert.Contains("complete", error.Message);
        Assert.Contains("same configuration", error.Message);
    }

    private static void CreateViewer(string executable)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(executable)!);

        foreach (string extension in new[] { ".exe", ".dll", ".deps.json", ".runtimeconfig.json" })
            File.WriteAllText(Path.ChangeExtension(executable, extension), "");
    }

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_directory, true);
}
