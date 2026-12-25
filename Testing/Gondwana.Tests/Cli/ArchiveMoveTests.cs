using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Scenes.GSCN;
using Gondwana.Tooling.Assets;
using ICSharpCode.SharpZipLib.Zip;

namespace Gondwana.Tests.Cli;

public sealed partial class SemanticAssetPackTests
{
    /// <summary>A reviewed move replaces only its typed target and updates loose inbound references.</summary>
    [Fact]
    public void ArchiveMoveReplacesOnlySelectedTypeAndPreservesEncryption()
    {
        Image("tower.png");
        var image = Path.Combine(Source, "tower.png");
        var original = File.ReadAllBytes(image);
        var sheet = Path.Combine(Source, "tiles.gts");
        TilesheetDefinitionSerializer.Instance.Save(sheet, Sheet("terrain", "tower.png"));
        var path = Path.Combine(Source, "game.gaf");

        using (var archive = AssetsFile.LoadOrCreate(
                   path,
                   "secret",
                   true,
                   register: false))
        {
            using var previous = new MemoryStream([1]);
            using var unrelated = new MemoryStream([42]);
            archive.Add(AssetTypes.Image, "tower.png", previous);
            archive.Add(AssetTypes.Misc, "tower.png", unrelated);
            archive.Save();
        }

        var before = File.ReadAllBytes(path);
        AssetImportSource[] sources = [new(image, AssetTypes.Image, "TOWER.png")];
        Assert.Throws<InvalidDataException>(() => AssetRelocationPlan.CreateArchiveMove(Source, path, sources));

        Assert.Throws<InvalidDataException>(() => AssetRelocationPlan.Create(
            Source,
            [new(new(AssetTypes.Image, image), new(AssetTypes.Image, path, "TOWER.png"))],
            _ => "secret"));

        var plan = AssetRelocationPlan.CreateArchiveMove(Source, path, sources, _ => "secret");
        Assert.Equal(1, plan.ReplacementCount);
        Assert.Contains(plan.Preview, line => line.StartsWith("Replace:") && line.Contains("TOWER.png"));
        Assert.Contains(sheet, plan.AffectedFiles);
        Assert.Equal(image, Assert.Single(plan.RetiredFiles));
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal(original, File.ReadAllBytes(image));
        plan.Commit();
        Assert.False(File.Exists(image));
        var reference = TilesheetDefinitionSerializer.Instance.Load(sheet).Image;
        Assert.Null(reference.FilePath);
        Assert.Equal(path, Path.GetFullPath(reference.AssetsFilePath!, Source));
        Assert.Equal("TOWER.png", reference.AssetEntryName, ignoreCase: true);

        using (var zip = new ZipFile(path))
            Assert.All(zip.Cast<ZipEntry>(), entry => Assert.True(entry.AESKeySize > 0));

        using var result = AssetsFile.LoadOrCreate(
            path,
            "secret",
            true,
            register: false);

        var entries = AssetImportPlan.Snapshot(result);
        Assert.Equal(2, entries.Count);
        Assert.Equal(original, entries[new() { AssetType = AssetTypes.Image, AssetName = "tower.png" }]);
        Assert.Equal(new byte[] { 42 }, entries[new() { AssetType = AssetTypes.Misc, AssetName = "tower.png" }]);
    }

    /// <summary>The first move into an empty archive uses the open editor's encryption setting.</summary>
    [Fact]
    public void ArchiveMoveEncryptsFirstEntry()
    {
        var path = Path.Combine(Source, "empty.gaf");
        var loose = Path.Combine(Source, "data.bin");
        File.WriteAllBytes(loose, [42]);

        using (var archive = AssetsFile.LoadOrCreate(path, "secret", true, register: false))
            archive.Save();

        AssetRelocationPlan.CreateArchiveMove(
            Source,
            path,
            [new(loose, AssetTypes.Misc, "data.bin")],
            _ => "secret",
            encryptEmptyArchive: true).Commit();

        Assert.False(File.Exists(loose));
        using var zip = new ZipFile(path);
        Assert.True(Assert.Single(zip.Cast<ZipEntry>()).AESKeySize > 0);
    }

