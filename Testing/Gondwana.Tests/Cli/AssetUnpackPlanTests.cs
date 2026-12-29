using System.Text;
using Gondwana.Assets;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tests.Cli;

public sealed partial class SemanticAssetPackTests
{
    [Fact]
    public void UnpackAllRestoresCrossFolderReferencesAndLeavesBothPackagesIntact()
    {
        var art = Directory.CreateDirectory(Path.Combine(Source, "art")).FullName;
        var image = Path.Combine(art, "tower.png");
        Image("art/tower.png");
        var bytes = File.ReadAllBytes(image);
        var sheet = Path.Combine(Source, "tower.gts");
        TilesheetDefinitionSerializer.Instance.Save(sheet, Sheet("tower", "art/tower.png"));
        var game = Path.Combine(Source, "game.gaf");
        var media = Path.Combine(art, "art.gaf");
        AssetPackAllPlan.Create(Source, game, ActiveDefinitions, includeSubdirectories: true).Relocation!.Commit();
        var originalGame = File.ReadAllBytes(game);
        var originalMedia = File.ReadAllBytes(media);
        Assert.False(File.Exists(image));
        Assert.False(File.Exists(sheet));

        var single = AssetUnpackPlan.Create(game);
        Assert.Equal(sheet, Assert.Single(single.Outputs));
        single.Commit();
        Assert.False(File.Exists(image));
        var packed = TilesheetDefinitionSerializer.Instance.Load(sheet).Image;
        Assert.Equal("tower.png", packed.AssetEntryName);
        Assert.Equal(media, Path.GetFullPath(packed.AssetsFilePath!, Source));

        var all = AssetUnpackPlan.Create(Source);
        Assert.Equal(2, all.Archives.Count);
        Assert.Equal(2, all.Outputs.Count);
        Assert.Equal(1, all.Replacements);
        all.Commit();
        var restored = TilesheetDefinitionSerializer.Instance.Load(sheet).Image;
        Assert.Null(restored.AssetEntryName);
        Assert.Equal(image, Path.GetFullPath(restored.FilePath!, Source));
        Assert.Equal(bytes, File.ReadAllBytes(image));
        Assert.Equal(originalGame, File.ReadAllBytes(game));
        Assert.Equal(originalMedia, File.ReadAllBytes(media));
        Assert.Empty(AssetUnpackPlan.Create(Source).Outputs);
    }

