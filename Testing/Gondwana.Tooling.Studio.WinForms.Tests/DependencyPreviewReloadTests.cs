using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Audio.Editing;
using Gondwana.Tooling.Studio.Shared.WinForms.Preview;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Fact]
    public void ReloadChecksChangedPackedImagesEvenWhenTheirOnlyCycleIsNotSelected() => RunSta(root =>
    {
        string path = CreatePreviewArchive(root, "artwork.gaf", Color.Red);
        using var studio = Host(root);
        var tab = studio.OpenDocument(Path.Combine(root, "water.gani"));
        Assert.Equal("unrelated", tab.Document.SelectedMember);
        var image = Assert.Single(tab.Document.Sources, pair =>
            pair.Key.AssetType == AssetTypes.Image && pair.Key.AssetEntryName == "images/atlas.png");
        var accepted = image.Value.Accepted;
        ReplaceImage([1, 2, 3]);
        VerifySources(studio);
        studio.ReloadPreviews(tab);
        Assert.True(tab.Document.PreviewStale);
        Assert.Equal(accepted, tab.Document.Sources[image.Key].Accepted);
        var blue = Path.Combine(root, "blue.png");
        WritePreviewImage(blue, Color.Blue);
        ReplaceImage(File.ReadAllBytes(blue));
        studio.ReloadPreviews(tab);
        Assert.False(tab.Document.PreviewStale);
        Assert.Equal(DocumentSourceVersion.Read(image.Key), tab.Document.Sources[image.Key].Accepted);
        Assert.True(tab.Document.SelectMember("water.flow"));
        AssertSourceImages(Private(tab.Document.Editor, "_sources"), Color.Blue);

        void ReplaceImage(byte[] bytes)
        {
            string replacement = Path.Combine(root, "next.gaf");
            File.Copy(path, replacement);

            using (var package = AssetsFile.LoadOrCreate(replacement, null, false, register: false))
            {
                using var data = new MemoryStream(bytes);
                package.Add(AssetTypes.Image, "images/atlas.png", data);
                package.Save();
            }

            File.Replace(replacement, path, null);
        }
    });

    [Theory]
    [InlineData("gani")]
    [InlineData("gspr")]
    [InlineData("gscn")]
    public void UndecodableDependencyKeepsAcceptedVersionUntilPixelsAreRestored(string format) => RunSta(root =>
    {
        var path = WriteImageDependentDocument(root, format);
        var image = Path.Combine(root, "atlas.png");
        using var studio = Host(root);
        var tab = studio.OpenDocument(path);
        var dependency = Assert.Single(tab.Document.Sources, pair => pair.Key.Path == image);
        var accepted = dependency.Value.Accepted;
        ReplaceMonitoredFile(image, "readable bytes that do not decode as pixels");
        VerifySources(studio);
        Assert.True(tab.Document.PreviewStale);

        for (int attempt = 0; attempt < 2; attempt++)
        {
            studio.ReloadPreviews(tab);
            Assert.True(tab.Document.PreviewStale);
            Assert.Equal(accepted, tab.Document.Sources[dependency.Key].Accepted);
        }

        var replacement = Path.Combine(root, "replacement.png");
        WritePreviewImage(replacement, Color.Blue);
        File.Replace(replacement, image, null);
        studio.ReloadPreviews(tab);
        Assert.False(tab.Document.PreviewStale);
        Assert.NotEqual(accepted, tab.Document.Sources[dependency.Key].Accepted);
        Assert.Equal(DocumentSourceVersion.Read(dependency.Key), tab.Document.Sources[dependency.Key].Accepted);
        AssertSourceImages(Private(tab.Document.Editor, format == "gscn" ? "_tilesheetSources" : "_sources"), Color.Blue);
    });

    [Fact]
    public void StandaloneAnimationRetainsDecodeFailureUntilReloadCanReadTheImage() => RunSta(root =>
    {
        var path = WriteImageDependentDocument(root, "gani");
        var image = Path.Combine(root, "atlas.png");
        using var host = StandaloneHost(path, "gani");
        var editor = StandaloneEditor(host, "gani");
        var sources = StandaloneSources(StandaloneTab(editor));
        ReplaceMonitoredFile(image, "corrupt");
        VerifyStandalone(StandaloneMonitor(host));
        Assert.True(sources.PreviewStale);
        sources.RefreshPreviews();
        Assert.True(sources.PreviewStale);
        var replacement = Path.Combine(root, "replacement.png");
        WritePreviewImage(replacement, Color.Blue);
        File.Replace(replacement, image, null);
        sources.RefreshPreviews();
        Assert.False(sources.PreviewStale);
        AssertSourceImages(Private(editor, "_sources"), Color.Blue);
    });

    private static string WriteImageDependentDocument(string root, string format)
    {
        WritePreviewImage(Path.Combine(root, "atlas.png"), Color.Red);
        TilesheetDefinitionSerializer.Instance.SaveAll(Path.Combine(root, "sheet.gts"), [PreviewSheet("terrain")]);
        var path = Path.Combine(root, "actor." + format);

        switch (format)
        {
            case "gani":
                AnimationDefinitionSerializer.Instance.SaveAll(path,
                [
                    new()
                    {
                        Key = "actor",
                        TilesheetSources = [AnimationTilesheetSourceDefinition.Loose("terrain", "sheet.gts")],
                        Frames = [new() { Tilesheet = "terrain", RegionName = "default" }]
                    }
                ]);
                break;
            case "gspr":
                SpriteDefinitionSerializer.Instance.SaveAll(path,
                [
                    new()
                    {
                        Key = "actor",
                        TilesheetSources = [SpriteTilesheetSourceDefinition.Loose("terrain", "sheet.gts")],
                        Frame = new() { Tilesheet = "terrain", RegionName = "default" }
                    }
                ]);
                break;
            case "gscn":
                SceneDefinitionSerializer.Instance.SaveAll(path,
                [
                    new()
                    {
                        ID = "scene",
                        TilesheetSources = [SceneTilesheetSourceDefinition.Loose("terrain", "sheet.gts")],
                        Layers = [new() { ID = "layer", Columns = 1, Rows = 1, TileWidth = 16, TileHeight = 16 }]
                    }
                ]);
                break;
        }

        return path;
    }

    [Fact]
    public void AudioReloadRetiresTheCurrentAuditionAndItsPrivatePackageWithoutAutoplay() => RunSta(root =>
    {
        var package = Path.Combine(root, "sound.gaf");
        var path = Path.Combine(root, "sounds.gsnd");
        SaveSound(package, [1, 2, 3]);
        var stamp = File.GetLastWriteTimeUtc(package);
        var length = new FileInfo(package).Length;

        using (var document = AudioDocument.Create(root))
        {
            document.AddPackedAudio(package, "tone.wav");
            document.Save(path);
        }

        using var studio = Host(root);
        var tab = studio.OpenDocument(path);
        var list = (ListView)Private(tab.Document.Editor, "_resources");
        list.Items[0].Selected = true;
        Application.DoEvents();
        var audio = (AudioPreviewControl)Private(tab.Document.Editor, "_audioPreview");
        var previous = (AudioPreviewSource)Private(audio, "_source");
        Assert.Equal(new byte[] { 1, 2, 3 }, previous.ReadBytes!());
        string replacement = Path.Combine(root, "replacement.gaf");
        SaveSound(replacement, [4, 5, 6]);
        Assert.Equal(length, new FileInfo(replacement).Length);
        File.Replace(replacement, package, null);
        File.SetLastWriteTimeUtc(package, stamp);
        VerifySources(studio);
        Assert.True(tab.Document.PreviewStale);
        studio.ReloadPreviews(tab);
        Assert.False(tab.Document.PreviewStale);
        Assert.ThrowsAny<OperationCanceledException>(() => previous.ReadBytes!());
        var current = (AudioPreviewSource)Private(audio, "_source");
        Assert.Null(Private(audio, "_handle"));
        Assert.Equal(new byte[] { 4, 5, 6 }, current.ReadBytes!());
        Assert.False(tab.Document.Dirty());

        static void SaveSound(string filename, byte[] bytes)
        {
            using var archive = AssetsFile.LoadOrCreate(filename, null, false, register: false);
            using var stream = new MemoryStream(bytes);
            archive.Add(AssetTypes.Audio, "tone.wav", stream);
            archive.Save();
        }
    });
}
