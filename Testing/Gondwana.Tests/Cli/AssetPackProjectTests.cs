using System.Text;
using Gondwana.Assets;
using Gondwana.Cli.Catalog;
using Gondwana.Drawing.Tilesheets.GTS;
using Gondwana.Tooling.Assets;
using Spectre.Console.Cli;

namespace Gondwana.Tests.Cli;

public sealed class AssetPackProjectTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("gondwana-project-").FullName;
    private string Assets => Path.Combine(_root, "Shared", "assets");
    private string Game => Path.Combine(Assets, "Game.gaf");
    private string Inventory => Path.Combine(Assets, AssetPackInventory.FileName);
    private string Destination(string stem) => Path.Combine(Assets, "packs", stem + ".gaf");
    private AssetPackProject Open() => new(Game);

    public AssetPackProjectTests()
    {
        Directory.CreateDirectory(Assets);
        File.WriteAllText(Path.Combine(_root, "Game.sln"), "");
        File.WriteAllText(Path.Combine(_root, "Shared", "Game.Shared.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
              <ItemGroup><PackageReference Include="Gondwana" Version="[2.7.0]" /></ItemGroup>
            </Project>
            """);
        using var game = AssetsFile.LoadOrCreate(Game, null, false, register: false);
        game.Save();
    }

    [Fact]
    public void InstallsOnlyExplicitFilesInOrderWithoutRewritingThem()
    {
        var original = File.ReadAllBytes(Game);
        var source = Save("Keep2");
        var bytes = File.ReadAllBytes(source);
        var second = Save("art");
        var plan = Open().Install(source);
        Assert.Equal(2, plan.ChangedFiles);
        Assert.False(File.Exists(Inventory));
        Assert.False(Directory.Exists(Path.GetDirectoryName(Destination("Keep2"))));
        plan.Commit();
        Assert.Equal(bytes, File.ReadAllBytes(Destination("Keep2")));
        Assert.False(File.Exists(Destination("art")));
        Assert.Equal(0, Open().Install(source).ChangedFiles);
        Open().Install(second).Commit();

        using (var stream = File.OpenRead(Inventory))
        {
            var inventory = AssetPackInventory.Read(stream);
            Assert.Equal(["packs/Keep2.gaf", "packs/art.gaf", "Game.gaf"], inventory.Packs.Select(p => p.RelativePath));
            Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)), inventory.Packs[0].Sha256);
            Assert.Null(inventory.Packs[2].Sha256);
        }

        Add(source, "tower.gspr", """{"Key":"tower"}""");
        Open().Install(source, update: true).Commit();
        Assert.Equal(["packs/Keep2.gaf", "packs/art.gaf", "Game.gaf"], Open().List());
        Assert.Equal(File.ReadAllBytes(source), File.ReadAllBytes(Destination("Keep2")));
        Open().Remove("keep2.gaf").Commit();
        Assert.True(File.Exists(Destination("art")));
        Open().Remove("art").Commit();
        Assert.Equal("Game.gaf", Assert.Single(Open().List()));
        Assert.DoesNotContain("sha256", File.ReadAllText(Inventory));
        Assert.True(File.Exists(source));
        Assert.Equal(original, File.ReadAllBytes(Game));
    }

    [Fact]
    public void InstallsBeforeTheGameAndKeepsManualEntriesInOrder()
    {
        var art = Save("art");
        Add(art, "tower.gspr", """{"Key":"tower"}""");
        Add(Game, "main.gscn", """
            {"ID":"Main","Layers":[{"ID":"actors","Columns":1,"Rows":1,"Sprites":[{"TemplateKey":"tower"}]}]}
            """);
        Directory.CreateDirectory(Path.GetDirectoryName(Destination("manual"))!);
        File.Copy(Save("manual"), Destination("manual"));
        File.Copy(Save("extra"), Path.Combine(Assets, "extra.gaf"));
        File.WriteAllText(Inventory, """
            {"packs":[{"fileName":"packs/manual.gaf"},{"fileName":"Game.gaf"},{"fileName":"extra.gaf"}]}
            """);

        Open().Install(art).Commit();

        Assert.Equal(["packs/manual.gaf", "packs/art.gaf", "Game.gaf", "extra.gaf"], Open().List());
        using var stream = File.OpenRead(Inventory);
        var entries = AssetPackInventory.Read(stream).Packs;
        Assert.Equal("packs/art.gaf", Assert.Single(entries, item => item.Sha256 is not null).RelativePath);
        Assert.Throws<InvalidOperationException>(() => Open().Remove("manual"));
        Assert.Throws<InvalidOperationException>(() => Open().Install(Save("manual"), update: true));
        Assert.Throws<InvalidOperationException>(() => Open().Remove("Game"));
        Assert.Throws<InvalidOperationException>(() => Open().Install(Save("Game")));
        Assert.True(File.Exists(Game));
        Assert.True(File.Exists(Destination("manual")));
    }

    [Fact]
    public void ExplicitListCanReplaceTheDefaultArchive()
    {
        File.Move(Game, Path.Combine(Assets, "Board.gaf"));
        File.WriteAllText(Inventory, """{"packs":[{"fileName":"Board.gaf"}]}""");
        Open().Install(Save("art")).Commit();
        Assert.Equal(["Board.gaf", "packs/art.gaf"], Open().List());
        Assert.False(File.Exists(Game));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EmptyListIgnoresMissingOrCorruptGameEvenAfterRemovingTheLastPack(bool missing)
    {
        File.WriteAllText(Inventory, """{"packs":[]}""");

        if (missing)
            File.Delete(Game);
        else
            File.WriteAllText(Game, "not an archive");

        Assert.Empty(Open().List());
        var art = Save("art");
        Open().Install(art).Commit();
        Assert.Equal("packs/art.gaf", Assert.Single(Open().List()));
        Open().Remove("art").Commit();
        Assert.False(File.Exists(Destination("art")));
        Assert.Empty(Open().List());
        Open().Install(art).Commit();
        Assert.Equal("packs/art.gaf", Assert.Single(Open().List()));

        if (missing)
            Assert.False(File.Exists(Game));
        else
            Assert.Equal("not an archive", File.ReadAllText(Game));
    }

    [Fact]
    public void EditingAnEmptyInventoryAfterPreviewCancelsInstallation()
    {
        File.WriteAllText(Inventory, """{"packs":[]}""");
        var plan = Open().Install(Save("art"));
        const string edited = """{"packs":[{"fileName":"Game.gaf"}]}""";
        File.WriteAllText(Inventory, edited);

        Assert.Throws<IOException>(() => plan.Commit());
        Assert.Equal(edited, File.ReadAllText(Inventory));
        Assert.False(File.Exists(Destination("art")));
    }

    [Fact]
    public void ValidatesTheExactStartupOrderWithoutAppendingTheGame()
    {
        Add(Game, "tower.gspr", """{"Key":"tower"}""");
        var level = Save("level");
        Add(level, "level.gscn", """
            {"ID":"Level","Layers":[{"ID":"actors","Columns":1,"Rows":1,"Sprites":[{"TemplateKey":"tower"}]}]}
            """);
        File.Copy(level, Path.Combine(Assets, "level.gaf"));
        File.WriteAllText(Inventory, """{"packs":[{"fileName":"level.gaf"},{"fileName":"Game.gaf"}]}""");
        var other = Save("other");
        Assert.Throws<InvalidDataException>(() => Open().Install(other));

        File.WriteAllText(Inventory, """{"packs":[{"fileName":"Game.gaf"},{"fileName":"level.gaf"}]}""");
        Open().Install(other).Commit();
        Assert.Equal(["packs/other.gaf", "Game.gaf", "level.gaf"], Open().List());
    }

    [Fact]
    public void ValidationAndCheckFollowManualEditsToStartupOrderWithoutWritingFiles()
    {
        var shared = Path.Combine(_root, "Shared", "Game.Shared.csproj");
        var host = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, "Avalonia")).FullName, "Game.Avalonia.csproj");
        File.WriteAllText(host, """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="../Shared/Game.Shared.csproj" />
                <PackageReference Include="Gondwana.Avalonia" Version="[2.7.0]" />
              </ItemGroup>
              <Import Project="../Shared/AssetPacks.targets" Condition="Exists('../Shared/AssetPacks.targets')" />
            </Project>
            """);
        var art = Destination("art");
        Directory.CreateDirectory(Path.GetDirectoryName(art)!);
        Add(art, "tower.gspr", """{"Key":"tower"}""");
        Add(Game, "main.gscn", """
            {"ID":"Main","Layers":[{"ID":"actors","Columns":1,"Rows":1,"Sprites":[{"TemplateKey":"tower"}]}]}
            """);
        var gameBytes = File.ReadAllBytes(Game);
        var artBytes = File.ReadAllBytes(art);
        const string ordered = """{"packs":[{"fileName":"packs/art.gaf"},{"fileName":"Game.gaf"}]}""";
        const string reversed = """{"packs":[{"fileName":"Game.gaf"},{"fileName":"packs/art.gaf"}]}""";
        File.WriteAllText(Inventory, ordered);
        Assert.Equal([art, Game], AssetPackValidator.ValidateInventory(Inventory).LoadOrder);
        Assert.Equal(0, Run("packs", "validate", "--json", "--project", Path.Combine(_root, "Game.sln")));

        foreach (var project in new[] { _root, shared, host })
        {
            Assert.Equal(0, Run("packs", "validate", "--project", project));
            Assert.Equal(0, Run("check", "-p", project));
        }

        Assert.Equal(ordered, File.ReadAllText(Inventory));

        File.WriteAllText(Inventory, reversed);
        var missing = Assert.Single(AssetPackValidator.ValidateInventory(Inventory).Diagnostics,
            issue => issue.Code == "pack.reference" && issue.Message.Contains("tower", StringComparison.Ordinal));
        Assert.Contains("load the GAF that supplies it first", missing.Message);

        foreach (var project in new[] { _root, shared, host })
        {
            Assert.Equal(1, Run("packs", "validate", "--project", project));
            Assert.Equal(1, Run("check", "-p", project));
        }

        Assert.Equal(reversed, File.ReadAllText(Inventory));
        Assert.Equal(gameBytes, File.ReadAllBytes(Game));
        Assert.Equal(artBytes, File.ReadAllBytes(art));
    }

    [Fact]
    public void StartupValidationIgnoresUnlistedArchivesAndAllowsWarnings()
    {
        File.WriteAllText(Game, "not an archive");
        File.WriteAllText(Inventory, """{"packs":[]}""");
        Assert.Empty(AssetPackValidator.ValidateInventory(Inventory).LoadOrder);
        Assert.Equal(0, Run("packs", "validate", "-p", _root));

        var intro = Path.Combine(Assets, "intro.gaf");
        Add(intro, "intro.gvid", """
            {"Key":"intro","Resources":[{"Key":"clip","SourceKind":"Uri","SourceUri":"https://example.invalid/intro.mp4"}]}
            """);
        File.WriteAllText(Inventory, """{"packs":[{"fileName":"intro.gaf"}]}""");
        var report = AssetPackValidator.ValidateInventory(Inventory);
        Assert.Equal(intro, Assert.Single(report.LoadOrder));
        Assert.True(Assert.Single(report.Diagnostics).IsWarning);
        Assert.Equal(0, Run("packs", "validate", "-p", _root));
        Assert.Equal("not an archive", File.ReadAllText(Game));
    }

    [Fact]
    public void ValidationAndCheckRejectDuplicateKeysAcrossStartupArchives()
    {
        Add(Game, "tower.gspr", """{"Key":"tower"}""");
        Add(Path.Combine(Assets, "other.gaf"), "fort.gspr", """{"Key":"TOWER"}""");
        File.WriteAllText(Inventory, """{"packs":[{"fileName":"Game.gaf"},{"fileName":"other.gaf"}]}""");
        Assert.Contains(AssetPackValidator.ValidateInventory(Inventory).Diagnostics, issue => issue.Code == "pack.duplicate");
        Assert.Equal(1, Run("packs", "validate", "-p", _root));
        Assert.Equal(1, Run("check", "-p", _root));
    }

    [Fact]
    public void OnlyLegacyProjectsWithoutStagingCanSkipTheInventoryDuringCheck()
    {
        Assert.Equal(0, Run("check", "-p", _root));
        Assert.Equal(1, Run("packs", "validate", "-p", _root));
        File.WriteAllText(Path.Combine(_root, "Shared", "AssetPacks.targets"), "<Project />");
        Assert.Equal(1, Run("check", "-p", _root));
        Assert.False(File.Exists(Inventory));
    }

    [Theory]
    [InlineData("{", "pack.inventory")]
    [InlineData("""{"packs":[{"fileName":"Game.gaf"},{"fileName":"GAME.gaf"}]}""", "pack.inventory")]
    [InlineData("""{"packs":[{"fileName":"missing.gaf"}]}""", "pack.archive")]
    public void ValidationAndCheckRejectInvalidOrIncompleteInventories(string contents, string code)
    {
        File.WriteAllText(Inventory, contents);
        Assert.Equal(code, Assert.Single(AssetPackValidator.ValidateInventory(Inventory).Diagnostics).Code);
        Assert.Equal(1, Run("packs", "validate", "--json", "-p", _root));
        Assert.Equal(1, Run("check", "-p", _root));
        Assert.Equal(contents, File.ReadAllText(Inventory));
        Assert.False(File.Exists(Path.Combine(Assets, "missing.gaf")));
    }

    [Fact]
    public void OnlyCliInstallsCanHaveAnEditHash()
    {
        var invalid = new AssetPackInventory { Packs = [new("Game.gaf", new string('0', 64))] };
        Assert.Throws<InvalidDataException>(() => invalid.ToBytes());
        var malformed = new AssetPackInventory { Packs = [new("packs/art.gaf", "broken")] };
        Assert.Throws<InvalidDataException>(() => malformed.ToBytes());
    }

    [Fact]
    public void AcceptsPlainKeysAndRejectsConflictsBeforeWriting()
    {
        var art = Save("art");
        Add(art, "tower.gspr", """{"Key":"tower"}""");
        var plan = Open().Install(art);
        Assert.DoesNotContain(plan.Preview, line => line.StartsWith("Warning:", StringComparison.Ordinal));
        plan.Commit();
        Assert.True(File.Exists(Destination("art")));

        var other = Save("other");
        Add(other, "castle.gspr", """{"Key":"TOWER"}""");
        var error = Assert.Throws<InvalidDataException>(() => Open().Install(other));
        Assert.Contains("TOWER", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(Destination("other")));
    }

    [Fact]
    public void InstallAndRemoveCheckTheSelectedArchivesInOrder()
    {
        var art = Save("art");
        Add(art, "tower.gspr", """{"Key":"tower"}""");
        var map = Save("map");
        Add(map, "level.gscn", """
            {"ID":"Level","Layers":[{"ID":"actors","Columns":1,"Rows":1,"Sprites":[{"TemplateKey":"tower"}]}]}
            """);
        Assert.Contains("tower", Assert.Throws<InvalidDataException>(() => Open().Install(map)).Message);
        Assert.False(File.Exists(Inventory));
        Open().Install(art).Commit();
        Open().Install(map).Commit();
        Assert.Contains("tower", Assert.Throws<InvalidDataException>(() => Open().Remove("art")).Message);
        Open().Remove("map").Commit();
        Assert.Equal(["packs/art.gaf", "Game.gaf"], Open().List());
    }

    [Fact]
    public void LocalEditsPreventReplacementAndRemoval()
    {
        var art = Save("art");
        Open().Install(art).Commit();
        Add(Destination("art"), "custom.gspr", """{"Key":"art.custom"}""");
        var edited = File.ReadAllBytes(Destination("art"));
        Assert.Equal(0, Open().Install(Destination("art"), update: true).ChangedFiles);
        Open().Install(Save("other")).Commit();
        Assert.Contains("locally modified", Open().List().First());
        Assert.Throws<InvalidOperationException>(() => Open().Install(art, update: true));
        Assert.Throws<InvalidOperationException>(() => Open().Remove("art"));
        Assert.Equal(edited, File.ReadAllBytes(Destination("art")));
    }

    [Fact]
    public void RejectsAnUpdateOrRemovalThatBreaksTheGame()
    {
        var art = Save("art");
        Add(art, "tower.gspr", """{"Key":"art.tower"}""");
        Open().Install(art).Commit();
        Add(Game, "main.gscn", """
            {"ID":"Main","Layers":[{"ID":"actors","Columns":1,"Rows":1,"Sprites":[{"TemplateKey":"art.tower"}]}]}
            """);
        File.Delete(art);
        Save("art");
        Assert.Throws<InvalidOperationException>(() => Open().Install(art));
        Assert.Contains("art.tower", Assert.Throws<InvalidDataException>(() => Open().Install(art, update: true)).Message);
        Assert.Throws<InvalidDataException>(() => Open().Remove("art"));
        Assert.True(File.Exists(Destination("art")));
        Add(art, "tower.gspr", """{"Key":"art.tower"}""");
        Add(art, "wall.gspr", """{"Key":"wall"}""");
        Open().Install(art, update: true).Commit();
        Assert.Equal(File.ReadAllBytes(art), File.ReadAllBytes(Destination("art")));
    }

    [Fact]
    public void RefusesUnmanagedTargetsAndUpdatesOfUninstalledFiles()
    {
        Assert.Throws<InvalidOperationException>(() => Open().Install(Save("art"), update: true));
        Directory.CreateDirectory(Path.GetDirectoryName(Destination("maps"))!);
        File.WriteAllText(Destination("maps"), "unmanaged");
        Assert.Throws<IOException>(() => Open().Install(Save("maps")));
        Assert.Equal("unmanaged", File.ReadAllText(Destination("maps")));
        Assert.False(File.Exists(Inventory));
    }

    [Fact]
    public void RejectsCaseOnlyDuplicatesEvenOnCaseSensitiveSystems()
    {
        var source = Save("Keep2");
        Open().Install(source).Commit();
        var renamed = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, "other")).FullName, "keep2.gaf");
        File.Copy(source, renamed);
        Assert.Throws<InvalidOperationException>(() => Open().Install(renamed));
        Assert.Throws<InvalidOperationException>(() => Open().Install(renamed, update: true));
        var hash = new string('0', 64);
        var inventory = new AssetPackInventory { Packs = [new("packs/Keep2.gaf", hash), new("packs/keep2.gaf", hash)] };
        Assert.Throws<InvalidDataException>(() => inventory.ToBytes());
        Assert.Equal(["packs/Keep2.gaf", "Game.gaf"], Open().List());
    }

    [Fact]
    public void ChangesSincePreviewCancelTheCommit()
    {
        var file = Save("art");
        var plan = Open().Install(file);
        File.AppendAllText(file, "changed");
        Assert.Throws<IOException>(() => plan.Commit());
        Assert.False(File.Exists(Inventory));
        Assert.False(File.Exists(Destination("art")));
    }

    [Theory]
    [InlineData("stage")]
    [InlineData("install")]
    [InlineData("retire")]
    public void FailedTransactionRestoresPreviousInventoryAndPack(string failAt)
    {
        Open().Install(Save("art")).Commit();
        var inventory = File.ReadAllBytes(Inventory);
        var art = File.ReadAllBytes(Destination("art"));
        var plan = failAt == "retire" ? Open().Remove("art") : Open().Install(Save("maps"));
        Assert.ThrowsAny<Exception>(() => plan.CommitCore((stage, _) =>
        {
            if (stage == failAt)
                throw new IOException("Test failure");
        }, default));
        Assert.Equal(inventory, File.ReadAllBytes(Inventory));
        Assert.Equal(art, File.ReadAllBytes(Destination("art")));
        Assert.False(File.Exists(Destination("maps")));
    }

    [Theory]
    [InlineData("../outside.gaf")]
    [InlineData(@"..\outside.gaf")]
    [InlineData("con.gaf")]
    [InlineData("Lpt1.extra.gaf")]
    [InlineData("/root.gaf")]
    [InlineData("C:other.gaf")]
    [InlineData("foo;bar.gaf")]
    [InlineData("*.gaf")]
    [InlineData("packs/../evil.gaf")]
    [InlineData("packs/con.gaf")]
    [InlineData("packs/subdir/valid.gaf")]
    [InlineData("elsewhere/valid.gaf")]
    [InlineData(@"packs\\evil.gaf")]
    [InlineData("not-a-gaf.zip")]
    public void InventoryCannotRedirectPackPaths(string fileName)
    {
        var inventory = new AssetPackInventory { Packs = [new(fileName)] };
        Assert.Throws<InvalidDataException>(() => inventory.ToBytes());
    }

    [Fact]
    public void CommandLinePreviewAndCommitUseTheSelectedGame()
    {
        var path = Save("art");
        Assert.Equal(0, Run("packs", "find", _root));
        Assert.Equal(0, Run("packs", "install", path, "--project", _root));
        Assert.False(File.Exists(Inventory));
        Assert.Equal(0, Run("packs", "install", path, "--project", Path.Combine(_root, "Game.sln"), "--commit"));
        Assert.True(File.Exists(Inventory));
        Assert.Equal(0, Run("packs", "list", "--project", Path.Combine(_root, "Shared", "Game.Shared.csproj")));
        Assert.Equal(0, Run("packs", "remove", "art", "--project", _root, "--commit"));
        Assert.True(File.Exists(Inventory));
        Assert.Equal("Game.gaf", Assert.Single(Open().List()));
    }

    private static int Run(params string[] args)
    {
        var app = new CommandApp();
        app.Configure(config => CliApplication.Configure(config));
        return app.Run(args);
    }

    private string Save(string stem)
    {
        var path = Path.Combine(_root, stem + ".gaf");
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        archive.Save();
        return path;
    }

    private static void Add(string path, string name, string json)
    {
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        archive.Add(AssetImportPlan.InferType(name), name, stream);
        archive.Save();
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}

public sealed partial class SemanticAssetPackTests
{
    [Fact]
    public void AssetPackProjectPreservesTheFileNameAndPackedImageReference()
    {
        Image("tower.png");
        var sheets = TilesheetDefinitionSerializer.Instance;
        sheets.Save(Path.Combine(Source, "stone.gts"), Sheet("stone", "tower.png"));
        var download = Path.Combine(_root, "Keep2.gaf");
        Assert.Equal(0, Run("assets", "pack", Source, download));
        var original = File.ReadAllBytes(download);
        Directory.CreateDirectory(Path.GetDirectoryName(Output)!);

        using (var game = AssetsFile.LoadOrCreate(Output, null, false, register: false))
            game.Save();

        new AssetPackProject(Output).Install(download).Commit();
        var installed = Path.Combine(Path.GetDirectoryName(Output)!, "packs", "Keep2.gaf");
        Assert.Equal(original, File.ReadAllBytes(installed));
        Assert.Equal(original, File.ReadAllBytes(download));
        File.Delete(download);
        Directory.Delete(Source, recursive: true);

        Assert.Equal(new[] { "packs/Keep2.gaf", Path.GetFileName(Output) }, new AssetPackProject(Output).List());
        Assert.True(AssetPackValidator.Validate(installed).IsValid);
        using var copy = AssetsFile.LoadOrCreate(installed, null, false, register: false);
        var image = sheets.Load(copy, "stone.gts").Image;
        Assert.Equal("tower.png", image.AssetEntryName);
        Assert.Equal("Keep2.gaf", Path.GetFileName(image.AssetsFilePath));
    }
}
