using System.Diagnostics;
using Gondwana.Assets;
using Gondwana.Audio;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Animation;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Sprites.GSPR;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Tooling.Audio.Editing;
using Gondwana.Tooling.Audio.WinForms;
using Gondwana.Tooling.Studio.Animations.WinForms;
using Gondwana.Tooling.Studio.Assets.WinForms;
using Gondwana.Tooling.Studio.Shared.WinForms.Preview;
using Gondwana.Tooling.Tilesheets.Sources;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    public void PackedSceneDrawsLowerTowerOverUpperTowerRegardlessOfTileOrder(int firstRow, int secondRow) => RunSta(root =>
    {
        using var archive = AssetsFile.LoadOrCreate(Path.Combine(root, "towers.gaf"), null, false, register: false);
        using var image = new Bitmap(128, 256);

        using (var graphics = Graphics.FromImage(image))
        {
            graphics.FillRectangle(Brushes.Gold, 0, 32, 128, 72);
            graphics.FillRectangle(Brushes.Blue, 0, 104, 128, 128);
        }

        using var png = new MemoryStream();
        image.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        png.Position = 0;
        archive.Add(AssetTypes.Image, "images/atlas.png", png);
        var sheet = PreviewSheet("tower", "towers.gaf");
        var region = sheet.Regions[0];
        region.Area = new(Point.Empty, image.Size);
        region.TileSize = new(128, 200);
        region.RegionMargin = new(0, 32, 0, 24);
        region.Overhang = new(0, 72, 0, 0);
        TilesheetDefinitionSerializer.Instance.Save(Path.Combine(root, "tower.gts"), sheet);

        var path = Path.Combine(root, "main.gscn");
        SceneDefinitionSerializer.Instance.Save(path, new SceneDefinition
        {
            ID = "main",
            TilesheetSources = [SceneTilesheetSourceDefinition.Loose("tower", "tower.gts")],
            Layers =
            [
                new()
                {
                    ID = "ground",
                    Columns = 1,
                    Rows = 2,
                    TileWidth = 128,
                    TileHeight = 128,
                    Tiles =
                    [
                        new() { Y = firstRow, Frame = new() { Tilesheet = "tower" } },
                        new() { Y = secondRow, Frame = new() { Tilesheet = "tower" } }
                    ]
                }
            ]
        });
        archive.Add(AssetTypes.SceneDefinition, path);
        using var session = PreviewSession(archive, AssetTypes.SceneDefinition, "main.gscn");
        var content = session.Load(Assert.Single(session.LoadDefinitions()).Member);
        using var result = new Bitmap(128, 256);

        using (var graphics = Graphics.FromImage(result))
            content.SceneRenderer!.DrawLayer(graphics, Assert.Single(content.Scene!.Layers), bounds => bounds);

        // The lower cap covers y = 56..127 of the upper tower's blue base.
        Assert.Equal(Color.Blue.ToArgb(), result.GetPixel(64, 52).ToArgb());
        Assert.Equal(Color.Gold.ToArgb(), result.GetPixel(64, 60).ToArgb());
        Assert.Equal(Color.Gold.ToArgb(), result.GetPixel(64, 124).ToArgb());
        Assert.Equal(Color.Blue.ToArgb(), result.GetPixel(64, 132).ToArgb());
    });

    [Fact]
    public void PackedSceneResolvesImplicitTemplatesAndPreservesOtherContentWhenOneIsMissing() => RunSta(root =>
    {
        string path = CreatePreviewArchive(root, "preview.gaf", Color.LimeGreen);
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        var templates = new SpriteDefinitionDocument
        {
            Definitions =
        [
            new() { Key = "Decoy" },
            new() { Key = "Guard", Visible = true, AnimationKey = "water.flow", StartAnimation = true },
            new() { Key = "Torch", Visible = true, Frame = new() { Tilesheet = "terrain" } }
        ]
        };
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(SpriteDefinitionSerializer.Instance.ToDocumentJson(templates)));
        archive.Add(AssetTypes.SpriteDefinition, "actors.gspr", stream);
        archive.Save();
        int reads = 0;
        using var packages = new AssetPackageCatalog
        {
            OpenAssetOverride = (_, type, entry) =>
            {
                if (type == AssetTypes.SpriteDefinition)
                    reads++;

                return AssetPackageCatalog.OpenExactAsset(archive, type, entry);
            }
        };
        using var session = new AssetPreviewSession(new(path, AssetTypes.SceneDefinition, "map.gscn"), packages, CancellationToken.None);
        var scene = PreviewScene("preview.gaf");
        var torch = SceneSpriteSourceDefinition.Packed("torch", "preview.gaf", "actors.gspr");
        torch.GsprPath = "unused.gspr";
        scene.SpriteSources.Add(torch);
        scene.Layers[0].Sprites =
        [
            new() { TemplateKey = "GUARD" },
            new() { TemplateKey = "torch" },
            new() { TemplateKey = "Missing" },
            new()
        ];
        var content = session.Load(scene);
        Assert.Equal(1, reads);
        Assert.Same(scene, content.Scene);
        Assert.Contains("Missing", content.Metadata);
        Assert.Contains("requires a GSPR template key", content.Metadata);
        var renderer = content.SceneRenderer!;
        Assert.Equal(2, renderer.Placements.Count);
        var animated = renderer.Placements[0];
        Assert.NotNull(animated.Artwork);
        var previous = SpriteManager.Instance.SizeNewSpritesToSceneLayer;

        try
        {
            SpriteManager.Instance.SizeNewSpritesToSceneLayer = false;
            var projection = renderer.GetProjection(scene.Layers[0]);
            Assert.Equal(Size.Empty, animated.Bounds(projection, PointF.Empty).Size);
            Assert.Equal(new Size(16, 16), renderer.Placements[1].Bounds(projection, PointF.Empty).Size);
        }
        finally
        {
            SpriteManager.Instance.SizeNewSpritesToSceneLayer = previous;
        }
    });

    [Fact]
    public void EnhancedPreviewLooseReadsAllowAtomicReplacementWithoutChangingTheirSnapshot() => RunSta(root =>
    {
        var path = Path.Combine(root, "image.png");
        var replacement = Path.Combine(root, "replacement.png");
        WritePreviewImage(path, Color.Red);
        WritePreviewImage(replacement, Color.Blue);
        var original = File.ReadAllBytes(path);
        var next = File.ReadAllBytes(replacement);
        using var packages = new AssetPackageCatalog();
        using var stream = new AuthoringResourceResolver(packages).Open(new(path, AssetTypes.Image), AssetTypes.Image);
        File.Replace(replacement, path, destinationBackupFileName: null);
        using var buffered = new MemoryStream();
        stream.CopyTo(buffered);
        Assert.Equal(original, buffered.ToArray());
        Assert.Equal(next, File.ReadAllBytes(path));
    });

    [Fact]
    public void EnhancedPreviewUsesUnsavedTypedArchiveEntriesAndNeverOwnsTheArchive() => RunSta(root =>
    {
        var path = CreatePreviewArchive(root, "preview.gaf", Color.LimeGreen);
        var saved = File.ReadAllBytes(path);
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        WritePreviewImage(Path.Combine(root, "atlas.png"), Color.Blue);
        archive.Add(AssetTypes.Image, Path.Combine(root, "atlas.png"), "images/atlas.png");
        archive.Add(AssetTypes.Misc, "images/atlas", () => new MemoryStream([1, 2]));
        var registrations = AssetManager.Instance.GetAll().ToArray();
        var sheetRegistrations = Gondwana.Drawing.Tilesheets.TilesheetRegistry.Instance.Names.ToArray();

        using (var session = PreviewSession(archive, AssetTypes.TilesheetDefinition, "definitions/world.gts"))
        {
            var members = session.LoadDefinitions();
            Assert.Equal(new[] { "unrelated", "terrain" }, members.Select(member => member.Identity));
            var preview = session.Load(members[1].Member);
            AssertPreviewColor(preview.Image!, Color.Blue);
            Assert.Same(preview, session.Load(members[1].Member));
            Assert.Throws<InvalidDataException>(() => session.Packages.OpenAsset(path, AssetTypes.Image, "images/atlas"));
            Assert.Throws<InvalidDataException>(() => session.Packages.OpenAsset(path, AssetTypes.Misc, "images/atlas.png"));
        }

        using var stillOpen = archive[AssetTypes.Image, "images/atlas.png"];
        Assert.NotNull(stillOpen);
        Assert.Equal(saved, File.ReadAllBytes(path));
        Assert.Equal(registrations, AssetManager.Instance.GetAll());
        Assert.Equal(sheetRegistrations, Gondwana.Drawing.Tilesheets.TilesheetRegistry.Instance.Names);
    });

    [Fact]
    public void EnhancedPreviewUsesAuthenticatedUnsavedArchiveEvenWithoutADiskFile() => RunSta(root =>
    {
        string path = Path.Combine(root, "unsaved.gaf");
        using var archive = AssetsFile.LoadOrCreate(path, "password", true, register: false);
        WritePreviewImage(Path.Combine(root, "image.png"), Color.Red);
        archive.Add(AssetTypes.Image, Path.Combine(root, "image.png"), "image");
        using var session = PreviewSession(archive, AssetTypes.Image, "image");
        session.Packages.PasswordProvider = _ => throw new Exception("Current archive must not request credentials again.");
        AssertPreviewColor(session.Load(session.Resource).Image!, Color.Red);
        Assert.False(File.Exists(path));
    });

    [Fact]
    public void EnhancedPreviewSelectsGtsMembersAndAppliesAlphaMask() => RunSta(root =>
    {
        string path = CreatePreviewArchive(root, "preview.gaf", Color.LimeGreen);
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        var first = PreviewSheet("first");
        first.Image = new() { AssetEntryName = "images/atlas.png" };
        var second = PreviewSheet("second");
        second.Image = first.Image;
        second.Mask = new() { Red = 50, Green = 205, Blue = 50, Alpha = 255 };
        string gts = Path.Combine(root, "multi.gts");
        TilesheetDefinitionSerializer.Instance.SaveAll(gts, [first, second]);
        archive.Add(AssetTypes.TilesheetDefinition, gts, "multi");
        using var host = new Form { Opacity = 0, ShowInTaskbar = false };
        using var preview = new AssetPreviewControl();
        host.Controls.Add(preview);
        host.Show();
        FinishPreview(preview.ShowAssetAsync(archive, AssetTypes.TilesheetDefinition, "multi", "multi"));
        var definitions = (ToolStripComboBox)Private(preview, "_definitions");
        Assert.True(definitions.Available);
        Assert.Equal(0, definitions.SelectedIndex);
        AssertPreviewColor(Assert.Single(Descendants(preview).OfType<PictureBox>()).Image as Bitmap ?? throw new Exception(), Color.LimeGreen);
        definitions.SelectedIndex = 1;
        FinishPreview(preview.LoadContentAsync());
        var image = (Bitmap)Assert.Single(Descendants(preview).OfType<PictureBox>()).Image!;
        Assert.Equal(0, image.GetPixel(8, 8).A);
        Assert.False(((ToolStripComboBox)Private(preview, "_resources")).Available);
        FinishPreview(preview.ShowAssetAsync(archive, AssetTypes.TilesheetDefinition, "multi", "multi", definitionIndex: 1));
        Assert.Equal(1, definitions.SelectedIndex);
    });

    [Fact]
    public void EnhancedPreviewKeepsExternalAndLooseDependenciesDistinct() => RunSta(root =>
    {
        var current = CreatePreviewArchive(root, "current.gaf", Color.LimeGreen);
        CreatePreviewArchive(root, "external.gaf", Color.Blue);
        WritePreviewImage(Path.Combine(root, "atlas.png"), Color.Red);
        using var archive = AssetsFile.LoadOrCreate(current, null, false, register: false);
        using var session = PreviewSession(archive, AssetTypes.TilesheetDefinition, "definitions/world.gts");
        AssertPreviewColor(session.Load(PreviewSheet("loose")).Image!, Color.Red);
        AssertPreviewColor(session.Load(PreviewSheet("external", "external.gaf")).Image!, Color.Blue);
        AssertPreviewColor(session.Load(PreviewSheet("current", "current.gaf")).Image!, Color.LimeGreen);
    });

    [Fact]
    public void EnhancedPreviewResolvesAnimationSceneAndRepresentativeSpriteWithoutRegistries() => RunSta(root =>
    {
        string path = CreatePreviewArchive(root, "preview.gaf", Color.LimeGreen);
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        using var session = PreviewSession(archive, AssetTypes.AnimationDefinition, "definitions/water.gani");
        var animation = PreviewAnimation("preview.gaf");
        animation.CycleType = CycleType.PingPong;
        animation.Frames.Add(new() { Tilesheet = "terrain", RegionName = "default", DurationSeconds = .2 });
        var animated = session.Load(animation);
        Assert.Equal(2, animated.Frames.Count);
        Assert.All(animated.Frames.Values, frame => AssertPreviewColor(frame!.Value.Image, Color.LimeGreen));
        using var player = new AnimationPreviewControl();
        player.Configure(animation, frame => animated.Frames[frame]);
        Assert.Equal(0, player.CurrentFrameIndex);
        player.Step();
        Assert.Equal(1, player.CurrentFrameIndex);
        player.Step();
        Assert.Equal(0, player.CurrentFrameIndex);
        player.Play();
        player.Visible = false;
        Assert.False(player.IsPlaying);

        var scene = PreviewScene("preview.gaf");
        var spritePath = Path.Combine(root, "actors.gspr");
        SpriteDefinitionSerializer.Instance.SaveAll(spritePath,
            [new() { Key = "hidden" }, new() { Key = "actor", Visible = true, Frame = new() { Tilesheet = "terrain" } }]);
        var authoredSource = SceneSpriteSourceDefinition.Loose("actor", "actors.gspr");
        authoredSource.AssetsFilePath = "unused.gaf";
        authoredSource.AssetEntryName = "unused.gspr";
        scene.SpriteSources.Add(authoredSource);
        scene.Layers[0].Sprites.Add(new() { TemplateKey = "actor", Overrides = new() { NudgeX = 3 } });
        scene.Layers[0].Sprites.Add(new() { TemplateKey = "actor" });
        var scenePreview = session.Load(scene);
        var placements = scenePreview.SceneRenderer!.Placements;
        Assert.Equal(2, placements.Count);
        Assert.Equal(3, placements[0].Sprite.NudgeX);
        Assert.Equal(0, placements[1].Sprite.NudgeX);
        Assert.All(placements, placement => Assert.NotNull(placement.Artwork));
        Assert.False(scenePreview.SceneBounds.IsEmpty);
        using var sceneControl = new SceneAssetPreviewControl(scene, scenePreview.SceneRenderer!, scenePreview.SceneBounds);
        using var host = new Form { Opacity = 0, ShowInTaskbar = false };
        host.Controls.Add(sceneControl);
        AssertRenderedColor(sceneControl, Color.LimeGreen);
        Assert.False(sceneControl.AllowDrop);

        var sprite = new SpriteDefinition
        {
            Key = "hero",
            AnimationKey = "water.flow",
            StartAnimation = true,
            Visible = true,
            AnimationSources = [SpriteAnimationSourceDefinition.Packed("water.flow", "preview.gaf", "definitions/water.gani")]
        };
        var spritePreview = session.Load(sprite);
        AssertPreviewColor(spritePreview.SpriteSource!.Image!, Color.LimeGreen);
        Assert.Equal("hero", spritePreview.Sprite!.Key);
        Assert.Equal("terrain", spritePreview.SpriteFrame!.Tilesheet);
    });

    [Fact]
    public void EnhancedPreviewReportsMissingMalformedAndOversizedContent() => RunSta(root =>
    {
        string path = CreatePreviewArchive(root, "preview.gaf", Color.LimeGreen);
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        archive.Add(AssetTypes.TilesheetDefinition, "bad", () => new MemoryStream([1, 2, 3]));
        using var session = PreviewSession(archive, AssetTypes.TilesheetDefinition, "bad");
        Assert.ThrowsAny<Exception>(() => session.LoadDefinitions());
        Assert.ThrowsAny<Exception>(() => session.Load(PreviewSheet("missing", "missing.gaf")));
        Assert.Throws<InvalidDataException>(() => session.Load(new SceneDefinition
        {
            ID = "large",
            Layers = [new() { ID = "layer", Columns = 1000, Rows = 1000 }]
        }));
        Assert.Throws<InvalidDataException>(() => session.Packages.ReservePreviewImage(5000, 4000));
    });

    [Fact]
    public void EnhancedPreviewRawTextImageAndDeferredVideoRemainAvailable() => RunSta(root =>
    {
        string path = CreatePreviewArchive(root, "preview.gaf", Color.LimeGreen);
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        archive.Add(AssetTypes.Misc, "large.txt", () => new MemoryStream(new byte[70000]));
        archive.Add(AssetTypes.Video, "video.mp4", () => new MemoryStream([0]));

        foreach (var (type, name) in new[] { (AssetTypes.Misc, "large.txt"), (AssetTypes.Video, "video.mp4"), (AssetTypes.Image, "images/atlas.png") })
        {
            using var session = PreviewSession(archive, type, name);
            var content = session.Load(session.Resource);

            if (type == AssetTypes.Image)
                AssertPreviewColor(content.Image!, Color.LimeGreen);
            else if (type == AssetTypes.Video)
                Assert.NotNull(content.Video);
            else
                Assert.Contains("truncated", content.Metadata);
        }
    });

    [Fact]
    public void EnhancedPreviewGsndSelectionDefersAudioAndHonorsExtensionlessSourceSettings() => RunSta(root =>
    {
        string path = Path.Combine(root, "audio.gaf");
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        archive.Add(AssetTypes.Audio, "sound", () => new MemoryStream([1, 2, 3]));
        using var session = PreviewSession(archive, AssetTypes.AudioDefinition, "sounds");
        var resource = new AudioResourceDefinition
        {
            Key = "effect",
            SourceKind = AudioResourceSourceKind.PackedAsset,
            AssetEntryName = "sound",
            SourceExtension = ".ogg",
            Volume = .4f,
            Pan = -.3f,
            PlaybackSpeed = 1.5f,
            IsLooping = true
        };
        var definition = new AudioDefinition { Key = "effects", Resources = [resource] };
        var source = session.Load(definition, resource).Audio!;
        var backend = new PreviewAudioBackend();
        using var player = new AudioPreviewControl(backend);
        player.Configure(source);
        Assert.Empty(backend.Handles);
        FinishPreview(player.PlayAsync());
        Assert.Equal(".ogg", backend.Format);
        var handle = Assert.Single(backend.Handles);
        Assert.Equal(.4f, handle.Volume);
        Assert.Equal(-.3f, handle.Pan);
        Assert.Equal(1.5f, handle.PlaybackSpeed);
        Assert.False(handle.IsLooping);
        var bar = (ToolStrip)Private(player, "_bar");
        bar.Items[1].PerformClick();
        Assert.Equal(AudioPlaybackState.Paused, handle.State);
        FinishPreview(player.PlayAsync());
        Assert.Equal(AudioPlaybackState.Playing, handle.State);
        player.Stop();
        Assert.True(handle.Disposed);
        Assert.True(handle.Stopped);
        Assert.Null(Private(player, "_handle"));
    });

    [Fact]
    public void EnhancedPreviewAudioUriIsExplicitAndErrorsStayInline() => RunSta(_ =>
    {
        var backend = new PreviewAudioBackend();
        using var player = new AudioPreviewControl(backend);
        player.Configure(new("remote", "https://invalid.test/audio", "", null, "https://invalid.test/audio"));
        Assert.Equal(0, backend.UriRequests);
        FinishPreview(player.PlayAsync());
        Assert.Equal(1, backend.UriRequests);
        Assert.Contains("unsupported", ((Label)Private(player, "_status")).Text);
    });

    [Theory]
    [InlineData("replace")]
    [InlineData("hide")]
    [InlineData("dispose")]
    public void EnhancedPreviewLateAudioHandlesAreReleased(string action) => RunSta(_ =>
    {
        using var opened = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var backend = new PreviewAudioBackend
        {
            BeforeOpen = () =>
        {
            opened.Set();
            Assert.True(release.Wait(TimeSpan.FromSeconds(10)));
        }
        };
        using var player = new AudioPreviewControl(backend);
        player.Configure(new("sound", "sound.wav", ".wav", () => [1], null));
        Task play = player.PlayAsync();
        Assert.True(opened.Wait(TimeSpan.FromSeconds(10)));

        if (action == "dispose")
            player.Dispose();
        else if (action == "hide")
            player.Visible = false;
        else
            player.Configure(null);

        release.Set();
        FinishPreview(play);
        Assert.True(Assert.Single(backend.Handles).Disposed);
        Assert.False(backend.Handles[0].Played);
    });

    [Fact]
    public void EnhancedPreviewSelectionChangeCannotInstallAnOldResult() => RunSta(root =>
    {
        string path = CreatePreviewArchive(root, "preview.gaf", Color.LimeGreen);
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        using var host = new Form { Opacity = 0, ShowInTaskbar = false };
        using var preview = new AssetPreviewControl();
        host.Controls.Add(preview);
        host.Show();
        Task old = preview.ShowAssetAsync(archive, AssetTypes.Image, "images/atlas.png", "old");
        Task newer = preview.ShowAssetAsync(archive, AssetTypes.Video, "metadata-only", "new");
        FinishPreview(Task.WhenAll(old, newer));
        Assert.Empty(Descendants(preview).OfType<PictureBox>());
        Assert.StartsWith("new", ((TextBoxBase)Private(preview, "_details")).Text);
        Assert.Single(Descendants(preview).OfType<VideoPreviewControl>());
        preview.Visible = false;
        Assert.Null(Private(preview, "_session"));
    });

    [Fact]
    public void EnhancedPreviewGsndEditorProvidesPlayerWithoutDirtyingDocument() => RunSta(root =>
    {
        var path = Path.Combine(root, "sounds.gsnd");
        AudioDefinitionSerializer.Instance.Save(path, new AudioDefinition
        {
            Key = "sounds",
            Resources = [new() { Key = "sample", FilePath = "missing.wav" }]
        });
        var document = AudioDocument.Open(path);
        using var editor = new AudioEditorControl(document);
        using var host = new Form { Opacity = 0, ShowInTaskbar = false };
        host.Controls.Add(editor);
        host.Show();
        ((ListView)Private(editor, "_resources")).Items[0].Selected = true;
        Application.DoEvents();
        Assert.NotNull(Private(editor, "_audioSession"));
        Assert.NotNull(Private(Private(editor, "_audioPreview"), "_source"));
        Assert.False(document.IsDirty);
        Assert.Contains("Preview", AudioEditorControl.PaneNames);
    });

    [Fact]
    public void EnhancedPreviewGsndDropdownsChooseFirstDefinitionAndResourceWithoutPlayback() => RunSta(root =>
    {
        var gsnd = Path.Combine(root, "sounds.gsnd");
        AudioDefinitionSerializer.Instance.SaveAll(gsnd,
        [
            new AudioDefinition
            {
                Key = "effects", Resources =
                [
                    new() { Key = "first", FilePath = "first.wav" },
                    new() { Key = "second", FilePath = "second.wav" }
                ]
            },
            new AudioDefinition { Key = "music", Resources = [new() { Key = "theme", FilePath = "theme.ogg" }] }
        ]);
        var path = Path.Combine(root, "audio.gaf");
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        archive.Add(AssetTypes.AudioDefinition, gsnd, "sounds");
        using var host = new Form { Opacity = 0, ShowInTaskbar = false };
        using var preview = new AssetPreviewControl();
        host.Controls.Add(preview);
        host.Show();
        FinishPreview(preview.ShowAssetAsync(archive, AssetTypes.AudioDefinition, "sounds", "sounds"));
        var definitions = (ToolStripComboBox)Private(preview, "_definitions");
        var resources = (ToolStripComboBox)Private(preview, "_resources");
        Assert.Equal(0, definitions.SelectedIndex);
        Assert.Equal(0, resources.SelectedIndex);
        Assert.True(definitions.Available);
        Assert.True(resources.Available);
        Assert.Equal("first", Source().Key);
        resources.SelectedIndex = 1;
        FinishPreview(preview.LoadContentAsync());
        Assert.Equal("second", Source().Key);
        definitions.SelectedIndex = 1;
        FinishPreview(preview.LoadContentAsync());
        Assert.False(resources.Available);
        Assert.Equal("theme", Source().Key);
        Assert.Null(Private(Assert.Single(Descendants(preview).OfType<AudioPreviewControl>()), "_handle"));

        FinishPreview(preview.ShowAssetAsync(archive, AssetTypes.AudioDefinition, "sounds", "sounds", resourceIndex: 1));
        Assert.Equal("second", Source().Key);

        AudioPreviewSource Source() => (AudioPreviewSource)Private(
            Assert.Single(Descendants(preview).OfType<AudioPreviewControl>()), "_source");
    });

    [Fact]
    public void EnhancedPreviewExternalProtectedDependenciesUseCatalogCredentials() => RunSta(root =>
    {
        WritePreviewImage(Path.Combine(root, "atlas.png"), Color.LimeGreen);
        var lockedPath = Path.Combine(root, "locked.gaf");

        using (var locked = AssetsFile.LoadOrCreate(lockedPath, "secret", true, register: false))
        {
            locked.Add(AssetTypes.Image, Path.Combine(root, "atlas.png"), "images/atlas.png");
            locked.Save();
        }

        using var archive = AssetsFile.LoadOrCreate(Path.Combine(root, "current.gaf"), null, false, register: false);
        using var session = PreviewSession(archive, AssetTypes.TilesheetDefinition, "sheet");
        int requests = 0;
        session.Packages.PasswordProvider = _ =>
        {
            requests++;
            return "secret";
        };
        var sheet = PreviewSheet("locked", "locked.gaf");
        AssertPreviewColor(session.Load(sheet).Image!, Color.LimeGreen);
        AssertPreviewColor(session.Load(sheet).Image!, Color.LimeGreen);
        Assert.Equal(1, requests);
        Assert.Equal("secret", session.Packages.CachedPassword(lockedPath));
    });

    [Fact]
    public void EnhancedPreviewDoesNotDirtyGafEditorAndReleasesActiveAudioOnHide() => RunSta(root =>
    {
        var path = CreatePreviewArchive(root, "assets.gaf", Color.LimeGreen);
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        using var editor = new AssetEditorControl(archive);
        using var host = new Form { Opacity = 0, ShowInTaskbar = false };
        host.Controls.Add(editor);
        host.Show();
        Application.DoEvents();
        var preview = (AssetPreviewControl)Private(editor, "_assetPreview");
        FinishPreview(preview.ShowAssetAsync(archive, AssetTypes.Image, "images/atlas.png", "image"));
        Assert.False(editor.IsDirty);

        var backend = new PreviewAudioBackend();
        using var audio = new AudioPreviewControl(backend);
        host.Controls.Add(audio);
        audio.Configure(new("raw", "raw.wav", ".wav", () => [1], null));
        FinishPreview(audio.PlayAsync());
        var handle = Assert.Single(backend.Handles);
        Assert.True(handle.Played);
        audio.Visible = false;
        Assert.True(handle.Stopped);
        Assert.True(handle.Disposed);
        Assert.False(editor.IsDirty);
    });

    [Fact]
    public void EnhancedPreviewDocumentSwitchDeactivatesEvenVisibleSplitDocuments() => RunSta(root =>
    {
        using var studio = Host(root);
        var first = studio.NewDocument("gaf", Path.Combine(root, "first.gaf"));
        var second = studio.NewDocument("gaf", Path.Combine(root, "second.gaf"));
        first.Activate();
        Application.DoEvents();
        Assert.True((bool)Private(first.Document.Editor, "_previewActive"));
        second.Activate();
        Application.DoEvents();
        Assert.False((bool)Private(first.Document.Editor, "_previewActive"));
        Assert.True((bool)Private(second.Document.Editor, "_previewActive"));
        Assert.Null(Private(Private(first.Document.Editor, "_assetPreview"), "_session"));
    });

    private static AssetPreviewSession PreviewSession(AssetsFile archive, AssetTypes type, string entry)
    {
        var packages = new AssetPackageCatalog
        {
            OpenAssetOverride = (path, expected, name) => string.Equals(path, archive.SourcePath, StringComparison.OrdinalIgnoreCase)
                ? AssetPackageCatalog.OpenExactAsset(archive, expected, name)
                : null
        };
        return new(new(archive.SourcePath!, type, entry), packages, CancellationToken.None);
    }

    private static void FinishPreview(Task task)
    {
        var context = SynchronizationContext.Current;
        var watch = Stopwatch.StartNew();

        while (!task.IsCompleted && watch.Elapsed < TimeSpan.FromSeconds(15))
        {
            Application.DoEvents();
            Thread.Sleep(1);
        }

        SynchronizationContext.SetSynchronizationContext(context);
        Assert.True(task.IsCompleted, "Preview operation timed out.");
        task.GetAwaiter().GetResult();
    }

    private sealed class PreviewAudioBackend : IAudioBackend
    {
        public string Name => "Test double";
        internal List<PreviewAudioHandle> Handles { get; } = [];
        internal string? Format { get; private set; }
        internal int UriRequests { get; private set; }
        internal Action? BeforeOpen { get; init; }
        internal Action? BeforeSeek { get; init; }
        internal Action<byte[], string>? Decode { get; init; }

        public IAudioPlaybackHandle CreateFromBytes(string key, byte[] data, string fileNameOrExtension, float volume, float pan, float playbackSpeed)
        {
            BeforeOpen?.Invoke();
            Decode?.Invoke(data, fileNameOrExtension);
            Format = fileNameOrExtension;
            var handle = new PreviewAudioHandle { Volume = volume, Pan = pan, PlaybackSpeed = playbackSpeed, BeforeSeek = BeforeSeek };
            Handles.Add(handle);
            return handle;
        }

        public IAudioPlaybackHandle CreateFromUri(string key, string uri, float volume, float pan, float playbackSpeed)
        {
            UriRequests++;
            throw new NotSupportedException("URI unsupported by test backend.");
        }
    }

    private sealed class PreviewAudioHandle : IAudioPlaybackHandle
    {
        public event EventHandler? PlaybackCompleted { add { } remove { } }
        public AudioPlaybackState State { get; private set; }
        public TimeSpan CurrentTime { get; private set; }
        public TimeSpan Duration => TimeSpan.FromSeconds(30);
        public bool IsLooping { get; set; }
        public float Volume { get; set; }
        public float Pan { get; set; }
        public float PlaybackSpeed { get; set; }
        public string? TemporaryFilePath => null;
        internal bool Disposed { get; private set; }
        internal bool Played { get; private set; }
        internal bool Stopped { get; private set; }
        internal Action? BeforeSeek { get; init; }

        public void Play(bool fromStart = true)
        {
            Played = true;
            State = AudioPlaybackState.Playing;
        }

        public void Pause() => State = AudioPlaybackState.Paused;
        public void Resume() => State = AudioPlaybackState.Playing;
        public void Seek(TimeSpan position)
        {
            BeforeSeek?.Invoke();
            CurrentTime = position;
        }

        public void Stop()
        {
            Stopped = true;
            State = AudioPlaybackState.Stopped;
            CurrentTime = TimeSpan.Zero;
        }

        public void Dispose() => Disposed = true;
    }
}