    /// <summary>Moving an image and its sheet together rewrites dependencies in both incoming and retained entries.</summary>
    [Fact]
    public void ArchiveMoveRebasesBatchReferencesAndKeepsUnselectedFiles()
    {
        Image("tower.png");
        var image = Path.Combine(Source, "tower.png");
        var path = Path.Combine(Source, "game.gaf");
        var loose = Path.Combine(Source, "tiles.gts");
        var serializer = TilesheetDefinitionSerializer.Instance;
        serializer.Save(loose, Sheet("first", "tower.png"));
        var related = Path.Combine(Source, "related.gts");
        serializer.Save(related, Sheet("second", "tower.png"));

        using (var archive = AssetsFile.LoadOrCreate(
                   path,
                   null,
                   false,
                   register: false))
        {
            archive.Add(AssetTypes.TilesheetDefinition, related, "related.gts");
            archive.Add(AssetTypes.Image, image, "art.png");
            archive.Save();
        }

        var plan = AssetRelocationPlan.CreateArchiveMove(
            Source,
            path,
            [new(loose, AssetTypes.TilesheetDefinition, "tiles.gts"), new(image, AssetTypes.Image, "art.png")]);

        Assert.Equal(1, plan.ReplacementCount);
        plan.Commit();
        Assert.False(File.Exists(image));
        Assert.False(File.Exists(loose));
        Assert.True(File.Exists(related));
        Assert.Equal("art.png", serializer.Load(related).Image.AssetEntryName);
        using var result = AssetsFile.LoadOrCreate(path);
        Assert.Equal("art.png", serializer.Load(result, "tiles.gts").Image.AssetEntryName);
        Assert.Equal("art.png", serializer.Load(result, "related.gts").Image.AssetEntryName);
    }

    /// <summary>A loose GTS can use an image in the destination and fulfill an existing packed selector.</summary>
    [Fact]
    public void ArchiveMoveValidatesPackedSelectorsAgainstIncomingSheet()
    {
        Image("tower.png");
        var path = Path.Combine(Source, "game.gaf");
        var scene = new SceneDefinition
        {
            ID = "Main",
            TilesheetSources = [SceneTilesheetSourceDefinition.Loose("Untitled", "Untitled.gts")],
            Layers =
            [
                new()
                {
                    ID = "Ground", Columns = 1, Rows = 1,
                    Tiles = [new() { Frame = new() { Tilesheet = "Untitled" } }]
                }
            ]
        };

        using (var archive = AssetsFile.LoadOrCreate(
                   path,
                   null,
                   false,
                   register: false))
        {
            archive.Add(AssetTypes.Image, Path.Combine(Source, "tower.png"), "tower.png");
            using var data = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(SceneDefinitionSerializer.Instance.ToJson(scene)));
            archive.Add(AssetTypes.SceneDefinition, "main.gscn", data);
            archive.Save();
        }

        File.Delete(Path.Combine(Source, "tower.png"));
        var loose = Path.Combine(Source, "Untitled.gts");
        var sheet = Sheet("Untitled", "unused");
        sheet.Image = new() { AssetsFilePath = "game.gaf", AssetEntryName = "tower.png" };
        TilesheetDefinitionSerializer.Instance.Save(loose, sheet);

        AnimationDefinitionSerializer.Instance.Save(
            Path.Combine(Source, "walk.gani"),
            new AnimationDefinition
            {
                Key = "walk",
                ThrottleTime = .2,
                Frames = [new() { Tilesheet = "Untitled" }],
                TilesheetSources = [AnimationTilesheetSourceDefinition.Packed("Untitled", path, "Untitled.gts")]
            });

