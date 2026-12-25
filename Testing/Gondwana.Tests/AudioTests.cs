using Gondwana.Assets;
using Gondwana.Audio;
using Gondwana.Audio.GSND;

namespace Gondwana.Tests;

/// <summary>
/// Contains regression tests for audio.
/// </summary>
[Collection("Global engine state")]
public sealed class AudioTests : IDisposable
{
    private readonly AudioResourceManager manager = AudioResourceManager.Instance;
    private readonly Backend backend = new();

    /// <summary>
    /// Initializes a new instance of the <c>AudioTests</c> class.
    /// </summary>
    public AudioTests()
    {
        manager.Clear();
        manager.ConfigureBackend(backend);
    }

    /// <inheritdoc/>
    public void Dispose() => manager.Clear();

    /// <summary>
    /// Verifies portable controls and completion are forwarded.
    /// </summary>
    [Fact]
    public void PortableControlsAndCompletionAreForwarded()
    {
        var sound = manager.LoadFromUri(
            "music",
            "music.ogg",
            2,
            -2,
            8);

        var handle = backend.Handles.Single();
        Assert.Equal(1, handle.Volume);
        Assert.Equal(-1, handle.Pan);
        Assert.Equal(4, handle.PlaybackSpeed);
        sound.PlaybackSpeed = 0;
        Assert.Equal(.25f, handle.PlaybackSpeed);
        Assert.Throws<ArgumentOutOfRangeException>(() => sound.PlaybackSpeed = float.NaN);
        sound.Play();
        Assert.True(sound.IsPlaying);
        sound.Pause();
        Assert.True(sound.IsPaused);
        sound.Resume();
        Assert.True(sound.IsPlaying);
        sound.CurrentTime = TimeSpan.FromSeconds(3);
        Assert.Equal(TimeSpan.FromSeconds(3), sound.CurrentTime);
        Assert.Equal(TimeSpan.FromSeconds(10), sound.Duration);
        var completed = 0;
        var asyncCompleted = 0;
        sound.PlaybackCompleted += (_, _) => completed++;

        sound.PlaybackCompletedAsync = () =>
        {
            asyncCompleted++;
            return Task.CompletedTask;
        };

        handle.Complete();
        Assert.Equal(1, completed);
        Assert.Equal(1, asyncCompleted);
        sound.Stop();
        sound.Dispose();
        handle.Complete();
        Assert.Equal(1, completed);
        Assert.False(manager.Contains("music"));
        Assert.Throws<ObjectDisposedException>(() => sound.Play());
    }

    /// <summary>
    /// Verifies uri clone and GSND restore retain source and settings.
    /// </summary>
    [Fact]
    public void UriCloneAndGsndRestoreRetainSourceAndSettings()
    {
        var sound = manager.LoadFromUri(
            "music",
            "assets/music.ogg",
            .4f,
            .2f,
            1.5f);

        sound.IsLooping = true;
        var clone = manager.Clone("music", "copy")!;
        Assert.Equal(sound.SourceUri, clone.SourceUri);
        Assert.Equal(1.5f, clone.PlaybackSpeed);
        Assert.True(clone.IsLooping);
        clone.Play();
        Assert.False(sound.IsPlaying);
        var json = AudioDefinitionSerializer.Instance.ToJson(new AudioDefinition
        {
            Resources = [AudioDefinitionSerializer.Instance.FromResource(sound)]
        });
        manager.Clear();
        AudioDefinitionSerializer.Instance.LoadIntoManager(AudioDefinitionSerializer.Instance.FromJson(json));
        var loaded = manager.Get("music")!;
        Assert.Equal("assets/music.ogg", loaded.SourceUri);
        Assert.Equal(.4f, loaded.Volume);
        Assert.Equal(.2f, loaded.Pan);
        Assert.Equal(1.5f, loaded.PlaybackSpeed);
        Assert.True(loaded.IsLooping);
    }

