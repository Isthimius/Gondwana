using Gondwana.Assets;
using Gondwana.Video;
using Gondwana.Video.GVID;

namespace Gondwana.Tests.Drawing.Direct;

public sealed class VideoDefinitionTests
{
    private static readonly VideoDefinitionSerializer Serializer = VideoDefinitionSerializer.Instance;

    [Fact]
    public void MultipleDefinitionsPreserveTargetsOnSaveAs()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Root, "movies.gvid");
        var moved = Path.Combine(Directory.CreateDirectory(Path.Combine(directory.Root, "nested")).FullName, "copy.gvid");
        var clip = new VideoResourceDefinition { Key = "intro", FilePath = "intro.mp4", Volume = 0.3f };
        Serializer.SaveDocument(path, new()
        {
            Definitions = [new() { Key = "game", Resources = [clip] }, new() { Key = "Game" }]
        });
        var document = Serializer.LoadDocument(path);
        Assert.Empty(Serializer.ValidateDocument(document));
        Assert.Throws<InvalidDataException>(() => Serializer.Load(path));
        Assert.Equal("Game", Serializer.Load(path, "Game").Key);
        Serializer.SaveDocument(moved, document);
        Assert.Equal("intro.mp4", document.Definitions[0].Resources[0].FilePath);
        Assert.DoesNotContain("BaseDirectory", File.ReadAllText(moved));
        var copy = Serializer.LoadDocument(moved);
        var resource = Assert.Single(copy.Definitions[0].Resources);
        using var player = new FakeVideoPlayer();
        VideoSource.FromResource(resource, copy.BaseDirectory!).Open(player);
        Assert.Equal(Path.Combine(directory.Root, "intro.mp4"), player.LastUri!.LocalPath);
        Assert.Equal(0.3f, player.Volume);
    }

    [Fact]
    public void MediaAndDefinitionUseDifferentTypedEntriesAndPlaybackOwnsTheStream()
    {
        using var directory = new TemporaryDirectory();
        string path = Path.Combine(directory.Root, "media.gaf");
        var clip = new VideoResourceDefinition
        {
            Key = "intro",
            SourceKind = VideoResourceSourceKind.PackedAsset,
            AssetsFilePath = "media.gaf",
            AssetEntryName = "intro",
            PlaybackSpeed = 1.5f,
            IsLooping = true
        };
        var json = Serializer.ToDocumentJson(new()
        {
            Definitions = [new() { Key = "movies", Resources = [clip] }]
        });
        VideoSource source;

        using (var archive = AssetsFile.LoadOrCreate(Path.GetRelativePath(Environment.CurrentDirectory, path), null, false, register: false))
        {
            using var bytes = new MemoryStream([1, 2, 3]);
            using var metadata = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
            archive.Add(AssetTypes.Video, "intro", bytes);
            archive.Add(AssetTypes.VideoDefinition, "intro", metadata);
            archive.Save();
            var loaded = Serializer.LoadDocument(archive, "intro");
            Assert.Equal(directory.Root, loaded.BaseDirectory);
            source = VideoSource.FromResource(loaded.Definitions[0].Resources[0], loaded.BaseDirectory!);
        }

        using var player = new FakeVideoPlayer();
        source.Open(player);
        var stream = Assert.IsAssignableFrom<Stream>(player.Stream);
        Assert.Equal(1, stream.ReadByte());
        Assert.Equal(1.5, player.Rate);
        Assert.True(player.Loop);
        source.Open(player);
        Assert.False(stream.CanRead);
        Assert.Equal(1, player.Stream!.ReadByte());
    }

    [Fact]
    public void UriPlaybackUsesASnapshotAndRejectsInvalidSettingsBeforeOpening()
    {
        var clip = new VideoResourceDefinition
        {
            Key = "intro",
            SourceKind = VideoResourceSourceKind.Uri,
            SourceUri = "https://example.org/intro.mp4"
        };
        using var player = new FakeVideoPlayer();
        var source = VideoSource.FromResource(clip, AppContext.BaseDirectory);
        clip.SourceUri = "missing";
        Assert.Throws<InvalidDataException>(() => VideoSource.FromResource(clip, AppContext.BaseDirectory));
        Assert.Equal(0, player.OpenCount);
        source.Open(player);
        Assert.Equal(new Uri("https://example.org/intro.mp4"), player.LastUri);
        clip.Volume = float.NaN;
        clip.PlaybackSpeed = 0;
        Assert.Equal(3, clip.Validate().Count());
        Assert.Throws<InvalidDataException>(() => Serializer.FromDocumentJson(
            """{"Definitions":[{"Key":"same"},{"Key":"same"}]}"""));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Root { get; } = Directory.CreateTempSubdirectory().FullName;

        public void Dispose() => Directory.Delete(Root, recursive: true);
    }
}
