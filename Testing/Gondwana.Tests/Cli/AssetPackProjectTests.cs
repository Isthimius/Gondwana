using System.Text;
using Gondwana.Assets;
using Gondwana.Cli.Catalog;
using Gondwana.Tooling.Assets;
using Spectre.Console.Cli;

namespace Gondwana.Tests.Cli;

public sealed class AssetPackProjectTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("gondwana-project-").FullName;
    private string Assets => Path.Combine(_root, "Shared", "assets");
    private string Game => Path.Combine(Assets, "Game.gaf");
    private string Inventory => Path.Combine(Assets, AssetPackInventory.FileName);
    private string Destination(string id) => Path.Combine(Assets, "packs", id + ".gaf");
    private AssetPackProject Open() => new(Game);

    public AssetPackProjectTests()
    {
        Directory.CreateDirectory(Assets);
        File.WriteAllText(Path.Combine(_root, "Game.sln"), "");
        File.WriteAllText(Path.Combine(_root, "Shared", "Game.Shared.csproj"), "<Project />");
        using var game = AssetsFile.LoadOrCreate(Game, null, false, register: false);
        game.Save();
    }

    [Fact]
    public void PreviewIsReadOnlyAndSharedDependenciesSurviveUntilTheLastRootIsRemoved()
    {
        var original = File.ReadAllBytes(Game);
        var source = Save("art");
        var bytes = File.ReadAllBytes(source);
        var first = Save("maps", "art");
        var second = Save("actors", "art");
        var plan = Open().Install(first);
        Assert.Equal(3, plan.ChangedFiles);
        Assert.False(File.Exists(Inventory));
        Assert.False(Directory.Exists(Path.GetDirectoryName(Destination("maps"))));
        plan.Commit();
        Assert.Equal(bytes, File.ReadAllBytes(Destination("art")));
        Assert.Equal(0, Open().Install(first).ChangedFiles);
        Open().Install(second).Commit();

        using (var stream = File.OpenRead(Inventory))
        {
            var inventory = AssetPackInventory.Read(stream);
            Assert.Equal(["art", "actors", "maps"], inventory.Packs.Select(p => p.Id));
            Assert.False(inventory.Packs[0].IsRoot);
        }

        Assert.Throws<InvalidOperationException>(() => Open().Remove("art"));
        Open().Remove("maps").Commit();
        Assert.True(File.Exists(Destination("art")));
        Open().Remove("actors").Commit();
        Assert.False(File.Exists(Destination("art")));
        Assert.False(File.Exists(Inventory));
        Assert.Equal(bytes, File.ReadAllBytes(source));
        Assert.Equal(original, File.ReadAllBytes(Game));
    }

    [Fact]
    public void InstallAllowsPrefixWarningsButRejectsConflictingKeysBeforeWriting()
    {
        var art = Save("art");
        Add(art, "tower.gspr", """{"Key":"tower"}""");
        var plan = Open().Install(art);
        Assert.Contains(plan.Preview, line => line.StartsWith("Warning:", StringComparison.Ordinal) &&
            line.Contains("tower", StringComparison.Ordinal));
        plan.Commit();
        Assert.True(File.Exists(Destination("art")));

        var other = Save("other");
        Add(other, "castle.gspr", """{"Key":"TOWER"}""");
        var error = Assert.Throws<InvalidDataException>(() => Open().Install(other));
        Assert.Contains("also supplied", error.Message);
        Assert.DoesNotContain("prefix", error.Message);
        Assert.False(File.Exists(Destination("other")));
    }

    [Fact]
    public void UpdatingAnIndirectPackDoesNotPromoteItButAnExplicitInstallDoes()
    {
        var art = Save("art");
        Open().Install(Save("maps", "art")).Commit();
        Assert.Equal(0, Open().Install(art, update: true).ChangedFiles);
        Open().Install(art).Commit();
        Assert.Throws<InvalidOperationException>(() => Open().Remove("art"));
        Open().Remove("maps").Commit();
        Assert.Single(Open().List());
        Open().Remove("art").Commit();
        Assert.Empty(Open().List());
    }

    [Fact]
    public void LocalEditsPreventReplacementAndRemoval()
    {
        var art = Save("art");
        Open().Install(art).Commit();
        Add(Destination("art"), "custom.gspr", """{"Key":"art.custom"}""");
        var edited = File.ReadAllBytes(Destination("art"));
        Assert.Contains("locally modified", Assert.Single(Open().List()));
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
        Save("art", version: "2.0.0");
        Assert.Throws<InvalidOperationException>(() => Open().Install(art));
        Assert.Contains("art.tower", Assert.Throws<InvalidDataException>(() => Open().Install(art, update: true)).Message);
        Assert.Throws<InvalidDataException>(() => Open().Remove("art"));
        Assert.Contains("1.0.0", Assert.Single(Open().List()));
        Add(art, "tower.gspr", """{"Key":"art.tower"}""");
        Open().Install(art, update: true).Commit();
        Assert.Contains("2.0.0", Assert.Single(Open().List()));
    }

    [Fact]
    public void RefusesUnmanagedTargetsAndWrongDependencyVersions()
    {
        Save("art", version: "2.0.0");
        Assert.Throws<InvalidDataException>(() => Open().Install(Save("maps", "art")));
        Directory.CreateDirectory(Path.GetDirectoryName(Destination("maps"))!);
        File.WriteAllText(Destination("maps"), "unmanaged");
        Assert.Throws<IOException>(() => Open().Install(Save("maps")));
        Assert.Equal("unmanaged", File.ReadAllText(Destination("maps")));
        Assert.False(File.Exists(Inventory));
    }

    [Fact]
    public void StaleInventoryCannotRetireAnUnrelatedPack()
    {
        Open().Install(Save("art")).Commit();
        Open().Install(Save("maps")).Commit();
        AssetPackInventory inventory;

        using (var stream = File.OpenRead(Inventory))
            inventory = AssetPackInventory.Read(stream);

        inventory.Packs[0] = inventory.Packs[0] with { IsRoot = false };
        File.WriteAllBytes(Inventory, inventory.ToBytes());
        Assert.Contains("unreachable", Assert.Throws<InvalidDataException>(() => Open()).Message);
        Assert.True(File.Exists(Destination("art")));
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
    [InlineData("../outside")]
    [InlineData("con")]
    [InlineData("/root")]
    public void InventoryCannotRedirectPackPaths(string id)
    {
        var inventory = new AssetPackInventory { Packs = [new(id, "1.0.0", new string('0', 64), true)] };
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
        Assert.False(File.Exists(Inventory));
    }

    private static int Run(params string[] args)
    {
        var app = new CommandApp();
        app.Configure(config => CliApplication.Configure(config));
        return app.Run(args);
    }

    private string Save(string id, string? dependency = null, string version = "1.0.0")
    {
        var path = Path.Combine(_root, id + ".gaf");
        using var archive = AssetsFile.LoadOrCreate(path, null, false, register: false);
        AssetPackManifestEditor.Write(archive, new()
        {
            Id = id,
            DisplayName = id,
            Version = version,
            Dependencies = dependency is null ? [] : [new() { Id = dependency, Version = "1.0.0" }]
        });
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
