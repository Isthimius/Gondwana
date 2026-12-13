using System.IO.Compression;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;

namespace Gondwana.Tests.Cli;

public sealed partial class SemanticAssetPackTests
{
    private static void WriteDiscoveryZip(string path, params string[] names)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);

        foreach (var name in names)
        {
            var entry = zip.CreateEntry(name);

            if (!name.EndsWith('/'))
            {
                using var stream = entry.Open();
                stream.WriteByte(1);
            }
        }
    }

    [Theory]
    [InlineData("Cursor_arrow.cur")]
    [InlineData(" cUrSoR _arrow.cur")]
    [InlineData("3_busy.ani")]
    public void RetiredCursorEntriesRequireRepacking(string name)
    {
        var path = Path.Combine(Source, "legacy.zip");
        WriteDiscoveryZip(path, name);
        Assert.False(AssetArchiveFormat.IsDiscoveryCandidate(path));
        Assert.False(Enum.IsDefined((AssetTypes)3));
        Assert.Contains(name, Assert.Throws<InvalidDataException>(() => AssetsFile.Validate(path)).Message);
        Assert.Contains(name, Assert.Throws<InvalidDataException>(() => AssetsFile.LoadOrCreate(path)).Message);

        var current = Path.Combine(Source, "current.gaf");
        using var archive = AssetsFile.LoadOrCreate(current, null, false, register: false);
        using var data = new MemoryStream([1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => archive.Add((AssetTypes)3, "arrow.cur", data));
        archive.Add(AssetTypes.Misc, "arrow.cur", data);
        archive.Save();
        AssetsFile.Validate(current);
        using var restored = archive.Get(AssetTypes.Misc, "arrow.cur");
        Assert.Equal(1, restored!.ReadByte());
    }

    [Fact]
    public void DiscoveryAndDiagnosticsIgnoreOrdinaryZips()
    {
        Content(true, false);
        var baseline = ProjectContentDiagnostics.Scan(Source);
        var ordinary = Path.Combine(Source, "fonts.zip");
        var empty = Path.Combine(Source, "empty.zip");
        WriteDiscoveryZip(ordinary, "Architects_Daughter/OFL.txt", "Font_directory/");
        WriteDiscoveryZip(empty);

        var scan = DefinitionReferenceDiscovery.Inspect(Source);
        var report = ProjectContentDiagnostics.Scan(Source);
        Assert.True(scan.IsComplete, string.Join(Environment.NewLine, scan.Problems));
        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Problems));
        Assert.Equal(baseline.ArchiveCount, report.ArchiveCount);
        Assert.Equal(baseline.InspectedFileCount, report.InspectedFileCount);
        Assert.Equal(baseline.ReferenceCount, report.ReferenceCount);
        Assert.DoesNotContain(ordinary, scan.InspectedFiles);
        Assert.DoesNotContain(empty, scan.InspectedFiles);

        var target = new AssetLocation(AssetTypes.AnimationDefinition, Path.Combine(Source, "cycles.gani"));
        Assert.True(ProjectContentDiagnostics.ScanTarget(Source, target).IsValid);
        Assert.NotEmpty(DefinitionReferenceDiscovery.Scan(Source).References);
    }

    [Theory]
    [InlineData("bundle.gaf", "OFL.txt")]
    [InlineData("bundle.zip", "Image_good.png", "OFL.txt")]
    [InlineData("bundle.zip", "Image_")]
    public void DiscoveryReportsMalformedPackageCandidates(string name, params string[] entries)
    {
        var path = Path.Combine(Source, name);
        WriteDiscoveryZip(path, entries);
        var scan = DefinitionReferenceDiscovery.Inspect(Source);
        Assert.False(scan.IsComplete);
        Assert.Contains(scan.Problems, problem => problem.Source == path);
        var report = ProjectContentDiagnostics.Scan(Source);
        Assert.False(report.IsValid);
        Assert.Equal(1, report.ArchiveCount);
        Assert.Throws<InvalidDataException>(() => DefinitionReferenceDiscovery.Scan(Source));
    }

    [Theory]
    [InlineData(".gaf")]
    [InlineData(".ZIP")]
    public void DiscoveryRecognizesTypedMediaPackages(string extension)
    {
        var path = Path.Combine(Source, "media" + extension);
        WriteDiscoveryZip(path, "iMaGe_art.png");
        Assert.True(AssetArchiveFormat.IsDiscoveryCandidate(path));
        Assert.True(DefinitionReferenceDiscovery.Inspect(Source).IsComplete);
        var report = ProjectContentDiagnostics.Scan(Source);
        Assert.True(report.IsValid);
        Assert.Equal(1, report.ArchiveCount);
    }

    [Fact]
    public void DiscoveryAlwaysValidatesExplicitPackagesAndUnreadableZips()
    {
        var ordinary = Path.Combine(Source, "fonts.zip");
        WriteDiscoveryZip(ordinary, "OFL.txt");
        Assert.False(DefinitionReferenceDiscovery.Inspect(ordinary).IsComplete);
        Assert.False(ProjectContentDiagnostics.ScanTarget(
            Source, new AssetLocation(AssetTypes.Misc, ordinary)).IsValid);

        var unreadable = Path.Combine(Source, "broken.zip");
        File.WriteAllText(unreadable, "not a ZIP");
        var scan = DefinitionReferenceDiscovery.Inspect(Source);
        Assert.False(scan.IsComplete);
        Assert.Contains(scan.Problems, problem => problem.Source == unreadable);
    }

    [Fact]
    public void ExplicitZipInspectionPreservesFullScopeAndAutomaticDiscoveryRules()
    {
        Content(true, false);
        var fonts = Path.Combine(Source, "fonts.zip");
        var other = Path.Combine(Source, "other.zip");
        WriteDiscoveryZip(fonts, "OFL.txt");
        WriteDiscoveryZip(other, "README.txt");
        var target = new AssetLocation(AssetTypes.Misc, fonts);
        var baseline = DefinitionReferenceDiscovery.Inspect(Source);
        Assert.True(baseline.IsComplete);
        Assert.True(baseline.RequiresExplicitArchiveInspection(target));

        var scan = DefinitionReferenceDiscovery.InspectIncludingArchive(Source, fonts);
        Assert.False(scan.IsComplete);
        Assert.Contains(scan.Problems, problem => problem.Source == fonts);
        Assert.DoesNotContain(scan.Problems, problem => problem.Source == other);
        Assert.Equal(baseline.References.Count, scan.References.Count);
        Assert.Equal(baseline.Scope, scan.Scope);
        Assert.False(scan.RequiresExplicitArchiveInspection(target));
        Assert.True(baseline.IsComplete);

        // Explicit empty ZIPs are valid empty packages; classification is not validation.
        File.Delete(fonts);
        WriteDiscoveryZip(fonts);
        var empty = DefinitionReferenceDiscovery.InspectIncludingArchive(Source, fonts);
        Assert.True(empty.IsComplete);
        Assert.Contains(fonts, empty.InspectedFiles);
        Assert.DoesNotContain(other, empty.InspectedFiles);
    }

    [Fact]
    public void DiscoveryRecognizesProtectedZipWithoutCredentials()
    {
        var path = Path.Combine(Source, "protected.zip");

        using (var archive = AssetsFile.LoadOrCreate(path, "secret", true, register: false))
        {
            using var stream = new MemoryStream([1, 2]);
            archive.Add(AssetTypes.Misc, "payload", stream);
            archive.Save();
        }

        Assert.True(AssetArchiveFormat.IsDiscoveryCandidate(path));
        Assert.Contains(DefinitionReferenceDiscovery.Inspect(Source).Problems,
            problem => problem.Kind == ReferenceProblemKind.Authentication);
        Assert.True(DefinitionReferenceDiscovery.Inspect(Source, _ => "secret").IsComplete);
    }

    [Fact]
    public void DeletionRejectsZipThatBecomesPackageAfterPlanning()
    {
        var path = Path.Combine(Source, "ordinary.zip");
        WriteDiscoveryZip(path, "OFL.txt");
        var target = Path.Combine(Source, "delete.bin");
        File.WriteAllBytes(target, [1]);
        var plan = AssetDeletionPlan.Create(Source, [new(AssetTypes.Misc, target)]);
        File.Delete(path);
        WriteDiscoveryZip(path, "Misc_new.bin");

        Assert.Throws<IOException>(() => plan.Commit(true));
        Assert.True(File.Exists(target));
    }
}