    /// <summary>
    /// Verifies failed replacement preserves resource and unload notifies once.
    /// </summary>
    [Fact]
    public void FailedReplacementPreservesResourceAndUnloadNotifiesOnce()
    {
        var sound = manager.LoadFromUri("music", "music.ogg");
        backend.Fail = true;
        Assert.Throws<NotSupportedException>(() => manager.LoadFromUri("music", "bad.ogg"));
        Assert.Same(sound, manager.Get("music"));
        Assert.False(backend.Handles[0].Disposed);
        Assert.Throws<InvalidOperationException>(() => manager.ConfigureBackend(new Backend()));
        var notifications = 0;
        void OnDisposed(object? sender, (string Key, AudioResource Resource) args) => notifications++;
        manager.SoundDisposed += OnDisposed;

        try
        {
            manager.Unload("music");
            sound.Dispose();
            Assert.Equal(1, notifications);
        }
        finally
        {
            manager.SoundDisposed -= OnDisposed;
        }

        manager.ConfigureBackend(new Backend());
    }

    /// <summary>
    /// Verifies file clone retains persisted source.
    /// </summary>
    [Fact]
    public void FileCloneRetainsPersistedSource()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");

        try
        {
            File.WriteAllBytes(path, [1, 2, 3]);
            manager.LoadFromFile("file", path);
            var clone = manager.Clone("file", "copy")!;
            Assert.Equal(path, clone.SourceFilePath);
            var json = AudioDefinitionSerializer.Instance.ToJson(new AudioDefinition
            {
                Resources = [AudioDefinitionSerializer.Instance.FromResource(clone)]
            });
            manager.Clear();
            AudioDefinitionSerializer.Instance.LoadIntoManager(AudioDefinitionSerializer.Instance.FromJson(json));
            Assert.Equal(new byte[] { 1, 2, 3 }, manager.Get("copy")!.OriginalBytes);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// Verifies asset clone and reload keep asset identity.
    /// </summary>
    [Fact]
    public void AssetCloneAndReloadKeepAssetIdentity()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".assets");
        using var assets = AssetsFile.LoadOrCreate(path);
        assets.Add(AssetTypes.Audio, "sound.wav", new MemoryStream([1, 2, 3]));
        var sound = Assert.Single(manager.LoadFromEngineAssetsFile(assets));
        Assert.Equal("sound.wav", sound.AssetIdentifier!.AssetName);
        var clone = manager.Clone("sound.wav", "copy")!;
        Assert.Same(sound.AssetIdentifier, clone.AssetIdentifier);
        var definition = new AudioDefinition { Resources = [AudioDefinitionSerializer.Instance.FromResource(clone)] };
        manager.Clear();
        AudioDefinitionSerializer.Instance.LoadIntoManager(definition);
        Assert.Same(assets, manager.Get("copy")!.AssetIdentifier!.AssetsFile);
        Assert.Equal(new byte[] { 1, 2, 3 }, manager.Get("copy")!.OriginalBytes);
    }

    /// <summary>
    /// Verifies existing clr signatures remain callable.
    /// </summary>
    [Fact]
    public void ExistingClrSignaturesRemainCallable()
    {
        Func<string, string, float, float, AudioResource> file = manager.LoadFromFile;
        Func<string, Stream, string, float, float, AudioResource> stream = manager.LoadFromStream;
        Func<AssetsFile, float, float, List<AudioResource>> assets = manager.LoadFromEngineAssetsFile;
        Func<string, string?, float?, float?, AudioResource?> clone = manager.Clone;
        Assert.Equal(4, file.Method.GetParameters().Length);
        Assert.Equal(5, stream.Method.GetParameters().Length);
        Assert.Equal(3, assets.Method.GetParameters().Length);
        Assert.Equal(4, clone.Method.GetParameters().Length);
        using var data = new MemoryStream([1, 2, 3]);

        var sound = stream(
            "legacy",
            data,
            ".wav",
            .5f,
            -.5f);

        Assert.Equal(1f, sound.PlaybackSpeed);
        sound.PlaybackSpeed = 2f;

        Assert.Equal(
            2f,
            clone(
                "legacy",
                "copy",
                null,
                null)!.PlaybackSpeed);
    }

    /// <summary>
    /// Verifies invalid uri after backend creation releases handle and preserves existing resource.
    /// </summary>
    [Fact]
    public void InvalidUriAfterBackendCreationReleasesHandleAndPreservesExistingResource()
    {
        var original = manager.LoadFromUri("music", "music.ogg");
        Assert.Throws<UriFormatException>(() => manager.LoadFromUri("music", "http://["));
        Assert.Same(original, manager.Get("music"));
        Assert.False(backend.Handles[0].Disposed);
        Assert.True(backend.Handles[1].Disposed);
        Assert.Equal(0, backend.Handles[1].CompletionSubscribers);
    }

    /// <summary>
    /// Verifies failed resource construction releases handle.
    /// </summary>
    /// <param name="uri">The uri value for this test case.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FailedResourceConstructionReleasesHandle(bool uri)
    {
        backend.FailDuringSetup = true;
        using var data = new MemoryStream([1, 2, 3]);

        Assert.Throws<InvalidOperationException>(() =>
        {
            if (uri)
                manager.LoadFromUri("broken", "music.ogg");
            else
                manager.LoadFromStream("broken", data, ".wav");
        });

        Assert.True(Assert.Single(backend.Handles).Disposed);
        Assert.Equal(0, backend.Handles[0].CompletionSubscribers);
        Assert.False(manager.Contains("broken"));
    }

    /// <summary>
    /// Verifies failed registration releases the new handle.
    /// </summary>
    [Fact]
    public void FailedRegistrationReleasesTheNewHandle()
    {
        var original = manager.LoadFromUri("music", "music.ogg");
        original.Disposed += (_, _) => throw new InvalidOperationException("Disposal subscriber failed");
        var error = Assert.Throws<InvalidOperationException>(() => manager.LoadFromUri("music", "replacement.ogg"));
        Assert.Equal("Disposal subscriber failed", error.Message);
        Assert.True(backend.Handles[1].Disposed);
        Assert.Equal(0, backend.Handles[1].CompletionSubscribers);
        Assert.False(manager.Contains("music"));
    }

    /// <summary>
    /// Verifies concurrent asset loads skip existing resource without disposing first result.
    /// </summary>
    /// <returns>A task that represents completion of the operation.</returns>
    [Fact]
    public async Task ConcurrentAssetLoads_SkipExistingResourceWithoutDisposingFirstResult()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".assets");
        using var assets = AssetsFile.LoadOrCreate(path);
        assets.Add(AssetTypes.Audio, "sound.wav", new MemoryStream([1, 2, 3]));
        using var release = new ManualResetEventSlim();
        var creating = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        backend.BeforeCreate = () =>
        {
            creating.TrySetResult();
            Assert.True(release.Wait(TimeSpan.FromSeconds(10)));
        };

        var first = Task.Run(() => manager.LoadFromEngineAssetsFile(assets));
        Task<List<AudioResource>>? second = null;

        try
        {
            await creating.Task.WaitAsync(TimeSpan.FromSeconds(5));

            second = Task.Run(() =>
            {
                secondStarted.SetResult();
                return manager.LoadFromEngineAssetsFile(assets);
            });

            await secondStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Assert.ThrowsAsync<TimeoutException>(() => second.WaitAsync(TimeSpan.FromMilliseconds(100)));
            release.Set();
            var sound = Assert.Single(await first);
            Assert.Empty(await second);
            Assert.Same(sound, manager.Get("sound.wav"));
            Assert.False(Assert.Single(backend.Handles).Disposed);
        }
        finally
        {
            release.Set();
            await first;

            if (second is not null)
                await second;

            backend.BeforeCreate = null;
        }
    }

    /// <summary>
    /// Verifies gsnd round trip and materialization preserve loose source and settings.
    /// </summary>
    [Fact]
    public void GsndRoundTripAndMaterializationPreserveLooseSourceAndSettings()
    {
        var root = Path.Combine(Path.GetTempPath(), "GondwanaGsnd-" + Guid.NewGuid());
        var mediaDirectory = Path.Combine(root, "media");
        var definitionDirectory = Path.Combine(root, "definitions");
        Directory.CreateDirectory(mediaDirectory);
        Directory.CreateDirectory(definitionDirectory);
        var audioPath = Path.Combine(mediaDirectory, "music.wav");
        var gsndPath = Path.Combine(definitionDirectory, "audio.gsnd");

        try
        {
            File.WriteAllBytes(audioPath, [1, 2, 3, 4]);

            var sound = manager.LoadFromFile(
                "music",
                audioPath,
                .35f,
                -.2f,
                1.5f);

            sound.IsLooping = true;

            AudioDefinitionSerializer.Instance.Save(gsndPath, manager);

            var definition = AudioDefinitionSerializer.Instance.Load(gsndPath);
            var resource = Assert.Single(definition.Resources);
            Assert.Equal("music", resource.Key);
            Assert.Equal(AudioResourceSourceKind.LooseFile, resource.SourceKind);
            Assert.False(Path.IsPathRooted(resource.FilePath));
            Assert.Equal(.35f, resource.Volume);
            Assert.Equal(-.2f, resource.Pan);
            Assert.Equal(1.5f, resource.PlaybackSpeed);
            Assert.True(resource.IsLooping);

            manager.Clear();
            AudioDefinitionSerializer.Instance.LoadIntoManager(definition);

            var restored = manager.Get("music");
            Assert.NotNull(restored);
            Assert.Equal(Path.GetFullPath(audioPath), Path.GetFullPath(restored!.SourceFilePath!));
            Assert.Equal(.35f, restored.Volume);
            Assert.Equal(-.2f, restored.Pan);
            Assert.Equal(1.5f, restored.PlaybackSpeed);
            Assert.True(restored.IsLooping);
        }
        finally
        {
            manager.Clear();

            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>A missing second clip must not leave live scenes or audio from the failed load.</summary>
    [Fact]
    public void ArchiveAudioFailureRollsBackScenesAndResourcesAndAllowsRetry()
    {
        var retained = manager.LoadFromUri("kept", "assets/kept.ogg");
        using var archive = AssetsFile.LoadOrCreate(
            Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.gaf"), null, false, register: false);
        using var other = AssetsFile.LoadOrCreate(archive.FilePath);
        archive.Add(AssetTypes.SceneDefinition, "stage.gscn", () => new MemoryStream("""{"ID":"audio.stage","Layers":[]}"""u8.ToArray()));
        archive.Add(AssetTypes.Audio, "first.wav", () => new MemoryStream([1, 2, 3]));
        var definition = new AudioDefinition
        {
            Key = "fx",
            Resources =
            [
                new() { Key = "first", SourceKind = AudioResourceSourceKind.PackedAsset, AssetsFilePath = Path.GetFileName(archive.FilePath), AssetEntryName = "first.wav" },
                new() { Key = "second", SourceKind = AudioResourceSourceKind.PackedAsset, AssetsFilePath = archive.FilePath, AssetEntryName = "second.wav" }
            ]
        };
        var json = AudioDefinitionSerializer.Instance.ToJson(definition);
        archive.Add(AssetTypes.AudioDefinition, "fx.gsnd", () => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)));

        try
        {
            var serializers = Engine.Instance.Serializers;
            var error = Assert.Throws<InvalidDataException>(() => serializers.LoadAll(archive));
            Assert.Contains("second.wav", error.Message);
            Assert.True(backend.Handles[1].Disposed);
            Assert.Same(retained, manager.Get("kept"));
            Assert.Null(manager.Get("first"));
            Assert.Null(Gondwana.Scenes.SceneManager.Instance.Get("audio.stage"));

            archive.Add(AssetTypes.Audio, "second.wav", () => new MemoryStream([4, 5, 6]));
            var loaded = serializers.LoadAll(archive);
            Assert.Equal("fx", Assert.Single(loaded.AudioDefinitions).Key);
            Assert.Equal(2, loaded.AudioResources.Count);
            Assert.Same(manager.Get("first"), loaded.AudioResources[0]);
            Assert.Same(archive, loaded.AudioResources[0].AssetIdentifier!.AssetsFile);
            Assert.DoesNotContain(archive, AssetManager.Instance.GetAll());
            Assert.Same(loaded.Scenes["audio.stage"], Gondwana.Scenes.SceneManager.Instance.Get("audio.stage"));
        }
        finally
        {
            Gondwana.Scenes.SceneManager.Instance.Get("audio.stage")?.Dispose();
        }
    }

    /// <summary>
    /// Verifies gsnd round trip materializes packed audio from loaded gaf.
    /// </summary>
    [Fact]
    public void GsndRoundTripMaterializesPackedAudioFromLoadedGaf()
    {
        var root = Path.Combine(Path.GetTempPath(), "GondwanaGsnd-" + Guid.NewGuid());
        var definitionDirectory = Path.Combine(root, "definitions");
        Directory.CreateDirectory(definitionDirectory);
        var gafPath = Path.Combine(root, "sounds.gaf");
        var gsndPath = Path.Combine(definitionDirectory, "audio.gsnd");

        try
        {
            using var assets = AssetsFile.LoadOrCreate(gafPath);
            assets.Add(AssetTypes.Audio, "tone.wav", new MemoryStream([4, 3, 2, 1]));

            var sound = Assert.Single(
                manager.LoadFromEngineAssetsFile(
                    assets,
                    defaultVolume: .6f,
                    defaultPan: .25f,
                    defaultPlaybackSpeed: 1.25f));

            sound.IsLooping = true;

            AudioDefinitionSerializer.Instance.Save(gsndPath, manager);
            var definition = AudioDefinitionSerializer.Instance.Load(gsndPath);
            var resource = Assert.Single(definition.Resources);
            Assert.Equal(AudioResourceSourceKind.PackedAsset, resource.SourceKind);
            Assert.False(Path.IsPathRooted(resource.AssetsFilePath));
            Assert.Equal("tone.wav", resource.AssetEntryName);

            manager.Clear();
            AudioDefinitionSerializer.Instance.LoadIntoManager(definition);

            var restored = manager.Get("tone.wav");
            Assert.NotNull(restored);
            Assert.Same(assets, restored!.AssetIdentifier!.AssetsFile);
            Assert.Equal(.6f, restored.Volume);
            Assert.Equal(.25f, restored.Pan);
            Assert.Equal(1.25f, restored.PlaybackSpeed);
            Assert.True(restored.IsLooping);
        }
        finally
        {
            manager.Clear();
            AssetManager.Instance.Clear();

            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// Verifies gsnd validation rejects duplicate keys and invalid source.
    /// </summary>
    [Fact]
    public void GsndValidationRejectsDuplicateKeysAndInvalidSource()
    {
        var definition = new AudioDefinition
        {
            Resources =
            [
                new AudioResourceDefinition
                {
                    Key = "music",
                    SourceKind = AudioResourceSourceKind.LooseFile,
                    FilePath = "music.ogg"
                },
                new AudioResourceDefinition
                {
                    Key = "music",
                    SourceKind = AudioResourceSourceKind.Uri,
                    SourceUri = ""
                }
            ]
        };

        var errors = AudioDefinitionValidator.Validate(definition);
        Assert.Contains(errors, error => error.Contains("duplicate key", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(errors, error => error.Contains("SourceUri is empty", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ProvenanceTrackingIsOptionalButRequiredMediaAndGroupIdentityRemain(bool trackProvenance)
    {
        string directory = Path.Combine(Path.GetTempPath(), "AudioProvenance-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);

        try
        {
            string media = Path.Combine(directory, "sound.wav");
            File.WriteAllBytes(media, [1, 2, 3]);
            using var archive = AssetsFile.LoadOrCreate(Path.Combine(directory, "media.gaf"));
            using var bytes = new MemoryStream([1, 2, 3]);
            archive.Add(AssetTypes.Audio, "packed.wav", bytes);
            string path = Path.Combine(directory, "audio.gsnd");

            AudioDefinitionSerializer.Instance.SaveAll(path,
            [
                new()
                {
                    Key = "first",
                    Resources = [new() { Key = "loose", FilePath = "sound.wav" }]
                },
                new()
                {
                    Key = "second",
                    Resources =
                    [
                        new() { Key = "packed", SourceKind = AudioResourceSourceKind.PackedAsset, AssetsFilePath = "media.gaf", AssetEntryName = "packed.wav" },
                        new() { Key = "uri", SourceKind = AudioResourceSourceKind.Uri, SourceUri = "https://example.test/sound.ogg" }
                    ]
                }
            ]);

            var groups = AudioDefinitionSerializer.Instance.LoadAllIntoManager(path, overwriteExisting: true, trackProvenance);
            Assert.Equal(2, groups.Count);
            Assert.Equal(media, Path.GetFullPath(groups[0][0].SourceFilePath!));
            Assert.Equal("https://example.test/sound.ogg", groups[1][1].SourceUri);
            Assert.Null(manager.DefinitionProvenance);

            foreach (var resource in groups.SelectMany(group => group))
            {
                if (trackProvenance)
                {
                    Assert.NotNull(resource.DefinitionProvenance);
                    Assert.Equal(resource.Key == "loose" ? "first" : "second", resource.DefinitionProvenance.DefinitionIdentity);
                }
                else
                    Assert.Null(resource.DefinitionProvenance);
            }

            Assert.Equal(3, AudioDefinitionSerializer.Instance.FromManager(manager).Resources.Count);
            manager.Clear();
            File.Delete(media);
            Assert.Throws<FileNotFoundException>(() => AudioDefinitionSerializer.Instance.LoadAllIntoManager(path, true, trackProvenance));
            Assert.Empty(manager.GetAll());
        }
        finally
        {
            manager.Clear();
            Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class Backend : IAudioBackend
    {
        /// <inheritdoc/>
        public string Name => "Test";

        /// <summary>
        /// Gets or sets whether fail is enabled.
        /// </summary>
        public bool Fail { get; set; }

        /// <summary>
        /// Gets or sets whether fail during setup is enabled.
        /// </summary>
        public bool FailDuringSetup { get; set; }

        /// <summary>
        /// Gets or sets the before create.
        /// </summary>
        public Action? BeforeCreate { get; set; }

        /// <summary>
        /// Gets the handles.
        /// </summary>
        public List<Handle> Handles { get; } = [];

        private Handle Create()
        {
            BeforeCreate?.Invoke();

            if (Fail)
                throw new NotSupportedException();

            var handle = new Handle { FailDuringSetup = FailDuringSetup };
            Handles.Add(handle);
            return handle;
        }

        /// <inheritdoc/>
        public IAudioPlaybackHandle CreateFromUri(
            string key,
            string uri,
            float volume,
            float pan,
            float playbackSpeed) => Create();

        /// <inheritdoc/>
        public IAudioPlaybackHandle CreateFromBytes(
            string key,
            byte[] data,
            string fileNameOrExtension,
            float volume,
            float pan,
            float playbackSpeed) => Create();
    }

    private sealed class Handle : IAudioPlaybackHandle
    {
        /// <inheritdoc/>
        public event EventHandler? PlaybackCompleted;

        /// <inheritdoc/>
        public AudioPlaybackState State { get; private set; }

        /// <inheritdoc/>
        public TimeSpan CurrentTime { get; private set; }

        /// <inheritdoc/>
        public TimeSpan Duration => TimeSpan.FromSeconds(10);

        /// <inheritdoc/>
        public bool IsLooping { get; set; }

        /// <summary>
        /// Gets or sets whether fail during setup is enabled.
        /// </summary>
        public bool FailDuringSetup { get; set; }

        private float volume;

        /// <inheritdoc/>
        public float Volume
        {
            get => volume;
            set
            {
                if (FailDuringSetup)
                    throw new InvalidOperationException("Setup failed");

                volume = value;
            }
        }

        /// <summary>
        /// Gets the completion subscribers.
        /// </summary>
        public int CompletionSubscribers => PlaybackCompleted?.GetInvocationList().Length ?? 0;

        /// <inheritdoc/>
        public float Pan { get; set; }

        /// <inheritdoc/>
        public float PlaybackSpeed { get; set; }

        /// <inheritdoc/>
        public string? TemporaryFilePath => null;

        /// <summary>
        /// Gets whether disposed is enabled.
        /// </summary>
        public bool Disposed { get; private set; }

        /// <inheritdoc/>
        public void Play(bool fromStart = true)
        {
            if (fromStart)
                CurrentTime = TimeSpan.Zero;

            State = AudioPlaybackState.Playing;
        }

        /// <inheritdoc/>
        public void Pause() => State = AudioPlaybackState.Paused;

        /// <inheritdoc/>
        public void Resume() => State = AudioPlaybackState.Playing;

        /// <inheritdoc/>
        public void Stop() => State = AudioPlaybackState.Stopped;

        /// <inheritdoc/>
        public void Seek(TimeSpan position) => CurrentTime = position;

        /// <summary>
        /// Simulates playback completion for the test.
        /// </summary>
        public void Complete()
        {
            State = AudioPlaybackState.Stopped;
            PlaybackCompleted?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Releases the resources owned by this instance.
        /// </summary>
        public void Dispose() => Disposed = true;
    }
}
