using System.Text;
using System.Text.RegularExpressions;
using Gondwana;
using Gondwana.Assets;
using Gondwana.Demos.MazeChase;
using Gondwana.Drawing.Animation.GANI;
using Gondwana.Physics.Collisions;
using SkiaSharp;

namespace MazeChase.Tests;

public sealed class ArchiveTests
{
    private static string Source => Path.Combine(AppContext.BaseDirectory, "assets", MazeContent.Archive);

    [Fact]
    public void PackedDependenciesStayWithinTheArchive()
    {
        using var input = File.OpenRead(Source);
        using var archive = AssetsFile.Load(input, register: false);
        var serializers = Engine.Instance.Serializers;
        var entries = archive.GetAllEntries().ToList();

        foreach (var entry in entries)
        {
            using var stream = archive.Get(entry.AssetType, entry.AssetName)!;
            Assert.NotNull(stream);

            if (entry.AssetType == AssetTypes.Image)
            {
                using var image = SKBitmap.Decode(stream);
                Assert.NotNull(image);
                continue;
            }

            if (entry.AssetType == AssetTypes.Audio)
            {
                using var reader = new BinaryReader(stream);
                Assert.Equal("RIFF", Encoding.ASCII.GetString(reader.ReadBytes(4)));
                continue;
            }

            using var text = new StreamReader(stream);
            string json = text.ReadToEnd();
            Assert.DoesNotMatch(@"[A-Za-z]:[\\/]|""(?:FilePath|GtsPath|GaniPath|GsprPath)""\s*:\s*""", json);

            foreach (Match match in Regex.Matches(json, @"""AssetsFilePath""\s*:\s*""([^""]+)"""))
                Assert.Equal(MazeContent.Archive, match.Groups[1].Value);

            foreach (Match match in Regex.Matches(json, @"""AssetEntryName""\s*:\s*""([^""]+)"""))
                Assert.Contains(entries, item => item.AssetName == match.Groups[1].Value);
        }

        var sounds = serializers.Audio.Load(archive, "sound.gsnd");
        string[] names = ["ready", "warning", "eat", "extra", "clear", "fruit", "over", "record",
            "pacman_start", "pacman_move", "pacman_death", "pacman_scatter"];

        foreach (string name in names)
        {
            var resource = Assert.Single(sounds.Resources, sound => sound.Key == name);
            Assert.Contains(entries, e => e.AssetType == AssetTypes.Audio && e.AssetName == resource.AssetEntryName);
            Assert.Equal(name == "pacman_scatter", resource.IsLooping);
        }

        var sheets = serializers.Tilesheets.LoadAll(archive, "arcade.gts");
        Assert.All(sheets, sheet => Assert.Contains(entries,
            e => e.AssetType == AssetTypes.Image && e.AssetName == sheet.Image.AssetEntryName));
        var templates = serializers.Sprites.LoadAll(archive, "cast.gspr");
        var scene = serializers.Scenes.Load(archive, "maze.gscn");
        var animations = serializers.Animations.LoadDocument(archive, "motion.gani");
        Assert.All(scene.Layers.Single().Sprites, sprite => Assert.Contains(templates, t => t.Key == sprite.TemplateKey));
        Assert.All(templates, template => Assert.Contains(animations.StateMachines,
            machine => machine.Key == template.AnimationStateMachineKey));

        foreach (var machine in animations.StateMachines)
        {
            foreach (string key in machine.ReferencedCycleKeys())
                Assert.Contains(animations.Definitions, clip => clip.Key == key);
        }
    }

    [Fact]
    public void RuntimeUsesEditedPlayerTimingAndAllScenePlacementsFromBufferedGaf()
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        string copy = Path.Combine(root, MazeContent.Archive);
        File.Copy(Source, copy);

        try
        {
            var serializer = AnimationDefinitionSerializer.Instance;

            using (var edit = AssetsFile.LoadOrCreate(copy, null, false, register: false))
            {
                var document = serializer.LoadDocument(edit, "motion.gani");
                var cycle = document.Definitions.Single(c => c.Key == "player.default");
                cycle.Frames[0].DurationSeconds = 0.375;
                using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(serializer.ToDocumentJson(document)));
                edit.Add(AssetTypes.AnimationDefinition, "motion.gani", bytes);
                edit.Save();
            }

            using var stream = new MemoryStream(File.ReadAllBytes(copy));
            using var content = new MazeContent(stream);
            var replay = Engine.Instance.Managers.Animations.GetCycle("player.default");
            Assert.Equal(0.375, replay.CurrentFrameDurationSeconds);
            Assert.Equal(10, content.Actors.Count);
            Assert.Equal(4, content.Maze.Pickups.Count(i => content.Maze.Cells[i] == Cell.Power));
            Assert.All(content.Maze.Pickups, i => Assert.Contains(i, content.Maze.Reachable));
            Assert.Equal(CollisionProfileNames.Actor, content.Actors["player"].CollisionProfileName);
            var game = new ArcadeGame(content.Maze, new Leaderboard(new TestStore()), new Random(5), _ => { });
            var presenter = new ScenePresenter(content);
            game.Title();

            using var cabinet = new Cabinet(content);
            using var bitmap = new SKBitmap(MazeRuntime.Width, MazeRuntime.Height);
            using var canvas = new SKCanvas(bitmap);
            cabinet.Draw(canvas, game);
            game.Start(2);
            game.Key('<');
            var hero = game.Field.Hero;
            var ghost = new Walker("blinky", hero.Cell);
            Assert.True(content.Maze.Overlaps(hero, ghost));

            for (int i = 0; i < 360; i++)
            {
                game.Advance(1d / 60);
                presenter.Update(game);
            }

            cabinet.Draw(canvas, game);
            Assert.True(game.Players[0].Score > 0);
            Assert.Equal(hero.Position, content.Actors["player"].GetPosition());
            Assert.True(content.Actors["blinky"].SetState("fright"));
            Assert.True(content.Actors["blinky"].SetState("flash"));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
