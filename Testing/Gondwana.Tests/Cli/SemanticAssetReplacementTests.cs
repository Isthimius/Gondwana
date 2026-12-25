using Gondwana.Assets;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tests.Cli;

public sealed partial class SemanticAssetPackTests
{
    private AssetsFile OpenReplacementArchive()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Output)!);
        return AssetsFile.LoadOrCreate(Output, null, false, register: false);
    }

    private AssetImportSource LooseBinary(string name, byte value)
    {
        var path = Path.Combine(Source, name);
        File.WriteAllBytes(path, [value]);
        return new(path, AssetTypes.Misc, name);
    }

    private AssetImportSource LooseAnimation(string name)
    {
        var path = Path.Combine(Source, name + ".gani");

        AnimationDefinitionSerializer.Instance.Save(
            path,
            new AnimationDefinition
            {
                Key = name,
                ThrottleTime = .2,
                Frames = [new() { Tilesheet = "terrain" }]
            });

        return new(path, AssetTypes.AnimationDefinition, Path.GetFileName(path));
    }

    [Fact]
    public void ReviewedImportCombinesTypedReplacementAndAdditionInOneUndoStep()
    {
        using var archive = OpenReplacementArchive();
        using var edits = new AssetEditSession(archive, true);
        var first = LooseBinary("one.bin", 1);
        var second = LooseBinary("two.bin", 2);

        using (var stream = new MemoryStream([9, 8]))
            archive.Add(AssetTypes.Misc, "ONE.bin", stream);

        using (var stream = new MemoryStream([7]))
            archive.Add(AssetTypes.Image, "two.bin", stream);

        Assert.Throws<InvalidDataException>(() => AssetImportPlan.Create(archive, [first], false));
        var plan = AssetImportPlan.CreateWithReplacements(archive, [first, second], false);
        Assert.Equal(1, plan.AdditionCount);
        Assert.Equal(1, plan.ReplacementCount);
        Assert.Contains("Replace: Misc / ONE.bin", plan.Preview);
        Assert.Contains("Add: Misc / two.bin", plan.Preview);

        using (var original = archive.Get(AssetTypes.Misc, first.EntryName))
            Assert.Equal(9, original!.ReadByte());

        Assert.Equal(2, edits.Import(plan));
        Assert.Equal(4, edits.History.RetainedBytes);
        Assert.False(File.Exists(Output));
        Assert.True(File.Exists(first.FilePath));
        Directory.Delete(Source, true);
        edits.History.Undo();
        Assert.False(edits.History.IsDirty);
        Assert.False(edits.History.CanUndo);
        Assert.Equal(2, archive.GetAllEntries().Count());

        using (var restored = archive.Get(AssetTypes.Misc, first.EntryName))
        {
            Assert.Equal(9, restored!.ReadByte());
            Assert.Equal(8, restored.ReadByte());
        }

        edits.History.Redo();

        using (var replaced = archive.Get(AssetTypes.Misc, first.EntryName))
            Assert.Equal(1, replaced!.ReadByte());

        using (var added = archive.Get(AssetTypes.Misc, second.EntryName))
            Assert.Equal(2, added!.ReadByte());

        using (var untouched = archive.Get(AssetTypes.Image, second.EntryName))
            Assert.Equal(7, untouched!.ReadByte());
    }

    [Fact]
    public void ReviewedImportSkipsIdenticalBytesButRejectsAmbiguousDestinations()
    {
        using var archive = OpenReplacementArchive();
        using var edits = new AssetEditSession(archive, true);
        var first = LooseBinary("one.bin", 1);
        var second = LooseBinary("two.bin", 1) with { EntryName = "ONE.BIN" };
        archive.Add(AssetTypes.Misc, first.FilePath);
        var plan = AssetImportPlan.CreateWithReplacements(archive, [first], false);
        Assert.Contains(plan.Preview, line => line.StartsWith("Reuse identical bytes:"));
        Assert.Equal(0, plan.AdditionCount);
        Assert.Equal(0, plan.ReplacementCount);
        Assert.Equal(0, edits.Import(plan));
        Assert.False(edits.History.CanUndo);

        Assert.Throws<InvalidDataException>(() =>
            AssetImportPlan.CreateWithReplacements(archive, [first, second], false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReviewedImportRollsBackBothKindsOfWriteAndRejectsStalePreview(bool useHistory)
    {
        using var archive = OpenReplacementArchive();
        using var edits = new AssetEditSession(archive, true);
        var first = LooseBinary("one.bin", 1);
        var second = LooseBinary("two.bin", 2);

        using (var stream = new MemoryStream([9]))
            archive.Add(AssetTypes.Misc, first.EntryName, stream);

        var plan = AssetImportPlan.CreateWithReplacements(archive, [first, second], false);
        int writes = 0;

        void FailAfterWriting(AssetsFileEntry key, byte[] bytes)
        {
            using var stream = new MemoryStream(bytes);
            archive.Add(key.AssetType, key.AssetName, stream);

            if (++writes == 2)
                throw new IOException("Injected post-write failure");
        }

        if (useHistory)
            Assert.Throws<IOException>(() => edits.ImportCore(plan, null, FailAfterWriting, default));
        else
            Assert.Throws<IOException>(() => plan.ApplyCore(FailAfterWriting, default));

        Assert.False(edits.History.CanUndo);
        Assert.False(edits.History.IsDirty);
        Assert.Equal(first.EntryName, Assert.Single(archive.GetAllEntries()).AssetName);

        using (var restored = archive.Get(AssetTypes.Misc, first.EntryName))
            Assert.Equal(9, restored!.ReadByte());

        using (var stream = new MemoryStream([3]))
            archive.Add(AssetTypes.Misc, first.EntryName, stream);

        Assert.Throws<InvalidOperationException>(() => plan.Apply());
        Assert.Throws<InvalidOperationException>(() => edits.Import(plan));
    }

    [Fact]
    public void ReviewedImportRequiresExplicitSelectionForDependencyReplacement()
    {
        using var archive = OpenReplacementArchive();
        Image("art.png");
        var path = Path.Combine(Source, "sheet.gts");
        TilesheetDefinitionSerializer.Instance.Save(path, Sheet("terrain", "art.png"));
        var sheet = new AssetImportSource(path, AssetTypes.TilesheetDefinition, "sheet.gts");

        using (var stream = new MemoryStream([9]))
            archive.Add(AssetTypes.Image, "art.png", stream);

        Assert.Throws<InvalidDataException>(() =>
            AssetImportPlan.CreateWithReplacements(archive, [sheet], true));

        Assert.Single(archive.GetAllEntries());
        var image = new AssetImportSource(Path.Combine(Source, "art.png"), AssetTypes.Image, "ART.png");
        var plan = AssetImportPlan.CreateWithReplacements(archive, [sheet, image], true);
        Assert.Equal(1, plan.ReplacementCount);
        Assert.Equal(2, plan.Apply());
        Assert.Equal("art.png", TilesheetDefinitionSerializer.Instance.Load(archive, "sheet.gts").Image.AssetEntryName);

        var repeat = AssetImportPlan.CreateWithReplacements(archive, [sheet, image], true);
        Assert.Equal(0, repeat.Apply());
    }

    [Fact]
    public void ReviewedImportResolvesPackedDependencyOfReusedSheetToItsReplacement()
    {
        using var archive = OpenReplacementArchive();
        Image("art.png");
        var path = Path.Combine(Source, "sheet.gts");
        TilesheetDefinitionSerializer.Instance.Save(path, Sheet("terrain", "art.png"));
        var sheet = new AssetImportSource(path, AssetTypes.TilesheetDefinition, "sheet.gts");
        AssetImportPlan.Create(archive, [sheet], true).Apply();

        using (var stream = new MemoryStream([9]))
            archive.Add(AssetTypes.Image, "art.png", stream);

        var image = new AssetImportSource(Path.Combine(Source, "art.png"), AssetTypes.Image, "art.png");
        var plan = AssetImportPlan.CreateWithReplacements(archive, [LooseAnimation("walk"), image], true);
        Assert.Equal(1, plan.AdditionCount);
        Assert.Equal(1, plan.ReplacementCount);
        Assert.Equal(2, plan.Apply());
        Assert.Equal("sheet.gts", AnimationDefinitionSerializer.Instance.Load(archive, "walk.gani").TilesheetSources[0].AssetEntryName);
    }

    [Fact]
    public void ReviewedSheetReplacementPreservesExistingConsumersAndResolvesNewOnes()
    {
        using var archive = OpenReplacementArchive();
        using var edits = new AssetEditSession(archive, true);
        Image("art.png");
        Image("updated.png");
        var path = Path.Combine(Source, "sheet.gts");
        var sheets = TilesheetDefinitionSerializer.Instance;
        sheets.Save(path, Sheet("terrain", "art.png"));
        var sheet = new AssetImportSource(path, AssetTypes.TilesheetDefinition, "sheet.gts");
        AssetImportPlan.Create(archive, [sheet, LooseAnimation("walk")], true).Apply();
        sheets.Save(path, Sheet("terrain", "updated.png"));

        var plan = AssetImportPlan.CreateWithReplacements(
            archive,
            [sheet with { EntryName = "SHEET.GTS" }, LooseAnimation("run")],
            true);

        Assert.Equal(1, plan.ReplacementCount);
        Assert.Equal(3, edits.Import(plan));
        Assert.Equal("updated.png", sheets.Load(archive, "sheet.gts").Image.AssetEntryName);

        foreach (var animation in new[] { "walk.gani", "run.gani" })
        {
            var stored = AnimationDefinitionSerializer.Instance.Load(archive, animation);
            Assert.Equal("sheet.gts", Assert.Single(stored.TilesheetSources).AssetEntryName);
        }

        sheets.Save(path, Sheet("renamed", "updated.png"));
        var failure = Assert.Throws<InvalidDataException>(() =>
            AssetImportPlan.CreateWithReplacements(archive, [sheet], false));

        Assert.Contains("terrain", failure.Message);
        Assert.Equal("terrain", sheets.Load(archive, "sheet.gts").Name);
        edits.History.Undo();
        Assert.Equal("art.png", sheets.Load(archive, "sheet.gts").Image.AssetEntryName);
        edits.History.Redo();
        Assert.Equal("updated.png", sheets.Load(archive, "sheet.gts").Image.AssetEntryName);
    }
}