        AssetImportSource[] sources = [new(loose, AssetTypes.TilesheetDefinition, "Untitled.gts")];
        var first = AssetRelocationPlan.CreateArchiveMove(Source, path, sources);
        Assert.Equal(0, first.ReplacementCount);
        first.Commit();
        Assert.False(File.Exists(loose));
        var before = File.ReadAllBytes(path);
        sheet.Name = "Wrong";
        TilesheetDefinitionSerializer.Instance.Save(loose, sheet);
        Assert.Throws<InvalidDataException>(() => AssetRelocationPlan.CreateArchiveMove(Source, path, sources));
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.True(File.Exists(loose));
        sheet.Name = "Untitled";
        TilesheetDefinitionSerializer.Instance.Save(loose, sheet);
        var replacement = AssetRelocationPlan.CreateArchiveMove(Source, path, sources);
        Assert.Equal(1, replacement.ReplacementCount);
        replacement.Commit();
        Assert.False(File.Exists(loose));
        Assert.True(DefinitionReferenceDiscovery.Scan(Source).IsComplete);
        using var result = AssetsFile.LoadOrCreate(path);
        var source = Assert.Single(SceneDefinitionSerializer.Instance.Load(result, "main.gscn").TilesheetSources);
        Assert.Null(source.GtsPath);
        Assert.Equal("Untitled.gts", source.AssetEntryName, ignoreCase: true);
        var packed = TilesheetDefinitionSerializer.Instance.Load(result, "Untitled.gts");
        Assert.Equal("Untitled", packed.Name);
        Assert.Equal("tower.png", packed.Image.AssetEntryName);
        Assert.Null(packed.Image.FilePath);
        var loaded = Engine.Instance.Serializers.LoadAll(result);
        Assert.Equal("Main", loaded.Scenes["Main"].ID);
        Assert.Single(loaded.Tilesheets);
    }

    /// <summary>Changed loose bytes invalidate a preview, and retirement failures restore all originals.</summary>
    [Fact]
    public void ArchiveMoveRechecksLooseFilesAndRollsBackReplacement()
    {
        var path = Path.Combine(Source, "game.gaf");
        var loose = Path.Combine(Source, "old.bin");
        File.WriteAllBytes(loose, [1]);

        using (var archive = AssetsFile.LoadOrCreate(
                   path,
                   null,
                   false,
                   register: false))
        {
            archive.Add(AssetTypes.Misc, loose, "old.bin");
            archive.Save();
        }

        var before = File.ReadAllBytes(path);
        AssetImportSource[] sources = [new(loose, AssetTypes.Misc, "old.bin")];
        var stale = AssetRelocationPlan.CreateArchiveMove(path, path, sources);
        File.WriteAllBytes(loose, [2]);
        Assert.Throws<IOException>(() => stale.Commit());
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal(new byte[] { 2 }, File.ReadAllBytes(loose));
        var plan = AssetRelocationPlan.CreateArchiveMove(path, path, sources);

        Assert.Throws<IOException>(() => plan.CommitCore(
            (phase, _) =>
            {
                if (phase == "retire")
                    throw new IOException("Retirement interrupted");
            },
            default));

        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal(new byte[] { 2 }, File.ReadAllBytes(loose));
    }

    /// <summary>Unreviewed overwrites and any retirement that would orphan an image reference are rejected.</summary>
    [Fact]
    public void ArchiveMoveRequiresSavedArchiveDistinctFilesAndMatchingTypes()
    {
        Image("tower.png");
        var image = Path.Combine(Source, "tower.png");
        var path = Path.Combine(Source, "game.gaf");
        var source = new AssetImportSource(image, AssetTypes.Image, "tower.png");
        Assert.Throws<FileNotFoundException>(() => AssetRelocationPlan.CreateArchiveMove(Source, path, [source]));

        using (var archive = AssetsFile.LoadOrCreate(
                   path,
                   null,
                   false,
                   register: false))
            archive.Save();

        TilesheetDefinitionSerializer.Instance.Save(Path.Combine(Source, "tiles.gts"), Sheet("terrain", "tower.png"));
        var before = File.ReadAllBytes(path);
        var misc = source with { AssetType = AssetTypes.Misc };
        Assert.Throws<InvalidDataException>(() => AssetRelocationPlan.CreateArchiveMove(Source, path, [source, misc]));
        Assert.Throws<InvalidDataException>(() => AssetRelocationPlan.CreateArchiveMove(Source, path, [misc]));
        Image("other.png");
        var duplicate = new AssetImportSource(Path.Combine(Source, "other.png"), AssetTypes.Image, "TOWER.png");
        Assert.Throws<InvalidDataException>(() => AssetRelocationPlan.CreateArchiveMove(Source, path, [source, duplicate]));
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.True(File.Exists(image));
    }
}
