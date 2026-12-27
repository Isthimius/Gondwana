using System.Text;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tooling.Studio.WinForms.Tests;

public sealed partial class CompositionTests
{
    [Fact]
    public void GafCopyRedirectsOnlyExactReferencesAndUndoesTheEntireCopy() => RunSta(root =>
    {
        var artPath = Path.Combine(root, "art.gaf");
        using var source = AssetsFile.LoadOrCreate(artPath, null, false, register: false);
        AddCopyFixture(source, "sheets/bee.gts", """
            {"Name":"bee", "Image":{"AssetEntryName":"bee.png"},
             "Regions":[{"Name":"row","Area":"0, 0, 1, 1","TileSize":"1, 1"}]}
            """);

        using (var image = new Bitmap(1, 1))
        using (var bytes = new MemoryStream())
        {
            image.Save(bytes, System.Drawing.Imaging.ImageFormat.Png);
            bytes.Position = 0;
            source.Add(AssetTypes.Image, "bee.png", bytes);
        }

        source.Save();
        var original = File.ReadAllBytes(artPath);
        using var draft = AssetsFile.LoadOrCreate(Path.Combine(root, "game.gaf"), null, false, register: false);
        AddCopyFixture(draft, "bee.gani", """
            {"Key":"bee.still","ThrottleTime":0.1,
             "TilesheetSources":[{"Tilesheet":"bee","Kind":"PackedDefinitionFile",
              "AssetsFilePath":"art.gaf","AssetEntryName":"sheets/bee.gts"}],
             "Frames":[{"Tilesheet":"bee","RegionName":"row","XTile":0,"YTile":0}]}
            """);
        AddCopyFixture(draft, "other.gts", """
            {"Name":"other","Image":{"AssetsFilePath":"other.gaf","AssetEntryName":"bee.png"},
             "Regions":[{"Name":"row","Area":"0, 0, 1, 1","TileSize":"1, 1"}]}
            """);
        var untouched = CopyFixtureText(draft, "other.gts");
        using var session = new AssetEditSession(draft, initiallySaved: true);
        var sheet = source.GetAllEntries().Single(entry => entry.AssetType == AssetTypes.TilesheetDefinition);
        var plan = AssetImportPlan.CreateCopy(draft, source, [sheet], true, true);
        Assert.Equal(2, plan.AdditionCount);
        Assert.Equal(1, plan.ReplacementCount);
        Assert.Contains("art.gaf", CopyFixtureText(draft, "bee.gani"));
        Assert.Equal(3, session.Import(plan));
        Assert.Contains("game.gaf", CopyFixtureText(draft, "bee.gani"));
        Assert.Contains("game.gaf", CopyFixtureText(draft, "sheets/bee.gts"));
        Assert.Equal(untouched, CopyFixtureText(draft, "other.gts"));
        Assert.Equal(original, File.ReadAllBytes(artPath));
        Assert.False(File.Exists(draft.SourcePath));
        session.History.Undo();
        Assert.Contains("art.gaf", CopyFixtureText(draft, "bee.gani"));
        Assert.Equal(2, draft.GetAllEntries().Count());
        Assert.False(session.History.CanUndo);
        session.History.Redo();
        Assert.Contains("game.gaf", CopyFixtureText(draft, "bee.gani"));
        Assert.Equal(4, draft.GetAllEntries().Count());
        Assert.Equal(0, AssetImportPlan.CreateCopy(draft, source, [sheet], true, true).Apply());
    });

