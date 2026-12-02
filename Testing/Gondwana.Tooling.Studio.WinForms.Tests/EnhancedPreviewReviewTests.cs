using System.Collections;
using System.Reflection;
using Gondwana.Assets;
using Gondwana.Audio;
using Gondwana.Audio.GSND;
using Gondwana.Audio.Midi;
using Gondwana.Audio.NAudio;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Scenes.GSCN;
using Gondwana.Testing;
using Gondwana.Tooling.Studio.Shared.WinForms.Preview;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData(0, 1_000_000)]
    [InlineData(1_000_000, 0)]
    [InlineData(-1, 1_000_000)]
    public void EnhancedPreviewDoesNotProjectEmptyLayers(int columns, int rows) => RunSta(root =>
    {
        using var archive = AssetsFile.LoadOrCreate(
            Path.Combine(root, "empty.gaf"),
            null,
            false,
            register: false);
        using var session = PreviewSession(archive, AssetTypes.SceneDefinition, "empty");
        var scene = new SceneDefinition
        {
            ID = "empty",
            Layers = [new() { ID = "empty", Columns = columns, Rows = rows, Visible = true }]
        };
        var content = session.Load(scene);
        using var control = new SceneAssetPreviewControl(scene, content.SceneRenderer!, content.SceneBounds);
        using var bitmap = new Bitmap(100, 100);
        control.Size = bitmap.Size;
        control.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
        Assert.Empty((IEnumerable)Private(Private(control, "_canvas"), "_layers"));
        Assert.Empty((IDictionary)Private(content.SceneRenderer!, "_projections"));
    });

    [Fact]
    public void EnhancedPreviewMatchesAnimationKeysIgnoringCase() => RunSta(root =>
    {
        var path = CreatePreviewArchive(root, "preview.gaf", Color.LimeGreen);
        using var archive = AssetsFile.LoadOrCreate(
            path,
            null,
            false,
            register: false);
        using var session = PreviewSession(archive, AssetTypes.SceneDefinition, "scene");
        var scene = PreviewScene("preview.gaf");
        var tile = scene.Layers[0].Tiles[1];
        tile.AnimationKey = "WATER.FLOW";
        var content = session.Load(scene);
        var frame = content.SceneRenderer!.ResolvePreviewFrame(tile);
        Assert.NotNull(frame);
        AssertPreviewColor(content.SceneRenderer.ResolveTilesheetSource(frame, tile.AnimationKey)!.Image!, Color.LimeGreen);
        var sprite = new SpriteInstanceDefinition { Nickname = "water", AnimationKey = "WATER.FLOW", StartAnimation = true };
        var collection = new SpriteDefinition
        {
            Key = "actors",
            AnimationSources = [SpriteAnimationSourceDefinition.Packed("water.flow", "preview.gaf", "definitions/water.gani")],
            Sprites = [sprite]
        };
        AssertPreviewColor(session.Load(collection, sprite).SpriteSource!.Image!, Color.LimeGreen);
    });

    [Theory]
    [InlineData(null)]
    [InlineData("secret")]
    public void EnhancedPreviewEnforcesAnAggregateExternalArchiveBudget(string? password) => RunSta(root =>
    {
        foreach (string name in new[] { "first.gaf", "second.gaf" })
        {
            using var archive = AssetsFile.LoadOrCreate(
                Path.Combine(root, name),
                password,
                password is not null,
                register: false);
            archive.Add(AssetTypes.Misc, "small", () => new MemoryStream(new byte[8]));
            archive.Save();
        }

        int requests = 0;
        using var packages = new AssetPackageCatalog
        {
            EnforcePreviewLimits = true,
            PasswordProvider = _ =>
            {
                requests++;
                return password;
            }
        };
        typeof(AssetPackageCatalog).GetField("_previewArchiveBytesRemaining", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(packages, 12L);
        using var entry = packages.OpenAsset(Path.Combine(root, "first.gaf"), AssetTypes.Misc, "small");
        Assert.Equal(8, entry.Length);
        // Cached reads do not reserve the budget twice.
        using var cached = packages.OpenAsset(Path.Combine(root, "first.gaf"), AssetTypes.Misc, "small");
        Assert.Equal(8, cached.Length);
        Assert.Throws<InvalidDataException>(() => packages.OpenAsset(Path.Combine(root, "second.gaf"), AssetTypes.Misc, "small"));
        Assert.Equal(password is null ? 0 : 1, requests);
    });

    [Theory]
    [InlineData(false, ".mid")]
    [InlineData(false, ".midi")]
    [InlineData(true, ".mid")]
    [InlineData(true, ".midi")]
    public void EnhancedPreviewAuditionsRawAndExtensionlessGsndMidi(bool definition, string extension) => RunSta(root =>
    {
        using var archive = AssetsFile.LoadOrCreate(
            Path.Combine(root, "midi.gaf"),
            null,
            false,
            register: false);
        string name = definition ? "music" : "music" + extension;
        archive.Add(AssetTypes.Audio, name, () => new MemoryStream(MidiTestData.Music));
        using var session = PreviewSession(archive, AssetTypes.Audio, name);
        var resource = new AudioResourceDefinition
        {
            Key = "theme",
            SourceKind = AudioResourceSourceKind.PackedAsset,
            AssetEntryName = name,
            SourceExtension = extension
        };
        var source = definition
            ? session.Load(new AudioDefinition { Key = "music", Resources = [resource] }, resource).Audio
            : session.Load(session.Resource).Audio;
        int decodes = 0;
        var backend = new PreviewAudioBackend
        {
            Decode = (bytes, format) =>
            {
                Assert.EndsWith(extension, format, StringComparison.OrdinalIgnoreCase);
                Assert.True(NAudioReaderRegistry.Supports(format));
                using var input = new MemoryStream(bytes);
                using var reader = MidiFileReader.CreateReader(input);
                Assert.Equal(TimeSpan.FromSeconds(2.5), reader.TotalTime);
                decodes++;
            }
        };
        using var player = new AudioPreviewControl(backend);
        player.Configure(source);
        Assert.Equal(0, decodes);
        FinishPreview(player.PlayAsync());
        Assert.DoesNotContain("unavailable", ((Label)Private(player, "_status")).Text);
        Assert.Equal(1, decodes);
        Assert.True(Assert.Single(backend.Handles).Played);
    });

    [Theory]
    [InlineData("replace")]
    [InlineData("hide")]
    [InlineData("dispose")]
    [InlineData("stop")]
    public void EnhancedPreviewPendingSeekNeverBlocksOrRevivesRetiredAudio(string action) => RunSta(_ =>
    {
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var backend = new PreviewAudioBackend
        {
            BeforeSeek = () =>
            {
                started.Set();
                Assert.True(release.Wait(TimeSpan.FromSeconds(10)));
            }
        };
        using var player = new AudioPreviewControl(backend);
        player.Configure(new(
            "sound",
            "sound.mid",
            ".mid",
            () => [1],
            null));
        FinishPreview(player.PlayAsync());
        var handle = Assert.Single(backend.Handles);
        var seek = player.SeekAsync(TimeSpan.FromSeconds(10));
        Assert.True(started.Wait(TimeSpan.FromSeconds(10)));
        Assert.False(seek.IsCompleted);
        Assert.Equal(AudioPlaybackState.Paused, handle.State);
        Assert.False(((TrackBar)Private(player, "_position")).Enabled);

        if (action == "dispose")
            player.Dispose();
        else if (action == "hide")
            player.Visible = false;
        else if (action == "stop")
            player.Stop();
        else
        {
            player.Configure(new(
                "next",
                "next.mid",
                ".mid",
                () => [2],
                null));
            FinishPreview(player.PlayAsync());
        }

        Assert.False(handle.Disposed);
        release.Set();
        FinishPreview(seek);
        Assert.True(SpinWait.SpinUntil(() => handle.Disposed, TimeSpan.FromSeconds(10)));
        Assert.True(handle.Stopped);
        Assert.Equal(AudioPlaybackState.Stopped, handle.State);

        if (action == "replace")
            Assert.Equal(AudioPlaybackState.Playing, backend.Handles[1].State);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EnhancedPreviewSeekPreservesPlayingOrPausedState(bool paused) => RunSta(_ =>
    {
        var backend = new PreviewAudioBackend();
        using var player = new AudioPreviewControl(backend);
        player.Configure(new(
            "sound",
            "sound.mid",
            ".mid",
            () => [1],
            null));
        FinishPreview(player.PlayAsync());
        var handle = Assert.Single(backend.Handles);

        if (paused)
            handle.Pause();

        FinishPreview(player.SeekAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(TimeSpan.FromSeconds(10), handle.CurrentTime);
        Assert.Equal(paused ? AudioPlaybackState.Paused : AudioPlaybackState.Playing, handle.State);
        Assert.True(((TrackBar)Private(player, "_position")).Enabled);
    });

    [Fact]
    public void EnhancedPreviewSeekFailureIsInlineAndReleasesHandle() => RunSta(_ =>
    {
        var backend = new PreviewAudioBackend { BeforeSeek = () => throw new InvalidDataException("bad seek") };
        using var player = new AudioPreviewControl(backend);
        player.Configure(new(
            "sound",
            "sound.mid",
            ".mid",
            () => [1],
            null));
        FinishPreview(player.PlayAsync());
        FinishPreview(player.SeekAsync(TimeSpan.FromSeconds(1)));
        Assert.Contains("bad seek", ((Label)Private(player, "_status")).Text);
        Assert.True(SpinWait.SpinUntil(() => backend.Handles[0].Disposed, TimeSpan.FromSeconds(10)));
    });
}
