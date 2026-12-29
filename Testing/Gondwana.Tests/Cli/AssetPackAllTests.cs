using Gondwana.Assets;
using Gondwana.Audio.GSND;
using Gondwana.Drawing.Sprites;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using Gondwana.Video.GVID;
using ICSharpCode.SharpZipLib.Zip;

namespace Gondwana.Tests.Cli;

public sealed partial class SemanticAssetPackTests
{
    private static readonly AssetTypes[] ActiveDefinitions =
    [
        AssetTypes.TilesheetDefinition, AssetTypes.AnimationDefinition, AssetTypes.SceneDefinition,
        AssetTypes.SpriteDefinition, AssetTypes.AudioDefinition
    ];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PackAllReopensSharedAndUnusedMembersWithoutTheWorkingDirectory(bool video)
    {
        Content(explicitSources: false, legacy: false);
        var scenes = SceneDefinitionSerializer.Instance;
        var levels = Path.Combine(Source, "worlds.gscn");
        var world = scenes.LoadDocument(levels);
        world.Definitions[1].Layers[0].Sprites[0].TemplateKey = "actors0";
        scenes.SaveDocument(levels, world);
        var sheets = TilesheetDefinitionSerializer.Instance;
        var tiles = Path.Combine(Source, "tiles.gts");
        var terrain = sheets.LoadDocument(tiles);
        terrain.Definitions[1].Image.FilePath = "art0.png";
        sheets.SaveDocument(tiles, terrain);
        var intro = Path.Combine(Source, "intro.mp4");
        var clips = Path.Combine(Source, "clips.gvid");
        File.WriteAllBytes(intro, [5, 6, 7]);

        VideoDefinitionSerializer.Instance.SaveDocument(clips, new()
        {
            Definitions =
            [
                new()
                {
                    Key = "clips",
                    Resources =
                    [
                        new() { Key = "intro", FilePath = "intro.mp4" },
                        new() { Key = "stream", SourceKind = VideoResourceSourceKind.Uri, SourceUri = "https://example.invalid/movie" }
                    ]
                }
            ]
        });

        var types = video ? [.. ActiveDefinitions, AssetTypes.VideoDefinition] : ActiveDefinitions;
        var plan = AssetPackAllPlan.Create(Source, Output, types);
        Assert.Equal(video ? 6 : 5, plan.DefinitionCount);
        Assert.Equal(video ? 4 : 3, plan.MediaCount);
        Assert.Equal(video ? 0 : 1, plan.SkippedDefinitionCount);
        Assert.True(plan.IsCurrent());
        Assert.False(Directory.Exists(Path.GetDirectoryName(Output)));

        if (video)
            Assert.Contains(plan.Preview, line => line.Contains("https://example.invalid/movie"));

        var move = Assert.IsType<AssetRelocationPlan>(plan.Relocation);
        Assert.All(move.RetiredFiles, path => Assert.True(File.Exists(path)));
        move.Commit();
        Assert.All(move.RetiredFiles, path => Assert.False(File.Exists(path)));
        Assert.True(File.Exists(Path.Combine(Source, "art1.png")));
        Assert.Equal(!video, File.Exists(clips));
        Assert.Equal(!video, File.Exists(intro));
        Assert.Null(AssetPackAllPlan.Create(Source, Output, types).Relocation);

        Directory.Move(Source, Source + "-offline");
        Assert.True(DefinitionReferenceDiscovery.Scan(Output).IsComplete);
        using var archive = AssetsFile.LoadOrCreate(Output, null, false, register: false);
        Assert.Single(archive.GetAllEntries(), entry => entry.AssetType == AssetTypes.Image);
        Assert.DoesNotContain(archive.GetAllEntries(), entry => entry.AssetType == AssetTypes.Misc);
        var loaded = Engine.Instance.Serializers.LoadAll(archive);
        Assert.Equal(2, loaded.Scenes.Count);
        Assert.Equal(2, loaded.Tilesheets.Count);
        Assert.Equal(2, loaded.Cycles.Count);
        Assert.Equal(2, loaded.AudioDefinitions.Count);
        Assert.Equal(2, loaded.SpriteTemplates.Count);
        Assert.NotNull(SpriteManager.Instance.GetTemplate("actors1"));
        var actor = SpriteManager.Instance.GetTemplate("actors0");
        Assert.NotNull(actor);
        Assert.Equal("actors.gspr", actor.DefinitionProvenance?.AssetEntryName);
        Assert.Equal(Output, actor.DefinitionProvenance?.AssetsFilePath);

        foreach (var scene in loaded.Scenes.Values)
        {
            Assert.Equal(Output, scene.DefinitionProvenance?.AssetsFilePath);
            Assert.Equal("worlds.gscn", scene.DefinitionProvenance?.AssetEntryName);
            Assert.Same(actor, Assert.Single(SpriteManager.Instance.AllSprites, sprite => sprite.SceneLayer.Scene == scene).Template);
        }

        if (video)
        {
            var resources = Assert.Single(loaded.Videos).Resources;
            Assert.Equal("intro.mp4", resources[0].AssetEntryName);
            Assert.Equal("https://example.invalid/movie", resources[1].SourceUri);
        }
        else
            Assert.Empty(loaded.Videos);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PackAllRootOnlyRebasesNestedDependenciesAndConsumersWithoutMovingThem(bool existing)
    {
        var art = Directory.CreateDirectory(Path.Combine(Source, "art")).FullName;
        var nested = Path.Combine(art, "nested.gts");
        var external = Path.Combine(art, "external.png");
        Image("shared.png");
        Image(Path.Combine("art", "external.png"));
        var sheets = TilesheetDefinitionSerializer.Instance;
        sheets.Save(Path.Combine(Source, "first.gts"), Sheet("first", "shared.png"));
        sheets.Save(Path.Combine(Source, "second.gts"), Sheet("second", "art/external.png"));
        sheets.Save(nested, Sheet("nested", "../shared.png"));

        if (existing)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Output)!);
            using var archive = AssetsFile.LoadOrCreate(Output, null, false, register: false);
            archive.Save();
        }

        var plan = AssetPackAllPlan.Create(Source, Output, ActiveDefinitions, includeSubdirectories: false);
        Assert.Equal(2, plan.DefinitionCount);
        Assert.Equal(1, plan.MediaCount);
        Assert.Contains(plan.Preview, line => line.Contains("Keep loose dependency") && line.Contains(external));
        Assert.Contains(plan.Preview, line => line.Contains("Update references") && line.Contains(nested));
        var move = Assert.IsType<AssetRelocationPlan>(plan.Relocation);
        Assert.Equal(3, move.RetiredFiles.Count);
        Assert.All(move.RetiredFiles, path => Assert.Equal(Source, Path.GetDirectoryName(path)));
        move.Commit();

        Assert.True(File.Exists(external));
        var inbound = sheets.Load(nested).Image;
        Assert.Equal(Output, Path.GetFullPath(inbound.AssetsFilePath!, art));
        Assert.Equal("shared.png", inbound.AssetEntryName);
        using var packed = AssetsFile.LoadOrCreate(Output, null, false, register: false);
        Assert.Equal(3, packed.GetAllEntries().Count());
        var outbound = sheets.Load(packed, "second.gts").Image;
        Assert.Equal(external, Path.GetFullPath(outbound.FilePath!, Path.GetDirectoryName(Output)!));
    }

    [Fact]
    public void PackAllSeparatesSiblingFoldersAndSkipsDirectoriesWithoutSelectedContent()
    {
        foreach (var folder in new[] { "North", "South" })
        {
            var directory = Directory.CreateDirectory(Path.Combine(Source, folder));
            Image(Path.Combine(folder, "tower.png"));
            TilesheetDefinitionSerializer.Instance.Save(Path.Combine(directory.FullName, "tower.gts"), Sheet(folder, "tower.png"));
        }

        var excluded = Directory.CreateDirectory(Path.Combine(Source, "bin"));
        File.WriteAllText(Path.Combine(excluded.FullName, "ignored.gts"), "not a definition");
        File.WriteAllText(Path.Combine(Source, "Game.cs"), "class Game {}");
        var destination = Path.Combine(Source, "pack.gaf");
        Assert.Null(AssetPackAllPlan.Create(Source, destination, ActiveDefinitions, includeSubdirectories: false).Relocation);
        var plan = AssetPackAllPlan.Create(Source, destination, ActiveDefinitions, includeSubdirectories: true);
        Assert.Equal(2, plan.DefinitionCount);
        Assert.Equal(2, plan.MediaCount);
        Assert.Equal(2, plan.Destinations.Count);
        Assert.Equal(Path.Combine(Source, "North", "North.gaf"), plan.Destination);
        Assert.IsType<AssetRelocationPlan>(plan.Relocation).Commit();
        Assert.False(File.Exists(destination));
        Assert.False(File.Exists(Path.Combine(excluded.FullName, "bin.gaf")));
        Assert.True(File.Exists(Path.Combine(excluded.FullName, "ignored.gts")));
        Assert.True(File.Exists(Path.Combine(Source, "Game.cs")));

        foreach (var folder in new[] { "North", "South" })
        {
            var path = Path.Combine(Source, folder, folder + ".gaf");
            Assert.Contains(path, plan.Destinations);
            Assert.True(File.Exists(path));
            using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
            Assert.Equal(2, archive.GetAllEntries().Count());
            var sheet = TilesheetDefinitionSerializer.Instance.Load(archive, "tower.gts");
            Assert.Equal(folder, sheet.Name);
            Assert.Equal("tower.png", sheet.Image.AssetEntryName);
        }

        Assert.Null(AssetPackAllPlan.Create(Source, destination, ActiveDefinitions).Relocation);
    }

    [Fact]
    public void PackAllUpdatesCrossFolderReferencesAndRollsBackEveryArchiveTogether()
    {
        var art = Directory.CreateDirectory(Path.Combine(Source, "art")).FullName;
        var media = Directory.CreateDirectory(Path.Combine(art, "images")).FullName;
        var destination = Path.Combine(Source, "game.gaf");
        var sheetsPath = Path.Combine(art, "art.gaf");
        var imagesPath = Path.Combine(media, "images.gaf");
        var sheets = TilesheetDefinitionSerializer.Instance;
        var image = Path.Combine(media, "shared.png");
        Image(Path.Combine("art", "images", "shared.png"));
        var root = Path.Combine(Source, "root.gts");
        var nested = Path.Combine(art, "nested.gts");
        sheets.Save(root, Sheet("root", "art/images/shared.png"));
        sheets.Save(nested, Sheet("nested", "images/shared.png"));

        using (var existing = AssetsFile.LoadOrCreate(sheetsPath, "secret", true, register: false))
        {
            using var keep = new MemoryStream([7]);
            existing.Add(AssetTypes.Misc, "keep", keep);
            existing.Add(AssetTypes.TilesheetDefinition, nested, "nested.gts");
            existing.Save();
        }

        var before = File.ReadAllBytes(sheetsPath);
        Assert.Throws<InvalidDataException>(() =>
            AssetPackAllPlan.Create(Source, sheetsPath, ActiveDefinitions, _ => "secret"));

        var plan = AssetPackAllPlan.Create(Source, destination, ActiveDefinitions, path => path == sheetsPath ? "secret" : null);
        Assert.Equal(new[] { destination, sheetsPath, imagesPath }, plan.Destinations);
        Assert.Equal(1, plan.MediaCount);
        Assert.Equal(1, plan.ReplacementCount);
        var relocation = Assert.IsType<AssetRelocationPlan>(plan.Relocation);
        Assert.Throws<IOException>(() => relocation.CommitCore((phase, count) =>
        {
            if (phase == "retire" && count == 2)
                throw new IOException("Fail after installing all three outputs.");
        }, default));

        Assert.Equal(before, File.ReadAllBytes(sheetsPath));
        Assert.False(File.Exists(destination));
        Assert.False(File.Exists(imagesPath));
        Assert.True(File.Exists(root));
        Assert.True(File.Exists(nested));
        Assert.True(File.Exists(image));
        relocation.Commit();
        Assert.False(File.Exists(image));
        Assert.True(DefinitionReferenceDiscovery.Scan(Source, path => path == sheetsPath ? "secret" : null).IsComplete);
        using var rootArchive = AssetsFile.LoadOrCreate(destination, null, false, register: false);
        using var artArchive = AssetsFile.LoadOrCreate(sheetsPath, "secret", true, register: false);
        using var images = AssetsFile.LoadOrCreate(imagesPath, null, false, register: false);
        Assert.Equal("shared.png", Assert.Single(images.GetAllEntries()).AssetName);
        Assert.Contains(artArchive.GetAllEntries(), entry => entry.AssetName == "keep");
        Assert.Equal(imagesPath, Path.GetFullPath(sheets.Load(rootArchive, "root.gts").Image.AssetsFilePath!, Source));
        Assert.Equal(imagesPath, Path.GetFullPath(sheets.Load(artArchive, "nested.gts").Image.AssetsFilePath!, art));
        using var zip = new ZipFile(sheetsPath);
        Assert.All(zip.Cast<ZipEntry>(), entry => Assert.True(entry.AESKeySize > 0));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PackAllProtectsSharedMediaInSkippedVideoDocuments(bool existing)
    {
        var path = Path.Combine(Source, "game.gaf");
        var clips = Path.Combine(Source, "clips.gvid");
        var shared = Path.Combine(Source, "shared.bin");
        var videoOnly = Path.Combine(Source, "intro.mp4");
        File.WriteAllBytes(shared, [1, 2]);
        File.WriteAllBytes(videoOnly, [3, 4]);
        AudioDefinitionSerializer.Instance.Save(Path.Combine(Source, "sounds.gsnd"), new AudioDefinition
        {
            Key = "sounds",
            Resources = [new() { Key = "sample", FilePath = "shared.bin" }]
        });

        VideoDefinitionSerializer.Instance.SaveDocument(clips, new()
        {
            Definitions =
            [
                new()
                {
                    Key = "movies",
                    Resources = [new() { Key = "shared", FilePath = "shared.bin" }, new() { Key = "intro", FilePath = "intro.mp4" }]
                }
            ]
        });

        if (existing)
        {
            using var empty = AssetsFile.LoadOrCreate(path, null, false, register: false);
            empty.Save();
        }

        var plan = AssetPackAllPlan.Create(Source, path, ActiveDefinitions);
        Assert.Equal(1, plan.MediaCount);
        var move = Assert.IsType<AssetRelocationPlan>(plan.Relocation);
        Assert.Contains(clips, move.AffectedFiles);
        Assert.Equal(2, move.RetiredFiles.Count);
        move.Commit();
        Assert.False(File.Exists(shared));
        Assert.True(File.Exists(videoOnly));
        Assert.True(DefinitionReferenceDiscovery.Scan(Source).IsComplete);
        var resources = VideoDefinitionSerializer.Instance.Load(clips).Resources;
        Assert.Equal("shared.bin", resources[0].AssetEntryName);
        Assert.Equal("intro.mp4", resources[1].FilePath);
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        Assert.Contains(archive.GetAllEntries(), entry => entry.AssetType == AssetTypes.Video && entry.AssetName == "shared.bin");
        Assert.Contains(archive.GetAllEntries(), entry => entry.AssetType == AssetTypes.Audio && entry.AssetName == "shared.bin");
    }

    [Fact]
    public void PackAllPreservesProtectedEntriesAndRewritesInboundReferencesInOtherArchives()
    {
        var path = Path.Combine(Source, "destination.gaf");
        var other = Path.Combine(Source, "other.gaf");
        var tower = Path.Combine(Source, "tower.png");
        Image("tower.png");
        var before = File.ReadAllBytes(tower);
        var sheets = TilesheetDefinitionSerializer.Instance;
        var related = Path.Combine(Source, "related.gts");
        sheets.Save(related, Sheet("related", "tower.png"));

        using (var neighbor = AssetsFile.LoadOrCreate(other, null, false, register: false))
        {
            neighbor.Add(AssetTypes.TilesheetDefinition, related, "related.gts");
            neighbor.Add(AssetTypes.Image, tower, "stay.png");
            neighbor.Save();
        }

        File.Delete(related);
        sheets.Save(Path.Combine(Source, "tower.gts"), Sheet("tower", "tower.png"));
        var dependency = Sheet("other", "unused");
        dependency.Image = new() { AssetsFilePath = "other.gaf", AssetEntryName = "stay.png" };
        sheets.Save(Path.Combine(Source, "other.gts"), dependency);

        using (var target = AssetsFile.LoadOrCreate(path, "secret", true, register: false))
        {
            using var old = new MemoryStream([8]);
            using var keep = new MemoryStream([9]);
            target.Add(AssetTypes.Image, "tower.png", old);
            target.Add(AssetTypes.Misc, "tower.png", keep);
            target.Save();
        }

        var saved = File.ReadAllBytes(path);
        Assert.Throws<InvalidDataException>(() => AssetPackAllPlan.Create(Source, path, ActiveDefinitions));
        var prompts = new List<string>();
        var plan = AssetPackAllPlan.Create(Source, path, ActiveDefinitions, file =>
        {
            prompts.Add(file);
            return "secret";
        });

        Assert.Equal(path, Assert.Single(prompts));
        Assert.Equal(1, plan.ReplacementCount);
        Assert.Contains(plan.Preview, line => line.Contains("Replace:") && line.Contains("tower.png"));
        Assert.Contains(plan.Preview, line => line.Contains("Keep packed") && line.Contains("stay.png"));
        Assert.Equal(saved, File.ReadAllBytes(path));
        var move = Assert.IsType<AssetRelocationPlan>(plan.Relocation);
        Assert.Contains(other, move.AffectedFiles);
        move.Commit();
        using var zip = new ZipFile(path);
        Assert.All(zip.Cast<ZipEntry>(), entry => Assert.True(entry.AESKeySize > 0));
        using var result = AssetsFile.LoadOrCreate(path, "secret", true, register: false);
        var entries = AssetImportPlan.Snapshot(result);
        Assert.Equal(before, entries[new() { AssetType = AssetTypes.Image, AssetName = "tower.png" }]);
        Assert.Equal(new byte[] { 9 }, entries[new() { AssetType = AssetTypes.Misc, AssetName = "tower.png" }]);
        Assert.Equal("stay.png", sheets.Load(result, "other.gts").Image.AssetEntryName);
        using var changed = AssetsFile.LoadOrCreate(other, null, false, register: false);
        var inbound = sheets.Load(changed, "related.gts").Image;
        Assert.Equal(path, Path.GetFullPath(inbound.AssetsFilePath!, Source));
        Assert.Equal("tower.png", inbound.AssetEntryName);
        Assert.True(DefinitionReferenceDiscovery.Scan(Source, file => file == path ? "secret" : null).IsComplete);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("obj")]
    public void PackAllBlocksExternalOrExcludedLooseMediaBeforeWriting(string folder)
    {
        var other = Directory.CreateDirectory(Path.Combine(Source, folder));
        var path = Path.Combine(other.FullName, "outside.png");
        File.WriteAllBytes(path, [42]);
        var source = Path.Combine(Source, "tower.gts");
        TilesheetDefinitionSerializer.Instance.Save(source, Sheet("tower", Path.Combine(folder, "outside.png")));
        var error = Assert.Throws<InvalidDataException>(() => AssetPackAllPlan.Create(Source, Output, ActiveDefinitions));
        Assert.Contains(path, error.Message);
        Assert.True(File.Exists(source));
        Assert.True(File.Exists(path));
        Assert.False(File.Exists(Output));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void PackAllResolvesIncomingTemplatesBeforeDiscoveringMedia(bool replace, bool newArchive)
    {
        string path = Path.Combine(Source, "destination.gaf");
        var actors = Path.Combine(Source, "actors.gspr");
        File.WriteAllText(actors, """{ "Key": "tower" }""");

        if (!newArchive)
        {
            using var existing = AssetsFile.LoadOrCreate(path, null, false, register: false);

            if (replace)
                existing.Add(AssetTypes.SpriteDefinition, actors, "actors.gspr");

            existing.Save();
        }

        var scene = """
            { "ID":"castle", "Layers":[{"ID":"actors","Columns":1,"Rows":1,
              "Sprites":[{"TemplateKey":"tower"}]}] }
            """;
        var serializer = SceneDefinitionSerializer.Instance;
        var level = serializer.FromDocumentJson(scene, "castle.gscn");

        if (!replace)
            level.Definitions[0].SpriteSources.Add(SceneSpriteSourceDefinition.Packed("tower", "destination.gaf", "actors.gspr"));

        var loose = Path.Combine(Source, "castle.gscn");
        serializer.SaveDocument(loose, level);
        var plan = AssetPackAllPlan.Create(Source, path, ActiveDefinitions);
        Assert.Equal(replace ? 1 : 0, plan.ReplacementCount);
        Assert.True(File.Exists(actors));
        Assert.True(File.Exists(loose));
        plan.Relocation!.Commit();
        Assert.False(File.Exists(actors));
        Assert.False(File.Exists(loose));
        using var result = AssetsFile.LoadOrCreate(path, null, false, register: false);
        var packed = serializer.LoadDocument(result, "castle.gscn");
        Assert.Equal("actors.gspr", Assert.Single(packed.Definitions[0].SpriteSources).AssetEntryName);
    }

    [Fact]
    public void PackAllRejectsMissingAndAmbiguousInputsWithoutCreatingADestination()
    {
        Content(explicitSources: false, legacy: true);
        var path = Path.Combine(Source, "art0.png");
        File.Delete(path);
        Assert.Throws<InvalidDataException>(() => AssetPackAllPlan.Create(Source, Output, ActiveDefinitions));
        Image("art0.png");
        File.Copy(Path.Combine(Source, "tiles.gts"), Path.Combine(Source, "duplicate.gts"));
        var error = Assert.Throws<InvalidDataException>(() => AssetPackAllPlan.Create(Source, Output, ActiveDefinitions));
        Assert.Contains("terrain0", error.Message);
        Assert.True(File.Exists(path));
        Assert.False(File.Exists(Output));
    }

    [Fact]
    public void PackAllRejectsChangedInputsAndRecoversAfterInterruptedRetirement()
    {
        Content(explicitSources: true, legacy: true);
        var plan = AssetPackAllPlan.Create(Source, Output, ActiveDefinitions);
        var image = Path.Combine(Source, "art0.png");
        File.AppendAllText(image, "changed");
        Assert.False(plan.IsCurrent());
        Assert.Throws<IOException>(() => plan.Relocation!.Commit());
        Assert.False(File.Exists(Output));
        var before = Directory.GetFiles(Source).ToDictionary(path => path, File.ReadAllBytes);
        var fresh = AssetPackAllPlan.Create(Source, Output, ActiveDefinitions);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            AssetPackAllPlan.Create(Source, Output, ActiveDefinitions, cancellation: cancelled.Token));

        Assert.Throws<OperationCanceledException>(() => fresh.Relocation!.Commit(cancelled.Token));
        Assert.Throws<IOException>(() => fresh.Relocation!.CommitCore((phase, count) =>
        {
            if (phase == "retire" && count == 2)
                throw new IOException("Forced retirement failure.");
        }, default));

        Assert.False(File.Exists(Output));
        Assert.Equal(before.Count, Directory.GetFiles(Source).Length);

        foreach (var pair in before)
            Assert.Equal(pair.Value, File.ReadAllBytes(pair.Key));
    }
}
