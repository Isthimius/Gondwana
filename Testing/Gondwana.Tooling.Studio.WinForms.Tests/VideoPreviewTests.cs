using System.Runtime.InteropServices;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Studio.Shared.WinForms.Preview;
using Gondwana.Tooling.Tilesheets.Sources;
using Gondwana.Video;
using Gondwana.Video.GVID;
using SkiaSharp.Views.Desktop;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Fact]
    public void PackedVideoDefinitionPreviewsItsImportedMediaWithAuthoredDefaults() => RunSta(root =>
    {
        string path = Path.Combine(root, "game.gaf");
        string metadata = Path.Combine(root, "cutscenes.gvid");
        File.WriteAllBytes(Path.Combine(root, "intro.mp4"), [42, 43]);
        var clip = new VideoResourceDefinition
        {
            Key = "intro",
            FilePath = "intro.mp4",
            Volume = 0.3f,
            IsLooping = true,
            PlaybackSpeed = 1.5f
        };
        var serializer = VideoDefinitionSerializer.Instance;
        serializer.SaveDocument(metadata, new()
        {
            Definitions = [new() { Key = "opening", Resources = [clip] }]
        });
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        var plan = AssetImportPlan.Create(archive,
            [new(metadata, AssetImportPlan.InferType(metadata), "cutscenes.gvid")], true);
        Assert.Equal(2, plan.Apply());
        using var session = PreviewSession(archive, AssetTypes.VideoDefinition, "cutscenes.gvid");
        var member = Assert.IsType<VideoDefinition>(Assert.Single(session.LoadDefinitions()).Member);
        var packed = Assert.Single(member.Resources);
        Assert.Equal(VideoResourceSourceKind.PackedAsset, packed.SourceKind);
        Assert.Equal(path, packed.ResolveLocation(root)!.Path);
        var fake = new PreviewVideoPlayer();
        using var control = new VideoPreviewControl(() => fake);
        control.Configure(session.Load(member, packed).Video);
        FinishPreview(control.PlayAsync());
        Assert.Equal(42, fake.FirstByte);
        Assert.True(fake.Loop);
        Assert.Equal(clip.Volume, fake.Volume);
        Assert.Equal(1.5, fake.Rate);
    });

    [Fact]
    public void VideoPreviewRetainsAuthoredDefaultsOnPlay() => RunSta(root =>
    {
        var clip = new VideoResourceDefinition
        {
            Key = "intro",
            FilePath = "intro.mp4",
            IsLooping = true,
            Volume = 0.4f,
            PlaybackSpeed = 1.5f
        };
        var fake = new PreviewVideoPlayer { ExpectedUri = new Uri(Path.Combine(root, clip.FilePath)) };
        using var control = new VideoPreviewControl(() => fake);
        control.Configure(new(clip.Key, null, VideoSource.FromResource(clip, root), clip.Volume));
        FinishPreview(control.PlayAsync());
        Assert.True(fake.Played);
        Assert.True(fake.Loop);
        Assert.Equal(clip.Volume, fake.Volume);
        Assert.Equal(1.5, fake.Rate);
    });

    [Fact]
    public void VideoPreviewDocumentSwitchDisposesAnActivePlayer() => RunSta(root =>
    {
        using var studio = Host(root);
        var first = studio.NewDocument("gaf", Path.Combine(root, "first.gaf"));
        var second = studio.NewDocument("gaf", Path.Combine(root, "second.gaf"));
        first.Activate();
        Application.DoEvents();
        var preview = (AssetPreviewControl)Private(first.Document.Editor, "_assetPreview");
        var fake = new PreviewVideoPlayer();
        var control = new VideoPreviewControl(() => fake);
        ((Panel)Private(preview, "_surface")).Controls.Add(control);
        control.Configure(new("clip", () => new MemoryStream([1])));
        FinishPreview(control.PlayAsync());
        second.Activate();
        Application.DoEvents();
        Assert.True(SpinWait.SpinUntil(() => fake.Disposed, TimeSpan.FromSeconds(10)));
        Assert.True(control.IsDisposed);
        Assert.False(fake.IsPlaying);
    });

    [Fact]
    public void VideoPreviewUsesUnsavedExactEntriesAndPreservesBorrowedArchive() => RunSta(root =>
    {
        string path = Path.Combine(root, "video.gaf");
        using var archive = AssetsFile.LoadOrCreate(
            path,
            null,
            false,
            register: false);
        archive.Add(AssetTypes.Video, "clip.mp4", () => new MemoryStream([1, 2]));
        archive.Save();
        var saved = File.ReadAllBytes(path);
        archive.Add(AssetTypes.Video, "clip.mp4", () => new MemoryStream([3, 4]));
        archive.Add(AssetTypes.Audio, "clip.mp4", () => new MemoryStream([9]));
        using var session = PreviewSession(archive, AssetTypes.Video, "clip.mp4");
        var source = session.Load(session.Resource).Video!;
        var fake = new PreviewVideoPlayer();
        int creates = 0;
        using var control = new VideoPreviewControl(() =>
        {
            creates++;
            return fake;
        });
        control.Configure(source);
        Assert.Equal(0, creates);
        FinishPreview(control.PlayAsync());
        Assert.Equal(1, creates);
        Assert.Equal(3, fake.FirstByte);
        Assert.True(fake.IsPlaying);
        Assert.False(fake.Loop);
        var playback = (VideoPreviewPlayback)Private(control, "_playback");
        control.Stop();
        FinishPreview(playback.Retire());
        Assert.True(fake.Disposed);
        Assert.False(fake.Input!.CanRead);
        using var stillOpen = archive.Get(AssetTypes.Video, "clip.mp4");
        Assert.Equal(3, stillOpen!.ReadByte());
        Assert.Equal(saved, File.ReadAllBytes(path));
        using var missing = PreviewSession(archive, AssetTypes.Video, "clip");
        Assert.Throws<InvalidDataException>(() => OpenVideoStream(missing.Load(missing.Resource).Video));
    });

    private static Stream OpenVideoStream(VideoPreviewSource? source)
    {
        Assert.NotNull(source);
        Assert.NotNull(source.OpenStream);
        return source.OpenStream();
    }

    [Fact]
    public void VideoPreviewSharesLocalExternalAndProtectedResolution() => RunSta(root =>
    {
        string loose = Path.Combine(root, "clip.mp4");
        File.WriteAllBytes(loose, [5, 6]);
        string packed = Path.Combine(root, "protected.gaf");

        using (var archive = AssetsFile.LoadOrCreate(
            packed,
            "secret",
            true,
            register: false))
        {
            archive.Add(AssetTypes.Video, loose, "clip.mp4");
            archive.Save();
        }

        foreach (var address in new[] { new AuthoringResource(loose, AssetTypes.Video), new(packed, AssetTypes.Video, "clip.mp4") })
        {
            using var packages = new AssetPackageCatalog { PasswordProvider = _ => "secret" };
            using var session = new AssetPreviewSession(address, packages, CancellationToken.None);
            using var stream = OpenVideoStream(session.Load(address).Video);
            Assert.Equal(5, stream.ReadByte());
        }
    });

    [Fact]
    public void VideoPreviewControlsVolumeMutePauseSeekAndFramePresentation() => RunSta(_ =>
    {
        var fake = new PreviewVideoPlayer();
        using var host = new Form { Opacity = 0, ShowInTaskbar = false };
        using var control = new VideoPreviewControl(() => fake);
        host.Controls.Add(control);
        host.Show();
        control.Configure(new("clip", () => new MemoryStream([1])));
        ((TrackBar)Private(control, "_volume")).Value = 35;
        ((ToolStripButton)Private(control, "_mute")).Checked = true;
        FinishPreview(control.PlayAsync());
        Assert.Equal(.35f, fake.Volume);
        Assert.True(fake.IsMuted);
        ((ToolStripButton)Private(control, "_mute")).Checked = false;
        FinishPreview(control.SetAudioAsync());
        Assert.False(fake.IsMuted);
        Assert.Equal(.35f, fake.Volume);
        var playback = (VideoPreviewPlayback)Private(control, "_playback");
        ((ToolStrip)Private(control, "_bar")).Items[1].PerformClick();
        FinishPreview(playback.ExecuteAsync(_ => { }));
        Assert.False(fake.IsPlaying);
        FinishPreview(control.SeekAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(TimeSpan.FromSeconds(5), fake.Position);
        Assert.False(fake.IsPlaying);
        FinishPreview(control.PlayAsync());
        Assert.True(fake.IsPlaying);
        fake.EmitFrame();
        control.RefreshPreview();
        var canvas = Assert.Single(Descendants(control).OfType<SKControl>());
        using var image = new Bitmap(canvas.Width, canvas.Height);
        canvas.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
        Assert.Equal(Color.Red.ToArgb(), image.GetPixel(image.Width / 4, image.Height / 2).ToArgb());
        fake.Complete();
        FinishPreview(control.PlayAsync());
        Assert.True(fake.IsPlaying);
        Assert.Equal(TimeSpan.Zero, fake.Position);
        Assert.False(fake.Loop);
        fake.Fail("broken codec");
        FinishPreview(playback.ExecuteAsync(_ => { }));
        control.RefreshPreview();
        Assert.Contains("broken codec", ((Label)Private(control, "_status")).Text);
        FinishPreview(playback.Retire());
        Assert.True(fake.Disposed);
    });

    [Theory]
    [InlineData("replace")]
    [InlineData("hide")]
    [InlineData("dispose")]
    public void VideoPreviewRetiresLateOpenWithoutPlaybackOrUiCleanup(string action) => RunSta(_ =>
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var fake = new PreviewVideoPlayer
        {
            BeforeOpen = () =>
            {
                entered.Set();
                Assert.True(release.Wait(TimeSpan.FromSeconds(10)));
            }
        };
        using var control = new VideoPreviewControl(() => fake);
        control.Configure(new("clip", () => new MemoryStream([1])));
        Task open = control.PlayAsync();
        Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));

        if (action == "dispose")
            control.Dispose();
        else if (action == "hide")
            control.Visible = false;
        else
            control.Configure(new("next", () => new MemoryStream([2])));

        release.Set();
        // Cleanup must not require a surviving UI synchronization context.
        Assert.True(SpinWait.SpinUntil(() => fake.Disposed, TimeSpan.FromSeconds(10)));
        Assert.False(fake.Played);
        Assert.False(fake.Input!.CanRead);
        FinishPreview(open);
    });

    [Fact]
    public void VideoPreviewStopsPendingSeekWithoutResumingRetiredPlayer() => RunSta(_ =>
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var fake = new PreviewVideoPlayer
        {
            BeforeSeek = () =>
            {
                entered.Set();
                Assert.True(release.Wait(TimeSpan.FromSeconds(10)));
            }
        };
        using var control = new VideoPreviewControl(() => fake);
        control.Configure(new("clip", () => new MemoryStream([1])));
        FinishPreview(control.PlayAsync());
        Task seek = control.SeekAsync(TimeSpan.FromSeconds(2));
        Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));
        Assert.False(fake.IsPlaying);
        control.RefreshPreview();
        control.Stop();
        release.Set();
        Assert.True(SpinWait.SpinUntil(() => fake.Disposed, TimeSpan.FromSeconds(10)));
        FinishPreview(seek);
        Assert.Equal(1, fake.PlayCalls);
    });

    [Fact]
    public void VideoPreviewFactoryFailureAndResourceLimitsAreInlineAndCloseStreams() => RunSta(root =>
    {
        using var input = new MemoryStream([1]);
        using var control = new VideoPreviewControl(() => throw new InvalidOperationException("native runtime missing"));
        control.Configure(new("clip", () => input));
        FinishPreview(control.PlayAsync());
        Assert.Contains("native runtime missing", ((Label)Private(control, "_status")).Text);
        Assert.False(input.CanRead);
        using var large = new DeclaredVideoStream();
        using var packages = new AssetPackageCatalog { OpenAssetOverride = (_, _, _) => large };
        var resource = new AuthoringResource(Path.Combine(root, "fake.gaf"), AssetTypes.Video, "large");
        using var session = new AssetPreviewSession(resource, packages, CancellationToken.None);
        Assert.Throws<InvalidDataException>(() => OpenVideoStream(session.Load(resource).Video));
        Assert.False(large.CanRead);
    });

    private sealed class DeclaredVideoStream : MemoryStream
    {
        public override long Length => 256L * 1024 * 1024 + 1;
    }

    private sealed class PreviewVideoPlayer : IVideoPlayer
    {
        internal Action? BeforeOpen { get; init; }
        internal Action? BeforeSeek { get; init; }
        internal Stream? Input { get; private set; }
        internal int FirstByte { get; private set; }
        internal bool Disposed { get; private set; }
        internal bool Played { get; private set; }
        internal int PlayCalls { get; private set; }
        public bool Loop { get; set; }
        public bool IsPlaying { get; private set; }
        public bool CanControlAudio => true;
        public bool CanSeek => true;
        public float Volume { get; set; } = 1;
        public bool IsMuted { get; set; }
        public VideoMetadata Metadata => new(VideoMetadataStatus.Ready, true, TimeSpan.FromSeconds(30));
        public TimeSpan Duration => Metadata.Duration;
        public TimeSpan Position { get; private set; }
        public (int width, int height) NaturalSize => (2, 1);
        public bool HasAudio => true;
        public Exception? LastError { get; private set; }
        public event EventHandler? Started;
        public event EventHandler? Paused;
        public event EventHandler? Stopped;
        public event EventHandler? Ended;
        public event EventHandler<VideoStateChangedEventArgs>? StateChanged;
        public event EventHandler<VideoFrameReadyEventArgs>? FrameReady;
        internal Uri? ExpectedUri { get; init; }
        internal double Rate { get; private set; }

        public void Open(Uri source)
        {
            if (source != ExpectedUri)
                throw new NotSupportedException("Unexpected preview URI.");
        }

        public void Open(Stream source, bool leaveOpen = false)
        {
            BeforeOpen?.Invoke();
            Input = source;
            FirstByte = source.ReadByte();
            StateChanged?.Invoke(this, new("MediaOpened"));
        }

        public void Play()
        {
            Played = true;
            PlayCalls++;
            IsPlaying = true;
            Started?.Invoke(this, EventArgs.Empty);
        }

        public void Pause()
        {
            IsPlaying = false;
            Paused?.Invoke(this, EventArgs.Empty);
        }

        public void Stop()
        {
            IsPlaying = false;
            Position = TimeSpan.Zero;
            Stopped?.Invoke(this, EventArgs.Empty);
        }

        public void Seek(TimeSpan position)
        {
            BeforeSeek?.Invoke();
            Position = position;
        }

        public void SetRate(double rate) => Rate = rate;

        internal void Complete()
        {
            IsPlaying = false;
            Position = Duration;
            Ended?.Invoke(this, EventArgs.Empty);
        }

        internal void Fail(string message)
        {
            LastError = new InvalidDataException(message);
            StateChanged?.Invoke(this, new("Error"));
        }

        internal void EmitFrame()
        {
            byte[] pixels = [0, 0, 255, 0, 255, 0, 0, 0];
            var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);

            try
            {
                FrameReady?.Invoke(this, new(
                    pin.AddrOfPinnedObject(),
                    2,
                    1,
                    8,
                    0));
            }
            finally
            {
                pin.Free();
            }

            Array.Clear(pixels);
        }

        public void Dispose()
        {
            Stop();
            Input?.Dispose();
            Disposed = true;
        }
    }
}