    [Fact]
    public void GafCopyFollowsLogicalAndPhysicalDependenciesOnceFromTheLiveSource() => RunSta(root =>
    {
        using var source = AssetsFile.LoadOrCreate(Path.Combine(root, "source.gaf"), null, false, register: false);
        using var draft = AssetsFile.LoadOrCreate(Path.Combine(root, "target.gaf"), null, false, register: false);
        AddCopyFixture(source, "bee.gani", """
            {"Key":"bee.still","ThrottleTime":0.1,
             "Frames":[{"Tilesheet":"bee","RegionName":"row","XTile":0,"YTile":0}]}
            """);
        AddCopyFixture(source, "sheets/actors.gts", """
            {"Name":"bee", "Image":{"AssetEntryName":"art/bee.png"},
             "Regions":[{"Name":"row","Area":"0, 0, 1, 1","TileSize":"1, 1"}]}
            """);
        var animation = source.GetAllEntries().Single(item => item.AssetType == AssetTypes.AnimationDefinition);
        Assert.ThrowsAny<IOException>(() => AssetImportPlan.CreateCopy(draft, source, [animation], true, true));
        Assert.Empty(draft.GetAllEntries());
        source.Add(AssetTypes.Image, "art/bee.png", () => new MemoryStream([1, 2, 3]));
        var plan = AssetImportPlan.CreateCopy(draft, source, [animation], true, true);
        Assert.Equal(3, plan.Apply());
        Assert.Contains("target.gaf", CopyFixtureText(draft, "bee.gani"));
        Assert.Contains("sheets/actors.gts", CopyFixtureText(draft, "bee.gani"));
        Assert.Contains("target.gaf", CopyFixtureText(draft, "sheets/actors.gts"));
        Assert.Contains(draft.GetAllEntries(), entry => entry.AssetName == "art/bee.png");
    });

    [Fact]
    public void GafCopyCanKeepDependenciesExternalAndCopyThemSeparately() => RunSta(root =>
    {
        var subdirectory = Directory.CreateDirectory(Path.Combine(root, "shared")).FullName;
        var sound = Path.Combine(subdirectory, "chime.wav");
        File.WriteAllBytes(sound, [1, 2, 3]);
        using var source = AssetsFile.LoadOrCreate(Path.Combine(subdirectory, "art.gaf"), null, false, register: false);
        AddCopyFixture(source, "clips.gsnd", """
            {"Key":"clips","Resources":[{"Key":"clip","SourceKind":"LooseFile","FilePath":"chime.wav"}]}
            """);
        using var destination = AssetsFile.LoadOrCreate(Path.Combine(root, "game.gaf"), null, false, register: false);
        var plan = AssetImportPlan.CreateCopy(destination, source, source.GetAllEntries(), false, false);
        Assert.Equal(1, plan.Apply());
        Assert.Contains("shared", CopyFixtureText(destination, "clips.gsnd"));

        var loose = new AssetLocation(AssetTypes.Audio, sound);
        Assert.Equal(1, AssetImportPlan.CreateCopy(destination, loose, true, false).Apply());
        Assert.Contains("shared", CopyFixtureText(destination, "clips.gsnd"));
        Assert.Equal(1, AssetImportPlan.CreateCopy(destination, loose, true, true).Apply());
        Assert.Contains("game.gaf", CopyFixtureText(destination, "clips.gsnd"));
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(sound));
    });

    [Fact]
    public void GafCopyRejectsConflictsAndStalePlansWithoutMutatingDrafts() => RunSta(root =>
    {
        using var source = AssetsFile.LoadOrCreate(Path.Combine(root, "art.gaf"), null, false, register: false);
        using var destination = AssetsFile.LoadOrCreate(Path.Combine(root, "game.gaf"), null, false, register: false);
        AddCopyFixture(source, "actors.gspr", """{"Key":"bee"}""");
        var selected = source.GetAllEntries().ToArray();
        var planned = AssetImportPlan.CreateCopy(destination, source, selected, true, true);
        AddCopyFixture(destination, "other.gspr", """{"Key":"BEE"}""");
        Assert.Throws<InvalidOperationException>(() => planned.Apply());
        Assert.Throws<InvalidDataException>(() => AssetImportPlan.CreateCopy(destination, source, selected, true, true));
        Assert.Throws<InvalidDataException>(() => AssetImportPlan.CreateCopy(source, source, selected, true, true));
        Assert.Single(destination.GetAllEntries());
        AddCopyFixture(destination, "actors.gspr", """{"Key":"beetle"}""");
        Assert.Throws<InvalidDataException>(() => AssetImportPlan.CreateCopy(destination, source, selected, false, false));
        Assert.Equal("""{"Key":"beetle"}""", CopyFixtureText(destination, "actors.gspr"));
        Assert.Equal("""{"Key":"bee"}""", CopyFixtureText(source, "actors.gspr"));
    });

    private static void AddCopyFixture(AssetsFile archive, string name, string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        archive.Add(AssetImportPlan.InferType(name), name, stream);
    }

    private static string CopyFixtureText(AssetsFile archive, string name)
    {
        using var stream = archive.Get(AssetImportPlan.InferType(name), name);
        using var reader = new StreamReader(stream!);
        return reader.ReadToEnd();
    }
}