    [Fact]
    public void UnpackAllPreservesEntryPathsAndRejectsStaleReplacements()
    {
        Archive((AssetTypes.Misc, "docs/readme.txt", [1]), (AssetTypes.Misc, "config.json", [2]));
        var root = Path.GetDirectoryName(Output)!;
        var nested = Path.Combine(root, "docs", "readme.txt");
        var config = Path.Combine(root, "config.json");
        File.WriteAllBytes(config, [4]);
        var original = File.ReadAllBytes(Output);
        var plan = AssetUnpackPlan.Create(root);
        Assert.Equal(1, plan.Replacements);
        Assert.False(File.Exists(nested));
        File.WriteAllBytes(config, [5]);
        Assert.Throws<IOException>(() => plan.Commit());
        Assert.Equal(new byte[] { 5 }, File.ReadAllBytes(config));
        Assert.False(File.Exists(nested));

        var update = AssetUnpackPlan.Create(root);
        update.Commit();
        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(nested));
        Assert.Equal(new byte[] { 2 }, File.ReadAllBytes(config));
        Assert.Equal(original, File.ReadAllBytes(Output));
    }

    [Fact]
    public void UnpackAllQualifiesCollisionsAndReservesEveryOriginalName()
    {
        Archive((AssetTypes.Misc, "same.bin", [1]), (AssetTypes.Misc, "same.game.bin", [2]),
            (AssetTypes.Misc, "shared.bin", [3]));
        var root = Path.GetDirectoryName(Output)!;

        using (var second = AssetsFile.LoadOrCreate(Path.Combine(root, "other.gaf"), null, false, register: false))
        {
            using var stream = new MemoryStream([3]);
            second.Add(AssetTypes.Image, "same.bin", stream);
            using var shared = new MemoryStream([3]);
            second.Add(AssetTypes.Image, "shared.bin", shared);
            second.Save();
        }

        var plan = AssetUnpackPlan.Create(root);
        Assert.Equal(4, plan.Outputs.Count);
        plan.Commit();
        Assert.False(File.Exists(Path.Combine(root, "same.bin")));
        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(Path.Combine(root, "same.game.2.bin")));
        Assert.Equal(new byte[] { 2 }, File.ReadAllBytes(Path.Combine(root, "same.game.bin")));
        Assert.Equal(new byte[] { 3 }, File.ReadAllBytes(Path.Combine(root, "same.other.bin")));
        Assert.Equal(new byte[] { 3 }, File.ReadAllBytes(Path.Combine(root, "shared.bin")));
    }

    [Fact]
    public void UnpackAllRoutesEachLooseDefinitionToItsOwnQualifiedMedia()
    {
        var sheet = Sheet("tower", "unused");
        sheet.Image = new() { AssetEntryName = "shared.png" };
        var json = Encoding.UTF8.GetBytes(TilesheetDefinitionSerializer.Instance.ToJson(sheet));
        Archive((AssetTypes.TilesheetDefinition, "tiles.gts", json), (AssetTypes.Image, "shared.png", [1]));
        var root = Path.GetDirectoryName(Output)!;

        using (var second = AssetsFile.LoadOrCreate(Path.Combine(root, "other.gaf"), null, false, register: false))
        {
            using var document = new MemoryStream(json);
            using var image = new MemoryStream([2]);
            second.Add(AssetTypes.TilesheetDefinition, "tiles.gts", document);
            second.Add(AssetTypes.Image, "shared.png", image);
            second.Save();
        }

        AssetUnpackPlan.Create(root).Commit();

        foreach (var (archive, expected) in new[] { ("game", (byte)1), ("other", (byte)2) })
        {
            var copy = TilesheetDefinitionSerializer.Instance.Load(Path.Combine(root, $"tiles.{archive}.gts"));
            Assert.Equal($"shared.{archive}.png", copy.Image.FilePath);
            Assert.Equal(expected, Assert.Single(File.ReadAllBytes(Path.Combine(root, copy.Image.FilePath!))));
        }
    }

    [Fact]
    public void UnpackRewritesSharedAndDistinctTargetsInOneDocument()
    {
        var sheets = new[] { Sheet("wall", ""), Sheet("gate", ""), Sheet("tower", "") };
        sheets[0].Image = new() { AssetEntryName = "shared.png" };
        sheets[1].Image = new() { AssetEntryName = "shared.png" };
        sheets[2].Image = new() { AssetEntryName = "tower.png" };
        var serializer = TilesheetDefinitionSerializer.Instance;
        var json = serializer.ToDocumentJson(new() { Definitions = [.. sheets] });
        Archive(
            (AssetTypes.TilesheetDefinition, "tiles.gts", Encoding.UTF8.GetBytes(json)),
            (AssetTypes.Image, "shared.png", [1]),
            (AssetTypes.Image, "tower.png", [2]),
            (AssetTypes.Image, "unrelated.png", [3]));

        AssetUnpackPlan.Create(Output).Commit();

        var root = Path.GetDirectoryName(Output)!;
        var copy = serializer.FromDocumentJson(File.ReadAllText(Path.Combine(root, "tiles.gts")));
        Assert.Equal(new[] { "shared.png", "shared.png", "tower.png" }, copy.Definitions.Select(sheet => sheet.Image.FilePath));
        Assert.All(copy.Definitions, sheet => Assert.Null(sheet.Image.AssetEntryName));
        Assert.Equal(new byte[] { 3 }, File.ReadAllBytes(Path.Combine(root, "unrelated.png")));
    }

    [Fact]
    public void UnpackAllRollsBackAcrossFoldersIncludingEncryptedPackages()
    {
        Archive((AssetTypes.Misc, "existing.txt", [1]));
        var root = Path.GetDirectoryName(Output)!;
        var nested = Directory.CreateDirectory(Path.Combine(root, "nested")).FullName;
        var protectedFile = Path.Combine(nested, "extra.GAF");
        var existing = Path.Combine(root, "existing.txt");
        File.WriteAllBytes(existing, [9]);

        using (var archive = AssetsFile.LoadOrCreate(protectedFile, "password", true, register: false))
        {
            using var stream = new MemoryStream([2]);
            archive.Add(AssetTypes.Misc, "example.txt", stream);
            archive.Save();
        }

        var original = File.ReadAllBytes(protectedFile);
        var plan = AssetUnpackPlan.Create(root, path =>
        {
            Assert.Equal(protectedFile, path);
            return "password";
        });

        Assert.Equal(2, plan.Outputs.Count);
        Assert.Throws<IOException>(() => plan.Commit((stage, index) =>
        {
            if (stage == "install" && index == 2)
                throw new IOException("Simulated second install failure.");
        }));
        Assert.Equal(new byte[] { 9 }, File.ReadAllBytes(existing));
        Assert.False(File.Exists(Path.Combine(nested, "example.txt")));
        Assert.Equal(original, File.ReadAllBytes(protectedFile));
        Assert.Empty(Directory.GetFiles(root, ".gondwana-*", SearchOption.AllDirectories));
    }

    [Fact]
    public void UnpackCannotOverwriteAnArchiveOrExternalDependency()
    {
        Archive((AssetTypes.Misc, "game.gaf", [1]));
        var original = File.ReadAllBytes(Output);
        Assert.Throws<IOException>(() => AssetUnpackPlan.Create(Output));
        Assert.Equal(original, File.ReadAllBytes(Output));
        File.Delete(Output);
        var target = Path.Combine(Path.GetDirectoryName(Output)!, "image.png");
        File.WriteAllBytes(target, [5]);
        var json = TilesheetDefinitionSerializer.Instance.ToJson(Sheet("tiles", "image.png"));
        Archive((AssetTypes.TilesheetDefinition, "tiles.gts", Encoding.UTF8.GetBytes(json)),
            (AssetTypes.Image, "image.png", [1]));
        Assert.Throws<IOException>(() => AssetUnpackPlan.Create(Output));
        Assert.Equal(new byte[] { 5 }, File.ReadAllBytes(target));
    }
}
