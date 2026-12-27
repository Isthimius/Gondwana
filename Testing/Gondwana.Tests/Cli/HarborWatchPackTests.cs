using System.Drawing;
using System.Text;
using System.Xml.Linq;
using Gondwana.Assets;
using Gondwana.Cli.Catalog;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Drawing.Sprites;
using Gondwana.Physics.Collisions;
using Gondwana.Tooling.Assets;
using Spectre.Console.Cli;

namespace Gondwana.Tests.Cli;

public sealed partial class SemanticAssetPackTests
{
    [Fact]
    public void HarborWatchInstallsInTwoCleanGamesAndOnlyTheEditedCopyChanges()
    {
        const string fileName = "siege.fortifications.gaf";
        var repository = RepositoryRoot();
        var demo = Path.Combine(repository, "Demos", "AssetPacks", "Fortifications");

        foreach (var file in Directory.EnumerateFiles(Path.Combine(demo, "Source")))
            File.Copy(file, Path.Combine(Source, Path.GetFileName(file)));

        var svg = XDocument.Load(Path.Combine(demo, "harbor.svg"));
        var image = svg.Descendants(XName.Get("image", "http://www.w3.org/2000/svg")).Single();
        var pixels = Convert.FromBase64String(image.Attribute("href")!.Value.Split(',')[1]);
        File.WriteAllBytes(Path.Combine(Source, "harbor.png"), pixels);
        var sourcePack = Path.Combine(_root, "published", fileName);
        Command("assets", "pack", Source, sourcePack);
        Directory.Delete(Source, recursive: true);
        Command("assets", "validate", sourcePack, "--pack");
        var published = File.ReadAllBytes(sourcePack);
        var west = Install("West");
        var east = Install("East");
        var unchanged = File.ReadAllBytes(west.Game);
        CheckScenes(west.Game, west.Pack, 0.2);

        using (var archive = AssetsFile.LoadOrCreate(west.Pack, null, false, register: false))
        {
            var serializer = AnimationDefinitionSerializer.Instance;
            var damage = serializer.Load(archive, "damage.gani");
            damage.ThrottleTime = 0.45;
            using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(serializer.ToJson(damage)));
            archive.Add(AssetTypes.AnimationDefinition, "damage.gani", bytes);
            archive.Save();
        }

        CheckScenes(west.Game, west.Pack, 0.45);
        CheckScenes(east.Game, east.Pack, 0.2);
        Assert.Equal(unchanged, File.ReadAllBytes(west.Game));
        Assert.Equal(published, File.ReadAllBytes(east.Pack));
        Assert.Equal(published, File.ReadAllBytes(sourcePack));
        Assert.Throws<InvalidOperationException>(() => new AssetPackProject(west.Game).Install(sourcePack, update: true));

        (string Game, string Pack) Install(string name)
        {
            var project = Path.Combine(_root, name);
            var assets = Directory.CreateDirectory(Path.Combine(project, "Shared", "assets")).FullName;
            File.WriteAllText(Path.Combine(project, name + ".sln"), "");
            File.WriteAllText(Path.Combine(project, "Shared", name + ".Shared.csproj"), "<Project />");
            var game = Path.Combine(assets, name + ".gaf");
            File.Copy(Path.Combine(repository, "Tooling", "Gondwana.Templates", "templates", "Shared", "assets", "MyGame.gaf"), game);
            var starter = File.ReadAllBytes(game);
            var list = Path.Combine(assets, AssetPackInventory.FileName);
            var original = new AssetPackInventory { Packs = [new(name + ".gaf")] }.ToBytes();
            File.WriteAllBytes(list, original);
            var installed = Path.Combine(assets, "packs", fileName);
            Command("packs", "install", sourcePack, "--project", project);
            Assert.False(File.Exists(installed));
            Assert.Equal(original, File.ReadAllBytes(list));
            Command("packs", "install", sourcePack, "--project", project, "--commit");
            Assert.Equal(starter, File.ReadAllBytes(game));
            Assert.Equal(published, File.ReadAllBytes(installed));
            Assert.Equal(new[] { "packs/" + fileName, name + ".gaf" }, new AssetPackProject(game).List());
            var scenes = Path.Combine(demo, "Consumer", "ports.gscn");
            Command("assets", "replace", scenes, game, "--entry", "Main.gscn", "--type", "SceneDefinition", "--raw", "--commit");
            return (game, installed);
        }

        static void Command(params string[] args)
        {
            var app = new CommandApp();
            app.Configure(config => CliApplication.Configure(config));
            Assert.Equal(0, app.Run(args));
        }

        static string RepositoryRoot()
        {
            for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
                if (File.Exists(Path.Combine(folder.FullName, "Gondwana.sln")))
                    return folder.FullName;

            throw new DirectoryNotFoundException("Cannot locate the Harbor Watch sample.");
        }
    }

    private static void CheckScenes(string game, string pack, double interval)
    {
        var validation = AssetPackValidator.ValidateGame(game, [pack]);
        Assert.True(validation.IsValid, string.Join(Environment.NewLine, validation.Diagnostics));
        using var provider = AssetsFile.LoadOrCreate(pack, null, false, register: false);
        using var consumer = AssetsFile.LoadOrCreate(game, null, false, register: false);
        var serializers = Engine.Instance.Serializers;
        Assert.Empty(serializers.LoadAll(provider).Scenes);
        var scenes = serializers.LoadAll(consumer).Scenes;

        try
        {
            var manager = SpriteManager.Instance;
            var tower = manager.GetTemplate("siege.fortifications.tower");
            Assert.NotNull(tower);
            Assert.NotNull(manager.GetTemplate("siege.fortifications.flag"));
            Assert.Equal(2, manager.AllSprites.Count);
            var main = Assert.Single(manager.AllSprites, sprite => sprite.SceneLayer.Scene == scenes["Main"]);
            var harbor = Assert.Single(manager.AllSprites, sprite => sprite.SceneLayer.Scene == scenes["Harbor"]);
            Assert.NotEqual(main.GetPosition(), harbor.GetPosition());
            Assert.Equal(2, main.ZOrder);
            Assert.Equal(4, harbor.ZOrder);

            foreach (var sprite in new[] { main, harbor })
            {
                Assert.Same(tower, sprite.Template);
                Assert.Equal(new Size(20, 32), sprite.RenderSize);
                Assert.Equal(new Size(16, 8), sprite.CollisionArea.Size);
                Assert.Equal(23, sprite.CurrentFrame.Overhang.Top);
                Assert.Equal(new Rectangle(2, 23, 16, 8), sprite.CurrentFrame.CollisionArea);
                Assert.Equal(TileCollisionType.Blocking, sprite.CollisionType);
                Assert.Equal(interval, sprite.TileAnimator.CurrentCycle!.ThrottleTime);
            }

            main.Visible = false;
            Assert.True(harbor.Visible);
        }
        finally
        {
            foreach (var scene in scenes.Values)
                scene.Dispose();

            Clear();
        }
    }
}
