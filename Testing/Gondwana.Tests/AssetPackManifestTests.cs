using System.Text;
using Gondwana.Assets;
using Gondwana.Tooling.Assets;
using ICSharpCode.SharpZipLib.Zip;

namespace Gondwana.Tests;

public sealed class AssetPackManifestTests : IDisposable
{
    private const string Entry = AssetPackManifest.EntryName;
    private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".gaf");

    public void Dispose() => File.Delete(_path);

    private AssetsFile Open() => AssetsFile.LoadOrCreate(
        _path,
        "secret",
        encrypt: true,
        register: false);

    private static AssetPackManifest Tower() => new()
    {
        Id = "siege.fortifications",
        Version = "1.0.0",
        DisplayName = "Siege Fortifications"
    };

    private static void Put(AssetsFile archive, string name, string data) =>
        archive.Add(AssetTypes.Misc, name, () => new MemoryStream(Encoding.UTF8.GetBytes(data)));

    private static string Get(AssetsFile archive, string name)
    {
        using var reader = new StreamReader(archive.Get(AssetTypes.Misc, name)!);
        return reader.ReadToEnd();
    }

    [Fact]
    public void PackHistoryTracksOnlyExplicitChangesAndSurvivesAdoption()
    {
        using var archive = Open();
        using var edits = new AssetEditSession(archive, initiallySaved: true);
        Assert.False(edits.SetPackManifest(null));
        Assert.False(edits.History.IsDirty);
        var original = Tower();
        Assert.True(edits.SetPackManifest(original));
        Assert.False(edits.SetPackManifest(original));
        original.Id = "edited";
        Assert.True(edits.History.IsDirty);
        edits.History.Undo();
        Assert.Null(AssetPackManifest.Read(archive));
        Assert.False(edits.History.IsDirty);
        edits.History.Redo();
        Assert.Equal(Tower().Id, AssetPackManifest.Read(archive)!.Id);
        archive.Save();
        using var saved = Open();
        edits.AcceptSavedArchive(saved);
        Assert.True(edits.SetPackManifest(original));
        Assert.True(edits.SetPackManifest(null));
        Assert.Null(AssetPackManifest.Read(saved));
        edits.History.Undo();
        Assert.Equal("edited", AssetPackManifest.Read(saved)!.Id);
        edits.History.Undo();
        Assert.Equal(Tower().Id, AssetPackManifest.Read(saved)!.Id);
        Assert.False(edits.History.IsDirty);
    }

    [Fact]
    public void EquivalentMetadataPreservesOriginalBytesAndAnOversizedChangeIsRefused()
    {
        using var archive = Open();
        string data = "  " + Tower().ToJson() + "\r\n";
        Put(archive, Entry, data);
        using var edits = new AssetEditSession(archive, initiallySaved: true);
        Assert.False(edits.SetPackManifest(Tower()));
        Assert.False(edits.History.CanUndo);
        Assert.True(edits.SetPackManifest(null));
        edits.History.Undo();
        Assert.Equal(data, Get(archive, Entry));
        edits.History.ByteLimit = 1;
        Assert.Throws<InvalidOperationException>(() => edits.SetPackManifest(null));
        Assert.False(edits.History.IsDirty);
        Assert.Equal(data, Get(archive, Entry));
    }

    [Fact]
    public void OrdinaryArchiveIgnoresSimilarNamesAndOtherTypes()
    {
        using var archive = Open();
        Put(archive, $"nested/{Entry}", "nested");
        Put(archive, "gondwana.pack.txt", "other");
        archive.Add(AssetTypes.Image, Entry, () => new MemoryStream([12]));

        // The normal archive indexer can find a similar entry by basename.
        using var fallback = archive.Get(AssetTypes.Misc, Entry);
        Assert.NotNull(fallback);
        Assert.Null(AssetPackManifest.Read(archive));
        Assert.False(AssetPackManifestEditor.Remove(archive));
        Assert.False(File.Exists(_path));

        AssetPackManifestEditor.Write(archive, Tower());
        Assert.Equal("siege.fortifications", AssetPackManifest.Read(archive)!.Id);
        Assert.True(AssetPackManifestEditor.Remove(archive));
        Assert.Null(AssetPackManifest.Read(archive));
        Assert.Equal("nested", Get(archive, $"nested/{Entry}"));
        Assert.Equal("other", Get(archive, "gondwana.pack.txt"));
        using var image = archive.Get(AssetTypes.Image, Entry);
        Assert.Equal(12, image!.ReadByte());
    }

    [Fact]
    public void EncryptedArchiveRoundTripsOnlyTheIntendedEdit()
    {
        using (var source = Open())
        {
            Put(source, "docs/license.txt", "original terms");
            source.Add(AssetTypes.Image, "ui/preview.png", () => new MemoryStream([5, 6]));
            source.Save();
        }

        var original = File.ReadAllBytes(_path);
        var pack = Tower();
        pack.Author = "Test Studio";
        pack.Description = "Défense";
        pack.License = "See license";
        pack.LicenseEntry = "docs/LICENSE.txt";
        pack.ThumbnailEntry = "ui/preview.png";
        pack.MinimumEngineVersion = "2.7.1";
        pack.Dependencies.Add(new() { Id = "stone-wall.art2", Version = "2.1.0-beta.2+art" });

        using (var archive = Open())
        {
            Assert.Null(AssetPackManifest.Read(archive));
            AssetPackManifestEditor.Write(archive, pack);
            Assert.Equal(original, File.ReadAllBytes(_path));
            archive.Save();
        }

        using var reopened = Open();
        var result = Assert.IsType<AssetPackManifest>(AssetPackManifest.Read(reopened));
        Assert.Equal(pack.ToJson(), result.ToJson());
        Assert.Equal("2.1.0-beta.2+art", Assert.Single(result.Dependencies).Version);
        Assert.Equal("original terms", Get(reopened, "docs/license.txt"));
        Assert.Equal(3, reopened.GetAllEntries().Count());
        result.Version = "1.1.0";
        AssetPackManifestEditor.Write(reopened, result);
        Assert.Equal("1.1.0", AssetPackManifest.Read(reopened)!.Version);
        Assert.Equal(3, reopened.GetAllEntries().Count());
    }

    [Fact]
    public void DuplicateRootManifestsFailBeforeBufferingCanHideOne()
    {
        using var data = new MemoryStream();

        using (var zip = new ZipOutputStream(data) { IsStreamOwner = false })
        {
            foreach (var name in new[] { "Misc_gondwana.pack.json", "misc_GONDWANA.PACK.JSON" })
            {
                zip.PutNextEntry(new ZipEntry(name));
                zip.Write(Encoding.UTF8.GetBytes(Tower().ToJson()));
                zip.CloseEntry();
            }
        }

        data.Position = 0;
        Assert.Contains(Entry, Assert.Throws<InvalidDataException>(() => AssetsFile.ReadEntryIndex(data)).Message);
        data.Position = 0;
        Assert.Contains(Entry, Assert.Throws<InvalidDataException>(() => AssetsFile.Load(data, register: false)).Message);
    }

    [Theory]
    [InlineData("{", "Invalid")]
    [InlineData("{}", "schemaVersion")]
    [InlineData("""{"schemaVersion":2,"newSetting":true}""", "schemaVersion 2")]
    [InlineData("""{"schemaVersion":1,"id":"art","id":"music","version":"1.0.0","displayName":"Art"}""", "id")]
    [InlineData("""{"schemaVersion":1,"id":"art","version":"1.0.0","displayName":"Art","extra":true}""", "extra")]
    [InlineData("""{"schemaVersion":1,"id":"art","version":"1.0.0","displayName":"Art","dependencies":[null]}""", "dependencies")]
    [InlineData("""{"schemaVersion":1,"id":"art","version":"1.0.0","displayName":"Art","dependencies":null}""", "dependencies")]
    [InlineData("""{"schemaVersion":1,"id":"art","version":"1.0.0"}""", "displayName")]
    public void BadOrUnsupportedMetadataIsNeverSilentlyReplaced(string json, string diagnostic)
    {
        using var archive = Open();
        Put(archive, Entry, json);
        var error = Assert.Throws<InvalidDataException>(() => AssetPackManifest.Read(archive));
        Assert.Contains(diagnostic, error.Message);
        Assert.Throws<InvalidDataException>(() => AssetPackManifestEditor.Write(archive, Tower()));
        Assert.Throws<InvalidDataException>(() => AssetPackManifestEditor.Remove(archive));
        Assert.Equal(json, Get(archive, Entry));
    }

    [Fact]
    public void Utf8BomIsAcceptedButInvalidUtf8IsNotRepaired()
    {
        using var archive = Open();
        Put(archive, Entry, "\uFEFF" + Tower().ToJson());
        Assert.Equal(Tower().Id, AssetPackManifest.Read(archive)!.Id);
        archive.Add(AssetTypes.Misc, Entry, () => new MemoryStream([0xff]));
        Assert.Contains("UTF-8", Assert.Throws<InvalidDataException>(() => AssetPackManifest.Read(archive)).Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("../escape")]
    [InlineData("walls/stone")]
    [InlineData("Wall")]
    [InlineData("wall..stone")]
    [InlineData("wall.")]
    [InlineData("wall-")]
    [InlineData("wall\n")]
    [InlineData("con.fortifications")]
    [InlineData("com9")]
    public void IdRulesAlsoApplyToDependencies(string id)
    {
        var pack = Tower();
        pack.Id = id;
        Assert.False(AssetPackManifest.IsValidId(id));
        Assert.Throws<InvalidDataException>(() => pack.ToJson());
        pack = Tower();
        pack.Dependencies.Add(new() { Id = id, Version = "1.0.0" });
        Assert.Contains("dependencies[0].id", Assert.Throws<InvalidDataException>(pack.Validate).Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("1.2")]
    [InlineData("1.2.*")]
    [InlineData(">=1.2.3")]
    [InlineData("1.02.3")]
    [InlineData("1.2.3.4")]
    [InlineData("1.2.3-beta..1")]
    public void VersionsAreExact(string version)
    {
        var pack = Tower();
        pack.MinimumEngineVersion = version;
        Assert.Throws<InvalidDataException>(pack.Validate);
        pack = Tower();
        pack.Version = version;
        Assert.Throws<InvalidDataException>(pack.Validate);
        pack = Tower();
        pack.Dependencies.Add(new() { Id = "art", Version = version });
        Assert.Contains("dependencies[0].version", Assert.Throws<InvalidDataException>(pack.Validate).Message);
    }

    [Fact]
    public void DirectDependenciesAreUniqueAndExcludeThePackItself()
    {
        var pack = Tower();
        pack.Dependencies.Add(new() { Id = pack.Id, Version = "2.0.0" });
        Assert.Throws<InvalidDataException>(pack.Validate);
        pack.Dependencies[0].Id = "walls";
        pack.Dependencies.Add(new() { Id = "walls", Version = "1.0.0" });
        Assert.Throws<InvalidDataException>(pack.Validate);
    }

    [Theory]
    [InlineData("../LICENSE.txt", null)]
    [InlineData(Entry, null)]
    [InlineData("LICENSE.txt", null)]
    [InlineData(null, "preview.png")]
    [InlineData(null, "/nested/preview.png")]
    [InlineData(null, "https://example.org/preview.png")]
    public void InvalidLocalReferencesLeaveAnEarlierManifestIntact(string? license, string? thumbnail)
    {
        using var archive = Open();
        Put(archive, "nested/LICENSE.txt", "terms");
        Put(archive, "preview.png", "wrong type");
        archive.Add(AssetTypes.Image, "nested/preview.png", () => new MemoryStream([4]));
        AssetPackManifestEditor.Write(archive, Tower());
        var before = Get(archive, Entry);
        var pack = Tower();
        pack.LicenseEntry = license;
        pack.ThumbnailEntry = thumbnail;
        Assert.Throws<InvalidDataException>(() => AssetPackManifestEditor.Write(archive, pack));
        Assert.Equal(before, Get(archive, Entry));
    }
}
